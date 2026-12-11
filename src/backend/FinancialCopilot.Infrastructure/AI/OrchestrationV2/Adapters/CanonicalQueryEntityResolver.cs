using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;

public sealed class CanonicalQueryEntityResolver(
    FinancialIngestionDbContext dbContext,
    IOptions<CanonicalEntityResolutionOptions> options,
    Feature154RoutingScope? routingScope = null,
    ISymbolCatalog? symbolCatalog = null) : ICanonicalQueryEntityResolver, ICanonicalQueryIndustryResolver
{
    private readonly Feature154RoutingScope _scope = routingScope ?? Feature154RoutingScope.V2;

    public async Task<IndustryResolutionResult> ResolveIndustryMentionAsync(string? mention, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeIdentity(mention);
        if (string.IsNullOrWhiteSpace(normalized) || QueryNormalization.IsPresentationWord(normalized))
            return new IndustryResolutionResult.Missing("Industry");

        var industries = await dbContext.Industries.AsNoTracking()
            .Where(row => row.ProviderName == "NoavaranCurrentApi")
            .ToArrayAsync(cancellationToken);
        var exact = industries.Where(row =>
                string.Equals(NormalizeIdentity(row.ExternalId), normalized, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(NormalizeIdentity(row.Name), normalized, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (exact.Length == 1)
            return new IndustryResolutionResult.Resolved(
                new CanonicalQueryIndustry(exact[0].Id, exact[0].ExternalId, exact[0].Name, exact[0].ProviderName, "canonical_industry"),
                new EntityResolutionEvidence("exact_industry", 1m));
        if (exact.Length > 1)
            return new IndustryResolutionResult.Ambiguous(exact
                .Take(Math.Clamp(options.Value.MaxCandidates, 1, 10))
                .Select(row => new CanonicalQueryIndustry(row.Id, row.ExternalId, row.Name, row.ProviderName, "canonical_industry"))
                .ToArray());

        var contained = industries.Where(row =>
                NormalizeIdentity(row.Name).Contains(normalized, StringComparison.OrdinalIgnoreCase) ||
                normalized.Contains(NormalizeIdentity(row.Name), StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (contained.Length == 1)
            return new IndustryResolutionResult.Resolved(
                new CanonicalQueryIndustry(contained[0].Id, contained[0].ExternalId, contained[0].Name, contained[0].ProviderName, "canonical_industry_variant"),
                new EntityResolutionEvidence("canonical_industry_variant", 0.95m));
        if (contained.Length > 1)
            return new IndustryResolutionResult.Ambiguous(contained
                .Take(Math.Clamp(options.Value.MaxCandidates, 1, 10))
                .Select(row => new CanonicalQueryIndustry(row.Id, row.ExternalId, row.Name, row.ProviderName, "canonical_industry_variant"))
                .ToArray());

        return new IndustryResolutionResult.NotFound(normalized);
    }

    public async Task<EntityResolutionResult> ResolveMentionAsync(string? mention, CancellationToken cancellationToken = default) =>
        SymbolCatalogMatcher.Match(await SnapshotAsync(cancellationToken), mention, options.Value, _scope.IsActive);

    public async Task<EntityResolutionResult> ResolveFromInterpretationAsync(
        QueryInterpretation interpretation,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await SnapshotAsync(cancellationToken);
        var mentions = interpretation.EntityMentions
            .Where(mention => !QueryNormalization.IsPresentationWord(mention.Text) &&
                !string.Equals(mention.EntityType, "product", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(mention.Scope, "product", StringComparison.OrdinalIgnoreCase))
            .OrderBy(mention => mention.Start)
            .ToArray();
        EntityResolutionResult.Ambiguous? bestAmbiguity = null;
        foreach (var text in ContiguousPhrases(mentions)
                     .Concat(mentions.OrderByDescending(mention => mention.Length).Select(mention => mention.Text)))
        {
            var result = SymbolCatalogMatcher.Match(snapshot, text, options.Value, _scope.IsActive);
            if (result is EntityResolutionResult.Resolved)
                return result;
            if (result is EntityResolutionResult.Ambiguous ambiguous && IsBetter(ambiguous, bestAmbiguity))
                bestAmbiguity = ambiguous;
        }

        // BUG-145: a fixed rule keeps every unknown word next to the company («اطلس نداره», «شگل نشون»). Before any
        // typo handling, try the words of each multi-word mention against exact catalog keys.
        EntityResolutionResult.Ambiguous? leftoverAmbiguity = null;
        foreach (var mention in mentions.Where(mention => mention.Text.Contains(' ', StringComparison.Ordinal)))
        {
            var leftover = SymbolCatalogMatcher.MatchLeftoverWords(snapshot, mention.Text, options.Value, _scope.IsActive);
            if (leftover is EntityResolutionResult.Resolved)
                return leftover;
            if (leftover is EntityResolutionResult.Ambiguous ambiguous)
                leftoverAmbiguity ??= ambiguous;
        }

        if (leftoverAmbiguity is not null && (bestAmbiguity is null || bestAmbiguity.IsTypoCandidates))
            return leftoverAmbiguity;

        // Feature 178: no mention is a known company. A single word that is one easily-made typing slip away
        // from exactly one trading symbol is taken as that symbol; anything less certain stays a question.
        var corrected = mentions
            .Where(mention => !mention.Text.Contains(' ', StringComparison.Ordinal))
            .Select(mention => (Mention: mention, Decision: SymbolCorrectionPolicy.Evaluate(snapshot, mention.Text, options.Value.AutoCorrectEnabled)))
            .Where(item => item.Decision.Decision == SymbolCorrectionDecision.Accept)
            .Select(item => SymbolCatalogMatcher.ResolveCorrected(
                snapshot, item.Mention.Text, item.Decision.AcceptedSymbol!, options.Value, _scope.IsActive))
            .Where(result => result is not null)
            .DistinctBy(result => result!.Entity.CanonicalId)
            .ToArray();
        if (corrected.Length == 1)
            return corrected[0]!;

        if (bestAmbiguity is not null)
            return bestAmbiguity.IsTypoCandidates
                ? bestAmbiguity with { Candidates = bestAmbiguity.Candidates.Take(Math.Clamp(options.Value.MaxTypoCandidates, 1, 5)).ToArray() }
                : bestAmbiguity;

        // The word reported as not found is a company mention when there is one, never the product of the question.
        return interpretation.EntityMentions.Count == 0
            ? new EntityResolutionResult.Missing("CompanyOrSymbol")
            : NotFoundFor((mentions.FirstOrDefault() ?? interpretation.EntityMentions[0]).Text);
    }

    public async Task<EntityResolutionResult> ResolveExactTickerFromTextAsync(
        string? text,
        CancellationToken cancellationToken = default) =>
        SymbolCatalogMatcher.MatchExactTickerInText(await SnapshotAsync(cancellationToken), text, options.Value);

    public async Task<IReadOnlyList<EntityResolutionResult.Resolved>> ResolveAllFromInterpretationAsync(
        QueryInterpretation interpretation,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await SnapshotAsync(cancellationToken);
        var mentions = interpretation.EntityMentions
            .Where(mention => !QueryNormalization.IsEntityDistractor(mention.Text) &&
                !string.Equals(mention.EntityType, "product", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(mention.Scope, "product", StringComparison.OrdinalIgnoreCase))
            .OrderBy(mention => mention.Start)
            .ToArray();
        var resolved = new List<(int Position, EntityResolutionResult.Resolved Result)>();

        foreach (var mention in mentions)
        {
            if (SymbolCatalogMatcher.Match(snapshot, mention.Text, options.Value, _scope.IsActive) is EntityResolutionResult.Resolved match)
                resolved.Add((mention.Start, match));
        }

        foreach (var phrase in ContiguousPhrases(mentions))
        {
            if (SymbolCatalogMatcher.Match(snapshot, phrase, options.Value, _scope.IsActive) is not EntityResolutionResult.Resolved match)
                continue;
            var position = interpretation.NormalizedText.IndexOf(
                QueryNormalization.Normalize(phrase),
                StringComparison.OrdinalIgnoreCase);
            resolved.Add((position < 0 ? int.MaxValue : position, match));
        }

        return resolved
            .OrderBy(item => item.Position)
            .GroupBy(item => item.Result.Entity.CanonicalId)
            .Select(group => group.First().Result)
            .Take(10)
            .ToArray();
    }

    /// <summary>
    /// The companies to match against: the cached catalog in the running application; a direct read of the
    /// table when no catalog is supplied (a resolver built by hand, as tests do).
    /// </summary>
    private async ValueTask<SymbolCatalogSnapshot> SnapshotAsync(CancellationToken cancellationToken) =>
        symbolCatalog is not null
            ? await symbolCatalog.GetSnapshotAsync(cancellationToken)
            : new SymbolCatalogSnapshot(
                (await dbContext.Companies.AsNoTracking().ToArrayAsync(cancellationToken)).Select(SymbolCatalogCompanyMapper.FromRow),
                DateTimeOffset.UtcNow);

    /// <summary>Companies sharing a name outrank similarity candidates; among candidates the closest symbol wins.</summary>
    private static bool IsBetter(EntityResolutionResult.Ambiguous candidate, EntityResolutionResult.Ambiguous? current) =>
        current is null ||
        !candidate.IsTypoCandidates && current.IsTypoCandidates ||
        candidate.IsTypoCandidates == current.IsTypoCandidates &&
        candidate.Candidates.Max(item => item.Confidence) > current.Candidates.Max(item => item.Confidence);

    private static IEnumerable<string> ContiguousPhrases(IReadOnlyList<EntityMention> mentions)
    {
        for (var length = Math.Min(4, mentions.Count); length >= 2; length--)
        for (var start = 0; start + length <= mentions.Count; start++)
        {
            var window = mentions.Skip(start).Take(length).ToArray();
            var contiguous = window.Zip(window.Skip(1), (left, right) =>
                    right.Start - (left.Start + left.Length) <= 2)
                .All(value => value);
            if (contiguous) yield return string.Join(' ', window.Select(item => item.Text));
        }
    }

    private static EntityResolutionResult.NotFound NotFoundFor(string text) =>
        new(NormalizeIdentity(text), SymbolCatalogMatcher.TypedText(text));

    private static string NormalizeIdentity(string? value) =>
        QueryNormalization.Normalize(value).Replace(" ", string.Empty, StringComparison.Ordinal);
}
