namespace FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;

/// <summary>An evaluated, applied adjustment event with a known ex-date.</summary>
public sealed record AppliedPriceAdjustment(
    DateOnly SourceDate,
    DateOnly ExDate,
    decimal Factor,
    PriceAdjustmentEventStatus Status);

/// <summary>
/// A factor taken from the exchange's base price on a recent day that no stored event explains yet
/// (the provider's list may lag an ex-date). Flagged; replaced once the event is stored and evaluated.
/// </summary>
public sealed record ProvisionalPriceAdjustment(
    DateOnly ExDate,
    decimal Factor,
    decimal PreviousClose,
    decimal PriceYesterday);

/// <param name="RawClose">Stored close; never changed.</param>
/// <param name="Factor">Product of the factors of every event (and provisional factor) whose ex-date is after this day and on or before the as-of date.</param>
/// <param name="AdjustedClose">RawClose × Factor, 4 decimals.</param>
public sealed record AdjustedPricePoint(
    DateOnly TradingDate,
    decimal RawClose,
    decimal Factor,
    decimal AdjustedClose);

/// <param name="AsOf">Only data dated on or before this day, and events with an ex-date on or before it, are used.</param>
/// <param name="Points">Oldest first.</param>
/// <param name="EventsApplied">Events whose ex-date falls inside the series and on or before <paramref name="AsOf"/>.</param>
public sealed record AdjustedPriceSeries(
    DateOnly AsOf,
    IReadOnlyList<AdjustedPricePoint> Points,
    IReadOnlyList<AppliedPriceAdjustment> EventsApplied,
    IReadOnlyList<ProvisionalPriceAdjustment> ProvisionalAdjustments)
{
    public IReadOnlyList<decimal> AdjustedCloses => Points.Select(point => point.AdjustedClose).ToArray();

    public bool HasProvisionalAdjustment => ProvisionalAdjustments.Count > 0;
}

/// <summary>
/// Backward adjustment as of a date (Feature 169, design 5.6), with no look-ahead: a close on day t is
/// multiplied by every applied event with t &lt; ex-date ≤ as-of. Closes on or after the newest ex-date
/// stay raw. Raw data is never changed; this only computes.
/// <para>
/// Provisional factor: within the last <see cref="ProvisionalLookbackTradingDays"/> trading days, a day
/// whose base price is more than <see cref="ProvisionalGapThreshold"/> below the previous close and that
/// no event explains gets factor base ÷ previous close, flagged.
/// </para>
/// </summary>
public static class BackwardAdjustment
{
    public const decimal ProvisionalGapThreshold = 0.005m;
    public const int ProvisionalLookbackTradingDays = 10;
    public const int AdjustedCloseDecimals = 4;

    public static AdjustedPriceSeries Adjust(
        IReadOnlyCollection<DailyPricePoint> raw,
        IReadOnlyCollection<AppliedPriceAdjustment> events,
        DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(raw);
        ArgumentNullException.ThrowIfNull(events);

        var days = raw
            .Where(point => point.TradingDate <= asOf && point.ClosingPrice > 0)
            .GroupBy(point => point.TradingDate)
            .Select(group => new DailyPricePoint(
                group.Key, group.Max(point => point.ClosingPrice), group.Max(point => point.PriceYesterday)))
            .OrderBy(point => point.TradingDate)
            .ToArray();
        if (days.Length == 0) return new AdjustedPriceSeries(asOf, [], [], []);

        var known = events
            .Where(item => item.ExDate <= asOf &&
                           PriceAdjustmentEventRules.IsApplied(item.Status) &&
                           item.Factor >= PriceAdjustmentEventRules.MinimumFactor &&
                           item.Factor <= PriceAdjustmentEventRules.MaximumFactor)
            .ToArray();
        var used = known
            .Where(item => item.ExDate > days[0].TradingDate)
            .OrderBy(item => item.ExDate)
            .ThenBy(item => item.SourceDate)
            .ToArray();

        var explainedDays = known.Select(item => item.ExDate).ToHashSet();
        var provisional = new List<ProvisionalPriceAdjustment>();
        for (var index = Math.Max(1, days.Length - ProvisionalLookbackTradingDays); index < days.Length; index++)
        {
            var day = days[index];
            var previousClose = days[index - 1].ClosingPrice;
            if (day.PriceYesterday is not > 0 || explainedDays.Contains(day.TradingDate)) continue;
            var ratio = day.PriceYesterday.Value / previousClose;
            if (ratio >= 1 - ProvisionalGapThreshold || ratio < PriceAdjustmentEventRules.MinimumFactor) continue;
            provisional.Add(new ProvisionalPriceAdjustment(
                day.TradingDate,
                PriceAdjustmentSourceRow.RoundToSignificantDigits(ratio, PriceAdjustmentSourceRow.FactorSignificantDigits),
                previousClose,
                day.PriceYesterday.Value));
        }

        // Walk from the newest day back, multiplying in each factor once its ex-date is passed.
        var boundaries = used.Select(item => (item.ExDate, item.Factor))
            .Concat(provisional.Select(item => (item.ExDate, item.Factor)))
            .OrderByDescending(item => item.ExDate)
            .ToArray();
        var points = new AdjustedPricePoint[days.Length];
        var factor = 1m;
        var next = 0;
        for (var index = days.Length - 1; index >= 0; index--)
        {
            var day = days[index];
            while (next < boundaries.Length && boundaries[next].ExDate > day.TradingDate)
            {
                factor *= boundaries[next].Factor;
                next++;
            }

            points[index] = new AdjustedPricePoint(
                day.TradingDate,
                day.ClosingPrice,
                factor,
                Math.Round(day.ClosingPrice * factor, AdjustedCloseDecimals, MidpointRounding.AwayFromZero));
        }

        return new AdjustedPriceSeries(asOf, points, used, provisional);
    }
}
