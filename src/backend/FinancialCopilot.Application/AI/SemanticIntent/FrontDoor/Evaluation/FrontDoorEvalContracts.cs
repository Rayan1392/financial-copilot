namespace FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation;

/// <summary>Earlier turn as sent in an eval request (scrubbed by the agent before the request is built).</summary>
public sealed record FrontDoorEvalTurn(string Question, string? Route = null, string? AnswerSummary = null);

public sealed record FrontDoorEvalSnapshot(
    DateOnly AsOf,
    IReadOnlyList<FrontDoorEvalTurn>? EarlierTurns = null,
    string? ActiveTask = null,
    IReadOnlyList<string>? ActiveSubjects = null,
    string? PendingClarification = null,
    bool IncompleteContext = false);

/// <summary>One expected parameter. <see cref="Value"/> is compared per type: a resolved symbol or written name, a code,
/// an enum value, a period, an expression, a condition «CODE op kind:value», or a number «kind:value».</summary>
public sealed record FrontDoorGoldParameter(string Name, string Value);

public sealed record FrontDoorGoldIntent(string Type, IReadOnlyList<FrontDoorGoldParameter>? Parameters = null);

/// <summary>One acceptable reading; an ambiguous question may list several (review R8).</summary>
public sealed record FrontDoorGoldReading(IReadOnlyList<FrontDoorGoldIntent> Intents);

/// <summary>Today's pipeline on this turn, from the logs (review R9).</summary>
public sealed record FrontDoorLegacyOutcome(
    string Class,
    string? Route = null,
    IReadOnlyList<string>? IntentTypes = null,
    string? ProductionOutcome = null,
    string? NonRoutingCause = null);

/// <summary>
/// The expected outcome of one item. <see cref="Outcome"/>: <c>intents</c>, <c>clarification</c> or <c>unsupported</c>.
/// Read only by the scorer, never by the reader (S1).
/// </summary>
public sealed record FrontDoorGold(
    string Outcome,
    string Domain,
    IReadOnlyList<FrontDoorGoldReading>? Acceptable = null,
    string? ClarificationItem = null,
    FrontDoorLegacyOutcome? Legacy = null,
    bool BareSymbol = false);

public sealed record FrontDoorEvalItem(string Id, string Question, FrontDoorEvalSnapshot Snapshot, FrontDoorGold Gold, int Repeat = 1);

/// <summary>Body of <c>POST api/v1/admin/front-door/eval</c>.</summary>
public sealed record FrontDoorEvalRequest(string? Dataset = null, string? DatasetHash = null, string? GoldHash = null, IReadOnlyList<FrontDoorEvalItem>? Items = null);

public static class FrontDoorEvalOutcomes
{
    public const string Intents = "intents";
    public const string Clarification = "clarification";
    public const string Unsupported = "unsupported";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Intents, Clarification, Unsupported };

    public const string LegacyCorrect = "correct";

    public static readonly IReadOnlySet<string> LegacyClasses = new HashSet<string>(StringComparer.Ordinal)
    {
        LegacyCorrect, "wrong_route", "generic_clarification", "not_recognized", "error", "correct_clarification", "correct_unsupported"
    };

    public static bool IsLegacyCorrect(string? legacyClass) =>
        legacyClass is LegacyCorrect or "correct_clarification" or "correct_unsupported";

    public static readonly IReadOnlySet<string> Datasets = new HashSet<string>(StringComparer.Ordinal)
    {
        "dev", "holdout", "regression", "consistency", "smoke"
    };
}

/// <summary>Request checks (FR-9): sizes, ids, outcomes. Returns null when the request is valid.</summary>
public static class FrontDoorEvalRequestRules
{
    public const int MaxQuestionCharacters = 500;
    public const int MaxRepeat = 3;

    public static string? Validate(FrontDoorEvalRequest? request, int maxItems)
    {
        if (request?.Items is not { Count: > 0 } items)
            return "No items.";
        if (items.Count > maxItems)
            return $"At most {maxItems} items per run.";
        if (request.Dataset is not { } dataset || !FrontDoorEvalOutcomes.Datasets.Contains(dataset))
            return "dataset must be one of: " + string.Join(", ", FrontDoorEvalOutcomes.Datasets) + ".";
        if (items.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != items.Count)
            return "Item ids must be unique.";
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || item.Id.Length > 40)
                return "Every item needs an id of at most 40 characters.";
            if (string.IsNullOrWhiteSpace(item.Question) || item.Question.Length > MaxQuestionCharacters)
                return $"Item {item.Id}: the question must be 1-{MaxQuestionCharacters} characters.";
            if (item.Snapshot is null || item.Gold is null)
                return $"Item {item.Id}: snapshot and gold are required.";
            if (!FrontDoorEvalOutcomes.All.Contains(item.Gold.Outcome))
                return $"Item {item.Id}: gold.outcome must be intents, clarification or unsupported.";
            if (item.Gold.Outcome == FrontDoorEvalOutcomes.Intents && item.Gold.Acceptable is not { Count: > 0 })
                return $"Item {item.Id}: gold.acceptable is required for outcome intents.";
            if (item.Gold.Legacy?.Class is { } legacy && !FrontDoorEvalOutcomes.LegacyClasses.Contains(legacy))
                return $"Item {item.Id}: unknown legacy class.";
            if (item.Repeat is < 1 or > MaxRepeat)
                return $"Item {item.Id}: repeat must be 1-{MaxRepeat}.";
            if ((item.Snapshot.EarlierTurns?.Count ?? 0) > ConversationStateSnapshot.MaxEarlierTurns)
                return $"Item {item.Id}: at most {ConversationStateSnapshot.MaxEarlierTurns} earlier turns.";
        }

        return null;
    }

    /// <summary>The reader's input of an item: question and earlier turns only (S1).</summary>
    public static ConversationStateSnapshot ToSnapshot(FrontDoorEvalSnapshot snapshot) => new ConversationStateSnapshot(
        snapshot.AsOf,
        (snapshot.EarlierTurns ?? []).Select(turn => new EarlierTurn(turn.Question, turn.Route, turn.AnswerSummary)).ToArray(),
        snapshot.ActiveTask,
        snapshot.ActiveSubjects,
        snapshot.PendingClarification,
        snapshot.IncompleteContext).Bounded();
}

public enum FrontDoorEvalStartOutcome
{
    Started,
    AlreadyRunning,
    Invalid
}

public sealed record FrontDoorEvalStatus(bool Running, FrontDoorEvalReport? Report, string? Error);

/// <summary>Starts, reads and cancels the one front door eval run of this process.</summary>
public interface IFrontDoorEvalRunner
{
    FrontDoorEvalStatus Status { get; }

    (FrontDoorEvalStartOutcome Outcome, string? Reason, string? RunId) Start(FrontDoorEvalRequest request, Guid tenantId, string actor);

    bool Cancel();
}
