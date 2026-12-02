namespace FinancialCopilot.Application.AI.Orchestration;

/// <param name="Text">The mention as normalized words separated by one space.</param>
/// <param name="Exact">True when the catalog knows it; false when it is only close to a trading symbol.</param>
public sealed record GroundedCompanyMention(string Text, int Start, int Length, bool Exact);

/// <summary>The company mentions of one message, found by comparing it with the symbol catalog.</summary>
public sealed record SymbolGrounding(IReadOnlyList<GroundedCompanyMention> Mentions)
{
    public static readonly SymbolGrounding None = new([]);

    public bool HasExactCompany => Mentions.Any(mention => mention.Exact);

    /// <summary>
    /// The phrases to treat as "the company" when a rule assigns the words of a sentence to slots: the known
    /// companies when the message names any, otherwise the words that look like a mistyped symbol.
    /// </summary>
    public IReadOnlyList<string> CompanyPhrases =>
        (HasExactCompany ? Mentions.Where(mention => mention.Exact) : Mentions)
        .Select(mention => mention.Text)
        .ToArray();
}

/// <summary>
/// Finds company mentions by what they are (Feature 178, requirements 4 and 5): a word, or a phrase of two to
/// four words, that the catalog knows. Position in the sentence plays no part.
/// </summary>
public static class SymbolMentionGrounder
{
    private const int MaximumPhraseWords = 4;
    private const int MaximumMentions = 10;

    public static SymbolGrounding Ground(
        string? message,
        SymbolCatalogSnapshot snapshot,
        CanonicalEntityResolutionOptions options,
        bool tiered)
    {
        var normalized = QueryNormalization.Normalize(message);
        if (normalized.Length == 0 || snapshot.Entries.Count == 0)
            return SymbolGrounding.None;

        var words = Tokenize(normalized);
        var candidate = words.Select(word => DeterministicCapabilityInterpreter.IsEntityCandidateToken(word.Text)).ToArray();
        var taken = new bool[words.Count];
        var mentions = new List<GroundedCompanyMention>();

        // Longest phrase first, so «فولاد خوزستان» is one company and not the ticker «فولاد» plus a stray word.
        for (var length = Math.Min(MaximumPhraseWords, words.Count); length >= 1 && mentions.Count < MaximumMentions; length--)
        for (var start = 0; start + length <= words.Count && mentions.Count < MaximumMentions; start++)
        {
            var end = start + length - 1;
            if (!candidate[start] || !candidate[end] || Enumerable.Range(start, length).Any(index => taken[index]))
                continue;
            var identity = string.Concat(words.Skip(start).Take(length).Select(word => word.Text));
            if (snapshot.FindExact(identity).Count == 0) continue;

            for (var index = start; index <= end; index++) taken[index] = true;
            mentions.Add(new GroundedCompanyMention(
                string.Join(' ', words.Skip(start).Take(length).Select(word => word.Text)),
                words[start].Start,
                words[end].Start + words[end].Text.Length - words[start].Start,
                Exact: true));
        }

        // A short company name the catalog holds inside one longer name («چادرملو»). Weaker than a full key, so
        // it counts only when the message has no full key: a product word can also sit inside a company name.
        if (mentions.Count == 0)
        {
            for (var index = 0; index < words.Count && mentions.Count < MaximumMentions; index++)
            {
                if (candidate[index] &&
                    SymbolCatalogMatcher.MatchKnown(snapshot, words[index].Text, options, tiered) is EntityResolutionResult.Resolved)
                    mentions.Add(new GroundedCompanyMention(words[index].Text, words[index].Start, words[index].Text.Length, Exact: true));
            }
        }

        if (mentions.Count == 0)
        {
            for (var index = 0; index < words.Count && mentions.Count < MaximumMentions; index++)
            {
                if (!candidate[index] || words[index].Text.Length < SymbolCorrectionPolicy.MinimumTypedLength)
                    continue;
                if (SymbolCorrectionPolicy.Evaluate(snapshot, words[index].Text, options.AutoCorrectEnabled).Decision
                    == SymbolCorrectionDecision.None)
                    continue;
                if (!IsCloseToTradingSymbol(snapshot, words[index].Text, options.FuzzyCandidateThreshold))
                    continue;
                mentions.Add(new GroundedCompanyMention(words[index].Text, words[index].Start, words[index].Text.Length, Exact: false));
            }
        }

        return mentions.Count == 0
            ? SymbolGrounding.None
            : new SymbolGrounding(mentions.OrderBy(mention => mention.Start).ToArray());
    }

    private static bool IsCloseToTradingSymbol(SymbolCatalogSnapshot snapshot, string word, decimal threshold) =>
        snapshot.TradingSymbols.Any(symbol =>
            Math.Abs(symbol.Normalized.Length - word.Length) <= 2 &&
            SymbolSimilarity.Score(word, symbol.Normalized) >= threshold);

    private static IReadOnlyList<(string Text, int Start)> Tokenize(string normalized)
    {
        var words = new List<(string, int)>();
        var position = 0;
        foreach (var word in normalized.Split(' '))
        {
            if (word.Length > 0) words.Add((word, position));
            position += word.Length + 1;
        }

        return words;
    }
}
