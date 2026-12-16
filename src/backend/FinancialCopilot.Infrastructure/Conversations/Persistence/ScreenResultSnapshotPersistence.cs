using FinancialCopilot.Application.AI.Orchestration.ScreenPaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Conversations.Persistence;

/// <summary>
/// Feature 210: the paging state of one filter answer. The rows stay in the assistant message's stored payload; this row
/// says how many of them the owner opened. Owner ids only; no question text.
/// </summary>
public sealed class ScreenResultSnapshotRow
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ActorId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid AssistantMessageId { get; set; }
    public int Kind { get; set; }
    public int StoredRows { get; set; }
    public int TotalMatches { get; set; }
    public int PagesOpened { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public Guid? LastPageOperationId { get; set; }
}

public sealed class ScreenResultSnapshotRowConfiguration : IEntityTypeConfiguration<ScreenResultSnapshotRow>
{
    public void Configure(EntityTypeBuilder<ScreenResultSnapshotRow> builder)
    {
        builder.ToTable("ScreenResultSnapshots");
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => row.AssistantMessageId).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.ActorId });
    }
}

/// <summary>The EF store behind <see cref="IScreenResultSnapshotStore"/>; a row is found only by its owner.</summary>
public sealed class EfCoreScreenResultSnapshotStore(ConversationDbContext dbContext) : IScreenResultSnapshotStore
{
    public async Task SaveAsync(ScreenResultSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var row = new ScreenResultSnapshotRow
        {
            Id = snapshot.Id,
            TenantId = snapshot.TenantId,
            ActorId = snapshot.ActorId,
            ConversationId = snapshot.ConversationId,
            AssistantMessageId = snapshot.AssistantMessageId,
            Kind = (int)snapshot.Kind,
            StoredRows = snapshot.StoredRows,
            TotalMatches = snapshot.TotalMatches,
            PagesOpened = snapshot.PagesOpened,
            CreatedAt = snapshot.CreatedAt,
            ExpiresAt = snapshot.ExpiresAt,
            LastPageOperationId = snapshot.LastPageOperationId
        };
        dbContext.Set<ScreenResultSnapshotRow>().Add(row);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            dbContext.Entry(row).State = EntityState.Detached;
        }
    }

    public async Task<ScreenResultSnapshot?> FindAsync(
        Guid tenantId, Guid actorId, Guid assistantMessageId, CancellationToken cancellationToken)
    {
        var row = await dbContext.Set<ScreenResultSnapshotRow>().AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.AssistantMessageId == assistantMessageId && item.TenantId == tenantId && item.ActorId == actorId,
                cancellationToken);
        return row is null ? null : Map(row);
    }

    public async Task<IReadOnlyDictionary<Guid, ScreenResultSnapshot>> FindManyAsync(
        Guid tenantId, Guid actorId, IReadOnlyCollection<Guid> assistantMessageIds, CancellationToken cancellationToken)
    {
        if (assistantMessageIds.Count == 0)
            return new Dictionary<Guid, ScreenResultSnapshot>();
        var ids = assistantMessageIds.Distinct().ToArray();
        var rows = await dbContext.Set<ScreenResultSnapshotRow>().AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.ActorId == actorId && ids.Contains(item.AssistantMessageId))
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(row => row.AssistantMessageId, Map);
    }

    public async Task<bool> TryUpdateAsync(
        ScreenResultSnapshot snapshot, int expectedPagesOpened, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var updated = await dbContext.Set<ScreenResultSnapshotRow>()
            .Where(item => item.Id == snapshot.Id && item.TenantId == snapshot.TenantId && item.ActorId == snapshot.ActorId &&
                           item.PagesOpened == expectedPagesOpened)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(item => item.PagesOpened, snapshot.PagesOpened)
                    .SetProperty(item => item.LastPageOperationId, snapshot.LastPageOperationId),
                cancellationToken);
        return updated == 1;
    }

    private static ScreenResultSnapshot Map(ScreenResultSnapshotRow row) =>
        new(
            row.Id,
            row.TenantId,
            row.ActorId,
            row.ConversationId,
            row.AssistantMessageId,
            (ScreenResultKind)row.Kind,
            row.StoredRows,
            row.TotalMatches,
            row.PagesOpened,
            row.CreatedAt,
            row.ExpiresAt,
            row.LastPageOperationId);
}
