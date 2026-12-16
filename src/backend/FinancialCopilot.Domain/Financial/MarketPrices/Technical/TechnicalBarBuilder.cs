using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical;

/// <summary>One instrument's bar with adjusted prices and its flags. The raw bar is kept unchanged beside them.</summary>
/// <param name="Factor">The Feature 169 backward factor of this day as of the build date (prices are multiplied by it).</param>
/// <param name="VolumeFactor">Product of the factors of only those events that changed the share count; volume is divided by it.</param>
public sealed record AdjustedDailyBar(
    RawDailyBar Raw,
    decimal Factor,
    decimal? Open,
    decimal? High,
    decimal? Low,
    decimal Close,
    decimal? Last,
    decimal VolumeFactor,
    long Volume,
    BarFactFlags Facts,
    BarDefectFlags Defects)
{
    public DateOnly TradingDate => Raw.TradingDate;
}

/// <summary>Inputs of one instrument's build besides its bars and events.</summary>
/// <param name="ShareCountChangedExDates">Ex-dates around which the instrument's total share count changed (capital increase); only these events adjust volume.</param>
/// <param name="Band">The band known for a trading date.</param>
/// <param name="MissedMarketTradingDays">For a trading date, the market trading days since the instrument's previous bar on which it had none.</param>
public sealed record TechnicalBarContext(
    IReadOnlySet<DateOnly> ShareCountChangedExDates,
    Func<DateOnly, BandOnDay> Band,
    Func<DateOnly, int> MissedMarketTradingDays,
    BarFlagSettings Settings,
    decimal? BaseVolume = null,
    bool DerivedAdjustments = false)
{
    public static TechnicalBarContext Without(BarFlagSettings? settings = null) =>
        new(new HashSet<DateOnly>(), _ => BandOnDay.Unknown, _ => 0, settings ?? BarFlagSettings.Default);
}

/// <summary>
/// Feature 199 B4 (design §4.5): adjusts open/high/low/close/last with the single Feature 169 backward factor, so the
/// adjusted close equals <see cref="BackwardAdjustment"/>'s for every day, and adjusts volume only by events that
/// changed the share count. Other events leave volume as published and flag the first
/// <see cref="VolumeUnadjustedTradingDays"/> bars from their ex-date, because a volume window there mixes both share
/// bases. Days covered by a provisional factor are flagged. Raw data is never changed; this only computes.
/// </summary>
public static class TechnicalBarBuilder
{
    public const int VolumeUnadjustedTradingDays = 20;

    public static IReadOnlyList<AdjustedDailyBar> Build(
        IReadOnlyCollection<RawDailyBar> bars,
        IReadOnlyCollection<AppliedPriceAdjustment> events,
        DateOnly asOf,
        TechnicalBarContext context)
    {
        ArgumentNullException.ThrowIfNull(bars);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(context);

        var days = bars.Where(bar => bar.TradingDate <= asOf).OrderBy(bar => bar.TradingDate).ToArray();
        if (days.Select(bar => bar.TradingDate).Distinct().Count() != days.Length)
            throw new ArgumentException("One bar per trading date is expected.", nameof(bars));
        if (days.Length == 0)
            return [];
        if (context.DerivedAdjustments)
            return BuildFromBaseGaps(days, events, asOf, context);

        var series = BackwardAdjustment.Adjust(
            days.Select(bar => new DailyPricePoint(bar.TradingDate, bar.Close, bar.Yesterday)).ToArray(), events, asOf);
        var factors = series.Points.ToDictionary(point => point.TradingDate, point => point.Factor);

        var volumeEvents = series.EventsApplied
            .Where(item => context.ShareCountChangedExDates.Contains(item.ExDate))
            .ToArray();
        var unadjustedFrom = series.EventsApplied
            .Where(item => !context.ShareCountChangedExDates.Contains(item.ExDate))
            .Select(item => item.ExDate)
            .Concat(series.ProvisionalAdjustments.Select(item => item.ExDate))
            .ToArray();
        var newestProvisional = series.ProvisionalAdjustments.Count == 0
            ? (DateOnly?)null
            : series.ProvisionalAdjustments.Max(item => item.ExDate);

        var volumeUnadjusted = new HashSet<DateOnly>();
        foreach (var exDate in unadjustedFrom)
        {
            foreach (var bar in days.Where(bar => bar.TradingDate >= exDate).Take(VolumeUnadjustedTradingDays))
                volumeUnadjusted.Add(bar.TradingDate);
        }

        var result = new AdjustedDailyBar[days.Length];
        for (var index = 0; index < days.Length; index++)
        {
            var bar = days[index];
            var factor = factors[bar.TradingDate];
            var volumeFactor = volumeEvents.Where(item => item.ExDate > bar.TradingDate).Aggregate(1m, (product, item) => product * item.Factor);
            var (facts, defects) = BarFlagRules.Evaluate(
                bar, context.Band(bar.TradingDate), context.MissedMarketTradingDays(bar.TradingDate), context.Settings);
            if (volumeUnadjusted.Contains(bar.TradingDate))
                defects |= BarDefectFlags.VolumeUnadjusted;
            if (newestProvisional is { } provisional && bar.TradingDate < provisional)
                defects |= BarDefectFlags.ProvisionalAdjustment;
            var volume = (long)Math.Round(bar.Volume / volumeFactor, MidpointRounding.AwayFromZero);
            // Owner 2026-12-14 (OQ-486): the latest base volume is the yardstick for every day; compared with the
            // volume in today's share terms. A fact, never a defect.
            if (context.BaseVolume is > 0 && !facts.HasFlag(BarFactFlags.ZeroTradeDay) && volume < context.BaseVolume)
                facts |= BarFactFlags.BelowBaseVolume;

            result[index] = new AdjustedDailyBar(
                bar,
                factor,
                Scale(bar.Open, factor),
                Scale(bar.High, factor),
                Scale(bar.Low, factor),
                Scale(bar.Close, factor),
                Scale(bar.Last, factor),
                volumeFactor,
                volume,
                facts,
                defects);
        }

        return result;
    }

    /// <summary>
    /// BUG-158 (switch <c>TechnicalBars:DerivedAdjustments</c>): factors from <see cref="BaseGapAdjustment"/> over the whole
    /// history. A capital increase or unit split (factor at or below the share-count threshold, OQ-557) or a known
    /// share-count change adjusts volume; other boundaries leave volume as published and flag the next
    /// <see cref="VolumeUnadjustedTradingDays"/> bars. A derived or confirmed boundary marks its ex-date bar with the
    /// fact <see cref="BarFactFlags.DerivedAdjustment"/>; only provisional ones (newest days) are a defect.
    /// </summary>
    private static IReadOnlyList<AdjustedDailyBar> BuildFromBaseGaps(
        RawDailyBar[] days,
        IReadOnlyCollection<AppliedPriceAdjustment> events,
        DateOnly asOf,
        TechnicalBarContext context)
    {
        var resolved = BaseGapAdjustment.Resolve(
            days.Select(bar => new DailyPricePoint(bar.TradingDate, bar.Close, bar.Yesterday)).ToArray(), events, asOf,
            context.MissedMarketTradingDays);
        var dates = days.Select(bar => bar.TradingDate).ToArray();
        var factors = resolved.FactorsFor(dates);
        bool AdjustsVolume(AdjustmentBoundary boundary) =>
            boundary.ChangesShareCount || context.ShareCountChangedExDates.Contains(boundary.ExDate);
        var volumeFactors = resolved.FactorsFor(dates, AdjustsVolume);

        var volumeUnadjusted = new HashSet<DateOnly>();
        foreach (var boundary in resolved.Boundaries.Where(boundary => !AdjustsVolume(boundary)))
        {
            foreach (var bar in days.Where(bar => bar.TradingDate >= boundary.ExDate).Take(VolumeUnadjustedTradingDays))
                volumeUnadjusted.Add(bar.TradingDate);
        }

        var derivedDays = resolved.Boundaries
            .Where(boundary => boundary.Source is AdjustmentBoundarySource.Derived or AdjustmentBoundarySource.Confirmed)
            .Select(boundary => boundary.ExDate)
            .ToHashSet();
        var provisional = resolved.Boundaries.Where(boundary => boundary.Source == AdjustmentBoundarySource.Provisional).ToArray();
        DateOnly? newestProvisional = provisional.Length == 0 ? null : provisional.Max(boundary => boundary.ExDate);

        var result = new AdjustedDailyBar[days.Length];
        for (var index = 0; index < days.Length; index++)
        {
            var bar = days[index];
            var factor = factors[bar.TradingDate];
            var volumeFactor = volumeFactors[bar.TradingDate];
            var (facts, defects) = BarFlagRules.Evaluate(
                bar, context.Band(bar.TradingDate), context.MissedMarketTradingDays(bar.TradingDate), context.Settings);
            if (derivedDays.Contains(bar.TradingDate))
                facts |= BarFactFlags.DerivedAdjustment;
            if (volumeUnadjusted.Contains(bar.TradingDate))
                defects |= BarDefectFlags.VolumeUnadjusted;
            if (newestProvisional is { } newest && bar.TradingDate < newest)
                defects |= BarDefectFlags.ProvisionalAdjustment;
            var volume = (long)Math.Round(bar.Volume / volumeFactor, MidpointRounding.AwayFromZero);
            if (context.BaseVolume is > 0 && !facts.HasFlag(BarFactFlags.ZeroTradeDay) && volume < context.BaseVolume)
                facts |= BarFactFlags.BelowBaseVolume;

            result[index] = new AdjustedDailyBar(
                bar,
                factor,
                Scale(bar.Open, factor),
                Scale(bar.High, factor),
                Scale(bar.Low, factor),
                Scale(bar.Close, factor),
                Scale(bar.Last, factor),
                volumeFactor,
                volume,
                facts,
                defects);
        }

        return result;
    }

    private static decimal Scale(decimal value, decimal factor) =>
        Math.Round(value * factor, BackwardAdjustment.AdjustedCloseDecimals, MidpointRounding.AwayFromZero);

    private static decimal? Scale(decimal? value, decimal factor) => value is { } price ? Scale(price, factor) : null;
}
