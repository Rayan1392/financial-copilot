using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.Orchestration.ScreenPaging;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.Scanner;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 210 slice 2: filter answers in pages of ten from the stored answer, two credits per further page.</summary>
public sealed class ScreenPaging210Tests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 6, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Owner = Guid.NewGuid();

    [Theory]
    [InlineData(1, 45, 10)]
    [InlineData(2, 45, 20)]
    [InlineData(5, 45, 45)]
    [InlineData(1, 7, 7)]
    [InlineData(20, 100, 100)]
    [InlineData(0, 45, 10)]
    public void RowsShown_IsTenPerPage_NeverMoreThanStored(int pages, int stored, int expected) =>
        Assert.Equal(expected, ScreenPagingPolicy.RowsShown(pages, stored));

    [Fact]
    public void OpenNext_RepeatedOperation_KeepsThePage()
    {
        var snapshot = Snapshot(storedRows: 25);
        var operation = Guid.NewGuid();

        var opened = snapshot.OpenNext(operation);

        Assert.Equal(2, opened.PagesOpened);
        Assert.Same(opened, opened.OpenNext(operation));
        Assert.Equal(3, opened.OpenNext(Guid.NewGuid()).PagesOpened);
        Assert.True(opened.HasMore);
        Assert.False(opened.OpenNext(Guid.NewGuid()).HasMore);
    }

    [Fact]
    public void Credits_PlainScannerListIsTwo_PageIsTwo_EmptyListIsNotCharged()
    {
        var listed = new SemanticScannerPayload(Plan(), Table(rows: 3));
        var status = SemanticBillingCompletionStatus.For(
            new CapabilityExecutionResult("stock_screening", 1, CapabilityExecutionStatus.Executed, "ok", listed));

        Assert.Equal(ScreenPagingPolicy.ListAnsweredStatus, status);
        Assert.Equal(2m, ScreenPagingPolicy.FixedCredits(status));
        Assert.Equal(2m, ScreenPagingPolicy.FixedCredits(ScreenPagingPolicy.PageOpenedStatus));
        Assert.Null(ScreenPagingPolicy.FixedCredits("Completed"));
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(
            new CapabilityExecutionResult("stock_screening", 1, CapabilityExecutionStatus.NoData, "no_rows",
                new SemanticScannerPayload(Plan(), Table(rows: 0)))));
    }

    [Fact]
    public async Task Capture_SavesState_AndShowsTenRows()
    {
        var store = new MemoryStore();
        var paging = Paging(store, out _, out _);
        var response = Response(rows: 45);

        var (firstPage, state) = await paging.CaptureAsync(response, Tenant, Owner, CancellationToken.None);

        Assert.Equal(10, firstPage.ScannerTable!.Rows.Count);
        Assert.Equal(1, firstPage.ScannerTable.ExecutionFacts.TotalPages);
        Assert.NotNull(state);
        Assert.Equal(10, state.RowsShown);
        Assert.Equal(45, state.StoredRows);
        Assert.True(state.HasMore);
        Assert.Single(store.Rows);
    }

    [Fact]
    public async Task Capture_OnePageAnswer_IsUnchanged_AndSavesNothing()
    {
        var store = new MemoryStore();
        var paging = Paging(store, out _, out _);
        var response = Response(rows: 8);

        var (firstPage, state) = await paging.CaptureAsync(response, Tenant, Owner, CancellationToken.None);

        Assert.Same(response, firstPage);
        Assert.Null(state);
        Assert.Empty(store.Rows);
    }

    [Fact]
    public async Task OpenNext_ReturnsRowsElevenToTwenty_ChargesTwoOnce()
    {
        var store = new MemoryStore();
        var paging = Paging(store, out var messages, out var billing);
        var response = Response(rows: 25);
        messages.Add(response, Table(rows: 25));
        await paging.CaptureAsync(response, Tenant, Owner, CancellationToken.None);
        var operation = Guid.NewGuid();

        var page = await paging.OpenNextPageAsync(Caller(), response.ConversationId, response.AssistantMessageId, operation, CancellationToken.None);
        var retry = await paging.OpenNextPageAsync(Caller(), response.ConversationId, response.AssistantMessageId, operation, CancellationToken.None);

        Assert.Equal(ScreenPageOutcome.Opened, page.Outcome);
        Assert.Equal(11, page.RankFrom);
        Assert.Equal(10, page.ScannerTable!.Rows.Count);
        Assert.Equal("S11", page.ScannerTable.Rows.First().SymbolCode);
        Assert.Equal(20, page.State!.RowsShown);
        Assert.Equal(ScreenPageOutcome.Opened, retry.Outcome);
        Assert.Equal(11, retry.RankFrom);
        Assert.Equal(1, billing.Finalized);
        Assert.Equal(2m, billing.EnsuredCredits);
        Assert.Equal(ScreenPagingPolicy.PageOpenedStatus, billing.LastStatus);

        var last = await paging.OpenNextPageAsync(Caller(), response.ConversationId, response.AssistantMessageId, Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(5, last.ScannerTable!.Rows.Count);
        Assert.False(last.State!.HasMore);
        var none = await paging.OpenNextPageAsync(Caller(), response.ConversationId, response.AssistantMessageId, Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(ScreenPageOutcome.NoMoreRows, none.Outcome);
        Assert.Equal(2, billing.Finalized);
    }

    [Fact]
    public async Task OpenNext_OtherActor_IsNotFound_AndNotCharged()
    {
        var store = new MemoryStore();
        var paging = Paging(store, out var messages, out var billing);
        var response = Response(rows: 25);
        messages.Add(response, Table(rows: 25));
        await paging.CaptureAsync(response, Tenant, Owner, CancellationToken.None);

        var page = await paging.OpenNextPageAsync(
            Caller() with { ActorId = Guid.NewGuid() }, response.ConversationId, response.AssistantMessageId, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(ScreenPageOutcome.NotFound, page.Outcome);
        Assert.Equal(0, billing.Reserved);
    }

    [Fact]
    public async Task OpenNext_AfterSevenDays_IsExpired_AndNotCharged()
    {
        var store = new MemoryStore();
        var paging = Paging(store, out var messages, out var billing);
        var response = Response(rows: 25);
        messages.Add(response, Table(rows: 25));
        await paging.CaptureAsync(response, Tenant, Owner, CancellationToken.None);
        store.Rows[0] = store.Rows[0] with { ExpiresAt = Now.AddMinutes(-1) };

        var page = await paging.OpenNextPageAsync(Caller(), response.ConversationId, response.AssistantMessageId, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(ScreenPageOutcome.Expired, page.Outcome);
        Assert.Equal(0, billing.Reserved);
    }

    [Fact]
    public async Task OpenNext_ConcurrentOpen_ReleasesTheHold()
    {
        var store = new MemoryStore { RefuseUpdates = true };
        var paging = Paging(store, out var messages, out var billing);
        var response = Response(rows: 25);
        messages.Add(response, Table(rows: 25));
        await paging.CaptureAsync(response, Tenant, Owner, CancellationToken.None);

        await Assert.ThrowsAsync<ScreenPageConflictException>(() => paging.OpenNextPageAsync(
            Caller(), response.ConversationId, response.AssistantMessageId, Guid.NewGuid(), CancellationToken.None));

        Assert.Equal(1, billing.Released);
        Assert.Equal(0, billing.Finalized);
    }

    [Fact]
    public async Task StoredAnswer_ShowsTheOpenedRows_OldAnswersUnchanged()
    {
        var store = new MemoryStore();
        var paging = Paging(store, out _, out _);
        var paged = Response(rows: 45);
        await paging.CaptureAsync(paged, Tenant, Owner, CancellationToken.None);
        store.Rows[0] = store.Rows[0] with { PagesOpened = 2 };
        var old = Guid.NewGuid();
        var records = new List<MessageRecord>
        {
            Record(paged.ConversationId, paged.AssistantMessageId, Table(rows: 45)),
            Record(paged.ConversationId, old, Table(rows: 20))
        };

        var states = await paging.ApplyToStoredAsync(Tenant, Owner, records, CancellationToken.None);

        Assert.Equal(20, records[0].AssistantPayload!.ScannerTable!.Rows.Count);
        Assert.Equal(20, records[1].AssistantPayload!.ScannerTable!.Rows.Count);
        Assert.Equal(20, states[paged.AssistantMessageId].RowsShown);
        Assert.False(states.ContainsKey(old));
    }

    // --- helpers ---

    private static ScreenPageCaller Caller() => new(Tenant, Owner, Owner, null, "corr");

    private static ScreenResultPaging Paging(MemoryStore store, out MemoryMessages messages, out CountingBilling billing)
    {
        messages = new MemoryMessages();
        billing = new CountingBilling();
        return new ScreenResultPaging(store, new OwnedConversations(), messages, billing, new FixedTime());
    }

    private static ScreenResultSnapshot Snapshot(int storedRows) =>
        new(Guid.NewGuid(), Tenant, Owner, Guid.NewGuid(), Guid.NewGuid(), ScreenResultKind.ScannerTable, storedRows, storedRows,
            1, Now, Now + ScreenPagingPolicy.Lifetime);

    private static ScannerQueryPlan Plan() =>
        new(Guid.NewGuid(), "q", "fa", [], [], false, null, [], [], Now, "v1");

    private static ScannerTableResult Table(int rows) =>
        new(Guid.NewGuid(), [],
            Enumerable.Range(1, rows)
                .Select(index => new ScannerTableRow($"S{index}", $"Company {index}", new Dictionary<string, ScannerTableCell>(), index, []))
                .ToList(),
            new ScannerExecutionFacts(Now, TimeSpan.Zero, rows, rows, false, PageSize: 100, TotalPages: 1),
            []);

    private static AiQueryResponse Response(int rows) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.Scanner, Plan(), Table(rows), null, null, null, null,
            false, null, null);

    private static MessageRecord Record(Guid conversationId, Guid messageId, ScannerTableResult table) =>
        new(messageId, conversationId, MessageRole.Assistant, "text", null, Now,
            new AssistantMessagePayload(1, DetectedIntent.Scanner, false, null, null, Plan(), table, null, null, null, null, null));

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class MemoryStore : IScreenResultSnapshotStore
    {
        public List<ScreenResultSnapshot> Rows { get; } = [];
        public bool RefuseUpdates { get; init; }

        public Task SaveAsync(ScreenResultSnapshot snapshot, CancellationToken cancellationToken)
        {
            Rows.Add(snapshot);
            return Task.CompletedTask;
        }

        public Task<ScreenResultSnapshot?> FindAsync(Guid tenantId, Guid actorId, Guid assistantMessageId, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.SingleOrDefault(row =>
                row.TenantId == tenantId && row.ActorId == actorId && row.AssistantMessageId == assistantMessageId));

        public Task<IReadOnlyDictionary<Guid, ScreenResultSnapshot>> FindManyAsync(
            Guid tenantId, Guid actorId, IReadOnlyCollection<Guid> assistantMessageIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, ScreenResultSnapshot>>(Rows
                .Where(row => row.TenantId == tenantId && row.ActorId == actorId && assistantMessageIds.Contains(row.AssistantMessageId))
                .ToDictionary(row => row.AssistantMessageId));

        public Task<bool> TryUpdateAsync(ScreenResultSnapshot snapshot, int expectedPagesOpened, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(row => row.Id == snapshot.Id);
            if (RefuseUpdates || index < 0 || Rows[index].PagesOpened != expectedPagesOpened)
                return Task.FromResult(false);
            Rows[index] = snapshot;
            return Task.FromResult(true);
        }
    }

    private sealed class OwnedConversations : IConversationRepository
    {
        public Task<Guid> CreateAsync(Guid tenantId, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Guid> CreateEmptyAsync(Guid tenantId, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ConversationSummary?> FindAsync(Guid conversationId, Guid tenantId, Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult<ConversationSummary?>(tenantId == Tenant && actorId == Owner
                ? new ConversationSummary(conversationId, tenantId, actorId, Now, Now, 2, "t")
                : null);

        public Task<IReadOnlyCollection<ConversationSummary>> ListByActorAsync(Guid tenantId, Guid actorId, int limit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task TouchAsync(Guid conversationId, DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> DeleteAsync(Guid conversationId, Guid tenantId, Guid actorId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PersistedConversationExchange> PersistExchangeAsync(
            ConversationExchange exchange, bool createConversation, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class MemoryMessages : IMessageRepository
    {
        private readonly List<MessageRecord> records = [];

        public void Add(AiQueryResponse response, ScannerTableResult table) =>
            records.Add(Record(response.ConversationId, response.AssistantMessageId, table));

        public Task<Guid> AppendAsync(Guid conversationId, MessageRole role, string content, string? scannerQueryPlanJson,
            DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyCollection<MessageRecord>> ListByConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<MessageRecord>>(records.Where(record => record.ConversationId == conversationId).ToList());
    }

    private sealed class CountingBilling : IBillingFacadeHook
    {
        public int Reserved { get; private set; }
        public int Released { get; private set; }
        public int Finalized { get; private set; }
        public decimal EnsuredCredits { get; private set; }
        public string? LastStatus { get; private set; }

        public Task<BillingReservationHandle?> TryReserveAsync(BillingReservationRequest request, CancellationToken cancellationToken)
        {
            Reserved++;
            return Task.FromResult<BillingReservationHandle?>(new BillingReservationHandle(
                Guid.NewGuid().ToString("N"), request.CorrelationId, Guid.NewGuid(), request.TenantId, request.ActorId,
                request.ApiClientId, null, request.OperationCode, ReservedCredits: 1m));
        }

        public Task<BillingReservationHandle> EnsureReservedCapacityAsync(
            BillingReservationHandle handle, decimal requiredCredits, CancellationToken cancellationToken)
        {
            EnsuredCredits = requiredCredits;
            return Task.FromResult(handle with { ReservedCredits = requiredCredits });
        }

        public Task<UsageAccountingResult?> FinalizeAsync(BillingReservationHandle handle, BillingFinalizationRequest request, CancellationToken cancellationToken)
        {
            Finalized++;
            LastStatus = request.CompletionStatus;
            return Task.FromResult<UsageAccountingResult?>(null);
        }

        public Task ReleaseAsync(BillingReservationHandle handle, CancellationToken cancellationToken)
        {
            Released++;
            return Task.CompletedTask;
        }
    }
}
