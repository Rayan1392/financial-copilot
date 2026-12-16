namespace FinancialCopilot.Application.AI.Orchestration.ScreenPaging;

public enum ScreenResultKind
{
    /// <summary>A scanner table: F116 sales growth, P/E-P/S scanner, F204 expression screen.</summary>
    ScannerTable = 1,

    /// <summary>An F199 technical (or valuation) screen card.</summary>
    TechnicalScreen = 2
}

/// <summary>
/// Feature 210: the paging state of one filter answer. The rows themselves stay in the stored assistant message (at
/// most <see cref="ScreenPagingPolicy.MaxRows"/>); this record says how many of them the owner has opened.
/// </summary>
public sealed record ScreenResultSnapshot(
    Guid Id,
    Guid TenantId,
    Guid ActorId,
    Guid ConversationId,
    Guid AssistantMessageId,
    ScreenResultKind Kind,
    int StoredRows,
    int TotalMatches,
    int PagesOpened,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    Guid? LastPageOperationId = null)
{
    public int RowsShown => ScreenPagingPolicy.RowsShown(PagesOpened, StoredRows);

    public bool HasMore => RowsShown < StoredRows;

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    /// <summary>The next page, or the same state when the operation id repeats (a double tap or a retry).</summary>
    public ScreenResultSnapshot OpenNext(Guid operationId) =>
        LastPageOperationId == operationId ? this : this with { PagesOpened = PagesOpened + 1, LastPageOperationId = operationId };
}

/// <summary>Feature 210 port: the paging state of filter answers, found only by their owner.</summary>
public interface IScreenResultSnapshotStore
{
    Task SaveAsync(ScreenResultSnapshot snapshot, CancellationToken cancellationToken);

    Task<ScreenResultSnapshot?> FindAsync(
        Guid tenantId, Guid actorId, Guid assistantMessageId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, ScreenResultSnapshot>> FindManyAsync(
        Guid tenantId, Guid actorId, IReadOnlyCollection<Guid> assistantMessageIds, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the next page when the stored page count is still <paramref name="expectedPagesOpened"/>; false when a
    /// concurrent request opened it first.
    /// </summary>
    Task<bool> TryUpdateAsync(ScreenResultSnapshot snapshot, int expectedPagesOpened, CancellationToken cancellationToken);
}
