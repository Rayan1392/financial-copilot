using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Application.Scanner;

namespace FinancialCopilot.Application.AI.Orchestration.ScreenPaging;

/// <summary>What the chat needs to page a filter answer (Feature 210).</summary>
public sealed record ScreenPageState(
    Guid AssistantMessageId,
    int RowsShown,
    int StoredRows,
    int TotalMatches,
    bool HasMore,
    bool Expired,
    decimal CreditsPerPage)
{
    public static ScreenPageState From(ScreenResultSnapshot snapshot, DateTimeOffset now) =>
        new(
            snapshot.AssistantMessageId,
            snapshot.RowsShown,
            snapshot.StoredRows,
            snapshot.TotalMatches,
            snapshot.HasMore,
            snapshot.IsExpired(now),
            ScreenPagingPolicy.CreditsPerPage);
}

/// <summary>The caller of a page request: the owner of the conversation, as the API resolved it.</summary>
public sealed record ScreenPageCaller(
    Guid TenantId,
    Guid ActorId,
    Guid? UserId,
    Guid? ApiClientId,
    string CorrelationId);

public enum ScreenPageOutcome
{
    Opened,
    NotFound,
    Expired,
    NoMoreRows
}

/// <summary>The rows of one opened page (one of the two is set) and the new paging state.</summary>
public sealed record ScreenPageResult(
    ScreenPageOutcome Outcome,
    ScreenPageState? State = null,
    int RankFrom = 0,
    ScannerTableResult? ScannerTable = null,
    TechnicalScreenCard? TechnicalScreenCard = null);

/// <summary>
/// Feature 210 use case. A filter answer runs once with up to <see cref="ScreenPagingPolicy.MaxRows"/> rows, which the
/// stored assistant message keeps; the chat shows ten and opens ten more per request, each charged
/// <see cref="ScreenPagingPolicy.CreditsPerPage"/> credits, with no new message, no model call and no new run.
/// </summary>
public sealed class ScreenResultPaging(
    IScreenResultSnapshotStore snapshots,
    IConversationRepository conversations,
    IMessageRepository messages,
    IBillingFacadeHook billing,
    TimeProvider timeProvider)
{
    /// <summary>Billing operation of a page: the scanner operation, settled at the page's fixed price.</summary>
    public const string OperationCode = "AiQuery.Scanner";

    /// <summary>
    /// Saves the paging state of a filter answer with more than one page and returns the answer cut to its first page.
    /// An answer with one page, or none, is returned as it is. When the save fails the caller shows
    /// <see cref="FirstPageOnly"/>: one page, no further pages.
    /// </summary>
    public async Task<(AiQueryResponse Response, ScreenPageState? Page)> CaptureAsync(
        AiQueryResponse response,
        Guid tenantId,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        var shape = Shape(response.ScannerTable, response.TechnicalScreenCard);
        if (shape is null || shape.Value.StoredRows <= ScreenPagingPolicy.PageSize)
            return (response, null);

        var now = timeProvider.GetUtcNow();
        var snapshot = new ScreenResultSnapshot(
            Guid.NewGuid(),
            tenantId,
            actorId,
            response.ConversationId,
            response.AssistantMessageId,
            shape.Value.Kind,
            shape.Value.StoredRows,
            shape.Value.TotalMatches,
            PagesOpened: 1,
            now,
            now + ScreenPagingPolicy.Lifetime);
        await snapshots.SaveAsync(snapshot, cancellationToken);
        return (FirstPageOnly(response), ScreenPageState.From(snapshot, now));
    }

    /// <summary>The answer cut to its first ten rows.</summary>
    public static AiQueryResponse FirstPageOnly(AiQueryResponse response) => Cut(response, ScreenPagingPolicy.PageSize);

    /// <summary>
    /// Cuts stored answers to the rows their owner opened and returns their paging state, keyed by message id. Answers
    /// without paging state (older answers, one-page answers) are left as they are.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, ScreenPageState>> ApplyToStoredAsync(
        Guid tenantId,
        Guid actorId,
        IList<MessageRecord> records,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(records);
        var candidates = records
            .Where(record => record.AssistantPayload is { } payload &&
                             (payload.ScannerTable?.Rows.Count > ScreenPagingPolicy.PageSize ||
                              payload.TechnicalScreenCard?.Rows.Count > ScreenPagingPolicy.PageSize))
            .Select(record => record.MessageId)
            .ToArray();
        if (candidates.Length == 0)
            return new Dictionary<Guid, ScreenPageState>();

        var found = await snapshots.FindManyAsync(tenantId, actorId, candidates, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var states = new Dictionary<Guid, ScreenPageState>();
        for (var index = 0; index < records.Count; index++)
        {
            var record = records[index];
            if (record.AssistantPayload is not { } payload || !found.TryGetValue(record.MessageId, out var snapshot))
                continue;
            records[index] = record with
            {
                AssistantPayload = payload with
                {
                    ScannerTable = payload.ScannerTable is null ? null : CutTable(payload.ScannerTable, snapshot.RowsShown),
                    TechnicalScreenCard = payload.TechnicalScreenCard is null
                        ? null
                        : CutCard(payload.TechnicalScreenCard, snapshot.RowsShown)
                }
            };
            states[record.MessageId] = ScreenPageState.From(snapshot, now);
        }

        return states;
    }

    /// <summary>
    /// Opens the next ten rows of one answer for its owner and charges them. The operation id makes a retry or a double
    /// tap return the same page with one charge.
    /// </summary>
    public async Task<ScreenPageResult> OpenNextPageAsync(
        ScreenPageCaller caller,
        Guid conversationId,
        Guid assistantMessageId,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await conversations.FindAsync(conversationId, caller.TenantId, caller.ActorId, cancellationToken) is null)
            return new(ScreenPageOutcome.NotFound);
        var snapshot = await snapshots.FindAsync(caller.TenantId, caller.ActorId, assistantMessageId, cancellationToken);
        if (snapshot is null || snapshot.ConversationId != conversationId)
            return new(ScreenPageOutcome.NotFound);
        var message = await messages.FindAsync(conversationId, assistantMessageId, cancellationToken);
        if (message?.AssistantPayload is not { } payload)
            return new(ScreenPageOutcome.NotFound);

        var now = timeProvider.GetUtcNow();
        var repeat = snapshot.LastPageOperationId == operationId;
        if (!repeat && snapshot.IsExpired(now))
            return new(ScreenPageOutcome.Expired, ScreenPageState.From(snapshot, now));
        if (!repeat && !snapshot.HasMore)
            return new(ScreenPageOutcome.NoMoreRows, ScreenPageState.From(snapshot, now));

        var opened = snapshot.OpenNext(operationId);
        if (!repeat)
            await ChargeAndStoreAsync(caller, snapshot, opened, operationId, cancellationToken);

        var from = (opened.PagesOpened - 1) * ScreenPagingPolicy.PageSize;
        var count = opened.RowsShown - from;
        return new ScreenPageResult(
            ScreenPageOutcome.Opened,
            ScreenPageState.From(opened, now),
            from + 1,
            payload.ScannerTable is null ? null : SliceTable(payload.ScannerTable, from, count),
            payload.TechnicalScreenCard is null ? null : payload.TechnicalScreenCard with
            {
                Rows = payload.TechnicalScreenCard.Rows.Skip(from).Take(count).ToArray()
            });
    }

    private async Task ChargeAndStoreAsync(
        ScreenPageCaller caller,
        ScreenResultSnapshot current,
        ScreenResultSnapshot opened,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        var handle = await billing.TryReserveAsync(
            new BillingReservationRequest(
                caller.CorrelationId,
                caller.TenantId,
                caller.ActorId,
                OperationCode,
                caller.UserId,
                caller.ApiClientId,
                BillingOperationId: operationId,
                RequestFingerprint: $"screen-page:{current.AssistantMessageId:N}:{opened.PagesOpened}"),
            cancellationToken);
        try
        {
            if (handle is not null)
                handle = await billing.EnsureReservedCapacityAsync(handle, ScreenPagingPolicy.CreditsPerPage, cancellationToken);
            if (!await snapshots.TryUpdateAsync(opened, current.PagesOpened, cancellationToken))
                throw new ScreenPageConflictException(current.AssistantMessageId);
        }
        catch
        {
            if (handle is not null)
                await billing.ReleaseAsync(handle, CancellationToken.None);
            throw;
        }

        if (handle is not null)
            await billing.FinalizeAsync(
                handle,
                new BillingFinalizationRequest(ScreenPagingPolicy.PageOpenedStatus, ExecutionRoute: "screen_page"),
                CancellationToken.None);
    }

    private static (ScreenResultKind Kind, int StoredRows, int TotalMatches)? Shape(
        ScannerTableResult? table, TechnicalScreenCard? card) =>
        table is { Rows.Count: > 0 }
            ? (ScreenResultKind.ScannerTable, Math.Min(table.Rows.Count, ScreenPagingPolicy.MaxRows),
                Math.Max(table.ExecutionFacts.MatchingSymbolCount, table.Rows.Count))
            : card is { Rows.Count: > 0 }
                ? (ScreenResultKind.TechnicalScreen, Math.Min(card.Rows.Count, ScreenPagingPolicy.MaxRows),
                    Math.Max(card.Total, card.Rows.Count))
                : null;

    private static AiQueryResponse Cut(AiQueryResponse response, int rows) =>
        response with
        {
            ScannerTable = response.ScannerTable is null ? null : CutTable(response.ScannerTable, rows),
            TechnicalScreenCard = response.TechnicalScreenCard is null ? null : CutCard(response.TechnicalScreenCard, rows)
        };

    private static ScannerTableResult CutTable(ScannerTableResult table, int rows) => SliceTable(table, 0, rows);

    private static ScannerTableResult SliceTable(ScannerTableResult table, int from, int count) =>
        table with
        {
            Rows = table.Rows.Skip(from).Take(count).ToArray(),
            // The chat pages through the saved rows; the old page buttons (which asked again) are not offered.
            ExecutionFacts = table.ExecutionFacts with { Page = 1, PageSize = ScreenPagingPolicy.PageSize, TotalPages = 1 }
        };

    private static TechnicalScreenCard CutCard(TechnicalScreenCard card, int rows) =>
        card with { Rows = card.Rows.Take(rows).ToArray() };
}

/// <summary>Two requests opened the same page at once; the second is refused and charged nothing.</summary>
public sealed class ScreenPageConflictException(Guid assistantMessageId)
    : InvalidOperationException($"Another request opened the next page of message {assistantMessageId} first.");
