using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.FinancialData.Options.Selection;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.UnitTests.OptionSelection;

/// <summary>
/// Feature 196 group 8 (design §8.7, C4): the card's recalculation reruns the whole engine on the stored snapshot, for
/// its owner only, found from the message; an old snapshot is a simulation; an expired one asks to ask again.
/// </summary>
public sealed partial class OptionSelection196UseCaseTests
{
    [Fact]
    public async Task Recalculation_with_an_allocation_sizes_the_contracts_and_marks_changed_leaders()
    {
        var setup = await SeedAsync(Query(OptionRight.Call));

        var result = await setup.Recalculate(allocation: 300_000_000m, move: 0.25m);

        Assert.Equal(OptionSelectionRecalculationFailure.None, result.Failure);
        Assert.Equal(300_000_000m, result.Selection!.Question.Allocation);
        Assert.Equal(0.25m, result.Selection.Question.ExpectedMove);
        Assert.Contains(result.Selection.Rows, row => row.Sizing is { Contracts: > 0 });
        Assert.Contains(result.Changes!, change => change.Objective == "best_scenario_return" && change.Before is null && change.After is not null);
        Assert.Equal(4, result.Selection.Rows.Count);
    }

    [Fact]
    public async Task Recalculation_keeps_the_capital_apart_from_the_allocation()
    {
        var setup = await SeedAsync(Query(OptionRight.Call, capital: 1_000_000_000m));

        var result = await setup.Recalculate(allocation: 100_000_000m);

        Assert.Equal(1_000_000_000m, result.Selection!.Question.Capital);
        Assert.Equal(100_000_000m, result.Selection.Question.Allocation);
    }

    [Fact]
    public async Task Another_actor_gets_not_found()
    {
        var setup = await SeedAsync(Query(OptionRight.Call));

        var result = await setup.UseCase.ExecuteAsync(
            new OptionSelectionRecalculationQuery(setup.Tenant, Guid.NewGuid(), setup.Conversation, setup.Message, 100_000_000m, null, null),
            CancellationToken.None);

        Assert.Equal(OptionSelectionRecalculationFailure.NotFound, result.Failure);
    }

    [Fact]
    public async Task An_expired_snapshot_asks_to_ask_again()
    {
        var setup = await SeedAsync(Query(OptionRight.Call), clockShift: TimeSpan.FromDays(31));

        Assert.Equal(OptionSelectionRecalculationFailure.SnapshotExpired, (await setup.Recalculate(allocation: 100_000_000m)).Failure);
    }

    [Fact]
    public async Task An_old_snapshot_is_a_simulation_and_never_executable()
    {
        var fresh = await SeedAsync(Query(OptionRight.Call));
        var old = await SeedAsync(Query(OptionRight.Call), clockShift: TimeSpan.FromMinutes(16));

        Assert.True((await fresh.Recalculate(allocation: 100_000_000m)).Selection!.Executable);
        var simulated = (await old.Recalculate(allocation: 100_000_000m)).Selection!;
        Assert.False(simulated.Executable);
        Assert.Contains("simulation_old_book", simulated.Assumptions);
    }

    [Theory]
    [InlineData(0d, null, null)]
    [InlineData(-1d, null, null)]
    [InlineData(null, -1d, null)]
    [InlineData(null, 11d, null)]
    [InlineData(null, 0.1d, 12_000d)]
    [InlineData(null, null, 0d)]
    [InlineData(null, null, 10_000_000d)]
    public async Task Inputs_out_of_bounds_are_refused(double? allocation, double? move, double? price)
    {
        var setup = await SeedAsync(Query(OptionRight.Call));

        var result = await setup.Recalculate((decimal?)allocation, (decimal?)move, (decimal?)price);

        Assert.Equal(OptionSelectionRecalculationFailure.InvalidInput, result.Failure);
    }

    [Fact]
    public async Task The_switch_off_refuses_before_any_read()
    {
        var setup = await SeedAsync(Query(OptionRight.Call), switchOn: false);

        Assert.Equal(OptionSelectionRecalculationFailure.SwitchedOff, (await setup.Recalculate(allocation: 100_000_000m)).Failure);
    }

    [Fact]
    public async Task A_message_without_a_selection_answer_is_a_conflict()
    {
        var setup = await SeedAsync(Query(OptionRight.Call), payloadless: true);

        Assert.Equal(OptionSelectionRecalculationFailure.NoSelectionAnswer, (await setup.Recalculate(allocation: 100_000_000m)).Failure);
    }

    [Fact]
    public void The_query_never_prints_its_inputs()
    {
        var text = new OptionSelectionRecalculationQuery(Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, 123_456_789m, 0.1m, null).ToString();

        Assert.DoesNotContain("123456789", text);
        Assert.Contains("redacted", text);
    }

    private sealed record Setup(OptionSelectionRecalculationUseCase UseCase, Guid Tenant, Guid Actor, Guid Conversation, Guid Message)
    {
        public Task<OptionSelectionRecalculationResult> Recalculate(decimal? allocation = null, decimal? move = null, decimal? price = null) =>
            UseCase.ExecuteAsync(new OptionSelectionRecalculationQuery(Tenant, Actor, Conversation, Message, allocation, move, price),
                CancellationToken.None);
    }

    private static async Task<Setup> SeedAsync(OptionSelectionQuery query, TimeSpan clockShift = default, bool switchOn = true, bool payloadless = false)
    {
        var store = new MemoryStore();
        var run = (await UseCase(store).ExecuteAsync(query, CancellationToken.None)).Run!;
        var analysis = OptionSelectionPayloadMapper.Map(run, query, run.SnapshotExpiresAt, 2);
        var conversation = Guid.NewGuid();
        var message = new MessageRecord(Guid.NewGuid(), conversation, MessageRole.Assistant, "text", null, Now,
            new AssistantMessagePayload(2, DetectedIntent.OptionSelection, false, null, "text", null, null, null, null, null, null, null,
                OptionAnalytics: payloadless ? null : new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Selection, Selection: analysis)));
        var useCase = new OptionSelectionRecalculationUseCase(
            new OneConversation(conversation, query.TenantId, query.ActorId),
            new OneMessage(message),
            store,
            new OptionSelectionOptions(),
            new OptionAnswersOptions { SelectionEnabled = switchOn },
            new FixedTime(Now + clockShift));
        return new Setup(useCase, query.TenantId, query.ActorId, conversation, message.MessageId);
    }

    private sealed class OneConversation(Guid id, Guid tenant, Guid actor) : IConversationRepository
    {
        public Task<ConversationSummary?> FindAsync(Guid conversationId, Guid tenantId, Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult(conversationId == id && tenantId == tenant && actorId == actor
                ? new ConversationSummary(id, tenant, actor, Now, Now, 2, "t")
                : null);

        public Task<Guid> CreateAsync(Guid tenantId, Guid actorId, DateTimeOffset startedAt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Guid> CreateEmptyAsync(Guid tenantId, Guid actorId, DateTimeOffset startedAt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyCollection<ConversationSummary>> ListByActorAsync(Guid tenantId, Guid actorId, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task TouchAsync(Guid conversationId, DateTimeOffset updatedAt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> DeleteAsync(Guid conversationId, Guid tenantId, Guid actorId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PersistedConversationExchange> PersistExchangeAsync(ConversationExchange exchange, bool createConversation, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class OneMessage(MessageRecord message) : IMessageRepository
    {
        public Task<Guid> AppendAsync(Guid conversationId, MessageRole role, string content, string? scannerQueryPlanJson, DateTimeOffset createdAt, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyCollection<MessageRecord>> ListByConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<MessageRecord>>(conversationId == message.ConversationId ? [message] : []);
    }
}
