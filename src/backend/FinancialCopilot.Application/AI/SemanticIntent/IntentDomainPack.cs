namespace FinancialCopilot.Application.AI.SemanticIntent;

/// <summary>How a turn reached the layer (telemetry splits every metric by it, Gate B condition C7).</summary>
public enum IntentEntry
{
    /// <summary>The pack's deterministic detector recognized the message (design §3.1).</summary>
    Detector,

    /// <summary>The general interpretation or the F189 rewrite handed the turn to the pack (design §3.3, OQ-461).</summary>
    Handover,

    /// <summary>A follow-up inside an active task of the pack.</summary>
    FollowUp
}

/// <summary>
/// One turn as the layer sees it. <see cref="PreviousFrame"/> is the pack's compact frame of the last answer;
/// <see cref="KnownSubjects"/> are the names the domain can answer about (BUG-142: the fixed-rule reading finds them anywhere).
/// </summary>
public sealed record IntentTurnContext(
    string Message,
    string CorrelationId,
    Guid TenantId,
    Guid ActorId,
    DateOnly Today,
    string? ActiveCapability = null,
    string? PreviousFrame = null,
    bool GateMatched = false,
    bool Handover = false,
    Guid? ConversationId = null,
    DateTimeOffset? StartedAt = null,
    IReadOnlyCollection<string>? KnownSubjects = null);

/// <summary>What the pack's detector saw: in its domain, and whether the question needs more than a fixed rule.</summary>
public sealed record IntentDetection(bool InDomain, bool Complex, IntentEntry Entry, IReadOnlyList<string> Signals)
{
    public static readonly IntentDetection None = new(false, false, IntentEntry.Detector, []);
}

/// <summary>A closed-list or free-text parameter of a pack's schema.</summary>
public sealed record IntentParameterSpec(
    string Name,
    string Description,
    IReadOnlyList<string>? Values = null,
    IReadOnlyList<string>? Roles = null)
{
    public bool IsChoice => Values is { Count: > 0 };
}

/// <summary>An intent type of a pack, with the parameters it may carry and one example for the prompt.</summary>
public sealed record IntentTypeSpec(string Type, string Description, string Example, IReadOnlyList<string> Parameters);

/// <summary>A field the validator removed and why (shown in the answer's «not understood» line and counted).</summary>
public sealed record IntentDroppedField(string Scope, string Parameter, string Reason);

/// <summary>The pack's typed reading of a validated envelope; the pack's plan builder consumes its own subtype.</summary>
public abstract record IntentPackReading;

/// <summary>A pack-owned request a plan step carries to its executor.</summary>
public abstract record IntentStepPayload;

/// <summary>
/// A domain pack of the Semantic Intent Layer (Feature 196 §3, §19): the domain's detector, schema fragment, rules,
/// plan builder and deterministic extractor. The layer itself knows no domain.
/// </summary>
public interface IIntentDomainPack
{
    string Code { get; }

    IReadOnlyList<IntentTypeSpec> IntentTypes { get; }

    IReadOnlyList<IntentParameterSpec> Parameters { get; }

    /// <summary>The pack's rules and examples for the extraction prompt (static text, so it is a cacheable prefix).</summary>
    string PromptGuide { get; }

    IntentDetection Detect(IntentTurnContext turn);

    /// <summary>The fallback reading with fixed rules over the whole text (design §6, task 3.7). Never calls a model.</summary>
    IntentEnvelope ExtractDeterministic(string text, IntentTurnContext turn);

    /// <summary>Pack rules after the shared schema and evidence checks: parsing, roles, plausibility, required values.</summary>
    IntentPackReading Validate(IntentEnvelope envelope, IntentTurnContext turn, IList<IntentDroppedField> dropped);

    /// <summary>Every asked intent becomes a step; <see cref="IntentPlan.Create"/> applies the execution limit.</summary>
    IntentPlan BuildPlan(IntentPackReading reading, IntentTurnContext turn, int executionLimit);
}

public interface IIntentDomainPackRegistry
{
    IReadOnlyList<IIntentDomainPack> Packs { get; }
}

/// <summary>Only the packs passed in (Feature 196 registers the options pack alone, owner item 9).</summary>
public sealed class IntentDomainPackRegistry(IEnumerable<IIntentDomainPack> packs) : IIntentDomainPackRegistry
{
    public IReadOnlyList<IIntentDomainPack> Packs { get; } = packs.ToArray();
}
