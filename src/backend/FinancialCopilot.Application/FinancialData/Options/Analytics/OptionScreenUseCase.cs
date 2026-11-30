using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using FinancialCopilot.Domain.Financial.Services;

namespace FinancialCopilot.Application.FinancialData.Options.Analytics;

// ── Payload: persisted with the message and returned by the API ──────────────

/// <summary>One filter of a screen as it was applied, for the answer to state. Fractions (0.05 = 5%).</summary>
/// <param name="Field">Snake_case <see cref="OptionScreenField"/>.</param>
/// <param name="Values">For <c>side</c> (<c>call</c>, <c>put</c>) and <c>moneyness</c>; otherwise null.</param>
public sealed record OptionScreenFilterView(string Field, decimal? Minimum, decimal? Maximum, IReadOnlyList<string>? Values = null);

/// <summary>
/// One contract of a screen. Two time bases, never mixed silently: the market price, theoretical value, difference,
/// volatilities, Greeks, leverage, volume and trade value are those of the daily snapshot; bid, ask, spread, depth
/// and open interest are the current ones.
/// </summary>
/// <param name="DaysToExpiry">Calendar days from the day of the answer.</param>
/// <param name="Moneyness"><c>in_the_money</c>, <c>at_the_money</c> or <c>out_of_the_money</c>, at the snapshot price.</param>
/// <param name="BasisKind"><c>mid</c>, <c>last_trade</c> or <c>none</c>: what the snapshot's market price is.</param>
/// <param name="Greeks">Per share, in display units; null with <paramref name="GreeksMissing"/>.</param>
/// <param name="ThetaToPrice">|theta per day| ÷ market price.</param>
/// <param name="Book">Current level-1 book: <c>two_sided</c>, <c>one_sided</c>, <c>empty</c> or <c>not_current</c>.</param>
public sealed record OptionScreenRow(
    string ContractSymbol,
    string UnderlyingSymbol,
    OptionSide Side,
    decimal StrikePrice,
    DateOnly ExpiryDate,
    int DaysToExpiry,
    int ContractSize,
    decimal UnderlyingPrice,
    string Moneyness,
    string BasisKind,
    OptionFigure MarketPrice,
    OptionFigure TheoreticalValue,
    OptionFigure DifferenceFromMarket,
    OptionFigure ImpliedVolatility,
    decimal? HistoricalVolatility90,
    OptionFigure ImpliedToHistorical,
    OptionGreeksValues? Greeks,
    string? GreeksMissing,
    OptionFigure EffectiveLeverage,
    OptionFigure ThetaToPrice,
    string Book,
    decimal? Bid,
    decimal? Ask,
    OptionFigure RelativeSpread,
    long? BidDepth,
    long? AskDepth,
    long? OpenInterest,
    decimal? Volume,
    decimal? TradeValue,
    IReadOnlyList<string> Flags);

/// <summary>A screen of listed contracts (Feature 172): filters and order as applied, and at most the limit of rows.</summary>
/// <param name="UnderlyingSymbol">The one underlying the screen was limited to; null for the whole market.</param>
/// <param name="SortKey">Snake_case <see cref="OptionScreenSortKey"/>.</param>
/// <param name="SortDirection"><c>ascending</c> or <c>descending</c>.</param>
/// <param name="SortIsDefault">The question named no order; open interest is used (OQ-222).</param>
/// <param name="TotalMatches">Contracts that passed the filters; may exceed the rows returned.</param>
/// <param name="UniverseSize">Contracts the filters were applied to (not expired, not halted, with a current book or a trade).</param>
/// <param name="SnapshotDate">Trading date of the daily snapshot the figures come from.</param>
/// <param name="AsOfDate">The day of the answer, from which days to expiry are counted.</param>
public sealed record OptionScreenAnalysis(
    string? UnderlyingSymbol,
    IReadOnlyList<OptionScreenFilterView> Filters,
    string SortKey,
    string SortDirection,
    bool SortIsDefault,
    int Limit,
    int TotalMatches,
    int UniverseSize,
    IReadOnlyList<OptionScreenRow> Rows,
    DateOnly SnapshotDate,
    DateTimeOffset SnapshotComputedAt,
    DateOnly AsOfDate,
    bool OrderBookIsCurrent,
    DateTimeOffset? OrderBookObservedAt,
    DateTimeOffset? OpenInterestObservedAt,
    string Model,
    int ModelVersion);

// ── Use case ─────────────────────────────────────────────────────────────────

public enum OptionScreenFailure
{
    None,

    /// <summary>No end-of-day snapshot has been computed yet.</summary>
    NoSnapshot,

    /// <summary>The named underlying is unknown or has no unexpired listed option.</summary>
    NoOptionContracts
}

public sealed record OptionScreenQuery(OptionScreenCriteria Criteria, string? UnderlyingSymbol = null);

public sealed record OptionScreenOutcome(OptionScreenAnalysis? Analysis, OptionScreenFailure Failure);

public interface IOptionScreenerUseCase
{
    Task<OptionScreenOutcome> ExecuteAsync(OptionScreenQuery query, CancellationToken cancellationToken);
}

/// <summary>
/// Use case: filter and order listed contracts across underlyings (Feature 172). Reads the latest end-of-day snapshot
/// and the current books; solves no implied volatility and prices nothing per request. Neutral: it measures and
/// orders, it does not rank contracts as better (OQ-193).
/// </summary>
public sealed class OptionScreenerUseCase(
    IOptionDailyAnalyticsStore store,
    IOptionMarketSnapshotReader reader,
    TimeProvider timeProvider) : IOptionScreenerUseCase
{
    private static readonly TimeSpan MarketOffset = TimeSpan.FromHours(3.5);
    private const string ContractHaltedFlag = "contract_halted";
    private const string UnderlyingHaltedFlag = "underlying_halted";
    private const string NotTradedFlag = "not_traded_today";

    public async Task<OptionScreenOutcome> ExecuteAsync(OptionScreenQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        string? underlying = null;
        if (!string.IsNullOrWhiteSpace(query.UnderlyingSymbol))
        {
            var wanted = PersianSymbolNormalizer.Normalize(query.UnderlyingSymbol);
            underlying = (await reader.ListUnderlyingSymbolsAsync(cancellationToken))
                .FirstOrDefault(symbol => PersianSymbolNormalizer.Normalize(symbol) == wanted);
            if (underlying is null)
                return new OptionScreenOutcome(null, OptionScreenFailure.NoOptionContracts);
        }

        if (await store.ReadScreenSourceAsync(underlying, cancellationToken) is not { } source)
            return new OptionScreenOutcome(null, OptionScreenFailure.NoSnapshot);

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().ToOffset(MarketOffset).DateTime);
        var bookIsCurrent = OptionComparisonPolicy.IsOrderBookCurrent(source.OrderBookObservedAt, source.SnapshotDate);
        var universe = source.Rows
            .Select(stored => Candidate(stored, source.Books.GetValueOrDefault(stored.Snapshot.ContractInstrumentId), bookIsCurrent, today))
            .Where(candidate => candidate.InUniverse)
            .ToArray();
        var result = OptionScreen.Apply(universe, candidate => candidate.Figures, query.Criteria);

        return new OptionScreenOutcome(
            new OptionScreenAnalysis(
                underlying,
                Filters(query.Criteria),
                OptionAnalyticsCodes.Of(query.Criteria.SortKey),
                OptionAnalyticsCodes.Of(query.Criteria.SortDirection),
                query.Criteria.SortIsDefault,
                query.Criteria.Limit,
                result.TotalMatches,
                universe.Length,
                result.Rows.Select(candidate => candidate.Row).ToArray(),
                source.SnapshotDate,
                source.Rows.Count == 0 ? timeProvider.GetUtcNow() : source.Rows.Max(row => row.ComputedAt),
                today,
                bookIsCurrent,
                source.OrderBookObservedAt,
                source.OpenInterestObservedAt,
                OptionAnalyticsPayloadMapper.ModelName,
                OptionAnalyticsPayloadMapper.ModelVersion),
            OptionScreenFailure.None);
    }

    private sealed record ScreenCandidate(bool InUniverse, OptionScreenFigures Figures, OptionScreenRow Row);

    private static ScreenCandidate Candidate(OptionScreenSnapshotRow stored, OptionCurrentBook? current, bool bookIsCurrent, DateOnly today)
    {
        var snapshot = stored.Snapshot;
        // The current book through the one price-basis rule, so the spread and the book state mean what they mean
        // in every other option answer. No last trade is passed: only the book is wanted here.
        var book = PriceBasisPolicy.Choose(current?.Bid, current?.Ask, bookIsCurrent, null, null, snapshot.TradingDate);
        var usable = book.Book is OptionBookCondition.TwoSided or OptionBookCondition.OneSided;
        var bidDepth = book.Bid is null ? null : current?.BidDepth;
        var askDepth = book.Ask is null ? null : current?.AskDepth;
        var openInterest = current?.OpenInterest ?? snapshot.OpenInterest;
        var daysToExpiry = snapshot.ExpiryDate.DayNumber - today.DayNumber;
        var right = snapshot.Side == OptionSide.Call ? OptionRight.Call : OptionRight.Put;
        var moneyness = OptionMoneynessRule.Of(right == OptionRight.Call, snapshot.UnderlyingPrice, snapshot.StrikePrice);
        var impliedToHistorical = OptionScreen.ImpliedToHistorical(snapshot.ImpliedVolatility, snapshot.HistoricalVolatility90);
        var thetaToPrice = OptionScreen.ThetaToPrice(snapshot.ThetaPerDay, snapshot.Price);
        var relativeSpread = book.RelativeSpread is { } spread
            ? Math.Round(spread, OptionAnalyticsRounding.Ratio, MidpointRounding.AwayFromZero)
            : (decimal?)null;

        var figures = new OptionScreenFigures(
            stored.ContractSymbol, right, daysToExpiry, moneyness, snapshot.Delta, openInterest, snapshot.TradeValue,
            relativeSpread, bidDepth, askDepth, snapshot.ImpliedVolatility, impliedToHistorical,
            snapshot.DifferenceFromMarket, snapshot.EffectiveLeverage, thetaToPrice);

        var greeks = snapshot is { Delta: { } delta, Gamma: { } gamma, ThetaPerDay: { } theta, VegaPerPoint: { } vega, RhoPerPoint: { } rho }
            ? new OptionGreeksValues(delta, gamma, theta, vega, rho)
            : null;
        var row = new OptionScreenRow(
            stored.ContractSymbol,
            stored.UnderlyingSymbol,
            snapshot.Side,
            snapshot.StrikePrice,
            snapshot.ExpiryDate,
            daysToExpiry,
            snapshot.ContractSize,
            snapshot.UnderlyingPrice,
            OptionAnalyticsCodes.Of(moneyness),
            snapshot.PriceBasisKind,
            snapshot.Price is { } price ? new OptionFigure(price) : new OptionFigure(null, NoMarketPrice),
            OptionDailySnapshotMapper.Figure(snapshot.TheoreticalValue, snapshot.TheoreticalMissing),
            snapshot.DifferenceFromMarket is { } difference
                ? new OptionFigure(difference)
                : new OptionFigure(null, snapshot.TheoreticalValue is null ? snapshot.TheoreticalMissing : NoMarketPrice),
            OptionDailySnapshotMapper.Figure(snapshot.ImpliedVolatility, snapshot.ImpliedVolatilityMissing),
            snapshot.HistoricalVolatility90,
            impliedToHistorical is { } ratio
                ? new OptionFigure(Math.Round(ratio, OptionAnalyticsRounding.Leverage, MidpointRounding.AwayFromZero))
                : snapshot.ImpliedVolatility is null
                    ? OptionDailySnapshotMapper.Figure(null, snapshot.ImpliedVolatilityMissing)
                    : new OptionFigure(null, NoHistoricalVolatility),
            greeks,
            greeks is null ? snapshot.GreeksMissing : null,
            snapshot.EffectiveLeverage is { } leverage
                ? new OptionFigure(leverage)
                : new OptionFigure(null, snapshot.Price is null ? NoMarketPrice : snapshot.GreeksMissing),
            thetaToPrice is { } decay
                ? new OptionFigure(Math.Round(decay, OptionAnalyticsRounding.Ratio, MidpointRounding.AwayFromZero))
                : new OptionFigure(null, snapshot.Price is null ? NoMarketPrice : snapshot.GreeksMissing),
            OptionAnalyticsCodes.Of(book.Book),
            book.Bid,
            book.Ask,
            relativeSpread is { } shown ? new OptionFigure(shown) : new OptionFigure(null, NoTwoSidedBook),
            bidDepth,
            askDepth,
            openInterest,
            snapshot.Volume,
            snapshot.TradeValue,
            snapshot.Flags);

        var inUniverse = OptionScreen.InUniverse(
            daysToExpiry < 0,
            snapshot.Flags.Contains(ContractHaltedFlag, StringComparer.Ordinal),
            snapshot.Flags.Contains(UnderlyingHaltedFlag, StringComparer.Ordinal),
            usable,
            !snapshot.Flags.Contains(NotTradedFlag, StringComparer.Ordinal));
        return new ScreenCandidate(inUniverse, figures, row);
    }

    private const string NoMarketPrice = "no_market_price";
    private const string NoHistoricalVolatility = "no_historical_volatility";
    private const string NoTwoSidedBook = "no_two_sided_book";

    /// <summary>The filters as applied, in the order of <see cref="OptionScreenField"/>.</summary>
    internal static IReadOnlyList<OptionScreenFilterView> Filters(OptionScreenCriteria criteria)
    {
        var filters = new List<OptionScreenFilterView>();
        void Add(OptionScreenField field, decimal? minimum, decimal? maximum, IReadOnlyList<string>? values = null) =>
            filters.Add(new OptionScreenFilterView(OptionAnalyticsCodes.Of(field), minimum, maximum, values));

        if (criteria.Right is { } right)
            Add(OptionScreenField.Side, null, null, [OptionAnalyticsCodes.Of(right)]);
        if (criteria.DaysToExpiry is { } days) Add(OptionScreenField.DaysToExpiry, days.Minimum, days.Maximum);
        if (criteria.Moneyness.Count > 0)
            Add(OptionScreenField.Moneyness, null, null, criteria.Moneyness.Select(OptionAnalyticsCodes.Of).ToArray());
        if (criteria.AbsoluteDelta is { } delta) Add(OptionScreenField.Delta, delta.Minimum, delta.Maximum);
        if (criteria.MinimumOpenInterest is { } openInterest) Add(OptionScreenField.OpenInterest, openInterest, null);
        if (criteria.MinimumTradeValue is { } tradeValue) Add(OptionScreenField.TradeValue, tradeValue, null);
        if (criteria.MaximumRelativeSpread is { } spread) Add(OptionScreenField.RelativeSpread, null, spread);
        if (criteria.MinimumDepth is { } depth) Add(OptionScreenField.Depth, depth, null);
        if (criteria.ImpliedVolatility is { } implied) Add(OptionScreenField.ImpliedVolatility, implied.Minimum, implied.Maximum);
        if (criteria.ImpliedToHistorical is { } ratio) Add(OptionScreenField.ImpliedToHistorical, ratio.Minimum, ratio.Maximum);
        if (criteria.Difference is { } difference) Add(OptionScreenField.Difference, difference.Minimum, difference.Maximum);
        return filters;
    }
}
