using System.Text.RegularExpressions;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.ReportDiscussion;
using FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;

namespace FinancialCopilot.Application.AI.SemanticIntent.FrontDoor;

/// <summary>The closed parameter types of the front door (Feature 217 design §3.1). Each has a validator in code.</summary>
public enum FrontDoorParameterType
{
    Symbol,
    Fund,
    Holder,

    /// <summary>A named thing resolved later (industry, product, fund category, topic); checked for evidence only in phase 0.</summary>
    Name,
    Period,

    /// <summary>A canonical metric code of the financial metric catalog.</summary>
    Metric,
    Number,

    /// <summary>One fundamental condition: «metric_code operator number» with the number in its own fields.</summary>
    Condition,

    /// <summary>A Feature 204 Market Filter Expression.</summary>
    Expression,
    Enum
}

/// <summary>Whether a recognized intent can be answered today (design §3.1, review R4).</summary>
public enum IntentExecutability
{
    Executable,

    /// <summary>Recognized; its answer is planned in a later phase (for example <c>market.value</c>, phase 2).</summary>
    Planned,

    /// <summary>Recognized; Sapio does not answer it and has no plan to (for example personal buy/sell advice).</summary>
    NotPlanned
}

/// <summary>What a number means (review R6): amounts are rials, percent stays in percent units.</summary>
public enum NumberKind
{
    Amount,
    Percent,
    Multiplier,
    Ratio,
    Count,
    Quantity,
    Dimensionless
}

public sealed record FrontDoorParameterDefinition(
    string Name,
    FrontDoorParameterType Type,
    string Description,
    bool Required = false,
    bool Critical = false,
    bool Multiple = false,
    IReadOnlyList<string>? Values = null,
    bool ValueExpression = false);

/// <summary>
/// One intent: what the user wants, not the class that answers it (D-2, OQ-645). <see cref="CapabilityCodes"/> are the
/// registry capabilities that execute it (many-to-many).
/// </summary>
public sealed record FrontDoorIntentDefinition(
    string Code,
    string Purpose,
    IReadOnlyList<FrontDoorParameterDefinition> Parameters,
    IReadOnlyList<string> Examples,
    IReadOnlyList<string> CapabilityCodes,
    IntentExecutability Executability = IntentExecutability.Executable)
{
    public string Domain => Code[..Code.IndexOf('.', StringComparison.Ordinal)];

    public FrontDoorParameterDefinition? Parameter(string name) =>
        Parameters.FirstOrDefault(parameter => string.Equals(parameter.Name, name, StringComparison.Ordinal));
}

/// <summary>An intent offered to the reader for one registry state, with whether it is executable there.</summary>
public sealed record FrontDoorOfferedIntent(FrontDoorIntentDefinition Definition, bool Executable);

/// <summary>
/// Feature 217 FR-1: the single owner of the intent list. The prompt and the schema are generated from it. Codes are
/// <c>domain.action</c> (lower snake), unique, never reused and immutable once shipped; <see cref="Version"/> is bumped on
/// any change.
/// </summary>
public sealed class FrontDoorIntentCatalog
{
    /// <summary>2: <c>report.discuss</c> added (2026-12-19), before any live run of version 1.</summary>
    public const int Version = 2;

    private static readonly Regex CodePattern = new("^[a-z]+\\.[a-z][a-z_]*$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    /// <summary>
    /// Enabled capabilities that are outcomes of the front door, not intents: the unsupported-topic answer (reported
    /// through <c>unsupportedParts</c>) and Feature 196's options handover entry (internal to the old gate).
    /// </summary>
    public static IReadOnlySet<string> NonIntentCapabilities { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        UnavailableTopicCapability.Code,
        OptionsDomainHandover.Code
    };

    /// <summary>
    /// Routes that answer a user message without a registry capability: Feature 162 Report Discussion (the follow-up
    /// «… را تفسیر کن» and questions about a report already shown). The registry knows nothing of them, so their
    /// coverage and switches are checked here (<see cref="UncoveredConversationRoutes"/>, <see cref="Offered"/>).
    /// </summary>
    public static IReadOnlySet<string> ConversationRoutes { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        ReportDiscussionExecutionRoute.Code
    };

    private readonly Dictionary<string, FrontDoorIntentDefinition> _byCode;

    public FrontDoorIntentCatalog(IReadOnlyList<FrontDoorIntentDefinition> intents)
    {
        Validate(intents);
        Intents = intents;
        _byCode = intents.ToDictionary(intent => intent.Code, StringComparer.Ordinal);
    }

    public static FrontDoorIntentCatalog Default { get; } = new(FrontDoorIntentDefinitions.All);

    public IReadOnlyList<FrontDoorIntentDefinition> Intents { get; }

    public FrontDoorIntentDefinition? Find(string? code) =>
        code is not null && _byCode.TryGetValue(code, out var intent) ? intent : null;

    /// <summary>
    /// The intents the reader is offered (S3): an executable intent is offered while one of its capabilities is enabled;
    /// a planned or not-planned intent is always offered and never executable, whatever the registry says.
    /// <paramref name="enabledConversationRoutes"/> names the <see cref="ConversationRoutes"/> switched on (none by default).
    /// </summary>
    public IReadOnlyList<FrontDoorOfferedIntent> Offered(
        IConversationalCapabilityRegistry registry,
        IReadOnlySet<string>? enabledConversationRoutes = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        var offered = new List<FrontDoorOfferedIntent>();
        foreach (var intent in Intents)
        {
            if (intent.Executability != IntentExecutability.Executable)
            {
                offered.Add(new FrontDoorOfferedIntent(intent, false));
                continue;
            }

            if (intent.CapabilityCodes.Any(code => registry.Find(code)?.Enabled == true ||
                                                   (ConversationRoutes.Contains(code) && enabledConversationRoutes?.Contains(code) == true)))
                offered.Add(new FrontDoorOfferedIntent(intent, true));
        }

        return offered;
    }

    /// <summary>Enabled registry capabilities no intent reaches (FR-1a); empty when the catalog covers the registry.</summary>
    public IReadOnlyList<string> UncoveredCapabilities(IConversationalCapabilityRegistry registry) =>
        registry.GetAll()
            .Where(definition => definition.Enabled && !NonIntentCapabilities.Contains(definition.Code))
            .Select(definition => definition.Code)
            .Where(code => !Intents.Any(intent => intent.CapabilityCodes.Contains(code, StringComparer.Ordinal)))
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToArray();

    /// <summary>Capability codes the catalog names that the registry does not know (FR-1a).</summary>
    public IReadOnlyList<string> UnknownCapabilities(IConversationalCapabilityRegistry registry) =>
        Intents.SelectMany(intent => intent.CapabilityCodes)
            .Distinct(StringComparer.Ordinal)
            .Where(code => registry.Find(code) is null && !ConversationRoutes.Contains(code))
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToArray();

    /// <summary><see cref="ConversationRoutes"/> no intent reaches; empty when the catalog covers them.</summary>
    public IReadOnlyList<string> UncoveredConversationRoutes() =>
        ConversationRoutes
            .Where(route => !Intents.Any(intent => intent.CapabilityCodes.Contains(route, StringComparer.Ordinal)))
            .OrderBy(route => route, StringComparer.Ordinal)
            .ToArray();

    public static void Validate(IReadOnlyList<FrontDoorIntentDefinition> intents)
    {
        ArgumentNullException.ThrowIfNull(intents);
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var intent in intents)
        {
            if (!CodePattern.IsMatch(intent.Code))
                throw new InvalidOperationException($"Intent code '{intent.Code}' must be domain.action in lower snake case.");
            if (!codes.Add(intent.Code))
                throw new InvalidOperationException($"Duplicate intent code '{intent.Code}'.");
            if (string.IsNullOrWhiteSpace(intent.Purpose))
                throw new InvalidOperationException($"Intent '{intent.Code}' has no purpose.");
            if (intent.Examples.Count is < 2 or > 3 || intent.Examples.Any(string.IsNullOrWhiteSpace))
                throw new InvalidOperationException($"Intent '{intent.Code}' must have 2-3 examples.");
            if (intent.Executability == IntentExecutability.Executable && intent.CapabilityCodes.Count == 0)
                throw new InvalidOperationException($"Executable intent '{intent.Code}' names no capability.");
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var parameter in intent.Parameters)
            {
                if (string.IsNullOrWhiteSpace(parameter.Name) || !names.Add(parameter.Name))
                    throw new InvalidOperationException($"Intent '{intent.Code}' has an empty or duplicate parameter.");
                if (parameter.Type == FrontDoorParameterType.Enum && parameter.Values is not { Count: > 0 })
                    throw new InvalidOperationException($"Enum parameter '{intent.Code}.{parameter.Name}' has no values.");
            }
        }
    }
}
