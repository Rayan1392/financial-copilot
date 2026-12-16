using FinancialCopilot.Application.FinancialData.Options;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Whether an optional V2 chat capability is offered to the user: the V2 path is active and the capability is
/// available. The one rule behind <c>capabilities/availability</c> and the askable question catalog.
/// </summary>
public static class ChatCapabilityOffer
{
    public static bool IsV2Available(
        Feature154RoutingScope? routingScope,
        IChatCapabilityAvailability? availability,
        string executionRoute,
        string capabilityCode) =>
        routingScope?.IsActive == true &&
        availability?.EvaluateForV2(executionRoute, capabilityCode).IsAvailable == true;
}

/// <summary>
/// Lists the catalog questions that can be answered now. Built in memory from the content, the capability registry and
/// the switches; it reads no data and calls nothing.
/// </summary>
public sealed class AskableQuestionCatalog : IAskableQuestionCatalog
{
    // Iran Standard Time, fixed offset (no daylight saving).
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    private readonly IReadOnlyList<AskableTopic> topics;
    private readonly IReadOnlyList<AskableQuestion> questions;
    private readonly IConversationalCapabilityRegistry registry;
    private readonly IChatCapabilityAvailability? availability;
    private readonly Feature154RoutingScope? routingScope;
    private readonly Feature161CashFlowRoutingScope? cashFlowScope;
    private readonly OptionAnswersOptions? optionAnswers;
    private readonly TimeProvider timeProvider;

    public AskableQuestionCatalog(
        IConversationalCapabilityRegistry registry,
        IChatCapabilityAvailability? availability = null,
        Feature154RoutingScope? routingScope = null,
        Feature161CashFlowRoutingScope? cashFlowScope = null,
        OptionAnswersOptions? optionAnswers = null,
        TimeProvider? timeProvider = null)
        : this(AskableQuestionCatalogContent.Topics, AskableQuestionCatalogContent.Questions, registry, availability,
            routingScope, cashFlowScope, optionAnswers, timeProvider)
    {
    }

    /// <summary>For tests: a catalog over other content.</summary>
    public AskableQuestionCatalog(
        IReadOnlyList<AskableTopic> topics,
        IReadOnlyList<AskableQuestion> questions,
        IConversationalCapabilityRegistry registry,
        IChatCapabilityAvailability? availability = null,
        Feature154RoutingScope? routingScope = null,
        Feature161CashFlowRoutingScope? cashFlowScope = null,
        OptionAnswersOptions? optionAnswers = null,
        TimeProvider? timeProvider = null)
    {
        Validate(topics, questions);
        this.topics = topics;
        this.questions = questions;
        this.registry = registry;
        this.availability = availability;
        this.routingScope = routingScope;
        this.cashFlowScope = cashFlowScope;
        this.optionAnswers = optionAnswers;
        this.timeProvider = timeProvider ?? TimeProvider.System;
    }

    public AskableQuestionCatalogView Read()
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().ToOffset(TehranOffset).DateTime);
        var newTopics = NewTopics(today);
        var listed = topics
            .Select(topic => new AskableTopicView(
                topic,
                false,
                questions
                    .Where(question => question.TopicId == topic.Id && IsListed(question))
                    .Select(question => new AskableQuestionView(
                        question,
                        newTopics.Contains(topic.Id) && IsNew(question, today)))
                    .ToArray()))
            .Where(topic => topic.Questions.Count > 0)
            .Select(topic => topic with { IsNew = topic.Questions.Any(question => question.IsNew) })
            // «تازه» topics first; then the defined order.
            .OrderByDescending(topic => topic.IsNew)
            .ThenBy(topic => topic.Topic.Order)
            .ToArray();
        return new AskableQuestionCatalogView(listed);
    }

    /// <summary>
    /// Feature 213 FR-10: the topics marked «تازه», at most <see cref="AskableQuestionRules.MaxNewTopics"/>, by their
    /// newest listed question (ties by catalog order). Questions of the other topics are not new either.
    /// </summary>
    private HashSet<string> NewTopics(DateOnly today) =>
        topics
            .Select(topic => (
                Topic: topic,
                Newest: questions
                    .Where(question => question.TopicId == topic.Id && IsNew(question, today) && IsListed(question))
                    .Select(question => question.AddedOn)
                    .Max()))
            .Where(item => item.Newest is not null)
            .OrderByDescending(item => item.Newest)
            .ThenBy(item => item.Topic.Order)
            .Take(AskableQuestionRules.MaxNewTopics)
            .Select(item => item.Topic.Id)
            .ToHashSet(StringComparer.Ordinal);

    private bool IsListed(AskableQuestion question)
    {
        if (registry.Find(question.CapabilityCode) is not { Enabled: true } definition)
            return false;

        var available = question.V2Only
            ? ChatCapabilityOffer.IsV2Available(routingScope, availability, definition.ExecutionRoute, question.CapabilityCode)
            // A capability that also works without the V2 path is hidden only by an explicit "unavailable".
            : availability?.EvaluateForV2(definition.ExecutionRoute, question.CapabilityCode).IsAvailable != false;

        return question.Gate switch
        {
            AskableQuestionGate.OptionStarterCard => optionAnswers?.ShowsStarterCard(available) == true,
            AskableQuestionGate.CashFlowScope => available && cashFlowScope?.IsActive == true,
            _ => available
        };
    }

    private static bool IsNew(AskableQuestion question, DateOnly today) =>
        question.AddedOn is { } addedOn &&
        today >= addedOn &&
        today.DayNumber - addedOn.DayNumber <= AskableQuestionRules.NewForDays;

    private static void Validate(IReadOnlyList<AskableTopic> topics, IReadOnlyList<AskableQuestion> questions)
    {
        var topicIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var topic in topics)
        {
            if (!topicIds.Add(topic.Id))
                throw new InvalidOperationException($"Duplicate catalog topic '{topic.Id}'.");
        }

        var questionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var question in questions)
        {
            if (!questionIds.Add(question.Id))
                throw new InvalidOperationException($"Duplicate catalog question '{question.Id}'.");
            if (!topicIds.Contains(question.TopicId))
                throw new InvalidOperationException($"Catalog question '{question.Id}' names the unknown topic '{question.TopicId}'.");
        }
    }
}
