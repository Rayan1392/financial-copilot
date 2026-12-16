namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 212: decides whether a message can be a bare list of tickers («نماد بجهرم و بپیوند», «فولاد، فملی و کگل»,
/// «بجهرم بپیوند»). Only the words of the message are read here; whether each word is a ticker is the resolver's job.
/// The comparison wording around the list is accepted too («مقایسه شپاکسا و شگل؟», «مقایسهٔ بین X و Y», «X و Y را
/// مقایسه کن»): the old pair comparison inside an industry is retired (change «comparison-wording», OQ-573 revised).
/// A message with any other word («بهتره», «کدوم», «صنعتش») is not a list.
/// </summary>
public static class SymbolComparisonIntentRules
{
    public const int MaxMessageLength = 80;

    /// <summary>Longest ticker, in words, tried at one position (a few tickers are written with a space).</summary>
    public const int MaxWordsPerTicker = 3;

    private const int MaxWords = 16;
    private const char SlotSeparator = '|';

    private static readonly HashSet<string> LeadingFillers = new(StringComparer.Ordinal) { "نماد", "نمادهای", "سهم", "سهمهای", "سهام" };
    private static readonly HashSet<string> PluralSuffixes = new(StringComparer.Ordinal) { "ها", "های" };
    private static readonly HashSet<string> Connectors = new(StringComparer.Ordinal) { "و", "با" };
    private static readonly HashSet<string> CompareWords = new(StringComparer.Ordinal) { "مقایسه", "مقایسهٔ", "مقایسهی", "مقایسۀ" };
    private static readonly HashSet<string> CompareVerbs = new(StringComparer.Ordinal) { "کن", "کنید", "بکن", "بکنید", "کنیم" };
    private static readonly HashSet<string> ObjectMarkers = new(StringComparer.Ordinal) { "را", "رو" };

    /// <summary>
    /// The words of the message after the leading filler, or null when the message cannot be a list. Punctuation
    /// («،», «,», «/», «-») is already a space after normalization.
    /// </summary>
    public static IReadOnlyList<string>? Words(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength)
            return null;

        var words = QueryNormalization.Normalize(message).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (!StripComparisonWording(words))
            return null;
        if (words.Count > 1 && LeadingFillers.Contains(words[0]))
        {
            words.RemoveAt(0);
            if (words.Count > 1 && PluralSuffixes.Contains(words[0]))
                words.RemoveAt(0);
        }

        return words.Count is >= 2 and <= MaxWords ? words : null;
    }

    /// <summary>
    /// Removes one comparison wording: a leading «مقایسه[ٔ/ی] (بین)» or a trailing «(را/رو) مقایسه کن». Returns false
    /// when the comparison word appears in another place, so the message is not a plain list.
    /// </summary>
    private static bool StripComparisonWording(List<string> words)
    {
        if (words.Count > 2 && CompareWords.Contains(words[0]))
        {
            words.RemoveAt(0);
            if (words.Count > 2 && words[0] == "ی")
                words.RemoveAt(0);
            if (words.Count > 2 && words[0] == "بین")
                words.RemoveAt(0);
        }
        else if (words.Count > 3 && CompareVerbs.Contains(words[^1]) && CompareWords.Contains(words[^2]))
        {
            words.RemoveRange(words.Count - 2, 2);
            if (ObjectMarkers.Contains(words[^1]))
                words.RemoveAt(words.Count - 1);
        }

        return !words.Any(CompareWords.Contains);
    }

    /// <summary>
    /// Splits the words into tickers: at each position the longest run of words (up to <see cref="MaxWordsPerTicker"/>)
    /// that <paramref name="isTicker"/> accepts, with «و»/«با» allowed only between tickers. Returns the resolved tickers
    /// in typed order without repeats, or null when any word is left over.
    /// </summary>
    public static async Task<IReadOnlyList<T>?> SplitAsync<T>(
        IReadOnlyList<string> words,
        Func<string, CancellationToken, Task<T?>> isTicker,
        Func<T, string> keyOf,
        CancellationToken cancellationToken)
        where T : class
    {
        var found = new List<T>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var position = 0;
        var expectTicker = true;
        while (position < words.Count)
        {
            if (!expectTicker && Connectors.Contains(words[position]))
            {
                position++;
                expectTicker = true;
                continue;
            }

            T? match = null;
            var length = Math.Min(MaxWordsPerTicker, words.Count - position);
            for (; length >= 1; length--)
            {
                var key = string.Concat(words.Skip(position).Take(length));
                match = await isTicker(key, cancellationToken);
                if (match is not null) break;
            }

            if (match is null)
                return null;
            if (keys.Add(keyOf(match)))
                found.Add(match);
            if (found.Count > SymbolComparisonCapability.MaxListedSymbols)
                return null;
            position += length;
            expectTicker = false;
        }

        return expectTicker ? null : found;
    }

    public static string SlotValue(IEnumerable<string> symbols) => string.Join(SlotSeparator, symbols);

    public static IReadOnlyList<string> ParseSlot(string? value) =>
        (value ?? string.Empty).Split(SlotSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static QueryInterpretation BuildInterpretation(string message, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(SymbolComparisonCapability.Code, "bare-ticker-list", QueryValueProvenance.UserExplicit);
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            "fa",
            [new CapabilityCandidate(SymbolComparisonCapability.Code, registryVersion, confidence, [evidence])],
            [],
            [],
            null,
            null,
            null,
            [],
            [],
            confidence,
            [evidence],
            registryVersion,
            InterpretationConfidencePolicy.Band(confidence));
    }
}
