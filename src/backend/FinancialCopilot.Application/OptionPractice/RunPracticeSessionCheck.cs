using System.Diagnostics;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Domain.OptionPractice;

namespace FinancialCopilot.Application.OptionPractice;

/// <summary>
/// The check after a successful order-book sync (Feature 174, design D3). It runs inside the polling loop, so it is
/// bounded in orders and time; what it did not reach is judged by a later sync or after the close. An order is only
/// filled or marked as checked here, never ended.
/// </summary>
public sealed class RunPracticeSessionCheckUseCase(
    IPracticeAccountRepository accounts,
    IPracticeMarketReader market,
    IPracticeRunLog runs,
    OptionAnswersOptions answersOptions,
    TimeProvider timeProvider) : IRunPracticeSessionCheckUseCase
{
    public const int MaximumOrders = 500;
    public const int MaximumAttempts = 3;
    public const int MaximumReportedFailures = 20;
    public static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(20);

    public async Task<PracticeSessionCheckResult> ExecuteAsync(DateTimeOffset syncStartedAt, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var startedAt = timeProvider.GetUtcNow();
        var totals = new Totals();
        using var limit = new CancellationTokenSource(TimeLimit, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        var syncStart = PracticeClock.MomentOf(syncStartedAt);
        var timedOut = false;
        try
        {
            if (PracticeCalendar.IsInSession(syncStart)) await CheckAsync(syncStart, totals, linked.Token);
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            timedOut = true;
        }

        var result = new PracticeSessionCheckResult(
            totals.Contracts, totals.Processed, totals.Skipped, totals.Failed, totals.Orders, timedOut, watch.Elapsed)
        {
            Failures = totals.Failures
        };
        // Most syncs have nothing to judge; only a check that did something leaves a row.
        if (!result.IsEmpty)
            await runs.AddAsync(
                new PracticeRun(
                    PracticeRunKind.Session, syncStart.Date, startedAt, timeProvider.GetUtcNow(), result.AccountsProcessed,
                    result.AccountsSkipped, result.AccountsFailed, result.OrdersFilled, result.OrdersUnfilled, 0, timedOut),
                cancellationToken);
        return result;
    }

    private async Task CheckAsync(PracticeMoment syncStart, Totals totals, CancellationToken cancellationToken)
    {
        var contracts = await accounts.ListContractsToCheckAsync(syncStart, cancellationToken);
        if (contracts.Count == 0) return;

        var books = (await market.GetBooksAsync(contracts, syncStart.Date, cancellationToken))
            .Where(item => item.Value.IsCurrent(syncStart))
            .ToDictionary(item => item.Key, item => item.Value);
        totals.Contracts = books.Count;
        if (books.Count == 0) return;

        // Only contracts that can be judged now, so orders of a contract without a book never hold back the others.
        var accountIds = await accounts.ListAccountsToCheckAsync(syncStart, books.Keys, MaximumOrders, cancellationToken);
        var yesterday = syncStart.Date.AddDays(-1);
        var dates = await market.ListEndOfDayDatesAsync(
            yesterday.AddDays(-RunPracticeEndOfDayUseCase.HistoryDays), yesterday, cancellationToken);
        foreach (var accountId in accountIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await ProcessAccountAsync(accountId, books, dates, syncStart, totals, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                totals.Failed++;
                if (totals.Failures.Count < MaximumReportedFailures)
                    totals.Failures.Add(new PracticeAccountFailure(accountId, exception.GetType().Name));
            }
        }
    }

    private async Task ProcessAccountAsync(
        Guid accountId, IReadOnlyDictionary<Guid, PracticeBook> books, IReadOnlyList<DateOnly> earlierDates,
        PracticeMoment syncStart, Totals totals, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var account = await accounts.FindAsync(accountId, cancellationToken);
            if (account?.EarliestDateToProcess is not { } earliest) return;
            if (earlierDates.Any(date => date >= earliest))
            {
                // The end-of-day step of an earlier date comes first: it may fill, expire or change what is judged here.
                totals.Skipped++;
                return;
            }

            var judged = account.ProcessSession(books, syncStart, timeProvider.Now(), answersOptions.PracticeFees());
            if (judged.Count == 0) return;
            try
            {
                await accounts.SaveAsync(account, cancellationToken);
                totals.Processed++;
                foreach (var order in judged)
                    totals.Orders[order.State.SessionOutcome] = totals.Orders.GetValueOrDefault(order.State.SessionOutcome) + 1;
                return;
            }
            catch (PracticeConcurrencyException) when (attempt < MaximumAttempts)
            {
            }
        }
    }

    private sealed class Totals
    {
        public int Contracts { get; set; }
        public int Processed { get; set; }
        public int Skipped { get; set; }
        public int Failed { get; set; }
        public Dictionary<PracticeOrderOutcome, int> Orders { get; } = [];
        public List<PracticeAccountFailure> Failures { get; } = [];
    }
}
