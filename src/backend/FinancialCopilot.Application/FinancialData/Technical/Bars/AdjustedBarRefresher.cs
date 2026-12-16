using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;

namespace FinancialCopilot.Application.FinancialData.Technical.Bars;

/// <summary>
/// Feature 199 B5: builds one instrument's adjusted bars and stores them without rewriting history.
/// <list type="bullet">
/// <item>Same adjustment (<see cref="AdjustedBarRefresher.DataVersion"/>) and every stored day unchanged: only days after
/// the last stored one are appended to the current generation.</item>
/// <item>Anything else (a new or changed event, a provisional factor, a corrected or back-filled raw bar, or
/// <c>force</c>): a new generation; the previous one stays readable, marked superseded.</item>
/// </list>
/// Flags of already stored days are not compared, so a purged band row or a new band period does not churn
/// generations; a forced rebuild re-evaluates them.
/// </summary>
public sealed class AdjustedBarRefresher(
    IAdjustedBarInputs inputs,
    IAdjustedBarStore store,
    AdjustedBarSettings settings)
{
    public async Task<AdjustedBarRefreshResult> RefreshAsync(
        long insCode,
        DateOnly asOf,
        bool force,
        CancellationToken cancellationToken)
    {
        var input = await inputs.LoadAsync(insCode, asOf, cancellationToken);
        if (input.Bars.Count == 0)
            return new AdjustedBarRefreshResult(insCode, AdjustedBarRefreshOutcome.NoBars, 0, 0, null);

        var built = Build(input, asOf, settings);
        var version = DataVersion(built, input.BaseVolume, input.MarketBandPeriods, input.Source,
            settings.DerivedAdjustments && input.Source is null);
        var current = await store.GetCurrentAsync(insCode, cancellationToken);

        var (append, reason) = force ? (null, "forced") : Plan(current, version, built);
        if (append is null)
        {
            var generation = await store.SaveGenerationAsync(insCode, version, asOf, reason, built, cancellationToken);
            return new AdjustedBarRefreshResult(insCode, AdjustedBarRefreshOutcome.NewGeneration, generation, built.Count, reason);
        }

        if (append.Count == 0)
            return new AdjustedBarRefreshResult(insCode, AdjustedBarRefreshOutcome.Unchanged, current!.Generation, 0, null);

        await store.AppendAsync(insCode, current!.Generation, asOf, append, cancellationToken);
        return new AdjustedBarRefreshResult(insCode, AdjustedBarRefreshOutcome.Appended, current.Generation, append.Count, null);
    }

    public static IReadOnlyList<AdjustedDailyBar> Build(AdjustedBarInputs input, DateOnly asOf, AdjustedBarSettings settings)
    {
        var missed = MissedMarketDays(input.Bars.Select(bar => bar.TradingDate).ToArray(), input.MarketTradingDays);
        var periods = input.MarketBandPeriods is { Count: > 0 } market ? market : settings.BandPeriods;
        var context = new TechnicalBarContext(
            input.ShareCountChangedExDates,
            date => BandOnDay.From(date, input.StoredBands.GetValueOrDefault(date), periods),
            date => missed.GetValueOrDefault(date),
            settings.Flags,
            input.BaseVolume,
            settings.DerivedAdjustments && input.Source is null);
        return TechnicalBarBuilder.Build(input.Bars, input.Events, asOf, context);
    }

    /// <summary>
    /// Null when a new generation is needed (with the reason), otherwise the bars to append (possibly none).
    /// </summary>
    public static (IReadOnlyList<AdjustedDailyBar>? Append, string? Reason) Plan(
        StoredBarGeneration? current,
        string version,
        IReadOnlyList<AdjustedDailyBar> built)
    {
        if (current is null)
            return (null, "first build");
        if (current.DataVersion != version)
            return (null, "adjustment changed");

        var byDate = built.ToDictionary(bar => bar.TradingDate);
        foreach (var stored in current.Bars)
        {
            if (!byDate.TryGetValue(stored.TradingDate, out var bar))
                return (null, $"stored day {stored.TradingDate:yyyy-MM-dd} no longer has a raw bar");
            if (Key(bar) != stored)
                return (null, $"raw or factor changed on {stored.TradingDate:yyyy-MM-dd}");
        }

        var lastStored = current.Bars.Count == 0 ? DateOnly.MinValue : current.Bars.Max(bar => bar.TradingDate);
        var storedDates = current.Bars.Select(bar => bar.TradingDate).ToHashSet();
        var added = built.Where(bar => !storedDates.Contains(bar.TradingDate)).ToArray();
        if (added.Any(bar => bar.TradingDate < lastStored))
            return (null, "older days were added (back-fill)");
        return (added, null);
    }

    public static StoredBarKey Key(AdjustedDailyBar bar) =>
        new(bar.TradingDate, bar.Raw.Open, bar.Raw.High, bar.Raw.Low, bar.Raw.Close, bar.Raw.Last, bar.Raw.Yesterday,
            bar.Raw.Volume, bar.Factor, bar.VolumeFactor);

    /// <summary>
    /// Hash of the adjustment applied to the series: every date where the price or volume factor changes, with the
    /// factors after it, whether a provisional factor is in force, and the base volume used for the below-base-volume
    /// flag (so a new base volume re-evaluates the flags), and the market's applied band periods (B13, so applying new
    /// periods re-evaluates the limit flags once). Raw bars are compared separately.
    /// </summary>
    public static string DataVersion(IReadOnlyList<AdjustedDailyBar> bars, decimal? baseVolume = null,
        IReadOnlyList<PriceBandPeriod>? marketBandPeriods = null, string? source = null, bool derivedAdjustments = false)
    {
        // Newest first from factor 1, so days added before the first stored one (with the same factor) change nothing.
        // v2 (2026-12-14): close outside the day's range became a fact flag, so every instrument is re-flagged once.
        // v3 (BUG-158): factors from the base-price chain and the derived-adjustment fact flag (switch on only).
        var text = new StringBuilder(derivedAdjustments ? "v3" : "v2");
        var previousFactor = 1m;
        var previousVolumeFactor = 1m;
        foreach (var bar in bars.Reverse())
        {
            if (bar.Factor == previousFactor && bar.VolumeFactor == previousVolumeFactor)
                continue;
            text.Append(CultureInfo.InvariantCulture, $"|{bar.TradingDate:yyyyMMdd}:{bar.Factor}:{bar.VolumeFactor}");
            previousFactor = bar.Factor;
            previousVolumeFactor = bar.VolumeFactor;
        }

        if (bars.Any(bar => bar.Defects.HasFlag(BarDefectFlags.ProvisionalAdjustment)))
            text.Append("|provisional");
        if (baseVolume is > 0)
            text.Append(CultureInfo.InvariantCulture, $"|basevol:{baseVolume.Value:0.####}");
        foreach (var period in marketBandPeriods ?? [])
            text.Append(CultureInfo.InvariantCulture, $"|band:{period.From:yyyyMMdd}-{period.To:yyyyMMdd}:{period.Percent:0.###}");
        // Change "index gauges": the source of the raw bars when it is not the trade rows.
        if (!string.IsNullOrEmpty(source))
            text.Append("|src:").Append(source);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>For each bar after the first, the market trading days strictly between it and the previous bar.</summary>
    public static IReadOnlyDictionary<DateOnly, int> MissedMarketDays(IReadOnlyList<DateOnly> barDates, IReadOnlyList<DateOnly> marketDays)
    {
        var result = new Dictionary<DateOnly, int>();
        if (marketDays.Count == 0)
            return result;
        var sorted = marketDays as DateOnly[] ?? marketDays.ToArray();
        for (var index = 1; index < barDates.Count; index++)
        {
            var from = LowerBound(sorted, barDates[index - 1].AddDays(1));
            var to = LowerBound(sorted, barDates[index]);
            result[barDates[index]] = Math.Max(0, to - from);
        }

        return result;
    }

    private static int LowerBound(DateOnly[] sorted, DateOnly value)
    {
        var index = Array.BinarySearch(sorted, value);
        return index >= 0 ? index : ~index;
    }
}
