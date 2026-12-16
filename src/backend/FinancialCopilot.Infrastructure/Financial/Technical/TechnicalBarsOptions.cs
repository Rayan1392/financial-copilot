using System.Globalization;
using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>
/// Feature 199 B5 settings, section <c>TechnicalBars</c>. The nightly refresh is off until <see cref="Enabled"/> is
/// set; a single instrument can always be rebuilt from the admin endpoint.
/// </summary>
public sealed class TechnicalBarsOptions
{
    public const string SectionName = "TechnicalBars";

    /// <summary>Nightly refresh of every instrument by the worker.</summary>
    public bool Enabled { get; init; }

    /// <summary>Tehran time of the nightly refresh, after the live feed's end-of-day reads.</summary>
    public string RunAtTehran { get; init; } = "21:30";

    /// <summary>Instruments with fewer stored days are not built.</summary>
    public int MinimumBars { get; init; } = 20;

    /// <summary>Pause between two instruments of the nightly refresh, to keep the database responsive.</summary>
    public int DelayBetweenInstrumentsMs { get; init; } = 50;

    public int PostHaltMinimumMissedDays { get; init; } = 5;

    public decimal BandTolerancePercent { get; init; } = 0.15m;

    /// <summary>
    /// BUG-158: adjustment factors from the exchange's base price over the whole history (capital increases and fund
    /// unit splits the AdjPrice feed lacks). Off: AdjPrice events plus the 10-day provisional rule, as before. Turning it
    /// on changes the data version, so the next nightly writes a new generation for every instrument.
    /// </summary>
    public bool DerivedAdjustments { get; init; }

    /// <summary>
    /// Band percent by period before stored bands exist, «yyyy-MM-dd..yyyy-MM-dd=5» (end optional). Empty: old bars get
    /// <c>limit-unknown</c> (design §4.2; the owner or an analyst supplies the history).
    /// </summary>
    public string[] BandPeriods { get; init; } = [];

    /// <summary>
    /// B7: defect tolerance per consumer family (<c>IndicatorFamily</c> name), e.g.
    /// <c>TechnicalBars__Tolerances__CloseBased__DegradedMaxDefectiveBars=2</c>. Missing families use the default.
    /// </summary>
    public Dictionary<string, ToleranceOptions> Tolerances { get; init; } = [];

    public sealed class ToleranceOptions
    {
        public int OkMaxDefectiveBars { get; init; }
        public int DegradedMaxDefectiveBars { get; init; } = 1;
        public decimal DegradedMaxShare { get; init; } = 0.02m;
    }

    public DefectTolerance ToleranceFor(IndicatorFamily family) =>
        Tolerances.TryGetValue(family.ToString(), out var value)
            ? new DefectTolerance(value.OkMaxDefectiveBars, value.DegradedMaxDefectiveBars, value.DegradedMaxShare)
            : DefectTolerance.Default;

    private bool TolerancesValid =>
        Tolerances.All(pair =>
            Enum.TryParse<IndicatorFamily>(pair.Key, ignoreCase: false, out _) &&
            pair.Value.OkMaxDefectiveBars >= 0 && pair.Value.DegradedMaxDefectiveBars >= pair.Value.OkMaxDefectiveBars &&
            pair.Value.DegradedMaxShare is >= 0 and <= 1);

    public bool IsValid =>
        TolerancesValid &&
        TimeOnly.TryParseExact(RunAtTehran, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) &&
        MinimumBars is >= 1 and <= 5000 && DelayBetweenInstrumentsMs is >= 0 and <= 10_000 &&
        PostHaltMinimumMissedDays is >= 1 and <= 100 && BandTolerancePercent is >= 0 and <= 2 &&
        TryParsePeriods(BandPeriods, out _);

    public TimeOnly RunAt => TimeOnly.ParseExact(RunAtTehran, "HH:mm", CultureInfo.InvariantCulture);

    public AdjustedBarSettings ToSettings()
    {
        if (!TryParsePeriods(BandPeriods, out var periods))
            throw new InvalidOperationException("TechnicalBars:BandPeriods is not valid.");
        return new AdjustedBarSettings(periods, new BarFlagSettings(PostHaltMinimumMissedDays, BandTolerancePercent), DerivedAdjustments);
    }

    public static bool TryParsePeriods(IReadOnlyList<string> entries, out IReadOnlyList<PriceBandPeriod> periods)
    {
        var parsed = new List<PriceBandPeriod>();
        periods = parsed;
        foreach (var entry in entries)
        {
            var parts = entry.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || !decimal.TryParse(parts[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var percent))
                return false;
            var range = parts[0].Split("..", 2, StringSplitOptions.TrimEntries);
            if (range.Length != 2 || !DateOnly.TryParseExact(range[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
                return false;
            DateOnly? to = null;
            if (range[1].Length > 0)
            {
                if (!DateOnly.TryParseExact(range[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
                    return false;
                to = end;
            }

            try
            {
                parsed.Add(new PriceBandPeriod(from, to, percent));
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        var ordered = parsed.OrderBy(period => period.From).ToArray();
        for (var index = 1; index < ordered.Length; index++)
        {
            if (ordered[index - 1].To is not { } end || end >= ordered[index].From)
                return false;
        }

        return true;
    }
}
