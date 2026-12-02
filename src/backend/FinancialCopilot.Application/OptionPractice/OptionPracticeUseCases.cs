using System.Globalization;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Domain.Financial.Services;
using FinancialCopilot.Domain.OptionPractice;

namespace FinancialCopilot.Application.OptionPractice;

public sealed class OptionPracticeUseCases(
    IPracticeAccountRepository accounts,
    IPracticeMarketReader market,
    OptionPracticeOptions options,
    OptionAnswersOptions answersOptions,
    TimeProvider timeProvider) : IOptionPracticeUseCases
{
    public const int MaximumAttempts = 3;
    public const int RecentOrders = 20;
    public const int RecentRecords = 30;
    public const int MaximumPageSize = 50;

    public async Task<PracticeAccountView?> GetAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken) =>
        await accounts.FindAsync(tenantId, actorId, cancellationToken) is { } account
            ? await ViewAsync(account, cancellationToken)
            : null;

    public async Task<PracticeAccountView> StartAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        if (await accounts.FindAsync(tenantId, actorId, cancellationToken) is { } existing)
            return await ViewAsync(existing, cancellationToken);

        var account = PracticeAccount.Start(Guid.NewGuid(), tenantId, actorId, new Rial(options.StartingBalance), timeProvider.Now());
        try
        {
            await accounts.SaveAsync(account, cancellationToken);
        }
        catch (PracticeConcurrencyException)
        {
            // Two starts at the same time: the other one made the account.
            account = await accounts.FindAsync(tenantId, actorId, cancellationToken)
                ?? throw new InvalidOperationException("The practice account could not be started.");
        }

        return await ViewAsync(account, cancellationToken);
    }

    public async Task<PracticeQuoteView?> QuoteAsync(string contractSymbol, CancellationToken cancellationToken)
    {
        if (await market.FindContractAsync(contractSymbol, cancellationToken) is not { } quote) return null;
        var now = timeProvider.Now();
        var fees = answersOptions.PracticeFees();
        var (atZero, perRial) = PracticeSettlement.BreakEvenLine(quote.Contract, fees);
        return new PracticeQuoteView(
            quote, PracticeCalendar.TradingDateOf(now), fees, atZero, perRial,
            PracticeCalendar.IsRecentlyQuoted(quote.UnderlyingTradingDate, now.Date),
            await market.GetFiguresAsync(quote.Contract.Symbol, cancellationToken));
    }

    public async Task<PracticeOrderOutcomeView> PlaceAsync(PlacePracticeOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reason = string.IsNullOrWhiteSpace(command.Reason) ? null : command.Reason.Trim();
        for (var attempt = 1; ; attempt++)
        {
            if (await accounts.FindAsync(command.TenantId, command.ActorId, cancellationToken) is not { } account)
                return new PracticeOrderOutcomeView(null, PracticeFailure.NotStarted);

            if (await accounts.FindOrderAsync(account.Id, command.IdempotencyKey, cancellationToken) is { } earlier)
                return IsSameRequest(earlier, command, reason)
                    ? new PracticeOrderOutcomeView(earlier, PracticeFailure.None, Replayed: true)
                    : new PracticeOrderOutcomeView(null, PracticeFailure.IdempotencyKeyReused);

            if (await market.FindContractAsync(command.ContractSymbol, cancellationToken) is not { } quote)
                return new PracticeOrderOutcomeView(null, PracticeFailure.UnknownContract);

            // The clock is read after the market data, so an attempt never uses an earlier time than its checks.
            var now = timeProvider.Now();
            var result = command.Action == PracticeOrderAction.Buy
                ? account.PlaceBuy(
                    quote.Contract, command.Quantity, command.LimitPrice, reason, command.IdempotencyKey,
                    quote.UnderlyingTradingDate, answersOptions.PracticeFees(), now)
                : account.PlaceSell(
                    quote.Contract.InstrumentId, command.Quantity, command.LimitPrice, reason, command.IdempotencyKey, now);
            if (result.Order is null) return new PracticeOrderOutcomeView(null, PracticeFailure.Rejected, result.Rejection);

            try
            {
                await accounts.SaveAsync(account, cancellationToken);
                return new PracticeOrderOutcomeView(result.Order, PracticeFailure.None);
            }
            catch (PracticeConcurrencyException) when (attempt < MaximumAttempts)
            {
                // Loaded again: the other write may have used the cash, the bound or this very key.
            }
        }
    }

    public async Task<PracticeOrderOutcomeView> CancelAsync(
        Guid tenantId, Guid actorId, Guid orderId, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (await accounts.FindAsync(tenantId, actorId, cancellationToken) is not { } account)
                return new PracticeOrderOutcomeView(null, PracticeFailure.NotStarted);

            if (account.PendingOrders.All(order => order.Id != orderId))
                return await accounts.FindOrderAsync(account.Id, orderId, cancellationToken) is not { } decided
                    ? new PracticeOrderOutcomeView(null, PracticeFailure.Rejected, PracticeRejection.OrderNotFound)
                    : decided.Status == PracticeOrderStatus.Cancelled
                        ? new PracticeOrderOutcomeView(decided, PracticeFailure.None, Replayed: true)
                        : new PracticeOrderOutcomeView(decided, PracticeFailure.Rejected, PracticeRejection.OrderDecided);

            var dates = await UnprocessedDatesAsync(account, cancellationToken);
            var result = account.Cancel(orderId, timeProvider.Now(), dates);
            if (result.Rejection != PracticeRejection.None)
                return new PracticeOrderOutcomeView(result.Order, PracticeFailure.Rejected, result.Rejection);
            try
            {
                await accounts.SaveAsync(account, cancellationToken);
                return new PracticeOrderOutcomeView(result.Order, PracticeFailure.None);
            }
            catch (PracticeConcurrencyException) when (attempt < MaximumAttempts)
            {
            }
        }
    }

    public async Task<PracticeExerciseOutcome> RequestExerciseAsync(
        Guid tenantId, Guid actorId, Guid positionId, bool acceptLoss, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (await accounts.FindAsync(tenantId, actorId, cancellationToken) is not { } account)
                return new PracticeExerciseOutcome(null, PracticeFailure.NotStarted);
            if (account.OpenPositions.FirstOrDefault(item => item.Id == positionId) is not { } position)
                return new PracticeExerciseOutcome(null, PracticeFailure.Rejected, PracticeRejection.NoOpenPosition);

            var price = await market.FindUnderlyingPriceAsync(position.Contract.UnderlyingInstrumentId, cancellationToken);
            var result = account.RequestExercise(positionId, price, acceptLoss, answersOptions.PracticeFees(), timeProvider.Now());
            if (result.Rejection != PracticeRejection.None)
                return new PracticeExerciseOutcome(position, PracticeFailure.Rejected, result.Rejection, result.Estimate);
            if (await TrySaveAsync(account, attempt, cancellationToken))
                return new PracticeExerciseOutcome(position, PracticeFailure.None, Estimate: result.Estimate);
        }
    }

    public async Task<PracticeExerciseOutcome> WithdrawExerciseAsync(
        Guid tenantId, Guid actorId, Guid positionId, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (await accounts.FindAsync(tenantId, actorId, cancellationToken) is not { } account)
                return new PracticeExerciseOutcome(null, PracticeFailure.NotStarted);
            var result = account.WithdrawExercise(positionId, timeProvider.Now());
            if (result.Rejection != PracticeRejection.None)
                return new PracticeExerciseOutcome(result.Position, PracticeFailure.Rejected, result.Rejection);
            if (await TrySaveAsync(account, attempt, cancellationToken))
                return new PracticeExerciseOutcome(result.Position, PracticeFailure.None);
        }
    }

    public async Task<PracticeHistoryPage?> HistoryAsync(
        Guid tenantId, Guid actorId, PracticeHistoryKind kind, string? cursor, int take, CancellationToken cancellationToken)
    {
        if (await accounts.FindAsync(tenantId, actorId, cancellationToken) is not { } account) return null;
        take = Math.Clamp(take, 1, MaximumPageSize);
        var page = new PracticeHistoryPage(kind, [], [], [], [], null);
        switch (kind)
        {
            case PracticeHistoryKind.Orders or PracticeHistoryKind.Trades
                when PracticeHistoryCursor.TryRead(cursor, out PracticeCursor? after):
                var orders = kind == PracticeHistoryKind.Trades
                    ? await accounts.ListFilledOrdersAsync(account.Id, after, take + 1, cancellationToken)
                    : await accounts.ListDecidedOrdersAsync(account.Id, after, take + 1, cancellationToken);
                return page with
                {
                    Orders = [.. orders.Take(take)],
                    Next = orders.Count > take
                        ? PracticeHistoryCursor.Of(orders[take - 1].State.DecidedAt ?? orders[take - 1].Terms.CreatedAt, orders[take - 1].Id)
                        : null
                };
            case PracticeHistoryKind.Events when PracticeHistoryCursor.TryRead(cursor, out PracticeCursor? after):
                var events = await accounts.ListEventsAsync(account.Id, after, take + 1, cancellationToken);
                return page with
                {
                    Events = [.. events.Take(take)],
                    Next = events.Count > take
                        ? PracticeHistoryCursor.Of(events[take - 1].Event.CreatedAt, events[take - 1].Event.Id)
                        : null
                };
            case PracticeHistoryKind.Ledger when PracticeHistoryCursor.TryRead(cursor, out int? before):
                var ledger = await accounts.ListLedgerAsync(account.Id, before, take + 1, cancellationToken);
                return page with
                {
                    Ledger = [.. ledger.Take(take)],
                    Next = ledger.Count > take ? ledger[take - 1].Sequence.ToString(CultureInfo.InvariantCulture) : null
                };
            case PracticeHistoryKind.Records when PracticeHistoryCursor.TryRead(cursor, out DateOnly? before):
                var records = await accounts.ListDailyRecordsAsync(account.Id, before, take + 1, cancellationToken);
                return page with
                {
                    Records = [.. records.Take(take)],
                    Next = records.Count > take ? records[take - 1].Date.ToString("O", CultureInfo.InvariantCulture) : null
                };
            default:
                return null;
        }
    }

    public async Task<PracticeResetOutcome> ResetAsync(
        Guid tenantId, Guid actorId, int expectedCycle, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (await accounts.FindAsync(tenantId, actorId, cancellationToken) is not { } account)
                return new PracticeResetOutcome(null, PracticeFailure.NotStarted);
            var dates = await UnprocessedDatesAsync(account, cancellationToken);
            var rejection = account.Reset(expectedCycle, new Rial(options.StartingBalance), timeProvider.Now(), dates);
            if (rejection != PracticeRejection.None) return new PracticeResetOutcome(null, PracticeFailure.Rejected, rejection);
            if (await TrySaveAsync(account, attempt, cancellationToken)) break;
        }

        return await GetAsync(tenantId, actorId, cancellationToken) is { } view
            ? new PracticeResetOutcome(view, PracticeFailure.None)
            : new PracticeResetOutcome(null, PracticeFailure.NotStarted);
    }

    public async Task EraseAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken) =>
        await accounts.EraseAsync(tenantId, actorId, cancellationToken);

    /// <summary>False when another write came first and the caller should load the account again.</summary>
    private async Task<bool> TrySaveAsync(PracticeAccount account, int attempt, CancellationToken cancellationToken)
    {
        try
        {
            await accounts.SaveAsync(account, cancellationToken);
            return true;
        }
        catch (PracticeConcurrencyException) when (attempt < MaximumAttempts)
        {
            return false;
        }
    }

    /// <summary>
    /// The repeated request is compared without the market: its contract may have left the listing since.
    /// </summary>
    private static bool IsSameRequest(PracticeOrder earlier, PlacePracticeOrderCommand command, string? reason) =>
        PersianSymbolNormalizer.Normalize(command.ContractSymbol) == PersianSymbolNormalizer.Normalize(earlier.Contract.Symbol) &&
        earlier.HasContent(command.Action, earlier.Contract.InstrumentId, command.Quantity, command.LimitPrice, reason);

    private async Task<IReadOnlyList<DateOnly>> UnprocessedDatesAsync(PracticeAccount account, CancellationToken cancellationToken) =>
        account.EarliestDateToProcess is { } first
            ? await market.ListEndOfDayDatesAsync(first, timeProvider.Now().Date, cancellationToken)
            : [];

    private async Task<PracticeAccountView> ViewAsync(PracticeAccount account, CancellationToken cancellationToken)
    {
        var dates = await UnprocessedDatesAsync(account, cancellationToken);
        var now = timeProvider.Now();
        var awaiting = account.PendingOrders.Where(order => account.IsAwaitingJudgement(order, now, dates))
            .Select(order => order.Id).ToHashSet();
        var records = await accounts.ListDailyRecordsAsync(account.Id, null, RecentRecords, cancellationToken);
        var held = account.OpenPositions.Select(position => position.Contract.InstrumentId).Distinct().ToArray();
        var latestPrices = held.Length == 0
            ? new Dictionary<Guid, PracticeLatestPrice>()
            : await market.ListLatestPricesAsync(held, cancellationToken);
        return new PracticeAccountView(
            account,
            now.Date,
            PracticeCalendar.TradingDateOf(now),
            await accounts.ListDecidedOrdersAsync(account.Id, null, RecentOrders, cancellationToken),
            [.. records.Where(record => record.Cycle == account.Cycle)],
            awaiting,
            account.OpenPositions.Where(position => PracticeAccount.IsExerciseClosed(position, now))
                .Select(position => position.Id).ToHashSet(),
            awaiting.Count == 0 && !(account.NextResetAt > now.Instant),
            options.ChecksSession,
            options.EndOfDayEnabled)
        {
            LatestPrices = latestPrices,
            TradeFeeRate = answersOptions.PracticeFees().Trade
        };
    }
}

internal static class PracticeFeesOfAnswers
{
    /// <summary>The practice pays the fees every option answer states (Feature 168); there is no second setting.</summary>
    public static PracticeFees PracticeFees(this OptionAnswersOptions options) =>
        new(options.Fees.Trade, options.Fees.Exercise, options.Fees.ShareTransferTax);
}

/// <summary>Cursors are opaque to clients and checked when they come back.</summary>
internal static class PracticeHistoryCursor
{
    public static string Of(DateTimeOffset at, Guid id) =>
        at.UtcTicks.ToString(CultureInfo.InvariantCulture) + "_" + id.ToString("N");

    public static bool TryRead(string? text, out PracticeCursor? cursor)
    {
        cursor = null;
        if (string.IsNullOrEmpty(text)) return true;
        var parts = text.Split('_');
        if (parts.Length != 2 ||
            !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ||
            ticks > DateTime.MaxValue.Ticks ||
            !Guid.TryParseExact(parts[1], "N", out var id))
            return false;
        cursor = new PracticeCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }

    public static bool TryRead(string? text, out int? before)
    {
        before = null;
        if (string.IsNullOrEmpty(text)) return true;
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return false;
        before = value;
        return true;
    }

    public static bool TryRead(string? text, out DateOnly? before)
    {
        before = null;
        if (string.IsNullOrEmpty(text)) return true;
        if (!DateOnly.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)) return false;
        before = value;
        return true;
    }
}
