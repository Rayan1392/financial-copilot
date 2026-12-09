using System.Globalization;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using FinancialCopilot.Domain.Financial.Options.Selection;

namespace FinancialCopilot.Application.FinancialData.Options.Selection;

/// <summary>
/// Feature 196 task 6.2: reads the stored chain, books, quote, HV and rate through the existing ports, runs the
/// selection engine on every contract of the requested side and expiries, and stores the snapshot so a recalculation
/// can rerun the whole engine. Stored data only: no market data provider and no model call. Logs nothing (the adapters
/// log counts and outcomes, never inputs).
/// </summary>
public sealed class OptionSelectionUseCase(
    IOptionMarketSnapshotReader reader,
    OptionAnalyticsCalculator calculator,
    OptionSelectionOptions options,
    IOptionSelectionSnapshotStore store,
    TimeProvider clock) : IOptionSelectionUseCase
{
    /// <summary>All listed expiries are read when the question names months; they are filtered here.</summary>
    public const int AllExpiries = 24;

    private static readonly PersianCalendar Persian = new();

    public async Task<OptionSelectionOutcome> ExecuteAsync(OptionSelectionQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var side = query.Right == OptionRight.Call ? OptionSide.Call : OptionSide.Put;
        var snapshot = await reader.GetAsync(query.UnderlyingSymbol, null,
            query.ExpiryMonths.Count > 0 ? AllExpiries : options.MaxExpiries, cancellationToken);
        if (snapshot is null || !snapshot.Contracts.Any(contract => contract.Side == side))
            return new OptionSelectionOutcome(null, OptionSelectionFailure.NoOptionContracts, snapshot?.AvailableExpiryDates ?? []);
        if (snapshot.Underlying is not { LastPrice: > 0 })
            return new OptionSelectionOutcome(null, OptionSelectionFailure.NoUnderlyingPrice, snapshot.AvailableExpiryDates);

        SelectionRequest request;
        try
        {
            request = new SelectionRequest(
                query.Right,
                query.Goal,
                query.GoalStated,
                new SpendingLimits(query.CapitalRial, query.AllocationRial, query.MaxLossRial).Validated(),
                query.ExpectedMove is { } move && move > -1 ? move : query.ExpectedMove is null ? null : throw new ArgumentException("move"),
                query.TargetPriceRial is { } target && target > 0 ? target : query.TargetPriceRial is null ? null : throw new ArgumentException("target"),
                query.Appetite,
                null,
                query.SharesHeld is { } shares && shares >= 0 ? shares : query.SharesHeld is null ? null : throw new ArgumentException("shares"),
                query.SharesToAcquire is { } wanted && wanted > 0 ? wanted : query.SharesToAcquire is null ? null : throw new ArgumentException("wanted"));
        }
        catch (ArgumentException)
        {
            return new OptionSelectionOutcome(null, OptionSelectionFailure.InvalidInput, snapshot.AvailableExpiryDates);
        }

        var context = await calculator.LoadAsync(snapshot, cancellationToken);
        var picked = snapshot.Contracts
            .Where(contract => contract.Side == side)
            .Where(contract => query.ExpiryMonths.Count == 0 || query.ExpiryMonths.Contains(JalaliMonth(contract.ExpiryDate)))
            .OrderBy(contract => contract.ExpiryDate)
            .ThenBy(contract => contract.Symbol, StringComparer.Ordinal)
            .Take(options.MaxContractsPerSnapshot)
            .ToArray();
        if (picked.Length == 0)
            return new OptionSelectionOutcome(null, OptionSelectionFailure.NoExpiryInHorizon, snapshot.AvailableExpiryDates);

        var underlyingTradable = context.UnderlyingState.Status is not { } status || status == InstrumentTradingStatus.Unknown || status.IsTradable();
        var market = new SelectionMarket(
            context.UnderlyingSymbol,
            context.UnderlyingPrice,
            context.TradingDate,
            context.RiskFreeAnnualRate,
            context.HistoricalVolatility.FirstOrDefault(estimate => estimate.WindowReturns == 90)?.AnnualizedVolatility,
            new OptionTradingCosts(context.Fees.Trade, context.Fees.Exercise, context.Fees.TransferTaxFor(context.UnderlyingClass)),
            context.UnderlyingClass == OptionUnderlyingClass.FundUnit);
        var contracts = picked.Select(contract => ToSelection(contract, context, underlyingTradable)).ToArray();
        var settlement = options.ToSettlementTerms();
        var data = new OptionSelectionSnapshotData(
            market, contracts, request,
            options.SettlementTerms.Select(setting => setting.ToVersion()).ToArray(),
            context.OrderBookObservedAt);

        var now = clock.GetUtcNow();
        var id = Guid.NewGuid();
        var expiresAt = now.AddDays(options.SnapshotRetentionDays);
        await store.SaveAsync(new OptionSelectionSnapshot(id, query.TenantId, query.ActorId, now, expiresAt, data), cancellationToken);
        var result = ContractSelector.Select(market, contracts, request, settlement, options.ToPolicy());
        return new OptionSelectionOutcome(
            new OptionSelectionRun(id, data, result, context.OrderBookObservedAt ?? context.ObservedAt, context.BookIsCurrent, expiresAt),
            OptionSelectionFailure.None,
            snapshot.AvailableExpiryDates);
    }

    /// <summary>The stored contract as the engine reads it; a stale book keeps its levels out (shown from the last price).</summary>
    internal static SelectionContract ToSelection(OptionMarketContract contract, OptionAnalyticsContext context, bool underlyingTradable)
    {
        var asks = contract.Levels
            .Where(level => level.AskPrice is > 0 && level.AskVolume is > 0)
            .OrderBy(level => level.Level)
            .Select(level => new BookLevel(level.AskPrice!.Value, level.AskVolume!.Value))
            .ToArray();
        var level1 = contract.Levels.FirstOrDefault(level => level.Level == OptionOrderBookLevel.MinLevel);
        var contractTradable = contract.InstrumentId is not { } id
                               || context.ContractStates.GetValueOrDefault(id)?.Status is not { } status
                               || status == InstrumentTradingStatus.Unknown
                               || status.IsTradable();
        decimal? tradeValue = contract.TradedVolume is { } volume && contract.LastPrice is { } last
            ? volume * contract.ContractSize * last
            : null;
        return new SelectionContract(
            contract.Symbol,
            new ListedOptionTerms(contract.Side == OptionSide.Call ? OptionRight.Call : OptionRight.Put,
                contract.StrikePrice, contract.ContractSize, contract.ExpiryDate),
            asks,
            level1?.BidPrice is > 0 ? level1.BidPrice : null,
            context.BookIsCurrent,
            context.OrderBookObservedAt,
            contract.LastPrice is > 0 ? contract.LastPrice : null,
            contract.OpenInterest,
            tradeValue,
            underlyingTradable && contractTradable);
    }

    private static int JalaliMonth(DateOnly date) => Persian.GetMonth(date.ToDateTime(TimeOnly.MinValue));
}
