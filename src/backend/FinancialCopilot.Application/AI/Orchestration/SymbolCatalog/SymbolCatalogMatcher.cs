namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Matches one mention against the symbol catalog. The one owner of company matching: exact ticker, exact
/// company name, approved alias, a unique contained name, then similarity candidates. It never picks a
/// similarity candidate itself; <see cref="SymbolCorrectionPolicy"/> decides whether one may be accepted.
/// </summary>
public static class SymbolCatalogMatcher
{
    public const string NormalizedIdentityVariant = "normalized_identity_variant";
    private const int ContainedVariantMinimumLength = 4;

    private static readonly SymbolCatalogKeyKind[] AliasKinds =
    [
        SymbolCatalogKeyKind.TseSymbol, SymbolCatalogKeyKind.CompanySymbol, SymbolCatalogKeyKind.EnTicker,
        SymbolCatalogKeyKind.CompanySymbolEnglish, SymbolCatalogKeyKind.CompanySymbolPinglish
    ];

    /// <param name="tiered">Feature 158: the first provider tier with an exact hit decides.</param>
    public static EntityResolutionResult Match(
        SymbolCatalogSnapshot snapshot,
        string? mention,
        CanonicalEntityResolutionOptions options,
        bool tiered)
    {
        var normalized = SymbolCatalogSnapshot.NormalizeIdentity(mention);
        if (string.IsNullOrWhiteSpace(normalized) || QueryNormalization.IsPresentationWord(normalized))
            return new EntityResolutionResult.Missing("CompanyOrSymbol");

        if (MatchKnown(snapshot, normalized, options, tiered) is { } known)
            return known;

        var fuzzy = snapshot.Entries
            .Select(entry => (Entry: entry, Best: BestSimilarity(normalized, entry)))
            .Where(item => item.Best.Score >= options.FuzzyCandidateThreshold)
            .OrderByDescending(item => item.Best.Score)
            .ThenBy(item => item.Entry.ProviderTier)
            .ThenBy(item => item.Entry.DisplaySymbol, StringComparer.Ordinal)
            .Take(Math.Clamp(options.MaxCandidates, 1, 10))
            .ToArray();
        return fuzzy.Length > 0
            ? new EntityResolutionResult.Ambiguous(
                fuzzy.Select(item => new EntityResolutionCandidate(
                    ToEntity(item.Entry, EntityResolutionMatchKinds.FuzzyCandidate),
                    item.Best.Score,
                    EntityResolutionMatchKinds.FuzzyCandidate,
                    item.Best.Key)).ToArray(),
                normalized)
            : new EntityResolutionResult.NotFound(normalized, TypedText(mention));
    }

    /// <summary>BUG-145: the mention as the user wrote it, normalized letters and single spaces, for the reply only.</summary>
    public static string TypedText(string? mention) => QueryNormalization.Normalize(mention);

    /// <summary>
    /// BUG-145: a mention of two to four words that is not a catalog key («اطلس نداره», «ماهانه فباهنر», «شگل نشون») is
    /// tried by its contiguous sub-phrases, longest first, against exact catalog keys only (ticker, company name,
    /// approved alias; never a contained name and never similarity). The first length with a match decides: one company
    /// is Resolved, several are Ambiguous. Null when no sub-phrase is a key.
    /// </summary>
    public static EntityResolutionResult? MatchLeftoverWords(
        SymbolCatalogSnapshot snapshot,
        string? mention,
        CanonicalEntityResolutionOptions options,
        bool tiered)
    {
        var words = QueryNormalization.Normalize(mention)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length is < 2 or > MaxLeftoverWords || words.Any(GroupWords.Contains))
            return null;

        for (var length = words.Length - 1; length >= 1; length--)
        {
            var found = new List<KindMatch>();
            for (var start = 0; start + length <= words.Length; start++)
            {
                var phrase = string.Join(' ', words.Skip(start).Take(length));
                if (QueryNormalization.IsPresentationWord(phrase) || QueryNormalization.IsEntityDistractor(phrase))
                    continue;
                var identity = SymbolCatalogSnapshot.NormalizeIdentity(phrase);
                if (identity.Length < MinimumLeftoverKeyLength)
                    continue;
                found.AddRange(tiered
                    ? ExactMatchByProviderTier(snapshot, identity)
                    : ExactMatch(snapshot.FindExact(identity)));
            }

            var distinct = found.DistinctBy(match => match.Entry.CanonicalId).ToArray();
            if (distinct.Length == 1)
                return ToResolved(distinct[0]);
            if (distinct.Length > 1)
                return ToAmbiguous(distinct, options.MaxCandidates);
        }

        return null;
    }

    /// <summary>BUG-145: a fixed rule keeps at most four company words (<c>OptionComparisonIntentRules.MaxCompanyTokens</c> and kin).</summary>
    private const int MaxLeftoverWords = 4;

    /// <summary>
    /// BUG-145: a mention about a group, not a company («گروه خودرو», «صنعت سیمان», «شاخص کل»), is never narrowed to a
    /// company whose ticker is one of its words («خودرو»); industry questions keep today's handling.
    /// </summary>
    private static readonly HashSet<string> GroupWords = new(StringComparer.Ordinal)
    {
        "گروه", "گروهی", "گروههای", "صنعت", "صنایع", "صنعتی", "همگروه", "همگروهی", "همگروهها", "بازار", "شاخص", "بورس", "فرابورس",
        "industry", "sector", "group", "index", "market"
    };

    /// <summary>BUG-145: one-letter keys are never taken from a sentence.</summary>
    private const int MinimumLeftoverKeyLength = 2;

    /// <summary>
    /// Resolved or Ambiguous when the mention equals a catalog key or is uniquely contained in one company's
    /// names; null when the catalog does not know it. No similarity matching.
    /// </summary>
    public static EntityResolutionResult? MatchKnown(
        SymbolCatalogSnapshot snapshot,
        string normalizedIdentity,
        CanonicalEntityResolutionOptions options,
        bool tiered)
    {
        var exact = tiered
            ? ExactMatchByProviderTier(snapshot, normalizedIdentity)
            : ExactMatch(snapshot.FindExact(normalizedIdentity));
        if (exact.Length == 1)
            return ToResolved(exact[0]);
        if (exact.Length > 1)
            return ToAmbiguous(exact, options.MaxCandidates);

        // Canonical names often include legal/industry prefixes while users use the stable short company name
        // (for example "چادرملو"). Treat a unique, sufficiently specific contained identity as a normalized
        // variant; never choose it when more than one canonical company shares the phrase.
        if (normalizedIdentity.Length < ContainedVariantMinimumLength)
            return null;
        var variants = snapshot.Entries
            .Where(entry => entry.Keys.Any(key => key.Normalized.Contains(normalizedIdentity, StringComparison.OrdinalIgnoreCase)))
            .Select(entry => new KindMatch(entry, NormalizedIdentityVariant))
            .ToArray();
        if (variants.Length == 1)
            return new EntityResolutionResult.Resolved(
                ToEntity(variants[0].Entry, variants[0].Kind),
                new EntityResolutionEvidence(variants[0].Kind, 0.95m));
        return variants.Length > 1 ? ToAmbiguous(variants, options.MaxCandidates) : null;
    }

    /// <summary>The first token that is exactly one company's ticker; Missing when no token is.</summary>
    public static EntityResolutionResult MatchExactTickerInText(
        SymbolCatalogSnapshot snapshot,
        string? text,
        CanonicalEntityResolutionOptions options)
    {
        var tokens = QueryNormalization.Normalize(text)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var token in tokens)
        {
            var exact = PreferCanonical(snapshot.FindExact(token)
                .Where(match => match.Key.Kind == SymbolCatalogKeyKind.Ticker)
                .Select(match => new KindMatch(match.Entry, EntityResolutionMatchKinds.ExactTicker)));
            if (exact.Length == 1)
                return ToResolved(exact[0]);
            if (exact.Length > 1)
                return ToAmbiguous(exact, options.MaxCandidates);
        }

        return new EntityResolutionResult.Missing("CompanyOrSymbol");
    }

    /// <summary>
    /// Resolves a symbol the correction policy accepted for a mistyped word. Null when the accepted symbol does
    /// not name exactly one company.
    /// </summary>
    public static EntityResolutionResult.Resolved? ResolveCorrected(
        SymbolCatalogSnapshot snapshot,
        string typedMention,
        string acceptedSymbol,
        CanonicalEntityResolutionOptions options,
        bool tiered) =>
        MatchKnown(snapshot, acceptedSymbol, options, tiered) is EntityResolutionResult.Resolved resolved &&
        EntityResolutionMatchKinds.IsExact(resolved.Evidence.MatchKind)
            ? new EntityResolutionResult.Resolved(
                resolved.Entity with { IdentityProvenance = EntityResolutionMatchKinds.TypoCorrected },
                new EntityResolutionEvidence(
                    EntityResolutionMatchKinds.TypoCorrected,
                    SymbolSimilarity.Score(SymbolCatalogSnapshot.NormalizeIdentity(typedMention), acceptedSymbol),
                    TypedMention: typedMention))
            : null;

    private static KindMatch[] ExactMatchByProviderTier(SymbolCatalogSnapshot snapshot, string normalized)
    {
        foreach (var tier in snapshot.FindExact(normalized).GroupBy(match => match.Entry.ProviderTier).OrderBy(group => group.Key))
        {
            var matches = ExactMatch(tier.ToArray());
            if (matches.Length > 0)
                return matches;
        }

        return [];
    }

    private static KindMatch[] ExactMatch(IReadOnlyCollection<SymbolCatalogKeyMatch> matches)
    {
        var exactTicker = PreferCanonical(OfKind(matches, EntityResolutionMatchKinds.ExactTicker, SymbolCatalogKeyKind.Ticker));
        if (exactTicker.Length > 0)
            return exactTicker;

        var exactCompanyName = PreferCanonical(OfKind(matches, EntityResolutionMatchKinds.ExactCompanyName, SymbolCatalogKeyKind.CompanyName));
        if (exactCompanyName.Length > 0)
            return exactCompanyName;

        return PreferCanonical(OfKind(matches, EntityResolutionMatchKinds.ApprovedAlias, AliasKinds)
            .GroupBy(item => item.Entry.CanonicalId)
            .Select(group => group.First()));
    }

    private static IEnumerable<KindMatch> OfKind(
        IEnumerable<SymbolCatalogKeyMatch> matches,
        string matchKind,
        params SymbolCatalogKeyKind[] keyKinds) =>
        matches.Where(match => keyKinds.Contains(match.Key.Kind))
            .Select(match => new KindMatch(match.Entry, matchKind));

    private static KindMatch[] PreferCanonical(IEnumerable<KindMatch> matches)
    {
        var materialized = matches.ToArray();
        var canonical = materialized.Where(item => item.Entry.IsCanonicalProvider).ToArray();
        return canonical.Length > 0 ? canonical : materialized;
    }

    private static (decimal Score, string? Key) BestSimilarity(string mention, SymbolCatalogEntry entry)
    {
        var best = (Score: 0m, Key: (string?)null);
        foreach (var key in entry.Keys)
        {
            // A key much longer or shorter than the mention cannot reach any useful similarity.
            if (Math.Abs(key.Normalized.Length - mention.Length) > Math.Max(mention.Length, key.Normalized.Length) / 2)
                continue;
            var score = SymbolSimilarity.Score(mention, key.Normalized);
            if (score > best.Score)
                best = (score, key.Normalized);
        }

        return best;
    }

    private static EntityResolutionResult.Resolved ToResolved(KindMatch match) =>
        new(ToEntity(match.Entry, match.Kind), new EntityResolutionEvidence(match.Kind, 1m));

    private static EntityResolutionResult.Ambiguous ToAmbiguous(IEnumerable<KindMatch> matches, int limit) =>
        new(matches.OrderBy(item => item.Entry.DisplaySymbol, StringComparer.Ordinal)
            .Take(Math.Clamp(limit, 1, 10))
            .Select(item => new EntityResolutionCandidate(ToEntity(item.Entry, item.Kind), 1m, item.Kind))
            .ToArray());

    private static CanonicalQueryEntity ToEntity(SymbolCatalogEntry entry, string provenance) =>
        new(entry.CanonicalId, entry.DisplaySymbol, entry.CompanyName, "Company", provenance, entry.ExternalCompanyId);

    private sealed record KindMatch(SymbolCatalogEntry Entry, string Kind);
}

public enum SymbolCorrectionDecision
{
    /// <summary>No symbol is close to the typed word.</summary>
    None,

    /// <summary>Symbols are close, but not safely enough to choose one: ask the user.</summary>
    Ask,

    /// <summary>Exactly one symbol is one easily-made typing slip away: use it and say so.</summary>
    Accept
}

public sealed record SymbolCorrectionResult(SymbolCorrectionDecision Decision, string? AcceptedSymbol, string Reason);

/// <summary>One name a typed word is compared with, and what it names (a ticker, a fund). Several names may share an owner.</summary>
public readonly record struct CorrectionName<TOwner>(TOwner Owner, string Normalized, int Tier) where TOwner : notnull;

/// <param name="Accepted">The owner to use instead of the typed word; set only for <see cref="SymbolCorrectionDecision.Accept"/>.</param>
public sealed record CorrectionDecision<TOwner>(SymbolCorrectionDecision Decision, TOwner? Accepted, string Reason) where TOwner : notnull;

/// <summary>
/// Decides whether a mistyped symbol may be replaced without asking (Feature 178, requirement 10). A wrong
/// replacement on financial data is worse than a question, so every condition must hold. The one owner of this rule:
/// BUG-100 applies the same rule to fund names through <see cref="Decide{TOwner}"/>.
/// </summary>
public static class SymbolCorrectionPolicy
{
    public const int MinimumTypedLength = 4;
    private const int NeighbourhoodEdits = 2;

    public static SymbolCorrectionResult Evaluate(
        SymbolCatalogSnapshot snapshot,
        string? typedMention,
        bool autoCorrectEnabled)
    {
        // A trading symbol is its own owner: the snapshot holds each normalized symbol once.
        var decision = Decide(
            SymbolCatalogSnapshot.NormalizeIdentity(typedMention),
            snapshot.TradingSymbols.Select(symbol => new CorrectionName<string>(symbol.Normalized, symbol.Normalized, symbol.BestTier)),
            autoCorrectEnabled);
        return new(decision.Decision, decision.Accepted, decision.Reason);
    }

    /// <summary>
    /// The rule over any names. <paramref name="typed"/> and every <see cref="CorrectionName{TOwner}.Normalized"/>
    /// must be normalized the same way (no spaces). A lower tier is preferred when several owners are one slip away.
    /// </summary>
    public static CorrectionDecision<TOwner> Decide<TOwner>(
        string typed,
        IEnumerable<CorrectionName<TOwner>> names,
        bool autoCorrectEnabled) where TOwner : notnull
    {
        if (typed.Length == 0)
            return new(SymbolCorrectionDecision.None, default, "empty");

        var neighbours = names
            .Where(name => Math.Abs(name.Normalized.Length - typed.Length) <= NeighbourhoodEdits)
            .Select(name => (Name: name, Edits: SymbolSimilarity.EditDistance(typed, name.Normalized)))
            .Where(item => item.Edits <= NeighbourhoodEdits)
            .ToArray();
        if (neighbours.Length == 0)
            return new(SymbolCorrectionDecision.None, default, "no_close_symbol");
        if (!autoCorrectEnabled)
            return new(SymbolCorrectionDecision.Ask, default, "auto_correct_disabled");
        if (typed.Length < MinimumTypedLength)
            return new(SymbolCorrectionDecision.Ask, default, "typed_word_too_short");
        if (PersianRequestWords.Contains(typed) || DeterministicCapabilityInterpreter.IsNonEntityWord(typed))
            return new(SymbolCorrectionDecision.None, default, "common_word");

        var slips = neighbours
            .Where(item => SymbolSimilarity.IsSingleConfusableEdit(typed, item.Name.Normalized))
            .ToArray();
        if (slips.Length == 0)
            return new(SymbolCorrectionDecision.Ask, default, "not_a_single_confusable_edit");
        var bestTier = slips.Min(item => item.Name.Tier);
        var preferred = slips.Where(item => item.Name.Tier == bestTier).Select(item => item.Name.Owner).Distinct().ToArray();
        if (preferred.Length != 1)
            return new(SymbolCorrectionDecision.Ask, default, "several_single_edit_symbols");

        // The margin: no other symbol of any tier may be one edit away. Symbols two edits away do not block:
        // measured on the catalog, almost every symbol has one, and a second full edit is far from one slip.
        var accepted = preferred[0];
        var comparer = EqualityComparer<TOwner>.Default;
        if (neighbours.Any(item => !comparer.Equals(item.Name.Owner, accepted) && item.Edits <= 1))
            return new(SymbolCorrectionDecision.Ask, default, "another_symbol_one_edit_away");

        return new(SymbolCorrectionDecision.Accept, accepted, "single_confusable_edit");
    }
}
