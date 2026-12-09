using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Application.FinancialData.Options.Analytics;

/// <summary>
/// Use case (Feature 171): the P&amp;L grid of one position on a listed contract. Loads the same context as Feature 170
/// (price, rate, HV, trading states, fees) and computes the grid with <see cref="OptionScenarioCalculator"/>. Stored
/// data only; no provider call and no model call.
/// </summary>
public sealed class OptionScenarioUseCase(
    IOptionMarketSnapshotReader reader,
    OptionAnalyticsCalculator calculator,
    IInstrumentTradingStateReader tradingStates) : IOptionScenarioUseCase
{
    /// <summary>The latest stored band of the underlying is looked up this many calendar days back.</summary>
    public const int BandLookbackDays = 30;

    public async Task<OptionScenarioOutcome> ExecuteAsync(OptionScenarioQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfLessThan(query.Quantity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(query.Quantity, ContractAnalyticsCalculator.MaxQuantity);
        if (query.EntryPrice is { } given && given <= 0)
            throw new ArgumentOutOfRangeException(nameof(query), "The entry price must be positive.");

        if (await reader.FindContractAsync(OptionAnalyticsCalculator.AsciiDigits(query.ContractSymbol), cancellationToken) is not { } reference)
            return Failed(OptionScenarioFailure.UnknownContract);
        var snapshot = await reader.GetAsync(reference.UnderlyingSymbol, reference.ExpiryDate, 1, cancellationToken);
        var wanted = OptionAnalyticsCalculator.Normalize(reference.ContractSymbol);
        var contract = snapshot?.Contracts.FirstOrDefault(item => OptionAnalyticsCalculator.Normalize(item.Symbol) == wanted);
        if (snapshot is null || contract is null) return Failed(OptionScenarioFailure.UnknownContract);
        if (snapshot.Underlying is not { LastPrice: > 0 } underlying) return Failed(OptionScenarioFailure.NoUnderlyingPrice);
        if (contract.ExpiryDate < underlying.TradingDate) return Failed(OptionScenarioFailure.ContractExpired);
        if (query.Stance == OptionStance.Covered && contract.Side != OptionSide.Call)
            return Failed(OptionScenarioFailure.PositionNotForContract);

        var context = await calculator.LoadAsync(snapshot, cancellationToken);
        var basis = OptionAnalyticsCalculator.Basis(contract, context);
        var analytics = OptionAnalyticsCalculator.Calculate(contract, basis, context, 1);
        var (entryPrice, entrySource) = EntryPrice(query, contract, basis, context.BookIsCurrent, context.UnderlyingPrice);
        if (entryPrice is not { } entry || entry <= 0) return Failed(OptionScenarioFailure.NoEntryPrice);

        var spot = context.UnderlyingPrice;
        var targets = query.TargetPrices ?? [];
        if (targets.Any(target => target <= 0))
            return new OptionScenarioOutcome(null, OptionScenarioFailure.AxesRejected, ScenarioAxesRejection.MoveOutOfRange);
        var requestedMoves = (query.Moves ?? [])
            .Concat(targets.Select(target => target / spot - 1))
            .Select(move => Math.Round(move, 4))
            .Distinct()
            .ToArray();
        var requestedDays = (query.Days ?? []).Distinct().Order().ToArray();
        var requestedShifts = (query.VolatilityShifts ?? []).Select(shift => Math.Round(shift, 2)).Distinct().Order().ToArray();
        var rejection = ScenarioAxes.TryCreate(
            analytics.DaysToExpiry,
            requestedMoves.Select(move => (double)move).ToArray(),
            requestedDays,
            requestedShifts.Select(shift => (double)shift).ToArray(),
            out var axes);
        if (rejection != ScenarioAxesRejection.None) return new OptionScenarioOutcome(null, OptionScenarioFailure.AxesRejected, rejection);

        // OQ-209: the implied volatility at the price basis when solved, else the model's historical volatility.
        var (volatility, source) = analytics.DaysToExpiry == 0
            ? (OptionScenarioCalculator.VolatilityFloor, "not_needed")
            : analytics.ImpliedAtBasis.Value is { } implied
                ? (implied, OptionAnalyticsCodes.Of(GreeksVolatilitySource.ImpliedAtBasis))
                : analytics.ModelVolatility is { } model
                    ? (model.Volatility, OptionAnalyticsCodes.Of(GreeksVolatilitySource.Historical))
                    : (0d, null);
        if (source is null) return Failed(OptionScenarioFailure.NoVolatility);
        if (analytics.DaysToExpiry > 0 && analytics.ContinuousRate is null) return Failed(OptionScenarioFailure.NoRiskFreeRate);

        var (band, bandIsCurrent) = context.UnderlyingState.Band is { } todays
            ? (todays, true)
            : await LatestBandAsync(snapshot, context.TradingDate, cancellationToken);
        var right = OptionAnalyticsCalculator.Right(contract.Side);
        var position = OptionPosition.Create(
            query.Stance, right, query.Quantity, (double)entry, query.Stance == OptionStance.Covered ? (double)spot : null);
        var result = OptionScenarioCalculator.Calculate(new OptionScenarioInputs(
            new ListedOptionTerms(right, contract.StrikePrice, contract.ContractSize, contract.ExpiryDate),
            spot,
            context.TradingDate,
            analytics.ContinuousRate,
            volatility,
            position,
            new OptionTradingCosts(context.Fees.Trade, context.Fees.Exercise, context.Fees.TransferTaxFor(context.UnderlyingClass)),
            axes!,
            band,
            bandIsCurrent));

        var contractState = contract.InstrumentId is { } id
            ? context.ContractStates.GetValueOrDefault(id) ?? new InstrumentStateOnDate(null, null)
            : new InstrumentStateOnDate(null, null);
        var flags = OptionDataQuality.Flags(basis, spot, context.UnderlyingState, contractState, context.HistoricalVolatility);
        return new OptionScenarioOutcome(
            OptionScenarioPayloadMapper.Map(
                contract, context, basis, analytics, query, entry, entrySource, volatility, source, axes!, result,
                requestedMoves, requestedDays, requestedShifts, flags),
            OptionScenarioFailure.None);
    }

    /// <summary>
    /// The entry premium per share (design D1): the user's price as given; otherwise the order book's fill for the
    /// quantity on the side the position trades (a buyer pays the ask, a seller receives the bid), else Feature 170's
    /// basis. Orders that can never make sense (BUG-137: a put at or above its strike, a call at or above the share) are
    /// skipped. A market price is whole rial: rounded up for a buyer, down for a seller.
    /// </summary>
    internal static (decimal? Price, string Source) EntryPrice(
        OptionScenarioQuery query, OptionMarketContract contract, OptionPriceBasis basis, bool bookIsCurrent,
        decimal? underlyingPrice = null)
    {
        if (query.EntryPrice is { } given) return (given, "user");
        var buying = query.Stance == OptionStance.Long;
        if (bookIsCurrent
            && OptionComparisonPolicy.Fill(
                contract.Levels, query.Quantity, askSide: buying,
                OptionComparisonPolicy.MaxPlausiblePrice(contract.Side, contract.StrikePrice, underlyingPrice)) is { State: OptionRowState.Fillable, Price: { } filled })
            return (WholeRial(filled, buying), buying ? "ask_fill" : "bid_fill");
        return (basis.Price is { } market ? WholeRial(market, buying) : null, "market_basis");
    }

    private static decimal WholeRial(decimal price, bool buying) =>
        buying ? Math.Ceiling(price) : Math.Max(1, Math.Floor(price));

    private async Task<(DailyPriceBand? Band, bool IsCurrent)> LatestBandAsync(
        OptionMarketSnapshot snapshot, DateOnly tradingDate, CancellationToken cancellationToken)
    {
        if (snapshot.UnderlyingInstrumentId is not { } underlyingId) return (null, false);
        var bands = await tradingStates.GetBandsAsync(underlyingId, tradingDate.AddDays(-BandLookbackDays), tradingDate, cancellationToken);
        if (bands.Count == 0) return (null, false);
        var latest = bands.MaxBy(item => item.Key);
        return (latest.Value, latest.Key == tradingDate);
    }

    private static OptionScenarioOutcome Failed(OptionScenarioFailure failure) => new(null, failure);
}

/// <summary>
/// Maps the Domain grid to the versioned payload; figures are rounded once here (OQ-216: P&amp;L whole rial rounded down,
/// percent rounded down to one decimal of a percent).
/// </summary>
internal static class OptionScenarioPayloadMapper
{
    public const int Move = 4;
    public const int Shift = 2;

    /// <summary>Curve changes keep 8 decimals so the threshold kink stays within 0.01 rial per share of its place.</summary>
    public const int CurveMove = 8;

    /// <summary>Percent as a fraction with this many decimals (0.290 = 29.0%).</summary>
    public const int Percent = 3;

    /// <summary>Absorbs floating-point noise before rounding down (−375,876.0000001 stays −375,876).</summary>
    private const decimal FloorTolerance = 0.000001m;

    public static OptionScenarioAnalysis Map(
        OptionMarketContract contract,
        OptionAnalyticsContext context,
        OptionPriceBasis basis,
        ContractAnalytics analytics,
        OptionScenarioQuery query,
        decimal entry,
        string entrySource,
        double volatility,
        string volatilitySource,
        ScenarioAxes axes,
        OptionScenarioResult result,
        IReadOnlyList<decimal> requestedMoves,
        IReadOnlyList<int> requestedDays,
        IReadOnlyList<decimal> requestedShifts,
        IReadOnlyList<OptionDataQualityFlag> flags)
    {
        var side = contract.Side == OptionSide.Call ? "call" : "put";
        var stance = OptionAnalyticsCodes.Of(query.Stance);
        var capital = Math.Round((decimal)result.Capital.Amount, 0, MidpointRounding.AwayFromZero);
        OptionScenarioNodeView Node(ScenarioNode node) => NodeView(node, capital);
        var date = (int offset) => context.TradingDate.AddDays(offset);
        var requestedOnGrid = requestedDays.Where(day => day < result.DaysToExpiry).ToArray();
        return new OptionScenarioAnalysis(
            contract.Symbol,
            context.UnderlyingSymbol,
            contract.Side,
            contract.StrikePrice,
            contract.ExpiryDate,
            result.DaysToExpiry,
            contract.ContractSize,
            context.UnderlyingPrice,
            context.TradingDate,
            context.ObservedAt,
            stance,
            query.Stance == OptionStance.Covered ? "covered_call" : $"{stance}_{side}",
            query.Quantity,
            Math.Round(entry, OptionAnalyticsRounding.Price, MidpointRounding.AwayFromZero),
            entrySource,
            OptionAnalyticsCodes.Of(basis.Kind),
            basis.Price,
            query.Stance == OptionStance.Covered ? context.UnderlyingPrice : null,
            Round(volatility, OptionAnalyticsRounding.Volatility),
            volatilitySource,
            axes.Moves.Select(move => Round(move, Move)).ToArray(),
            axes.DayOffsets,
            axes.DayOffsets.Select(date).ToArray(),
            axes.VolatilityShiftPoints.Select(shift => Round(shift, Shift)).ToArray(),
            requestedMoves,
            requestedOnGrid,
            requestedShifts,
            result.Nodes.Select(Node).ToArray(),
            result.BreakEvens.Select(price => Round(price, OptionAnalyticsRounding.Price)).ToArray(),
            Node(result.Minimum),
            Node(result.Maximum),
            result.BandWidth is { } width ? Round(width, OptionAnalyticsRounding.Ratio) : null,
            result.BandWidth is null ? "band_unknown" : null,
            result.DaysToReach.Select(item => new OptionScenarioReachView(Round(item.Move, Move), item.TradingDays)).ToArray(),
            flags.Select(OptionAnalyticsCodes.Of).ToArray(),
            OptionAnalyticsPayloadMapper.Inputs(context, analytics.ModelVolatility),
            BandStatus(result.BandStatus),
            result.Reach.Select(range => new OptionScenarioReachRangeView(
                range.DayOffset,
                date(range.DayOffset),
                range.Sessions,
                Math.Ceiling((decimal)range.Lowest - FloorTolerance),
                FloorWhole(range.Highest))).ToArray(),
            result.Extremes.Select(item => new OptionScenarioExtremesView(
                Round(item.VolatilityShiftPoints, Shift), Node(item.Minimum), Node(item.Maximum))).ToArray(),
            Threshold(result.LapseThreshold),
            new OptionScenarioCapitalView(CapitalBasis(result.Capital.Basis), capital),
            Headline(result, context.UnderlyingPrice, requestedMoves, requestedOnGrid, capital, date),
            result.CurveMoves.Select(move => Round(move, CurveMove)).ToArray(),
            result.Curves.Select(curve => new OptionScenarioCurveView(
                curve.DayOffset,
                Round(curve.VolatilityShiftPoints, Shift),
                curve.ProfitLoss.Select(FloorWhole).ToArray())).ToArray(),
            query.TargetPrices is { Count: > 0 } targets ? targets.Distinct().ToArray() : null);
    }

    /// <summary>
    /// The direct-answer lines (design D5), at the current volatility: one per requested change with expiry and every
    /// earlier date that is feasible or named; without a requested change, the result at expiry with no change.
    /// </summary>
    private static IReadOnlyList<OptionScenarioHeadlineView> Headline(
        OptionScenarioResult result,
        decimal spot,
        IReadOnlyList<decimal> requestedMoves,
        IReadOnlyList<int> requestedDays,
        decimal capital,
        Func<int, DateOnly> date)
    {
        var current = result.Nodes.Where(node => node.VolatilityShiftPoints == 0).ToArray();
        var expiry = result.DaysToExpiry;
        OptionScenarioHeadlineView Line(string kind, decimal move, bool allDates)
        {
            var nodes = current.Where(node => Round(node.Move, Move) == move).OrderBy(node => node.DayOffset).ToArray();
            var entries = nodes
                .Where(node => node.DayOffset == expiry || (allDates && (node.Feasible || requestedDays.Contains(node.DayOffset))))
                .Select(node =>
                {
                    var profitLoss = FloorWhole(node.ProfitLoss);
                    return new OptionScenarioHeadlineEntryView(
                        node.DayOffset, date(node.DayOffset), profitLoss, PercentOf(profitLoss, capital), node.Feasible);
                })
                .ToArray();
            var sessions = result.DaysToReach.FirstOrDefault(item => Round(item.Move, Move) == move)?.TradingDays;
            return new OptionScenarioHeadlineView(
                kind, move, Math.Round(spot * (1 + move), OptionAnalyticsRounding.Price, MidpointRounding.AwayFromZero), sessions, entries);
        }

        return requestedMoves.Count == 0
            ? [Line("no_change", 0m, allDates: false)]
            : requestedMoves.Order().Select(move => Line("requested", move, allDates: true)).ToArray();
    }

    private static OptionScenarioNodeView NodeView(ScenarioNode node, decimal capital)
    {
        var profitLoss = FloorWhole(node.ProfitLoss);
        return new OptionScenarioNodeView(
            Round(node.Move, Move),
            node.DayOffset,
            Round(node.VolatilityShiftPoints, Shift),
            Round(node.UnderlyingPrice, OptionAnalyticsRounding.Price),
            Round(node.OptionValue, OptionAnalyticsRounding.Price),
            profitLoss,
            node.Exercised,
            node.Feasible,
            PercentOf(profitLoss, capital));
    }

    private static OptionScenarioThresholdView Threshold(ScenarioLapseThreshold threshold) => new(
        threshold.WholeRialPrice,
        Round(threshold.MoveFromSpot, Move),
        threshold.Right == OptionRight.Call ? "at_or_below" : "at_or_above",
        threshold.Outcome switch
        {
            ScenarioLapseOutcome.FullLoss => "full_loss",
            ScenarioLapseOutcome.PremiumKept => "premium_kept",
            _ => "not_exercised"
        });

    private static string BandStatus(ScenarioBandStatus status) => status switch
    {
        ScenarioBandStatus.Current => "current",
        ScenarioBandStatus.EarlierDay => "earlier_day",
        _ => "unknown"
    };

    private static string CapitalBasis(ScenarioCapitalBasis basis) => basis switch
    {
        ScenarioCapitalBasis.TotalPaid => "total_paid",
        ScenarioCapitalBasis.NetCapital => "net_capital",
        _ => "premium_received"
    };

    /// <summary>Whole rial rounded down (towards −∞), OQ-216.</summary>
    internal static decimal FloorWhole(double value) =>
        double.IsFinite(value)
            ? Math.Floor((decimal)value + FloorTolerance)
            : throw new InvalidOperationException("A non-finite scenario figure reached the payload.");

    /// <summary>The P&amp;L as a fraction of the capital, rounded down to 0.001 (one decimal of a percent), OQ-216.</summary>
    internal static decimal PercentOf(decimal profitLoss, decimal capital)
    {
        if (capital <= 0) return 0m;
        const decimal scale = 1000m;
        return Math.Floor(profitLoss / capital * scale + FloorTolerance) / scale;
    }

    private static decimal Round(double value, int decimals) =>
        double.IsFinite(value)
            ? Math.Round((decimal)value, decimals, MidpointRounding.AwayFromZero)
            : throw new InvalidOperationException("A non-finite scenario figure reached the payload.");
}
