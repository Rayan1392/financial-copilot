using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.AI.ModelProviders;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>Feature 178 slice 2 switches (section <c>QuestionUnderstanding</c>). Each part can be turned off alone.</summary>
public sealed class QuestionUnderstandingOptions
{
    public const string SectionName = "QuestionUnderstanding";

    /// <summary>The interpretation prompt carries each capability's aliases and examples and the catalog facts.</summary>
    public bool PromptV3Enabled { get; set; } = true;

    /// <summary>A corrected symbol from the model may order the "did you mean" buttons (requirement 6).</summary>
    public bool ModelCorrectionEnabled { get; set; } = true;

    /// <summary>One question rewrite when the first interpretation is not understood (requirement 7).</summary>
    public bool SecondAttemptEnabled { get; set; } = true;

    public int RewriteTimeoutMilliseconds { get; set; } = 4000;

    public decimal RewriteMinimumConfidence { get; set; } = 0.6m;

    /// <summary>BUG-124: includes the model's reasoning tokens; 160 left no room for a reasoning model's answer.</summary>
    public int RewriteMaxOutputTokens { get; set; } = 600;

    /// <summary>BUG-124: sent to providers that support it; empty sends none.</summary>
    public string? RewriteReasoningEffort { get; set; } = "low";

    public bool IsValid(out string? error)
    {
        error = RewriteTimeoutMilliseconds is < 500 or > 15000 ? "RewriteTimeoutMilliseconds must be 500-15000."
            : RewriteMinimumConfidence is < 0 or > 1 ? "RewriteMinimumConfidence must be 0-1."
            : RewriteMaxOutputTokens is < 100 or > 4000 ? "RewriteMaxOutputTokens must be 100-4000."
            : null;
        return error is null;
    }
}

/// <summary>How a question was rewritten before it was answered; shown to the user with the answer.</summary>
public sealed record QuestionRewrite(string Original, string Rewritten)
{
    /// <summary>The notice is shown only on a turn that answered (or found no data for) the rewritten question.</summary>
    public static bool IsShownFor(DialogueOutcome outcome) =>
        outcome is DialogueOutcome.Answered or DialogueOutcome.NoData;
}

/// <summary>Outcome codes of the second attempt, logged once per turn.</summary>
public static class SecondAttemptOutcomes
{
    public const string Rewritten = "rewritten";
    public const string NoProposal = "no_proposal";
    public const string TimedOut = "timeout";
    public const string ProviderError = "provider_error";

    public static string Discarded(string reason) => "discarded:" + reason;
}

/// <summary>Feature 189: why the second attempt ran, logged with its outcome.</summary>
public static class SecondAttemptReasons
{
    /// <summary>No capability was detected, or the named share was not found (Feature 178).</summary>
    public const string NotUnderstood = "not_understood";

    /// <summary>The detected capability needs a share and the question names none (Feature 189 requirement 6).</summary>
    public const string MissingShare = "missing_share";

    /// <summary>
    /// The question went to the stock screener; its rewrite is kept only when a gate-routed answer takes it (owner,
    /// 2026-12-07).
    /// </summary>
    public const string Screener = "screener";

    /// <summary>
    /// BUG-117: the first reading would ask the user for more (a missing input or a word read as a mistyped share) and
    /// the message names no exact share; the rewrite is kept only when a gate-routed answer takes it.
    /// </summary>
    public const string NeedsInput = "needs_input";

    /// <summary>
    /// BUG-145: a fixed rule read the question, but the words it kept as the share are no known share; the rewrite is
    /// kept only when the rewritten question names a known company.
    /// </summary>
    public const string FixedRuleShareNotFound = "fixed_rule_share_not_found";
}

public sealed record SymbolPromptCandidate(string Symbol, string CompanyName);

public sealed record SymbolPromptKnown(string Text, string Symbol, string CompanyName);

public sealed record SymbolPromptTypo(
    string Word,
    SymbolCorrectionDecision Decision,
    string? AcceptedSymbol,
    IReadOnlyList<SymbolPromptCandidate> Candidates);

/// <summary>
/// Feature 178 slice 2 (requirement 3): what the symbol catalog knows about this message, for the model. Only the
/// symbols of this message and the few candidates of a word that looks mistyped; never the full symbol list.
/// </summary>
public sealed record SymbolPromptFacts(
    IReadOnlyList<SymbolPromptKnown> Known,
    IReadOnlyList<SymbolPromptTypo> Typos,
    bool AllowModelCorrection)
{
    public const int MaxLines = 6;
    public const int MaxCandidatesPerWord = 3;

    public bool IsEmpty => Known.Count == 0 && Typos.Count == 0;

    public static SymbolPromptFacts? Build(
        SymbolGrounding? grounding,
        SymbolCatalogSnapshot snapshot,
        CanonicalEntityResolutionOptions options,
        bool tiered,
        bool allowModelCorrection)
    {
        if (grounding is null || grounding.Mentions.Count == 0)
            return null;
        var known = new List<SymbolPromptKnown>();
        var typos = new List<SymbolPromptTypo>();
        foreach (var mention in grounding.Mentions)
        {
            if (known.Count + typos.Count >= MaxLines)
                break;
            var normalized = SymbolCatalogSnapshot.NormalizeIdentity(mention.Text);
            if (mention.Exact)
            {
                if (SymbolCatalogMatcher.MatchKnown(snapshot, normalized, options, tiered) is EntityResolutionResult.Resolved resolved &&
                    known.All(item => item.Symbol != resolved.Entity.DisplaySymbol))
                    known.Add(new(mention.Text, resolved.Entity.DisplaySymbol, resolved.Entity.CompanyName));
                continue;
            }

            var decision = SymbolCorrectionPolicy.Evaluate(snapshot, mention.Text, options.AutoCorrectEnabled);
            if (decision.Decision == SymbolCorrectionDecision.None)
                continue;
            var candidates = SymbolCatalogMatcher.Match(snapshot, mention.Text, options, tiered) is EntityResolutionResult.Ambiguous ambiguous
                ? ambiguous.Candidates.Select(item => new SymbolPromptCandidate(item.Entity.DisplaySymbol, item.Entity.CompanyName)).ToList()
                : [];
            if (decision.AcceptedSymbol is { } accepted && candidates.All(item => item.Symbol != accepted) &&
                SymbolCatalogMatcher.MatchKnown(snapshot, accepted, options, tiered) is EntityResolutionResult.Resolved acceptedEntity)
                candidates.Insert(0, new(acceptedEntity.Entity.DisplaySymbol, acceptedEntity.Entity.CompanyName));
            typos.Add(new(mention.Text, decision.Decision, decision.AcceptedSymbol,
                candidates.DistinctBy(item => item.Symbol).Take(MaxCandidatesPerWord).ToArray()));
        }

        var facts = new SymbolPromptFacts(known, typos, allowModelCorrection);
        return facts.IsEmpty ? null : facts;
    }

    /// <summary>The facts section appended to the user's message (at most <see cref="MaxLines"/> lines).</summary>
    public IReadOnlyList<string> ToPromptLines() =>
        Known.Select(item => $"«{item.Text}» is the symbol {item.Symbol} ({item.CompanyName}).")
            .Concat(Typos.Select(item => item.Candidates.Count == 0
                ? $"«{item.Word}» is not a symbol."
                : $"«{item.Word}» is not a symbol; close symbols: {string.Join(", ", item.Candidates.Select(candidate => $"{candidate.Symbol} ({candidate.CompanyName})"))}."))
            .Take(MaxLines)
            .ToArray();

    /// <summary>The probable-typo entry of a span the model returned (exact word, or the span contains it).</summary>
    public SymbolPromptTypo? FindTypo(string? span)
    {
        var normalized = SymbolCatalogSnapshot.NormalizeIdentity(span);
        if (normalized.Length == 0)
            return null;
        return Typos.FirstOrDefault(item => SymbolCatalogSnapshot.NormalizeIdentity(item.Word) == normalized) ??
               Typos.FirstOrDefault(item => normalized.Contains(SymbolCatalogSnapshot.NormalizeIdentity(item.Word), StringComparison.Ordinal));
    }

    /// <summary>Every symbol a rewrite may name: the known symbols and the candidates of each typo word.</summary>
    public IReadOnlySet<string> AllowedSymbols() =>
        Known.Select(item => item.Symbol)
            .Concat(Typos.SelectMany(item => item.Candidates.Select(candidate => candidate.Symbol)))
            .Select(SymbolCatalogSnapshot.NormalizeIdentity)
            .ToHashSet(StringComparer.Ordinal);

    public string ToPromptSection()
    {
        var lines = ToPromptLines();
        return lines.Count == 0
            ? string.Empty
            : "Symbol facts from the catalog (the only symbols in this message; never name another):\n" + string.Join("\n", lines);
    }
}

/// <summary>
/// Feature 178 slice 2 (requirement 1): each enabled capability's code, Persian alias(es) and one Persian and one
/// English example, built once per registry version so the prompt prefix is identical on every call.
/// </summary>
public static class CapabilityPromptSection
{
    /// <summary>Budget of the section in estimated tokens (characters / 3); a test fails when it is outgrown.</summary>
    public const int TokenBudget = 1600;

    private static readonly ConcurrentDictionary<string, string> Cache = new(StringComparer.Ordinal);

    public static string Build(IConversationalCapabilityRegistry registry)
    {
        var enabled = registry.GetEnabled().OrderBy(item => item.Code, StringComparer.Ordinal).ToArray();
        var key = registry.Version + ":" + string.Join(",", enabled.Select(item => item.Code));
        return Cache.GetOrAdd(key, _ =>
        {
            var builder = new StringBuilder("Capabilities (code: Persian name | Persian example | English example):");
            foreach (var definition in enabled)
            {
                var persianNames = definition.Aliases.Where(item => item.Language == "fa").Select(item => item.Value).ToArray();
                var persianExample = definition.Examples.FirstOrDefault(item => item.Language == "fa")?.Text;
                var englishExample = definition.Examples.FirstOrDefault(item => item.Language == "en")?.Text;
                builder.Append('\n').Append("- ").Append(definition.Code).Append(": ")
                    .Append(persianNames.Length == 0 ? "-" : string.Join(" / ", persianNames))
                    .Append(" | ").Append(persianExample is null ? "-" : $"«{persianExample}»")
                    .Append(" | ").Append(englishExample is null ? "-" : $"\"{englishExample}\"");
                // Feature 180: the words the model returns in operations for this capability.
                if (definition.PromptOperations is { Count: > 0 } operations)
                    builder.Append(" | operations: ").Append(string.Join(", ", operations));
            }

            return builder.ToString();
        });
    }

    /// <summary>Feature 189: budget of the rewrite prompt's two sections together, in estimated tokens.</summary>
    public const int RewriteTokenBudget = 2800;

    private static readonly ConcurrentDictionary<string, string> TargetCache = new(StringComparer.Ordinal);

    /// <summary>
    /// Feature 189 requirement 2: the gate-routed answers offered to the rewrite (available now), each with its meaning
    /// words and the Persian wording its fixed rules accept. Empty when none is offered.
    /// </summary>
    public static string BuildRewriteTargets(IConversationalCapabilityRegistry registry, IReadOnlyCollection<string>? offered)
    {
        if (offered is not { Count: > 0 })
            return string.Empty;
        var targets = registry.GetRewriteTargets().Where(item => offered.Contains(item.Code)).ToArray();
        if (targets.Length == 0)
            return string.Empty;
        var key = registry.Version + ":" + string.Join(",", targets.Select(item => item.Code));
        return TargetCache.GetOrAdd(key, _ =>
        {
            var builder = new StringBuilder(
                "Answers with a fixed wording (code: Persian meaning words | the wording to rewrite into). Rewrite into " +
                "the wording exactly, putting the user's share, fund or holder in place of the example's; if the " +
                "wording names a share, fund or holder and the user named none, do not use it:");
            foreach (var definition in targets)
            {
                var example = definition.Examples.FirstOrDefault(item => item.Language == "fa")?.Text ?? "-";
                builder.Append('\n').Append("- ").Append(definition.Code).Append(": ")
                    .Append(string.Join(" / ", definition.RewriteHints!))
                    .Append(" | «").Append(example).Append('»');
            }

            return builder.ToString();
        });
    }

    public static int EstimateTokens(string text) => (text.Length + 2) / 3;
}

/// <param name="OfferedTargets">Feature 189: codes of the gate-routed answers available now that the rewrite may target.</param>
public sealed record QuestionRewriteRequest(
    string Question,
    Guid TenantId,
    string CorrelationId,
    SymbolPromptFacts? Facts,
    IReadOnlyCollection<string>? OfferedTargets = null);

public sealed record QuestionRewriteProposal(string RewrittenQuestion, decimal Confidence, string? Reason);

/// <summary>Feature 178 slice 2 (requirement 8): one model call that rewrites a question into a canonical wording.</summary>
public interface IQuestionRewriteProvider
{
    Task<QuestionRewriteProposal?> RewriteAsync(QuestionRewriteRequest request, CancellationToken cancellationToken);
}

public sealed class LlmQuestionRewriteProvider(
    IAiModelExecutionService executionService,
    IConversationalCapabilityRegistry registry,
    QuestionUnderstandingOptions? options = null) : IQuestionRewriteProvider
{
    public const string ContractName = "QuestionRewrite_v1";

    private const string SchemaJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["rewrittenQuestion", "confidence", "reason"],
          "properties": {
            "rewrittenQuestion": { "type": "string", "maxLength": 200 },
            "confidence": { "type": "number", "minimum": 0, "maximum": 1 },
            "reason": { "type": ["string", "null"], "maxLength": 128 }
          }
        }
        """;

    private static readonly AiStructuredOutputContract Contract = new(
        ContractName, ["rewrittenQuestion", "confidence", "reason"], SchemaJson);

    public async Task<QuestionRewriteProposal?> RewriteAsync(QuestionRewriteRequest request, CancellationToken cancellationToken)
    {
        var selection = new AiModelSelectionRequest(
            request.TenantId,
            AiWorkloadKind.ScannerParsing,
            AiModelCapability.ChatCompletion | AiModelCapability.StructuredOutput,
            request.CorrelationId);
        var facts = request.Facts?.ToPromptSection();
        var modelRequest = new AiModelRequest(
            request.CorrelationId,
            request.TenantId,
            AiWorkloadKind.ScannerParsing,
            [
                new AiConversationMessage(AiMessageRole.System, SystemPrompt(registry, request.OfferedTargets)),
                new AiConversationMessage(AiMessageRole.User,
                    string.IsNullOrEmpty(facts) ? request.Question : request.Question + "\n\n" + facts)
            ],
            StructuredOutput: Contract,
            MaxOutputTokens: options?.RewriteMaxOutputTokens ?? 600,
            ReasoningEffort: options is null ? "low"
                : string.IsNullOrWhiteSpace(options.RewriteReasoningEffort) ? null : options.RewriteReasoningEffort);
        var result = await executionService.ExecuteAsync(selection, modelRequest, cancellationToken);
        return Parse(result.StructuredJson);
    }

    public static string SystemPrompt(IConversationalCapabilityRegistry registry) =>
        "Return exactly one JSON object with rewrittenQuestion, confidence and reason. The user asked a question about " +
        "Tehran Stock Exchange companies that Sapio did not understand. Rewrite it as one short Persian question in the " +
        "wording of the capability that fits it best, using the examples below. Keep the user's meaning, period and " +
        "numbers. Keep every symbol the facts list as known exactly as written. Never add a symbol that the facts do " +
        "not list; a word the facts call mistyped may be replaced only by one of its close symbols. Request and " +
        "politeness words («رو میخوام», «میشه بگی», «ممنون میشم») are not part of the question. If no capability fits, " +
        "return the question unchanged with confidence 0.\n" + CapabilityPromptSection.Build(registry);

    /// <summary>
    /// Feature 189: the prompt above plus the gate-routed answers offered now. Without any offered answer it is the
    /// prompt above exactly.
    /// </summary>
    public static string SystemPrompt(IConversationalCapabilityRegistry registry, IReadOnlyCollection<string>? offered)
    {
        var targets = CapabilityPromptSection.BuildRewriteTargets(registry, offered);
        return targets.Length == 0
            ? SystemPrompt(registry)
            : SystemPrompt(registry) + "\n" + targets + "\n" + RewriteTargetRules;
    }

    /// <summary>Feature 189 requirements 7 and 9.</summary>
    public const string RewriteTargetRules =
        "If the question needs a share and names none, and no answer above that needs no share fits, return the question " +
        "unchanged with confidence 0. «ارزان», «ارزنده» or «زیر ارزش» with one named share and no buyer is the valuation " +
        "gauges question; with buyers («خریدند», «در حال خرید», «بزرگان بازار», «صندوق‌ها») and no share it is a green " +
        "value buyers question: funds when the user says funds, otherwise major shareholders. With no share and no " +
        "buyer it is the all-green ranking question (Feature 190), when that answer is listed above.";

    private static QuestionRewriteProposal? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (!root.TryGetProperty("rewrittenQuestion", out var text) || text.ValueKind != JsonValueKind.String)
                return null;
            var confidence = root.TryGetProperty("confidence", out var value) && value.TryGetDecimal(out var parsed) ? parsed : 0m;
            var reason = root.TryGetProperty("reason", out var reasonValue) && reasonValue.ValueKind == JsonValueKind.String
                ? reasonValue.GetString()
                : null;
            return new QuestionRewriteProposal(text.GetString() ?? string.Empty, confidence, reason);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Feature 178 slice 2 (requirement 8): a rewrite is used only when it keeps the question's symbols.</summary>
public static class QuestionRewriteValidator
{
    public const int MaxLength = 200;

    /// <returns>Null when the rewrite may be used; otherwise the reason it is discarded.</returns>
    public static string? Reject(
        string original,
        QuestionRewriteProposal? proposal,
        SymbolPromptFacts? facts,
        SymbolCatalogSnapshot snapshot,
        CanonicalEntityResolutionOptions options,
        bool tiered,
        decimal minimumConfidence)
    {
        if (proposal is null)
            return "no_proposal";
        var rewritten = proposal.RewrittenQuestion.Trim();
        if (rewritten.Length == 0)
            return "empty";
        if (rewritten.Length > MaxLength)
            return "too_long";
        var normalizedOriginal = QueryNormalization.Normalize(original);
        var normalizedRewritten = QueryNormalization.Normalize(rewritten);
        if (string.Equals(normalizedOriginal, normalizedRewritten, StringComparison.Ordinal))
            return "unchanged";
        if (proposal.Confidence < minimumConfidence)
            return "low_confidence";

        var rewrittenIdentity = SymbolCatalogSnapshot.NormalizeIdentity(rewritten);
        foreach (var known in facts?.Known ?? [])
        {
            if (!rewrittenIdentity.Contains(SymbolCatalogSnapshot.NormalizeIdentity(known.Text), StringComparison.Ordinal) &&
                !rewrittenIdentity.Contains(SymbolCatalogSnapshot.NormalizeIdentity(known.Symbol), StringComparison.Ordinal))
                return "dropped_symbol";
        }

        var allowed = facts?.AllowedSymbols() ?? new HashSet<string>(StringComparer.Ordinal);
        var originalWords = normalizedOriginal.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(SymbolCatalogSnapshot.NormalizeIdentity)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var mention in SymbolMentionGrounder.Ground(rewritten, snapshot, options, tiered).Mentions.Where(item => item.Exact))
        {
            var identity = SymbolCatalogSnapshot.NormalizeIdentity(mention.Text);
            if (originalWords.Contains(identity) || normalizedOriginal.Contains(QueryNormalization.Normalize(mention.Text), StringComparison.Ordinal))
                continue;
            var symbol = SymbolCatalogMatcher.MatchKnown(snapshot, identity, options, tiered) is EntityResolutionResult.Resolved resolved
                ? SymbolCatalogSnapshot.NormalizeIdentity(resolved.Entity.DisplaySymbol)
                : identity;
            if (!allowed.Contains(symbol) && !allowed.Contains(identity))
                return "added_symbol";
        }

        return null;
    }
}
