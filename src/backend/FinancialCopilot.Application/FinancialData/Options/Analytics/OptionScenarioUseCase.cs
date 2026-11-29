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
        if ((query.EntryPrice ?? basis.Price) is not { } entry || entry <= 0) return Failed(OptionScenarioFailure.NoEntryPrice);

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

        var band = context.UnderlyingState.Band ?? await LatestBandAsync(snapshot, context.TradingDate, cancellationToken);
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
            band));

        var contractState = contract.InstrumentId is { } id
            ? context.ContractStates.GetValueOrDefault(id) ?? new InstrumentStateOnDate(null, null)
            : new InstrumentStateOnDate(null, null);
        var flags = OptionDataQuality.Flags(basis, spot, context.UnderlyingState, contractState, context.HistoricalVolatility);
        return new OptionScenarioOutcome(
            OptionScenarioPayloadMapper.Map(
                contract, context, basis, analytics, query, entry, volatility, source, axes!, result,
                requestedMoves, requestedDays, requestedShifts, flags),
            OptionScenarioFailure.None);
    }

    private async Task<DailyPriceBand?> LatestBandAsync(OptionMarketSnapshot snapshot, DateOnly tradingDate, CancellationToken cancellationToken)
    {
        if (snapshot.UnderlyingInstrumentId is not { } underlyingId) return null;
        var bands = await tradingStates.GetBandsAsync(underlyingId, tradingDate.AddDays(-BandLookbackDays), tradingDate, cancellationToken);
        return bands.Count == 0 ? null : bands.MaxBy(item => item.Key).Value;
    }

    private static OptionScenarioOutcome Failed(OptionScenarioFailure failure) => new(null, failure);
}

/// <summary>Maps the Domain grid to the versioned payload; figures are rounded once here.</summary>
internal static class OptionScenarioPayloadMapper
{
    public const int Move = 4;
    public const int Shift = 2;
    public const int ProfitLoss = 0;

    public static OptionScenarioAnalysis Map(
        OptionMarketContract contract,
        OptionAnalyticsContext context,
        OptionPriceBasis basis,
        ContractAnalytics analytics,
        OptionScenarioQuery query,
        decimal entry,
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
            query.EntryPrice is null ? "market_basis" : "user",
            OptionAnalyticsCodes.Of(basis.Kind),
            basis.Price,
            query.Stance == OptionStance.Covered ? context.UnderlyingPrice : null,
            Round(volatility, OptionAnalyticsRounding.Volatility),
            volatilitySource,
            axes.Moves.Select(move => Round(move, Move)).ToArray(),
            axes.DayOffsets,
            axes.DayOffsets.Select(offset => context.TradingDate.AddDays(offset)).ToArray(),
            axes.VolatilityShiftPoints.Select(shift => Round(shift, Shift)).ToArray(),
            requestedMoves,
            requestedDays.Where(day => day < result.DaysToExpiry).ToArray(),
            requestedShifts,
            result.Nodes.Select(Node).ToArray(),
            result.BreakEvens.Select(price => Round(price, OptionAnalyticsRounding.Price)).ToArray(),
            Node(result.Minimum),
            Node(result.Maximum),
            result.BandWidth is { } width ? Round(width, OptionAnalyticsRounding.Ratio) : null,
            result.BandWidth is null ? "band_unknown" : null,
            result.DaysToReach.Select(item => new OptionScenarioReachView(Round(item.Move, Move), item.TradingDays)).ToArray(),
            flags.Select(OptionAnalyticsCodes.Of).ToArray(),
            OptionAnalyticsPayloadMapper.Inputs(context, analytics.ModelVolatility));
    }

    private static OptionScenarioNodeView Node(ScenarioNode node) => new(
        Round(node.Move, Move),
        node.DayOffset,
        Round(node.VolatilityShiftPoints, Shift),
        Round(node.UnderlyingPrice, OptionAnalyticsRounding.Price),
        Round(node.OptionValue, OptionAnalyticsRounding.Price),
        Round(node.ProfitLoss, ProfitLoss),
        node.Exercised);

    private static decimal Round(double value, int decimals) =>
        double.IsFinite(value)
            ? Math.Round((decimal)value, decimals, MidpointRounding.AwayFromZero)
            : throw new InvalidOperationException("A non-finite scenario figure reached the payload.");
}
