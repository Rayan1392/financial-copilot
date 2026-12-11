namespace FinancialCopilot.Application.AI.Orchestration;

public sealed record CanonicalQueryEntity(
    Guid CanonicalId,
    string DisplaySymbol,
    string CompanyName,
    string EntityType,
    string IdentityProvenance,
    string? ExternalCompanyId = null);

public sealed record CanonicalQueryIndustry(
    Guid CanonicalId,
    string ExternalId,
    string DisplayName,
    string ProviderName,
    string IdentityProvenance);

public static class EntityResolutionMatchKinds
{
    public const string ExactTicker = "exact_ticker";
    public const string ExactCompanyName = "exact_company_name";
    public const string ApprovedAlias = "approved_alias";

    /// <summary>A symbol close to the typed word, offered to the user; never chosen on its own.</summary>
    public const string FuzzyCandidate = "fuzzy_candidate";

    /// <summary>Feature 178: a mistyped symbol replaced under <see cref="SymbolCorrectionPolicy"/>.</summary>
    public const string TypoCorrected = "typo_corrected";

    public static bool IsExact(string matchKind) => matchKind is ExactTicker or ExactCompanyName or ApprovedAlias;
}

/// <param name="TypedMention">Set only for <see cref="EntityResolutionMatchKinds.TypoCorrected"/>: the word as the user typed it.</param>
public sealed record EntityResolutionEvidence(
    string MatchKind,
    decimal Confidence,
    QueryValueProvenance Provenance = QueryValueProvenance.UserExplicit,
    string? TypedMention = null);

/// <param name="MatchedKey">For a similarity candidate: the normalized catalog key the typed word was compared with.</param>
public sealed record EntityResolutionCandidate(
    CanonicalQueryEntity Entity,
    decimal Confidence,
    string MatchKind,
    string? MatchedKey = null);

/// <summary>Feature 178: what a mistyped symbol was replaced with, shown to the user with the answer.</summary>
public sealed record EntityCorrection(string Typed, string Symbol, string CompanyName);

public abstract record EntityResolutionResult
{
    public sealed record Resolved(CanonicalQueryEntity Entity, EntityResolutionEvidence Evidence) : EntityResolutionResult;

    /// <param name="TypedMention">For similarity candidates: the word they are candidates for.</param>
    public sealed record Ambiguous(IReadOnlyList<EntityResolutionCandidate> Candidates, string? TypedMention = null) : EntityResolutionResult
    {
        /// <summary>True when the candidates are symbols close to a typed word, not companies sharing a name.</summary>
        public bool IsTypoCandidates =>
            TypedMention is not null && Candidates.Count > 0 &&
            Candidates.All(candidate => candidate.MatchKind == EntityResolutionMatchKinds.FuzzyCandidate);
    }

    /// <param name="NormalizedMention">The mention as matched (spaces removed); the slot value.</param>
    /// <param name="TypedMention">BUG-145: the mention as written (single spaces), for the reply only; null when unknown.</param>
    public sealed record NotFound(string NormalizedMention, string? TypedMention = null) : EntityResolutionResult
    {
        /// <summary>The words to show the user: as typed when known, never the glued identity when it had spaces.</summary>
        public string DisplayMention => string.IsNullOrWhiteSpace(TypedMention) ? NormalizedMention : TypedMention;
    }

    public sealed record Missing(string EntityType) : EntityResolutionResult;
}

public abstract record IndustryResolutionResult
{
    public sealed record Resolved(CanonicalQueryIndustry Industry, EntityResolutionEvidence Evidence) : IndustryResolutionResult;

    public sealed record Ambiguous(IReadOnlyList<CanonicalQueryIndustry> Candidates) : IndustryResolutionResult;

    public sealed record NotFound(string NormalizedMention) : IndustryResolutionResult;

    public sealed record Missing(string EntityType) : IndustryResolutionResult;
}

public interface ICanonicalQueryEntityResolver
{
    Task<EntityResolutionResult> ResolveMentionAsync(string? mention, CancellationToken cancellationToken = default);

    Task<EntityResolutionResult> ResolveExactTickerFromTextAsync(
        string? text,
        CancellationToken cancellationToken = default);

    Task<EntityResolutionResult> ResolveFromInterpretationAsync(
        QueryInterpretation interpretation,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EntityResolutionResult.Resolved>> ResolveAllFromInterpretationAsync(
        QueryInterpretation interpretation,
        CancellationToken cancellationToken = default);
}

// Feature 119 remains the canonical authority for both company and industry identity.
// Feature-specific routes may adapt these outcomes, but may not reimplement matching.
public interface ICanonicalQueryIndustryResolver
{
    Task<IndustryResolutionResult> ResolveIndustryMentionAsync(string? mention, CancellationToken cancellationToken = default);
}

public enum QuerySlotType
{
    Insight,
    Conditions,
    CompanyOrSymbol,
    CompaniesOrSymbols,
    Product,
    Metric,
    Metrics,
    Period,
    ComparisonBaseline,
    Threshold,
    StatementType,
    AuditStatus,
    RestatementStatus,
    ConsolidationScope,
    MetricSet,
    AnalysisTopic,
    DisclosureTypes,
    PublishedFrom,
    PublishedTo,
    Industry,
    IndustryGroup,
    Presentation,
    ResultLimit,
    Sort,
    NumericClues,
    SourceTitle,
    GovernedAlias
}

public static class QuerySlotSchema
{
    private static readonly IReadOnlyDictionary<string, QuerySlotType> TypesByName =
        new Dictionary<string, QuerySlotType>(StringComparer.Ordinal)
        {
            ["conditions"] = QuerySlotType.Conditions,
            ["insight"] = QuerySlotType.Insight,
            ["symbol"] = QuerySlotType.CompanyOrSymbol,
            ["symbols"] = QuerySlotType.CompaniesOrSymbols,
            ["product"] = QuerySlotType.Product,
            ["metric"] = QuerySlotType.Metric,
            ["metrics"] = QuerySlotType.Metrics,
            ["period"] = QuerySlotType.Period,
            ["comparison"] = QuerySlotType.ComparisonBaseline,
            ["threshold"] = QuerySlotType.Threshold,
            ["statementType"] = QuerySlotType.StatementType,
            ["auditStatus"] = QuerySlotType.AuditStatus,
            ["restatementStatus"] = QuerySlotType.RestatementStatus,
            ["consolidationScope"] = QuerySlotType.ConsolidationScope,
            ["metricSet"] = QuerySlotType.MetricSet,
            ["topic"] = QuerySlotType.AnalysisTopic,
            ["disclosureTypes"] = QuerySlotType.DisclosureTypes,
            ["publishedFrom"] = QuerySlotType.PublishedFrom,
            ["publishedTo"] = QuerySlotType.PublishedTo,
            ["industry"] = QuerySlotType.Industry,
            ["industryGroup"] = QuerySlotType.IndustryGroup,
            ["presentation"] = QuerySlotType.Presentation,
            ["limit"] = QuerySlotType.ResultLimit,
            ["sort"] = QuerySlotType.Sort,
            ["numericClues"] = QuerySlotType.NumericClues,
            ["sourceTitle"] = QuerySlotType.SourceTitle,
            ["governedAlias"] = QuerySlotType.GovernedAlias
        };

    private static readonly IReadOnlyDictionary<QuerySlotType, string> NamesByType =
        TypesByName.ToDictionary(item => item.Value, item => item.Key);

    public static bool TryGetType(string name, out QuerySlotType type) =>
        TypesByName.TryGetValue(name, out type);

    public static string Name(QuerySlotType type) =>
        NamesByType.TryGetValue(type, out var name) ? name : type.ToString();
}

public enum QuerySlotValidationState
{
    Valid,
    Missing,
    Ambiguous,
    Unsupported,
    Invalid
}

public sealed record ResolvedQuerySlot(
    QuerySlotType Type,
    string? Value,
    QueryValueProvenance Provenance,
    decimal Confidence,
    QuerySlotValidationState ValidationState,
    string? CapabilityCode = null,
    string? Detail = null,
    CanonicalQueryEntity? CanonicalEntity = null,
    CanonicalQueryProduct? CanonicalProduct = null);

public sealed record SlotValidationResult(
    IReadOnlyList<ResolvedQuerySlot> Slots,
    ResolvedQuerySlot? NextClarificationSlot,
    IReadOnlyList<string> UnsupportedSlots);

public interface ICapabilitySlotValidator
{
    SlotValidationResult Validate(
        string capabilityCode,
        QueryInterpretation interpretation,
        EntityResolutionResult entityResolution,
        ProductResolutionResult? productResolution = null);
}

public sealed class CapabilitySlotValidator(IConversationalCapabilityRegistry registry) : ICapabilitySlotValidator
{
    public SlotValidationResult Validate(
        string capabilityCode,
        QueryInterpretation interpretation,
        EntityResolutionResult entityResolution,
        ProductResolutionResult? productResolution = null)
    {
        var definition = registry.Find(capabilityCode)
            ?? throw new InvalidOperationException($"Unknown capability '{capabilityCode}'.");
        var slots = new List<ResolvedQuerySlot>();

        foreach (var definitionSlot in definition.RequiredSlots.Concat(definition.OptionalSlots))
        {
            if (!QuerySlotSchema.TryGetType(definitionSlot.Name, out var type))
                continue;

            slots.Add(ResolveSlot(type, definitionSlot.Required, capabilityCode, interpretation, entityResolution, productResolution));
        }

        var priority = definition.RequiredSlots
            .Select(slot => QuerySlotSchema.TryGetType(slot.Name, out var type) ? type : (QuerySlotType?)null)
            .Where(type => type is not null)
            .Select(type => slots.Single(slot => slot.Type == type))
            .FirstOrDefault(slot => slot.ValidationState is QuerySlotValidationState.Missing or QuerySlotValidationState.Ambiguous);

        return new SlotValidationResult(
            slots,
            priority,
            slots.Where(slot => slot.ValidationState == QuerySlotValidationState.Unsupported)
                .Select(slot => slot.Type.ToString()).ToArray());
    }

    private static ResolvedQuerySlot ResolveSlot(
        QuerySlotType type,
        bool required,
        string capabilityCode,
        QueryInterpretation interpretation,
        EntityResolutionResult entityResolution,
        ProductResolutionResult? productResolution) =>
        type switch
        {
            QuerySlotType.CompanyOrSymbol => entityResolution switch
            {
                EntityResolutionResult.Resolved resolved => new(type, resolved.Entity.DisplaySymbol, QueryValueProvenance.UserExplicit, resolved.Evidence.Confidence, QuerySlotValidationState.Valid, capabilityCode, CanonicalEntity: resolved.Entity),
                EntityResolutionResult.Ambiguous => new(type, null, QueryValueProvenance.UserExplicit, 0m, QuerySlotValidationState.Ambiguous, capabilityCode),
                EntityResolutionResult.NotFound notFound => new(type, notFound.NormalizedMention, QueryValueProvenance.UserExplicit, 0m, QuerySlotValidationState.Invalid, capabilityCode, "entity_not_found"),
                _ => new(type, null, QueryValueProvenance.UserExplicit, 0m, required ? QuerySlotValidationState.Missing : QuerySlotValidationState.Valid, capabilityCode)
            },
            QuerySlotType.Product => productResolution switch
            {
                ProductResolutionResult.Resolved resolved => new(type, resolved.Product.DisplayTitle, QueryValueProvenance.UserExplicit, resolved.Evidence.Confidence, QuerySlotValidationState.Valid, capabilityCode, resolved.Product.ProductKey, CanonicalProduct: resolved.Product),
                ProductResolutionResult.Ambiguous => new(type, null, QueryValueProvenance.UserExplicit, 0m, QuerySlotValidationState.Ambiguous, capabilityCode, "product_ambiguous"),
                ProductResolutionResult.NotFound notFound => new(type, notFound.NormalizedMention, QueryValueProvenance.UserExplicit, 0m, QuerySlotValidationState.Invalid, capabilityCode, "product_not_found"),
                _ => new(type, null, QueryValueProvenance.UserExplicit, 0m, required ? QuerySlotValidationState.Missing : QuerySlotValidationState.Valid, capabilityCode)
            },
            QuerySlotType.Conditions => new(type, interpretation.OriginalText, QueryValueProvenance.UserExplicit, interpretation.Confidence, QuerySlotValidationState.Valid, capabilityCode),
            QuerySlotType.Insight => new(type, null, QueryValueProvenance.UserExplicit, 0m, required ? QuerySlotValidationState.Missing : QuerySlotValidationState.Valid, capabilityCode),
            QuerySlotType.Metric when interpretation.Metrics.FirstOrDefault() is { } metric => new(type, metric.MetricCode, metric.Provenance, interpretation.Confidence, QuerySlotValidationState.Valid, capabilityCode),
            QuerySlotType.Metric => new(type, null, QueryValueProvenance.UserExplicit, 0m, required ? QuerySlotValidationState.Missing : QuerySlotValidationState.Valid, capabilityCode),
            QuerySlotType.Period when interpretation.Period is { } period => new(type,
                period.Count.HasValue ? $"{period.Value}:{period.Count.Value}" : period.Value,
                period.Provenance, interpretation.Confidence, QuerySlotValidationState.Valid, capabilityCode),
            QuerySlotType.ComparisonBaseline when interpretation.Comparison is { } comparison => new(type, comparison.Value, comparison.Provenance, interpretation.Confidence, QuerySlotValidationState.Valid, capabilityCode),
            QuerySlotType.Presentation when interpretation.Presentation is { } presentation => new(type, presentation.Kind.ToString(), presentation.Provenance, interpretation.Confidence, QuerySlotValidationState.Valid, capabilityCode),
            _ => new(type, null, QueryValueProvenance.PolicyDefaulted, 1m, required ? QuerySlotValidationState.Missing : QuerySlotValidationState.Valid, capabilityCode)
        };
}

public sealed record CanonicalEntityResolutionOptions(bool Enabled = false, int MaxCandidates = 5, decimal FuzzyCandidateThreshold = 0.72m)
{
    public CanonicalEntityResolutionOptions() : this(false, 5, 0.72m) { }

    public const string SectionName = "CanonicalEntityResolution";

    /// <summary>Feature 178: how many "did you mean" symbols a mistyped word is answered with.</summary>
    public int MaxTypoCandidates { get; init; } = 3;

    /// <summary>Feature 178: replace a mistyped symbol without asking when <see cref="SymbolCorrectionPolicy"/> accepts it.</summary>
    public bool AutoCorrectEnabled { get; init; } = true;

    /// <summary>Feature 178: age after which the symbol catalog is reloaded. 0 reloads it on every call (no caching).</summary>
    public int CatalogRefreshMinutes { get; init; } = 15;

    /// <summary>Feature 178: age after which a catalog that could not be reloaded is no longer served.</summary>
    public int CatalogMaxStaleMinutes { get; init; } = 360;

    public bool IsValid(out string? error)
    {
        error = MaxCandidates is < 1 or > 10 ? "MaxCandidates must be 1-10."
            : FuzzyCandidateThreshold is < 0.5m or > 1m ? "FuzzyCandidateThreshold must be 0.5-1."
            : MaxTypoCandidates is < 1 or > 5 ? "MaxTypoCandidates must be 1-5."
            : CatalogRefreshMinutes is < 0 or > 1440 ? "CatalogRefreshMinutes must be 0-1440."
            : CatalogMaxStaleMinutes < CatalogRefreshMinutes || CatalogMaxStaleMinutes > 10080
                ? "CatalogMaxStaleMinutes must be between CatalogRefreshMinutes and 10080."
            : null;
        return error is null;
    }
}

public interface ICanonicalCompanyRouteAdapter
{
    Task<EntityResolutionResult?> ResolveForRouteAsync(
        string capabilityCode,
        QueryInterpretation interpretation,
        CancellationToken cancellationToken = default);
}

public sealed class CanonicalCompanyRouteAdapter(
    ICanonicalQueryEntityResolver resolver,
    CanonicalEntityResolutionOptions options) : ICanonicalCompanyRouteAdapter
{
    public async Task<EntityResolutionResult?> ResolveForRouteAsync(
        string capabilityCode,
        QueryInterpretation interpretation,
        CancellationToken cancellationToken = default)
    {
        if (!options.Enabled)
            return null;

        return await resolver.ResolveFromInterpretationAsync(interpretation, cancellationToken);
    }
}

public static class EntityResolutionOutcomeMapper
{
    public static DialogueOutcomeResult ToOutcome(string message, EntityResolutionResult result, bool resolvedHasData = true) =>
        result switch
        {
            EntityResolutionResult.Missing => new(
                DialogueOutcome.ClarificationNeeded,
                DialogueOutcomeReasonCodes.RequiredInputMissing,
                AiDialogueOutcomePolicy.DetectReplyLanguage(message), null, false),
            EntityResolutionResult.Ambiguous => new(
                DialogueOutcome.DisambiguationNeeded,
                DialogueOutcomeReasonCodes.EntityAmbiguous,
                AiDialogueOutcomePolicy.DetectReplyLanguage(message), null, false),
            EntityResolutionResult.NotFound => new(
                DialogueOutcome.ClarificationNeeded,
                DialogueOutcomeReasonCodes.EntityNotFound,
                AiDialogueOutcomePolicy.DetectReplyLanguage(message), null, false),
            EntityResolutionResult.Resolved when !resolvedHasData => new(
                DialogueOutcome.NoData,
                DialogueOutcomeReasonCodes.SupportedButNoRows,
                AiDialogueOutcomePolicy.DetectReplyLanguage(message), null, false),
            _ => new(DialogueOutcome.Answered, DialogueOutcomeReasonCodes.None, AiDialogueOutcomePolicy.DetectReplyLanguage(message), null, false)
        };
}
