using System.Text.Json;
using FinancialCopilot.Application.AI.OptionAnswerRefresh;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Change 168 «option-answer-refresh», step 1: the question of a saved comparison answer is rebuilt on the server and
/// answered again from stored data, for the owner of the message only and without any write.
/// </summary>
public sealed class OptionAnswerRefreshTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-02T06:30:00Z");
    private static readonly DateOnly Today = new(2026, 12, 2);
    private static readonly DateOnly Near = Today.AddDays(7);
    private static readonly DateOnly Far = Today.AddDays(42);
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Conversation = Guid.NewGuid();
    private static readonly Guid Message = Guid.NewGuid();

    // ── Rebuild rules (AC-04) ────────────────────────────────────────────────

    [Fact]
    public void Rebuild_KeepsUnderlyingViewAndQuantity_AndAsksForTheNearestExpiriesByDefault()
    {
        var saved = Saved(view: OptionComparisonView.CoveredCall, quantity: 15, expiries: [Near, Far]);

        var query = OptionAnswerRefreshRequest.ComparisonQueryOf(saved);

        Assert.Equal(new OptionComparisonQuery("اخابر", OptionComparisonView.CoveredCall, 15), query);
    }

    [Fact]
    public void Rebuild_UsesTheSavedRequestedExpiry()
    {
        var saved = Saved(expiries: [Far]) with { RequestedExpiryDate = Far };

        Assert.Equal(Far, OptionAnswerRefreshRequest.ComparisonQueryOf(saved)!.ExpiryDate);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Rebuild_OfAnOlderAnswer_TakesOneShownExpiryAmongSeveralListed_AsTheAskedOne(int version)
    {
        var asked = Saved(expiries: [Far], listed: [Near, Far]) with { Version = version };
        var nearest = Saved(expiries: [Near, Far], listed: [Near, Far]) with { Version = version };
        var onlyOneListed = Saved(expiries: [Near], listed: [Near]) with { Version = version };

        Assert.Equal(Far, OptionAnswerRefreshRequest.ComparisonQueryOf(asked)!.ExpiryDate);
        Assert.Null(OptionAnswerRefreshRequest.ComparisonQueryOf(nearest)!.ExpiryDate);
        Assert.Null(OptionAnswerRefreshRequest.ComparisonQueryOf(onlyOneListed)!.ExpiryDate);
    }

    [Fact]
    public void Rebuild_OfACurrentAnswerWithoutAnAskedExpiry_DoesNotGuessOne()
    {
        var saved = Saved(expiries: [Far], listed: [Near, Far]);

        Assert.Null(OptionAnswerRefreshRequest.ComparisonQueryOf(saved)!.ExpiryDate);
    }

    [Fact]
    public void Rebuild_KeepsTheMarkedContract()
    {
        var saved = Saved(expiries: [Near], requested: "ضمخا9021");

        Assert.Equal("ضمخا9021", OptionAnswerRefreshRequest.ComparisonQueryOf(saved)!.ContractSymbol);
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("اخابر", 0)]
    [InlineData("اخابر", OptionComparisonUseCase.MaxQuantity + 1)]
    public void Rebuild_RefusesAnAnswerItCannotAskAgain(string underlying, int quantity)
    {
        var saved = Saved(expiries: [Near]) with { UnderlyingSymbol = underlying, QuantityInContracts = quantity };

        Assert.Null(OptionAnswerRefreshRequest.ComparisonQueryOf(saved));
    }

    [Fact]
    public void ASavedVersion2Answer_IsReadWithoutARequestedExpiry()
    {
        var json = JsonSerializer.Serialize(Saved(expiries: [Near]) with { Version = 2 });
        var withoutMember = json.Replace(",\"RequestedExpiryDate\":null", string.Empty);

        var read = JsonSerializer.Deserialize<OptionComparison>(withoutMember)!;

        Assert.NotEqual(json, withoutMember);
        Assert.Equal(2, read.Version);
        Assert.Null(read.RequestedExpiryDate);
    }

    // ── Use case ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Refresh_AnswersTheRebuiltQuestion_FromTheUseCase()
    {
        var fresh = Saved(expiries: [Near]) with { UnderlyingPrice = 1700 };
        var comparison = new RecordingComparison(new OptionComparisonOutcome(fresh, OptionComparisonFailure.None, [Near]));
        var saved = Saved(quantity: 5, expiries: [Far], requested: "ضمخا9021") with { RequestedExpiryDate = Far };

        var result = await UseCase(comparison, Payload(saved)).ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.None, result.Failure);
        Assert.Same(fresh, result.OptionComparison);
        Assert.Equal(new OptionComparisonQuery("اخابر", OptionComparisonView.Call, 5, Far, "ضمخا9021"), Assert.Single(comparison.Queries));
    }

    [Theory]
    [InlineData(OptionComparisonFailure.NoOptionContracts, OptionAnswerRefreshFailure.NoOptionContracts)]
    [InlineData(OptionComparisonFailure.ExpiryNotListed, OptionAnswerRefreshFailure.ExpiryNotListed)]
    [InlineData(OptionComparisonFailure.NoUnderlyingPrice, OptionAnswerRefreshFailure.NoUnderlyingPrice)]
    public async Task Refresh_NamesWhyThereIsNoAnswer(OptionComparisonFailure failure, OptionAnswerRefreshFailure expected)
    {
        var comparison = new RecordingComparison(new OptionComparisonOutcome(null, failure, []));

        var result = await UseCase(comparison, Payload(Saved(expiries: [Near]))).ExecuteAsync(Query(), default);

        Assert.Equal(expected, result.Failure);
        Assert.Null(result.OptionComparison);
    }

    [Fact]
    public async Task Refresh_WithoutRows_SaysTheSymbolHasNoContracts()
    {
        var empty = Saved(expiries: []);
        var comparison = new RecordingComparison(new OptionComparisonOutcome(empty, OptionComparisonFailure.None, []));

        var result = await UseCase(comparison, Payload(Saved(expiries: [Near]))).ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.NoOptionContracts, result.Failure);
    }

    [Fact]
    public async Task Refresh_IsForTheOwnerOfTheConversationOnly()
    {
        var comparison = new RecordingComparison(new OptionComparisonOutcome(null, OptionComparisonFailure.None, []));
        var useCase = UseCase(comparison, Payload(Saved(expiries: [Near])));

        var otherActor = await useCase.ExecuteAsync(Query() with { ActorId = Guid.NewGuid() }, default);
        var otherTenant = await useCase.ExecuteAsync(Query() with { TenantId = Guid.NewGuid() }, default);
        var otherConversation = await useCase.ExecuteAsync(Query() with { ConversationId = Guid.NewGuid() }, default);
        var unknownMessage = await useCase.ExecuteAsync(Query() with { MessageId = Guid.NewGuid() }, default);

        Assert.All(
            new[] { otherActor, otherTenant, otherConversation, unknownMessage },
            result => Assert.Equal(OptionAnswerRefreshFailure.NotFound, result.Failure));
        Assert.Empty(comparison.Queries);
    }

    [Fact]
    public async Task Refresh_OfAUserMessage_IsNotFound()
    {
        var comparison = new RecordingComparison(new OptionComparisonOutcome(null, OptionComparisonFailure.None, []));
        var messages = new OneMessage(new MessageRecord(Message, Conversation, MessageRole.User, "اختیار خرید اخابر", null, Now));

        var result = await new OptionAnswerRefreshUseCase(new OneConversation(), messages, comparison, new OptionAnswersOptions { Enabled = true })
            .ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.NotFound, result.Failure);
    }

    [Fact]
    public async Task Refresh_OfAnAnswerWithoutAnOptionPayload_IsRefused()
    {
        var comparison = new RecordingComparison(new OptionComparisonOutcome(null, OptionComparisonFailure.None, []));

        var withoutOption = await UseCase(comparison, Payload(null)).ExecuteAsync(Query(), default);
        var notRebuildable = await UseCase(comparison, Payload(Saved(expiries: [Near]) with { QuantityInContracts = 0 }))
            .ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.NoOptionAnswer, withoutOption.Failure);
        Assert.Equal(OptionAnswerRefreshFailure.NoOptionAnswer, notRebuildable.Failure);
        Assert.Empty(comparison.Queries);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Refresh_IsOffWithItsSwitchOrWithTheCapability(bool capabilityEnabled, bool refreshEnabled)
    {
        var comparison = new RecordingComparison(new OptionComparisonOutcome(null, OptionComparisonFailure.None, []));
        var options = new OptionAnswersOptions { Enabled = capabilityEnabled, RefreshEnabled = refreshEnabled };
        var useCase = new OptionAnswerRefreshUseCase(
            new OneConversation(), new OneMessage(Assistant(Payload(Saved(expiries: [Near])))), comparison, options);

        var result = await useCase.ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.SwitchedOff, result.Failure);
        Assert.Empty(comparison.Queries);
    }

    // AC-01 and AC-11: the use case can only read; it has no port that writes, charges, or reaches a model or provider.
    [Fact]
    public void TheUseCase_DependsOnlyOnTheTwoReadsTheComparisonAndItsSettings()
    {
        var parameters = typeof(OptionAnswerRefreshUseCase).GetConstructors().Single().GetParameters()
            .Select(parameter => parameter.ParameterType)
            .ToArray();

        Assert.Equal(
            [typeof(IConversationRepository), typeof(IMessageRepository), typeof(IOptionComparisonUseCase), typeof(OptionAnswersOptions)],
            parameters);
    }

    // ── Settings ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(5, true)]
    [InlineData(15, true)]
    [InlineData(300, true)]
    [InlineData(4, false)]
    [InlineData(301, false)]
    public void TheGapBetweenTwoRefreshes_IsBetween5And300Seconds(int seconds, bool valid)
    {
        var options = new OptionAnswersOptions { RefreshMinimumGapSeconds = seconds };

        Assert.Equal(valid, options.IsValid(out _));
    }

    [Fact]
    public void Refresh_IsOnByDefault_WithA15SecondGap()
    {
        var options = new OptionAnswersOptions();

        Assert.True(options.RefreshEnabled);
        Assert.Equal(15, options.RefreshMinimumGapSeconds);
    }

    [Fact]
    public void TheComparison_SavesTheAskedExpiry_InVersion3()
    {
        Assert.True(OptionOrderBookLevel.TryCreate(1, 0, 0, 1, 544, 10, 1, out var level));
        var contract = new OptionMarketContract("ضمخا9021", OptionSide.Call, 1000, Near, 1000, 7, null, [level!]);
        var snapshot = new OptionMarketSnapshot("اخابر", "IRO1MKBT0001", new OptionUnderlyingQuote(1489, Today, Now), [Near, Far], [contract], Now, Now);

        var asked = OptionComparisonPolicy.Build(snapshot, new OptionComparisonQuery("اخابر", OptionComparisonView.Call, 1, Near), new OptionAnswersOptions(), null);
        var nearest = OptionComparisonPolicy.Build(snapshot, new OptionComparisonQuery("اخابر", OptionComparisonView.Call), new OptionAnswersOptions(), null);

        Assert.Equal(3, asked.Version);
        Assert.Equal(Near, asked.RequestedExpiryDate);
        Assert.Null(nearest.RequestedExpiryDate);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static OptionAnswerRefreshQuery Query() => new(Tenant, Actor, Conversation, Message);

    private static OptionAnswerRefreshUseCase UseCase(IOptionComparisonUseCase comparison, AssistantMessagePayload payload) =>
        new(new OneConversation(), new OneMessage(Assistant(payload)), comparison, new OptionAnswersOptions { Enabled = true });

    private static MessageRecord Assistant(AssistantMessagePayload payload) =>
        new(Message, Conversation, MessageRole.Assistant, "متن پاسخ", null, Now, payload);

    private static AssistantMessagePayload Payload(OptionComparison? comparison) =>
        JsonSerializer.Deserialize<AssistantMessagePayload>("""{"Version":1}""")! with
        {
            OptionComparison = comparison
        };

    private static OptionComparison Saved(
        OptionComparisonView view = OptionComparisonView.Call,
        int quantity = 1,
        DateOnly[]? expiries = null,
        DateOnly[]? listed = null,
        string? requested = null)
    {
        var shown = expiries ?? [Near];
        var rows = shown
            .Select((expiry, index) => new OptionComparisonExpiry(expiry, expiry.DayNumber - Today.DayNumber,
            [
                new OptionComparisonRow(
                    index == 0 && requested is not null ? requested : $"ض{index}", 1000, 1000, 7, OptionRowState.Fillable, 544, 10, null,
                    IsNearestToMoney: index == 0, IsRequestedContract: index == 0 && requested is not null, Highlights: [])
            ]))
            .ToArray();
        return new OptionComparison(
            OptionComparison.CurrentVersion, "اخابر", OptionUnderlyingClass.Share, 1654, Today, Now, quantity, view,
            [new OptionComparisonViewResult(OptionComparisonView.Call, rows), new OptionComparisonViewResult(OptionComparisonView.Put, [])],
            listed ?? shown, new OptionFeeRates(0.001m, 0.0005m, 0.005m), true, Now, Now);
    }

    private sealed class RecordingComparison(OptionComparisonOutcome outcome) : IOptionComparisonUseCase
    {
        public List<OptionComparisonQuery> Queries { get; } = [];

        public Task<OptionComparisonOutcome> ExecuteAsync(OptionComparisonQuery query, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            return Task.FromResult(outcome);
        }
    }

    /// <summary>One conversation of one owner. Every member that writes fails the test (AC-01).</summary>
    private sealed class OneConversation : IConversationRepository
    {
        public Task<ConversationSummary?> FindAsync(Guid conversationId, Guid tenantId, Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult(conversationId == Conversation && tenantId == Tenant && actorId == Actor
                ? new ConversationSummary(Conversation, Tenant, Actor, Now, Now, 2, "اختیار خرید اخابر")
                : null);

        public Task<Guid> CreateAsync(Guid tenantId, Guid actorId, DateTimeOffset startedAt, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh must not write.");

        public Task<Guid> CreateEmptyAsync(Guid tenantId, Guid actorId, DateTimeOffset startedAt, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh must not write.");

        public Task<IReadOnlyCollection<ConversationSummary>> ListByActorAsync(Guid tenantId, Guid actorId, int limit, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh reads one conversation.");

        public Task TouchAsync(Guid conversationId, DateTimeOffset updatedAt, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh must not write.");

        public Task<bool> DeleteAsync(Guid conversationId, Guid tenantId, Guid actorId, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh must not write.");

        public Task<PersistedConversationExchange> PersistExchangeAsync(ConversationExchange exchange, bool createConversation, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh must not write.");
    }

    private sealed class OneMessage(MessageRecord message) : IMessageRepository
    {
        public Task<Guid> AppendAsync(Guid conversationId, MessageRole role, string content, string? scannerQueryPlanJson, DateTimeOffset createdAt, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh must not write.");

        public Task<IReadOnlyCollection<MessageRecord>> ListByConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<MessageRecord>>(conversationId == message.ConversationId ? [message] : []);
    }
}
