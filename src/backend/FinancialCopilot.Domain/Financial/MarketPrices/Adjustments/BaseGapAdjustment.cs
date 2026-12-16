namespace FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;

/// <summary>Where an adjustment boundary of <see cref="BaseGapAdjustment"/> comes from.</summary>
public enum AdjustmentBoundarySource
{
    /// <summary>Base price below the previous close with no published event on that day: factor from the base price.</summary>
    Derived,

    /// <summary>A published (AdjPrice) event whose factor the base-price gap of its ex-date confirms.</summary>
    Confirmed,

    /// <summary>A published event on a day whose base price is not stored, so the chain cannot check it; applied as published.</summary>
    Published,

    /// <summary>A base-price gap on one of the newest stored days; applied, but the exchange may still correct it.</summary>
    Provisional
}

/// <param name="ExDate">First day priced on the new basis; closes before it are multiplied by <paramref name="Factor"/>.</param>
/// <param name="ChangesShareCount">Factor at or below <see cref="BaseGapAdjustment.ShareCountFactorThreshold"/> (capital increase or unit split, OQ-557).</param>
public sealed record AdjustmentBoundary(
    DateOnly ExDate,
    decimal Factor,
    AdjustmentBoundarySource Source,
    decimal? PreviousClose,
    decimal? PriceYesterday,
    bool ChangesShareCount);

/// <summary>A published event that the stored base prices contradict, so it is not applied.</summary>
public sealed record UnsupportedPriceAdjustment(AppliedPriceAdjustment Event, string Reason);

/// <param name="Boundaries">Oldest first.</param>
public sealed record BaseGapAdjustmentResult(
    IReadOnlyList<AdjustmentBoundary> Boundaries,
    IReadOnlyList<UnsupportedPriceAdjustment> Unsupported)
{
    /// <summary>Backward factor of each day: the product of every boundary whose ex-date is after it.</summary>
    public IReadOnlyDictionary<DateOnly, decimal> FactorsFor(IEnumerable<DateOnly> days) =>
        FactorsFor(days, _ => true);

    /// <summary>Backward factor of each day counting only the boundaries <paramref name="include"/> accepts.</summary>
    public IReadOnlyDictionary<DateOnly, decimal> FactorsFor(IEnumerable<DateOnly> days, Func<AdjustmentBoundary, bool> include)
    {
        var ordered = Boundaries.Where(include).OrderByDescending(item => item.ExDate).ToArray();
        var result = new Dictionary<DateOnly, decimal>();
        var factor = 1m;
        var next = 0;
        foreach (var day in days.Distinct().OrderByDescending(day => day))
        {
            while (next < ordered.Length && ordered[next].ExDate > day)
                factor *= ordered[next++].Factor;
            result[day] = factor;
        }

        return result;
    }
}

/// <summary>
/// BUG-158 (OQ-554): adjustment factors from the exchange's base-price chain. TSETMC sets a day's base price
/// (<c>PriceYesterday</c>) to the previous close except on a corporate action, so
/// <c>PriceYesterday(t) ÷ Close(t−1)</c> is the factor the exchange applied. Unlike
/// <see cref="BackwardAdjustment"/>'s provisional rule this reads the whole stored history, zero-trade days included
/// (a halted share's dividend and capital increase move the base price while it does not trade), and it does not
/// depend on the AdjPrice feed, which lacks most capital increases and every fund unit split.
/// <list type="bullet">
/// <item>Only plausible base prices count (<see cref="HasPlausibleBase"/>): TSETMC keeps placeholder base prices.</item>
/// <item>Gap below 1 − <see cref="GapThreshold"/>: a boundary. A published event on that day with the same factor
/// (within <see cref="AdjustmentBoundaryRule"/>'s tolerance) confirms it and its factor is used.</item>
/// <item>A published event the base price of its ex-date confirms is kept even below the gap threshold (small
/// dividends); one the base price contradicts is not applied (reported).</item>
/// <item>A published event whose ex-date has no stored base price is applied as published.</item>
/// <item>A raised base price (ratio above 1 + <see cref="GapThreshold"/>, at most
/// <see cref="PriceAdjustmentEventRules.MaximumFactor"/>) is applied too (owner card 2026-12-16): it is the exchange
/// correcting an earlier base price.</item>
/// <item>Gaps on the newest <see cref="ProvisionalNewestDays"/> stored days are provisional.</item>
/// </list>
/// Raw data is never changed; this only computes.
/// </summary>
public static class BaseGapAdjustment
{
    public const decimal GapThreshold = BackwardAdjustment.ProvisionalGapThreshold;

    /// <summary>Smallest factor taken from the chain; a 100:1 fund split is 0.01 less rounding.</summary>
    public const decimal MinimumFactor = 0.001m;

    public const int ProvisionalNewestDays = 2;

    /// <summary>OQ-557: a factor at or below this (capital increase or unit split) also adjusts volume.</summary>
    public const decimal ShareCountFactorThreshold = 0.8m;

    /// <summary>
    /// A base price is trusted only when the day's own close and the next stored close lie within this factor of it.
    /// TSETMC keeps placeholder base prices (1 rial on a relisting day) that no real trade is near.
    /// </summary>
    public const decimal PlausibleBaseSpread = 10m;

    /// <summary>
    /// The day has a base price that its own close and the next stored close are consistent with (within
    /// <see cref="PlausibleBaseSpread"/>), so it is the exchange's real base price and not a placeholder.
    /// </summary>
    public static bool HasPlausibleBase(IReadOnlyList<DailyPricePoint> days, int position)
    {
        ArgumentNullException.ThrowIfNull(days);
        if (days[position].PriceYesterday is not { } basePrice || basePrice <= 0)
            return false;
        bool Near(decimal close) => close / basePrice <= PlausibleBaseSpread && basePrice / close <= PlausibleBaseSpread;
        return Near(days[position].ClosingPrice) &&
               (position + 1 >= days.Count || Near(days[position + 1].ClosingPrice));
    }

    /// <param name="missedMarketDays">
    /// For a stored day, the market trading days since the instrument's previous stored day that have no row for it.
    /// When some are missing, the previous stored close is not necessarily the close the exchange based the day on
    /// (a sparse or partly back-filled instrument), so only a corporate-action-sized drop (at or below
    /// <see cref="ShareCountFactorThreshold"/>) is read from that day; published events there apply as published.
    /// </param>
    public static BaseGapAdjustmentResult Resolve(
        IReadOnlyCollection<DailyPricePoint> raw,
        IReadOnlyCollection<AppliedPriceAdjustment> events,
        DateOnly asOf,
        Func<DateOnly, int>? missedMarketDays = null)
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
        if (days.Length == 0)
            return new BaseGapAdjustmentResult([], []);

        var published = events
            .Where(item => item.ExDate <= asOf && item.ExDate > days[0].TradingDate &&
                           PriceAdjustmentEventRules.IsApplied(item.Status) &&
                           item.Factor >= PriceAdjustmentEventRules.MinimumFactor &&
                           item.Factor <= PriceAdjustmentEventRules.MaximumFactor)
            .OrderBy(item => item.ExDate)
            .ThenBy(item => item.SourceDate)
            .ToArray();

        bool Missed(DateOnly date) => missedMarketDays is not null && missedMarketDays(date) > 0;

        var index = days.Select((day, position) => (day.TradingDate, position))
            .ToDictionary(item => item.TradingDate, item => item.position);
        var boundaries = new List<AdjustmentBoundary>();
        var unsupported = new List<UnsupportedPriceAdjustment>();
        var used = new HashSet<AppliedPriceAdjustment>();

        for (var position = 1; position < days.Length; position++)
        {
            var day = days[position];
            if (!HasPlausibleBase(days, position))
                continue;
            var previousClose = days[position - 1].ClosingPrice;
            var ratio = day.PriceYesterday!.Value / previousClose;
            // A raised base price (owner card 2026-12-16) is the exchange correcting an earlier base price, e.g. غپینو
            // 2026-05-20 970 then 2026-05-21 3,066; ignoring it would leave the older bars a third of their size.
            var lowered = ratio < 1 - GapThreshold && ratio >= MinimumFactor;
            var raised = ratio > 1 + GapThreshold && ratio <= PriceAdjustmentEventRules.MaximumFactor;
            if (!lowered && !raised)
                continue;
            if (Missed(day.TradingDate) && !(lowered && ratio <= ShareCountFactorThreshold))
                continue;

            var factor = PriceAdjustmentSourceRow.RoundToSignificantDigits(ratio, PriceAdjustmentSourceRow.FactorSignificantDigits);
            var source = position >= days.Length - ProvisionalNewestDays
                ? AdjustmentBoundarySource.Provisional
                : AdjustmentBoundarySource.Derived;

            // The published events of this day (they may chain, e.g. dividend then capital increase in one row set).
            var sameDay = published.Where(item => item.ExDate == day.TradingDate && !used.Contains(item)).ToArray();
            if (sameDay.Length > 0)
            {
                var product = sameDay.Aggregate(1m, (total, item) => total * item.Factor);
                if (AdjustmentBoundaryRule.Matches(previousClose * product, day.PriceYesterday.Value))
                {
                    factor = product;
                    source = AdjustmentBoundarySource.Confirmed;
                    foreach (var item in sameDay)
                        used.Add(item);
                }
            }

            boundaries.Add(new AdjustmentBoundary(day.TradingDate, factor, source, previousClose, day.PriceYesterday,
                factor <= ShareCountFactorThreshold));
        }

        foreach (var item in published.Where(item => !used.Contains(item)))
        {
            // The first stored day on or after the ex-date carries the new base price.
            var exDay = days.FirstOrDefault(day => day.TradingDate >= item.ExDate);
            if (exDay is null)
                continue;
            var position = index[exDay.TradingDate];
            var onMissedDay = Missed(exDay.TradingDate) &&
                              boundaries.All(boundary => boundary.ExDate != exDay.TradingDate);
            if (position == 0 || onMissedDay || !HasPlausibleBase(days, position))
            {
                // No usable base price on that day: the chain cannot check the event, so it applies as published.
                boundaries.Add(new AdjustmentBoundary(item.ExDate, item.Factor, AdjustmentBoundarySource.Published, null, null,
                    item.Factor <= ShareCountFactorThreshold));
                continue;
            }

            var previousClose = days[position - 1].ClosingPrice;
            var onDay = boundaries.FirstOrDefault(boundary => boundary.ExDate == exDay.TradingDate);
            if (onDay is null && AdjustmentBoundaryRule.Matches(previousClose * item.Factor, exDay.PriceYesterday!.Value))
            {
                // A gap below the derivation threshold (a small dividend) that the base price confirms exactly.
                boundaries.Add(new AdjustmentBoundary(exDay.TradingDate, item.Factor, AdjustmentBoundarySource.Confirmed,
                    previousClose, exDay.PriceYesterday, item.Factor <= ShareCountFactorThreshold));
                continue;
            }

            unsupported.Add(new UnsupportedPriceAdjustment(item, onDay is null
                ? $"Base price {exDay.PriceYesterday!.Value:0.####} on {exDay.TradingDate:yyyy-MM-dd} vs previous close {previousClose:0.####}: no gap for factor {item.Factor:0.######}."
                : $"Base price on {exDay.TradingDate:yyyy-MM-dd} gives factor {onDay.Factor:0.######}, published {item.Factor:0.######}; the base price is used."));
        }

        return new BaseGapAdjustmentResult(
            boundaries.OrderBy(boundary => boundary.ExDate).ToArray(),
            unsupported);
    }
}
