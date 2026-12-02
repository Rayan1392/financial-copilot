using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Domain.OptionPractice;
using FinancialCopilot.Infrastructure.OptionPractice.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinancialCopilot.Infrastructure.OptionPractice;

/// <summary>
/// Stores one practice account per transaction. The version read by <c>FindAsync</c> must still be stored when the
/// account is saved; otherwise nothing is written.
/// </summary>
public sealed class EfCorePracticeAccountRepository(OptionPracticeDbContext dbContext) : IPracticeAccountRepository
{
    public Task<PracticeAccount?> FindAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken) =>
        LoadAsync(dbContext.Accounts.Where(row => row.TenantId == tenantId && row.ActorId == actorId), cancellationToken);

    public Task<PracticeAccount?> FindAsync(Guid accountId, CancellationToken cancellationToken) =>
        LoadAsync(dbContext.Accounts.Where(row => row.Id == accountId), cancellationToken);

    public async Task SaveAsync(PracticeAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        var row = dbContext.Accounts.Local.FirstOrDefault(item => item.Id == account.Id);
        if (row is null)
        {
            // A new account. A loaded one is always tracked, because FindAsync starts from a cleared tracker.
            row = new PracticeAccountRow
            {
                Id = account.Id, TenantId = account.TenantId, ActorId = account.ActorId, StartedAt = account.StartedAt
            };
            dbContext.Accounts.Add(row);
        }

        row.Cycle = account.Cycle;
        row.Cash = account.Cash.Amount;
        row.Reserved = account.Reserved.Amount;
        row.LastResetAt = account.LastResetAt;
        row.LastProcessedDate = account.LastProcessedDate;
        row.LedgerSequence = account.LedgerSequence;
        row.Version++;

        foreach (var order in account.Orders)
        {
            var orderRow = dbContext.Orders.Local.FirstOrDefault(item => item.Id == order.Id);
            if (orderRow is null) dbContext.Orders.Add(orderRow = PracticeRows.NewRow(account.Id, order));
            PracticeRows.Write(orderRow, order);
        }

        foreach (var position in account.Positions)
        {
            var positionRow = dbContext.Positions.Local.FirstOrDefault(item => item.Id == position.Id);
            if (positionRow is null) dbContext.Positions.Add(positionRow = PracticeRows.NewRow(account.Id, position));
            PracticeRows.Write(positionRow, position, position.IsOpen ? account.ReservedQuantity(position) : 0);
        }

        dbContext.LedgerEntries.AddRange(account.NewLedgerEntries.Select(entry => PracticeRows.NewRow(account.Id, entry)));
        dbContext.PositionEvents.AddRange(account.NewEvents.Select(PracticeRows.NewRow));
        dbContext.DailyRecords.AddRange(account.NewDailyRecords.Select(record => PracticeRows.NewRow(account.Id, record)));

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new PracticeConcurrencyException("The practice account changed.", exception);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            // A second start or the same key at the same time; or the account was erased meanwhile.
            SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation
        })
        {
            throw new PracticeConcurrencyException("The practice account changed.", exception);
        }
        finally
        {
            dbContext.ChangeTracker.Clear();
        }
    }

    public async Task<bool> EraseAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken) =>
        // Every other row of the account goes with it (ON DELETE CASCADE).
        await dbContext.Accounts.Where(row => row.TenantId == tenantId && row.ActorId == actorId)
            .ExecuteDeleteAsync(cancellationToken) > 0;

    public async Task<PracticeOrder?> FindOrderAsync(Guid accountId, string idempotencyKey, CancellationToken cancellationToken) =>
        await dbContext.Orders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.AccountId == accountId && row.IdempotencyKey == idempotencyKey, cancellationToken) is { } row
            ? PracticeRows.ToDomain(row)
            : null;

    public async Task<PracticeOrder?> FindOrderAsync(Guid accountId, Guid orderId, CancellationToken cancellationToken) =>
        await dbContext.Orders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.AccountId == accountId && row.Id == orderId, cancellationToken) is { } row
            ? PracticeRows.ToDomain(row)
            : null;

    public Task<IReadOnlyList<PracticeOrder>> ListDecidedOrdersAsync(
        Guid accountId, PracticeCursor? after, int take, CancellationToken cancellationToken) =>
        ListOrdersAsync(
            dbContext.Orders.AsNoTracking().Where(row => row.AccountId == accountId && row.Status != PracticeOrderRow.Pending),
            after, take, cancellationToken);

    public Task<IReadOnlyList<PracticeOrder>> ListFilledOrdersAsync(
        Guid accountId, PracticeCursor? after, int take, CancellationToken cancellationToken) =>
        ListOrdersAsync(
            dbContext.Orders.AsNoTracking().Where(row => row.AccountId == accountId && row.Status == FilledStatus),
            after, take, cancellationToken);

    // As PracticeRows writes the status.
    private const string FilledStatus = nameof(PracticeOrderStatus.Filled);

    /// <summary>Newest decision first, on the (account, decided) index; the cursor is the last item seen.</summary>
    private static async Task<IReadOnlyList<PracticeOrder>> ListOrdersAsync(
        IQueryable<PracticeOrderRow> orders, PracticeCursor? after, int take, CancellationToken cancellationToken)
    {
        if (after is { } cursor)
            orders = orders.Where(row =>
                row.DecidedAt < cursor.At || (row.DecidedAt == cursor.At && row.Id.CompareTo(cursor.Id) < 0));
        return (await orders.OrderByDescending(row => row.DecidedAt).ThenByDescending(row => row.Id)
                .Take(take)
                .ToListAsync(cancellationToken))
            .Select(PracticeRows.ToDomain)
            .ToArray();
    }

    public async Task<IReadOnlyList<PracticeEventItem>> ListEventsAsync(
        Guid accountId, PracticeCursor? after, int take, CancellationToken cancellationToken)
    {
        var events =
            from item in dbContext.PositionEvents.AsNoTracking()
            join position in dbContext.Positions.AsNoTracking() on item.PositionId equals position.Id
            where position.AccountId == accountId
            select new { Event = item, Position = position };
        if (after is { } cursor)
            events = events.Where(row =>
                row.Event.CreatedAt < cursor.At || (row.Event.CreatedAt == cursor.At && row.Event.Id.CompareTo(cursor.Id) < 0));
        return (await events.OrderByDescending(row => row.Event.CreatedAt).ThenByDescending(row => row.Event.Id)
                .Take(take)
                .ToListAsync(cancellationToken))
            .Select(row => new PracticeEventItem(PracticeRows.ToDomain(row.Event), PracticeRows.ContractOf(row.Position)))
            .ToArray();
    }

    public async Task<IReadOnlyList<PracticeLedgerEntry>> ListLedgerAsync(
        Guid accountId, int? before, int take, CancellationToken cancellationToken) =>
        (await dbContext.LedgerEntries.AsNoTracking()
            .Where(row => row.AccountId == accountId && (before == null || row.Sequence < before))
            .OrderByDescending(row => row.Sequence)
            .Take(take)
            .ToListAsync(cancellationToken))
        .Select(PracticeRows.ToDomain)
        .ToArray();

    public async Task<IReadOnlyList<PracticeDailyRecord>> ListDailyRecordsAsync(
        Guid accountId, DateOnly? before, int take, CancellationToken cancellationToken) =>
        (await dbContext.DailyRecords.AsNoTracking()
            .Where(row => row.AccountId == accountId && (before == null || row.Date < before))
            .OrderByDescending(row => row.Date)
            .Take(take)
            .ToListAsync(cancellationToken))
        .Select(PracticeRows.ToDomain)
        .ToArray();

    public async Task<IReadOnlyList<Guid>> ListToProcessAsync(DateOnly date, Guid? after, int take, CancellationToken cancellationToken)
    {
        var open = dbContext.Accounts.AsNoTracking()
            .Where(row => row.LastProcessedDate == null || row.LastProcessedDate < date)
            .Where(row =>
                dbContext.Orders.Any(order => order.AccountId == row.Id && order.Status == PracticeOrderRow.Pending && order.TradingDate <= date) ||
                dbContext.Positions.Any(position => position.AccountId == row.Id && position.ClosedOn == null && position.OpenedOn <= date));
        if (after is { } last) open = open.Where(row => row.Id > last);
        return await open.OrderBy(row => row.Id).Select(row => row.Id).Take(take).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListContractsToCheckAsync(PracticeMoment syncStart, CancellationToken cancellationToken) =>
        await ToCheck(syncStart).Select(row => row.ContractInstrumentId).Distinct().ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListAccountsToCheckAsync(
        PracticeMoment syncStart, IReadOnlyCollection<Guid> contractInstrumentIds, int take, CancellationToken cancellationToken)
    {
        var contracts = contractInstrumentIds.ToArray();
        var orders = await ToCheck(syncStart)
            .Where(row => contracts.Contains(row.ContractInstrumentId))
            .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id)
            .Select(row => row.AccountId)
            .Take(take)
            .ToListAsync(cancellationToken);
        return orders.Distinct().ToArray();
    }

    public async Task<IReadOnlyList<Guid>> ListContractsInUseAsync(CancellationToken cancellationToken) =>
        await dbContext.Orders.Where(row => row.Status == PracticeOrderRow.Pending).Select(row => row.ContractInstrumentId)
            .Union(dbContext.Positions.Where(row => row.ClosedOn == null).Select(row => row.ContractInstrumentId))
            .ToListAsync(cancellationToken);

    private IQueryable<PracticeOrderRow> ToCheck(PracticeMoment syncStart)
    {
        var (instant, date) = (syncStart.Instant.ToUniversalTime(), syncStart.Date);
        return dbContext.Orders.AsNoTracking().Where(row =>
            row.Status == PracticeOrderRow.Pending && row.SessionCheckedAt == null && row.TradingDate <= date && row.CreatedAt < instant);
    }

    private async Task<PracticeAccount?> LoadAsync(IQueryable<PracticeAccountRow> query, CancellationToken cancellationToken)
    {
        // Always the stored state: a retry must not see what a failed attempt left in the tracker.
        dbContext.ChangeTracker.Clear();
        if (await query.SingleOrDefaultAsync(cancellationToken) is not { } row) return null;
        var orders = await dbContext.Orders
            .Where(order => order.AccountId == row.Id && order.Status == PracticeOrderRow.Pending)
            .ToListAsync(cancellationToken);
        var positions = await dbContext.Positions
            .Where(position => position.AccountId == row.Id && position.ClosedOn == null)
            .OrderBy(position => position.OpenedOn).ThenBy(position => position.ContractSymbol)
            .ToListAsync(cancellationToken);
        return new PracticeAccount(
            row.Id, row.TenantId, row.ActorId, row.Cycle, new Rial(row.Cash), row.StartedAt, row.LastResetAt, row.LedgerSequence,
            row.LastProcessedDate, orders.OrderBy(order => order.CreatedAt).Select(PracticeRows.ToDomain),
            positions.Select(PracticeRows.ToDomain));
    }
}
