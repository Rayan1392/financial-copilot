using System.Diagnostics;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Domain.OptionPractice;

namespace FinancialCopilot.Application.OptionPractice;

/// <summary>
/// The end-of-day run (Feature 174, design D7): one transaction per account and date, oldest date first. A failed
/// account is counted and left for the next run; the others continue. It reads stored data only.
/// </summary>
public sealed class RunPracticeEndOfDayUseCase(
    IPracticeAccountRepository accounts,
    IPracticeMarketReader market,
    IPracticeRunLog runs,
    OptionAnswersOptions answersOptions,
    TimeProvider timeProvider) : IRunPracticeEndOfDayUseCase
{
    public const int PageSize = 200;
    public const int MaximumDatesPerAccount = 30;
    public const int MaximumAttempts = 3;
    public const int MaximumReportedFailures = 20;

    /// <summary>How far back the dates of accounts that missed runs are looked for.</summary>
    public const int HistoryDays = 400;

    public const int MaximumRowsCleaned = 5_000;

    /// <summary>Dates whose market data is kept in memory; an account that is further behind reads them again.</summary>
    public const int MaximumCachedDates = 8;

    public static readonly TimeSpan TimeLimit = TimeSpan.FromMinutes(10);

    public async Task<PracticeEndOfDayResult> ExecuteAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var startedAt = timeProvider.GetUtcNow();
        var deadline = startedAt + TimeLimit;
        var dates = await market.ListEndOfDayDatesAsync(date.AddDays(-HistoryDays), date, cancellationToken);
        var totals = new Totals();
        var days = new DayCache(market, accounts);
        var timedOut = false;

        Guid? after = null;
        while (dates.Count > 0 && !timedOut)
        {
            var page = await accounts.ListToProcessAsync(dates[^1], after, PageSize, cancellationToken);
            if (page.Count == 0) break;
            after = page[^1];
            foreach (var accountId in page)
            {
                if (timeProvider.GetUtcNow() >= deadline)
                {
                    timedOut = true;
                    break;
                }

                try
                {
                    await ProcessAccountAsync(accountId, dates, days, totals, cancellationToken);
                    totals.Processed++;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    totals.Failed++;
                    if (totals.Failures.Count < MaximumReportedFailures)
                        totals.Failures.Add(new PracticeAccountFailure(accountId, exception.GetType().Name));
                }
            }
        }

        var result = new PracticeEndOfDayResult(
            dates.Count == 0 ? null : dates[^1], await market.FindNewestSnapshotDateAsync(cancellationToken), totals.Processed,
            totals.Failed, totals.Orders, totals.Expiries, 0, timedOut, watch.Elapsed) { Failures = totals.Failures };
        // The run is recorded before the cleanup, so a failing cleanup does not hide what was processed.
        await runs.AddAsync(
            new PracticeRun(
                PracticeRunKind.EndOfDay, result.Date, startedAt, timeProvider.GetUtcNow(), result.AccountsProcessed, 0,
                result.AccountsFailed, result.OrdersFilled, result.OrdersUnfilled, result.Expiries, timedOut),
            cancellationToken);
        var cleaned = await runs.CleanUpAsync(timeProvider.Now().Date, MaximumRowsCleaned, cancellationToken);
        return result with { RowsCleaned = cleaned, Duration = watch.Elapsed };
    }

    private async Task ProcessAccountAsync(
        Guid accountId, IReadOnlyList<DateOnly> dates, DayCache days, Totals totals, CancellationToken cancellationToken)
    {
        for (var done = 0; done < MaximumDatesPerAccount; done++)
            if (!await ProcessNextDateAsync(accountId, dates, days, totals, cancellationToken))
                return;
    }

    /// <summary>False when the account has no date left. A write by the user in between is retried on the new state.</summary>
    private async Task<bool> ProcessNextDateAsync(
        Guid accountId, IReadOnlyList<DateOnly> dates, DayCache days, Totals totals, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var account = await accounts.FindAsync(accountId, cancellationToken);
            if (account?.EarliestDateToProcess is not { } earliest) return false;
            if (!dates.Any(item => item >= earliest)) return false;

            var date = dates.First(item => item >= earliest);
            var day = await days.GetAsync(date, ContractsOf(account), cancellationToken);
            var pending = account.PendingOrders.ToArray();
            var open = account.OpenPositions.ToArray();
            if (!account.ProcessEndOfDay(day, answersOptions.PracticeFees(), timeProvider.Now())) return false;
            try
            {
                await accounts.SaveAsync(account, cancellationToken);
                totals.Add(pending, open);
                return true;
            }
            catch (PracticeConcurrencyException) when (attempt < MaximumAttempts)
            {
            }
        }
    }

    private static Guid[] ContractsOf(PracticeAccount account) =>
    [
        .. account.PendingOrders.Select(order => order.Contract.InstrumentId)
            .Concat(account.OpenPositions.Select(position => position.Contract.InstrumentId))
            .Distinct()
    ];

    private sealed class Totals
    {
        public int Processed { get; set; }
        public int Failed { get; set; }
        public int Expiries { get; private set; }
        public Dictionary<PracticeOrderOutcome, int> Orders { get; } = [];
        public List<PracticeAccountFailure> Failures { get; } = [];

        public void Add(IEnumerable<PracticeOrder> pendingBefore, IEnumerable<PracticePosition> openBefore)
        {
            foreach (var order in pendingBefore.Where(order => !order.IsPending))
                Orders[order.Outcome] = Orders.GetValueOrDefault(order.Outcome) + 1;
            Expiries += openBefore.Count(position => !position.IsOpen && position.State.Closing != PracticeClosing.Sold);
        }
    }

    /// <summary>One query per date for the contracts in use, instead of one per account.</summary>
    private sealed class DayCache(IPracticeMarketReader market, IPracticeAccountRepository accounts)
    {
        private readonly Dictionary<DateOnly, (PracticeDay Day, HashSet<Guid> Contracts)> _days = [];

        public async Task<PracticeDay> GetAsync(
            DateOnly date, IReadOnlyCollection<Guid> contracts, CancellationToken cancellationToken)
        {
            if (!_days.TryGetValue(date, out var known))
            {
                if (_days.Count >= MaximumCachedDates) _days.Clear();
                var inUse = (await accounts.ListContractsInUseAsync(cancellationToken)).ToHashSet();
                inUse.UnionWith(contracts);
                known = (await market.GetDayAsync(date, inUse, cancellationToken), inUse);
            }
            else if (!known.Contracts.IsSupersetOf(contracts))
            {
                // A user opened something new while the run was going on.
                var missing = contracts.Except(known.Contracts).ToArray();
                var more = await market.GetDayAsync(date, missing, cancellationToken);
                known = (
                    new PracticeDay(date, Merge(known.Day.Quotes, more.Quotes), Merge(known.Day.UnderlyingPrices, more.UnderlyingPrices)),
                    [.. known.Contracts, .. missing]);
            }

            _days[date] = known;
            return known.Day;
        }

        private static Dictionary<Guid, TValue> Merge<TValue>(
            IReadOnlyDictionary<Guid, TValue> known, IReadOnlyDictionary<Guid, TValue> more)
        {
            var merged = new Dictionary<Guid, TValue>(known);
            foreach (var (key, value) in more) merged[key] = value;
            return merged;
        }
    }
}
