using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Domain.OptionPractice;
using FinancialCopilot.Infrastructure.OptionPractice.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.OptionPractice;

/// <summary>Run counts, operator counts and the bounded cleanup of the practice tables.</summary>
public sealed class EfCorePracticeRunLog(OptionPracticeDbContext dbContext) : IPracticeRunLog
{
    public const int DailyRecordDays = 400;
    public const int RunDays = 400;
    public const int ClosedCycleDays = 730;
    private const int MaximumCyclesPerRun = 100;

    public async Task AddAsync(PracticeRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        dbContext.ChangeTracker.Clear();
        dbContext.Runs.Add(new PracticeRunRow
        {
            Id = Guid.CreateVersion7(), Kind = run.Kind.ToString(), Date = run.Date, StartedAt = run.StartedAt,
            CompletedAt = run.CompletedAt, AccountsProcessed = run.AccountsProcessed, AccountsSkipped = run.AccountsSkipped,
            AccountsFailed = run.AccountsFailed, OrdersFilled = run.OrdersFilled, OrdersUnfilled = run.OrdersUnfilled,
            Expiries = run.Expiries, TimedOut = run.TimedOut
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    public async Task<IReadOnlyList<PracticeRun>> ListAsync(int take, CancellationToken cancellationToken) =>
        (await dbContext.Runs.AsNoTracking().OrderByDescending(row => row.StartedAt).Take(take).ToListAsync(cancellationToken))
        .Select(row => new PracticeRun(
            Enum.Parse<PracticeRunKind>(row.Kind), row.Date, row.StartedAt, row.CompletedAt, row.AccountsProcessed,
            row.AccountsSkipped, row.AccountsFailed, row.OrdersFilled, row.OrdersUnfilled, row.Expiries, row.TimedOut))
        .ToArray();

    public Task<DateOnly?> FindNewestProcessedDateAsync(CancellationToken cancellationToken) =>
        dbContext.Runs.Where(row => row.Kind == nameof(PracticeRunKind.EndOfDay) && !row.TimedOut)
            .MaxAsync(row => row.Date, cancellationToken);

    public async Task<PracticeCounts> CountAsync(CancellationToken cancellationToken)
    {
        var orders = await dbContext.Orders.GroupBy(row => row.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Status, item => item.Count, cancellationToken);
        return new PracticeCounts(
            await dbContext.Accounts.CountAsync(cancellationToken),
            await dbContext.Accounts.CountAsync(row =>
                dbContext.Orders.Any(order => order.AccountId == row.Id && order.Status == PracticeOrderRow.Pending) ||
                dbContext.Positions.Any(position => position.AccountId == row.Id && position.ClosedOn == null), cancellationToken),
            orders.GetValueOrDefault(nameof(PracticeOrderStatus.Pending)),
            await dbContext.Positions.CountAsync(row => row.ClosedOn == null, cancellationToken),
            orders.GetValueOrDefault(nameof(PracticeOrderStatus.Filled)),
            orders.GetValueOrDefault(nameof(PracticeOrderStatus.Unfilled)));
    }

    public async Task<int> CleanUpAsync(DateOnly today, int maximumRows, CancellationToken cancellationToken)
    {
        var recordsBefore = today.AddDays(-DailyRecordDays);
        var removed = await dbContext.DailyRecords.Where(row => row.Date < recordsBefore)
            .OrderBy(row => row.Date).Take(maximumRows).ExecuteDeleteAsync(cancellationToken);

        var runsBefore = Midnight(today.AddDays(-RunDays));
        removed += await dbContext.Runs.Where(row => row.StartedAt < runsBefore)
            .OrderBy(row => row.StartedAt).Take(maximumRows).ExecuteDeleteAsync(cancellationToken);

        return removed + await CleanUpClosedCyclesAsync(Midnight(today.AddDays(-ClosedCycleDays)), maximumRows, cancellationToken);
    }

    /// <summary>A cycle is closed by its reset entry, which goes last, so an interrupted cleanup is taken up again.</summary>
    private async Task<int> CleanUpClosedCyclesAsync(DateTimeOffset before, int maximumRows, CancellationToken cancellationToken)
    {
        var cycles = await dbContext.LedgerEntries.AsNoTracking()
            .Where(row => row.Kind == nameof(PracticeLedgerKind.Reset) && row.CreatedAt < before)
            .OrderBy(row => row.CreatedAt)
            .Select(row => new { row.AccountId, row.Cycle })
            .Take(MaximumCyclesPerRun)
            .ToListAsync(cancellationToken);
        var removed = 0;
        foreach (var cycle in cycles)
        {
            if (removed >= maximumRows) break;
            removed += await dbContext.Orders
                .Where(row => row.AccountId == cycle.AccountId && row.Cycle == cycle.Cycle).ExecuteDeleteAsync(cancellationToken);
            removed += await dbContext.Positions
                .Where(row => row.AccountId == cycle.AccountId && row.Cycle == cycle.Cycle).ExecuteDeleteAsync(cancellationToken);
            removed += await dbContext.LedgerEntries
                .Where(row => row.AccountId == cycle.AccountId && row.Cycle == cycle.Cycle && row.Kind != nameof(PracticeLedgerKind.Reset))
                .ExecuteDeleteAsync(cancellationToken);
            removed += await dbContext.LedgerEntries
                .Where(row => row.AccountId == cycle.AccountId && row.Cycle == cycle.Cycle).ExecuteDeleteAsync(cancellationToken);
        }

        return removed;
    }

    private static DateTimeOffset Midnight(DateOnly date) =>
        new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), PracticeClock.TehranOffset).ToUniversalTime();
}
