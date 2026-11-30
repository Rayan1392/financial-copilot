using System;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Domain.Financial.Options.Analytics;

/// <summary>What a screen can be ordered by (Feature 172). None of them ranks a contract as better.</summary>
public enum OptionScreenSortKey
{
    /// <summary>The default (OQ-222): a liquidity measure, not a value measure.</summary>
    OpenInterest,

    /// <summary>(theoretical − market) ÷ market.</summary>
    Difference,

    /// <summary>Implied volatility ÷ HV90.</summary>
    ImpliedToHistorical,

    /// <summary>Effective leverage, by its absolute value (a put's is negative).</summary>
    EffectiveLeverage,

    /// <summary>|theta per day| ÷ market price: the share of the price lost to one day's time decay.</summary>
    ThetaToPrice,

    RelativeSpread,
    DaysToExpiry
}

public enum OptionScreenSortDirection
{
    Ascending,
    Descending
}

/// <summary>A closed range; a null bound is open. A value outside it, or a missing value, does not pass.</summary>
public sealed record OptionScreenRange(decimal? Minimum, decimal? Maximum)
{
    public bool Contains(decimal value) =>
        (Minimum is not { } minimum || value >= minimum) && (Maximum is not { } maximum || value <= maximum);
}

/// <summary>The filter a rejection is about; snake_case in the API and the chat slot.</summary>
public enum OptionScreenField
{
    Side,
    DaysToExpiry,
    Moneyness,
    Delta,
    OpenInterest,
    TradeValue,
    RelativeSpread,
    Depth,
    ImpliedVolatility,
    ImpliedToHistorical,
    Difference,
    Sort,
    Limit
}

public enum OptionScreenRejectionReason
{
    /// <summary>A bound is outside the allowed values of its filter.</summary>
    OutOfBounds,

    /// <summary>The minimum is above the maximum.</summary>
    InvertedRange
}

public sealed record OptionScreenRejection(OptionScreenField Field, OptionScreenRejectionReason Reason);

/// <summary>The raw values of a screen request, before validation.</summary>
public sealed record OptionScreenRequestValues(
    OptionRight? Right = null,
    int? MinimumDaysToExpiry = null,
    int? MaximumDaysToExpiry = null,
    IReadOnlyCollection<OptionMoneyness>? Moneyness = null,
    decimal? MinimumAbsoluteDelta = null,
    decimal? MaximumAbsoluteDelta = null,
    long? MinimumOpenInterest = null,
    decimal? MinimumTradeValue = null,
    decimal? MaximumRelativeSpread = null,
    long? MinimumDepth = null,
    decimal? MinimumImpliedVolatility = null,
    decimal? MaximumImpliedVolatility = null,
    decimal? MinimumImpliedToHistorical = null,
    decimal? MaximumImpliedToHistorical = null,
    decimal? MinimumDifference = null,
    decimal? MaximumDifference = null,
    OptionScreenSortKey? SortKey = null,
    OptionScreenSortDirection? SortDirection = null,
    int? Limit = null);

/// <summary>
/// The validated filters, order and size of one screen (Feature 172; design 169 section 5.9). Every filter is
/// optional and bounded; ratios, volatilities and differences are fractions (0.05 = 5%).
/// </summary>
public sealed record OptionScreenCriteria
{
    public const int DefaultLimit = 20;
    public const int MaximumLimit = 50;
    public const int MaximumDaysToExpiryBound = 1500;

    /// <summary>(ask − bid) ÷ mid cannot exceed 2.</summary>
    public const decimal MaximumRelativeSpreadBound = 2m;

    public const decimal MinimumVolatilityBound = 0.01m;
    public const decimal MaximumVolatilityBound = 5m;
    public const decimal MaximumRatioBound = 100m;
    public const decimal MinimumDifferenceBound = -1m;
    public const decimal MaximumDifferenceBound = 100m;

    private OptionScreenCriteria(OptionScreenRequestValues values, OptionScreenSortKey sortKey, OptionScreenSortDirection direction, bool sortIsDefault, int limit)
    {
        Right = values.Right;
        DaysToExpiry = Range(values.MinimumDaysToExpiry, values.MaximumDaysToExpiry);
        Moneyness = values.Moneyness is { Count: > 0 } moneyness ? moneyness.Distinct().Order().ToArray() : [];
        AbsoluteDelta = Range(values.MinimumAbsoluteDelta, values.MaximumAbsoluteDelta);
        MinimumOpenInterest = values.MinimumOpenInterest;
        MinimumTradeValue = values.MinimumTradeValue;
        MaximumRelativeSpread = values.MaximumRelativeSpread;
        MinimumDepth = values.MinimumDepth;
        ImpliedVolatility = Range(values.MinimumImpliedVolatility, values.MaximumImpliedVolatility);
        ImpliedToHistorical = Range(values.MinimumImpliedToHistorical, values.MaximumImpliedToHistorical);
        Difference = Range(values.MinimumDifference, values.MaximumDifference);
        SortKey = sortKey;
        SortDirection = direction;
        SortIsDefault = sortIsDefault;
        Limit = limit;
    }

    public OptionRight? Right { get; }
    public OptionScreenRange? DaysToExpiry { get; }
    public IReadOnlyList<OptionMoneyness> Moneyness { get; }

    /// <summary>On |delta|, so one filter reads the same for calls and puts.</summary>
    public OptionScreenRange? AbsoluteDelta { get; }

    public long? MinimumOpenInterest { get; }
    public decimal? MinimumTradeValue { get; }
    public decimal? MaximumRelativeSpread { get; }

    /// <summary>Smallest level-1 volume required on both sides of the book.</summary>
    public long? MinimumDepth { get; }

    public OptionScreenRange? ImpliedVolatility { get; }
    public OptionScreenRange? ImpliedToHistorical { get; }
    public OptionScreenRange? Difference { get; }
    public OptionScreenSortKey SortKey { get; }
    public OptionScreenSortDirection SortDirection { get; }

    /// <summary>The request named no sort key: the order is the default one, not something the user asked for.</summary>
    public bool SortIsDefault { get; }

    public int Limit { get; }

    public bool HasFilters =>
        Right is not null || DaysToExpiry is not null || Moneyness.Count > 0 || AbsoluteDelta is not null ||
        MinimumOpenInterest is not null || MinimumTradeValue is not null || MaximumRelativeSpread is not null ||
        MinimumDepth is not null || ImpliedVolatility is not null || ImpliedToHistorical is not null || Difference is not null;

    /// <summary>The direction a key is ordered in when the request names none.</summary>
    public static OptionScreenSortDirection DefaultDirection(OptionScreenSortKey key) =>
        key is OptionScreenSortKey.RelativeSpread or OptionScreenSortKey.DaysToExpiry
            ? OptionScreenSortDirection.Ascending
            : OptionScreenSortDirection.Descending;

    /// <summary>Validates <paramref name="values"/>; on any rejection no criteria are returned.</summary>
    public static IReadOnlyList<OptionScreenRejection> TryCreate(OptionScreenRequestValues values, out OptionScreenCriteria? criteria)
    {
        ArgumentNullException.ThrowIfNull(values);
        var rejections = new List<OptionScreenRejection>();
        void Check(OptionScreenField field, decimal? minimum, decimal? maximum, decimal lowest, decimal highest)
        {
            if (minimum is { } low && (low < lowest || low > highest) || maximum is { } high && (high < lowest || high > highest))
                rejections.Add(new OptionScreenRejection(field, OptionScreenRejectionReason.OutOfBounds));
            else if (minimum is { } from && maximum is { } to && from > to)
                rejections.Add(new OptionScreenRejection(field, OptionScreenRejectionReason.InvertedRange));
        }

        Check(OptionScreenField.DaysToExpiry, values.MinimumDaysToExpiry, values.MaximumDaysToExpiry, 0, MaximumDaysToExpiryBound);
        Check(OptionScreenField.Delta, values.MinimumAbsoluteDelta, values.MaximumAbsoluteDelta, 0, 1);
        Check(OptionScreenField.OpenInterest, values.MinimumOpenInterest, null, 0, long.MaxValue);
        Check(OptionScreenField.TradeValue, values.MinimumTradeValue, null, 0, decimal.MaxValue);
        Check(OptionScreenField.RelativeSpread, null, values.MaximumRelativeSpread, 0, MaximumRelativeSpreadBound);
        Check(OptionScreenField.Depth, values.MinimumDepth, null, 0, long.MaxValue);
        Check(OptionScreenField.ImpliedVolatility, values.MinimumImpliedVolatility, values.MaximumImpliedVolatility, MinimumVolatilityBound, MaximumVolatilityBound);
        Check(OptionScreenField.ImpliedToHistorical, values.MinimumImpliedToHistorical, values.MaximumImpliedToHistorical, 0, MaximumRatioBound);
        Check(OptionScreenField.Difference, values.MinimumDifference, values.MaximumDifference, MinimumDifferenceBound, MaximumDifferenceBound);
        if (values.Right is { } right && !Enum.IsDefined(right))
            rejections.Add(new OptionScreenRejection(OptionScreenField.Side, OptionScreenRejectionReason.OutOfBounds));
        if (values.Moneyness is { } moneyness && moneyness.Any(item => !Enum.IsDefined(item)))
            rejections.Add(new OptionScreenRejection(OptionScreenField.Moneyness, OptionScreenRejectionReason.OutOfBounds));
        if (values.SortKey is { } key && !Enum.IsDefined(key) || values.SortDirection is { } direction && !Enum.IsDefined(direction))
            rejections.Add(new OptionScreenRejection(OptionScreenField.Sort, OptionScreenRejectionReason.OutOfBounds));
        if (values.Limit is < 1 or > MaximumLimit)
            rejections.Add(new OptionScreenRejection(OptionScreenField.Limit, OptionScreenRejectionReason.OutOfBounds));

        if (rejections.Count > 0)
        {
            criteria = null;
            return rejections;
        }

        var sortKey = values.SortKey ?? OptionScreenSortKey.OpenInterest;
        criteria = new OptionScreenCriteria(
            values,
            sortKey,
            values.SortDirection ?? DefaultDirection(sortKey),
            values.SortKey is null,
            values.Limit ?? DefaultLimit);
        return [];
    }

    private static OptionScreenRange? Range(decimal? minimum, decimal? maximum) =>
        minimum is null && maximum is null ? null : new OptionScreenRange(minimum, maximum);
}

/// <summary>
/// The figures of one contract a screen filters and orders on. A null figure is missing: its row fails any filter on
/// that figure and comes last when the screen is ordered by it.
/// </summary>
/// <param name="ThetaToPrice">|theta per day| ÷ market price.</param>
public sealed record OptionScreenFigures(
    string ContractSymbol,
    OptionRight Right,
    int DaysToExpiry,
    OptionMoneyness Moneyness,
    decimal? Delta,
    long? OpenInterest,
    decimal? TradeValue,
    decimal? RelativeSpread,
    long? BidDepth,
    long? AskDepth,
    decimal? ImpliedVolatility,
    decimal? ImpliedToHistorical,
    decimal? Difference,
    decimal? EffectiveLeverage,
    decimal? ThetaToPrice);

public sealed record OptionScreenResult<TRow>(IReadOnlyList<TRow> Rows, int TotalMatches);

/// <summary>
/// Filters and orders contracts (Feature 172). Neutral by construction: filters and sorting only, no score and no
/// signal (OQ-193). Pure and deterministic: the same rows and criteria always give the same result.
/// </summary>
public static class OptionScreen
{
    /// <summary>
    /// A contract belongs to the universe when it is not expired, neither it nor its underlying is halted, and it has
    /// a current order book or traded on the snapshot's trading date (OQ-202).
    /// </summary>
    public static bool InUniverse(bool expired, bool contractHalted, bool underlyingHalted, bool hasCurrentBook, bool tradedOnSnapshotDate) =>
        !expired && !contractHalted && !underlyingHalted && (hasCurrentBook || tradedOnSnapshotDate);

    /// <summary>Implied volatility ÷ HV90; no figure without both.</summary>
    public static decimal? ImpliedToHistorical(decimal? impliedVolatility, decimal? historicalVolatility90) =>
        impliedVolatility is { } implied && historicalVolatility90 is > 0 ? implied / historicalVolatility90.Value : null;

    /// <summary>|theta per day| ÷ market price; no figure without both.</summary>
    public static decimal? ThetaToPrice(decimal? thetaPerDay, decimal? marketPrice) =>
        thetaPerDay is { } theta && marketPrice is > 0 ? Math.Abs(theta) / marketPrice.Value : null;

    public static bool Matches(OptionScreenFigures row, OptionScreenCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(criteria);
        if (criteria.Right is { } right && row.Right != right) return false;
        if (criteria.DaysToExpiry is { } days && !days.Contains(row.DaysToExpiry)) return false;
        if (criteria.Moneyness.Count > 0 && !criteria.Moneyness.Contains(row.Moneyness)) return false;
        if (criteria.AbsoluteDelta is { } delta && !(row.Delta is { } value && delta.Contains(Math.Abs(value)))) return false;
        if (criteria.MinimumOpenInterest is { } openInterest && !(row.OpenInterest >= openInterest)) return false;
        if (criteria.MinimumTradeValue is { } tradeValue && !(row.TradeValue >= tradeValue)) return false;
        if (criteria.MaximumRelativeSpread is { } spread && !(row.RelativeSpread <= spread)) return false;
        if (criteria.MinimumDepth is { } depth && !(row.BidDepth >= depth && row.AskDepth >= depth)) return false;
        if (criteria.ImpliedVolatility is { } implied && !(row.ImpliedVolatility is { } iv && implied.Contains(iv))) return false;
        if (criteria.ImpliedToHistorical is { } ratio && !(row.ImpliedToHistorical is { } r && ratio.Contains(r))) return false;
        if (criteria.Difference is { } difference && !(row.Difference is { } d && difference.Contains(d))) return false;
        return true;
    }

    /// <summary>The value a row is ordered by; null when the row has no such figure.</summary>
    public static decimal? SortValue(OptionScreenFigures row, OptionScreenSortKey key) => key switch
    {
        OptionScreenSortKey.OpenInterest => row.OpenInterest,
        OptionScreenSortKey.Difference => row.Difference,
        OptionScreenSortKey.ImpliedToHistorical => row.ImpliedToHistorical,
        OptionScreenSortKey.EffectiveLeverage => row.EffectiveLeverage is { } leverage ? Math.Abs(leverage) : null,
        OptionScreenSortKey.ThetaToPrice => row.ThetaToPrice,
        OptionScreenSortKey.RelativeSpread => row.RelativeSpread,
        OptionScreenSortKey.DaysToExpiry => row.DaysToExpiry,
        _ => throw new ArgumentOutOfRangeException(nameof(key))
    };

    /// <summary>
    /// The rows that pass the filters, in the asked order, cut to the limit, with the number that passed. Rows without
    /// the sort figure come last in both directions; ties are broken by the contract symbol.
    /// </summary>
    public static OptionScreenResult<TRow> Apply<TRow>(
        IEnumerable<TRow> rows, Func<TRow, OptionScreenFigures> figures, OptionScreenCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(figures);
        ArgumentNullException.ThrowIfNull(criteria);
        var matched = rows
            .Select(row => (Row: row, Figures: figures(row)))
            .Where(item => Matches(item.Figures, criteria))
            .Select(item => (item.Row, item.Figures.ContractSymbol, Value: SortValue(item.Figures, criteria.SortKey)))
            .ToArray();
        var withValue = matched.Where(item => item.Value is not null);
        var ordered = (criteria.SortDirection == OptionScreenSortDirection.Ascending
                ? withValue.OrderBy(item => item.Value)
                : withValue.OrderByDescending(item => item.Value))
            .ThenBy(item => item.ContractSymbol, StringComparer.Ordinal)
            .Concat(matched.Where(item => item.Value is null).OrderBy(item => item.ContractSymbol, StringComparer.Ordinal));
        return new OptionScreenResult<TRow>(ordered.Take(criteria.Limit).Select(item => item.Row).ToArray(), matched.Length);
    }
}
