namespace FinancialCopilot.Application.AI.Orchestration;

public static class MonthlyActivityTrendIntentRules
{
    // BUG-054: long single-word symbols («بازرگام», «فرابورس») are companies; question words are filtered by vocabulary.
    private const int MaxSingleTokenSymbolCandidateLength = 12;
    private const int MaxCompoundSymbolCandidateLength = 12;

    // Feature 113 canonical aliases. Each describes the same persisted monthly sales-trend result;
    // production wording is an established alias, not a request for a new production series.
    private static readonly string[] CanonicalMonthlySalesTrendPhrases =
    [
        "روند فروش ماهانه",
        "چارت فروش ماهانه",
        "روند فروش",
        "روند تولید و فروش",
        "نمودار تولید و فروش ماهانه",
        "نمودار فروش",
        "نمودار فروش ماهانه"
    ];

    // Existing supported comparison/report phrases remain part of the same governed intent.
    private static readonly string[] SupportedTrendPhrases =
    [
        "روند تولید",
        "نمودار تولید",
        "مقایسه فروش سال جاری و سال گذشته",
        "مقایسه فروش سال جاری",
        "مقایسه سال جاری و سال قبل",
        "فروش امسال نسبت به پارسال",
        "فروش امسال نسبت به سال قبل",
        "فروش سال جاری نسبت به سال قبل",
        "فروش نسبت به میانگین ۱۲ ماهه",
        "فروش نسبت به میانگین دوازده ماهه",
        "میانگین ۱۲ ماهه فروش",
        "میانگین دوازده ماهه فروش",
        "گزارش تولید و فروش با نمودار",
        "گزارش فروش با نمودار",
        // BUG-120: the monthly activity report («گزارش فعالیت ماهانه» on Codal) is the same monthly sales result.
        "گزارش عملکرد ماهانه",
        "گزارش فعالیت ماهانه",
        "عملکرد ماهانه",
        "فعالیت ماهانه",
        "تولید و فروش نسبت به سال قبل",
        "تولید و فروش در سال جاری",
        "monthly sales trend",
        "monthly production trend",
        "sales chart",
        "production sales chart"
    ];

    private static readonly string[] UnicodeTrendPhrases =
    [
        "\u0631\u0648\u0646\u062f \u0641\u0631\u0648\u0634 \u0645\u0627\u0647\u0627\u0646\u0647",
        "\u0686\u0627\u0631\u062a \u0641\u0631\u0648\u0634 \u0645\u0627\u0647\u0627\u0646\u0647",
        "\u0631\u0648\u0646\u062f \u0641\u0631\u0648\u0634",
        "\u0631\u0648\u0646\u062f \u062a\u0648\u0644\u06cc\u062f \u0648 \u0641\u0631\u0648\u0634",
        "\u0646\u0645\u0648\u062f\u0627\u0631 \u062a\u0648\u0644\u06cc\u062f \u0648 \u0641\u0631\u0648\u0634 \u0645\u0627\u0647\u0627\u0646\u0647",
        "\u0646\u0645\u0648\u062f\u0627\u0631 \u0641\u0631\u0648\u0634",
        "\u0646\u0645\u0648\u062f\u0627\u0631 \u0641\u0631\u0648\u0634 \u0645\u0627\u0647\u0627\u0646\u0647"
    ];

    private static readonly string[] NormalizedTrendPhrases =
        CanonicalMonthlySalesTrendPhrases
            .Concat(SupportedTrendPhrases)
            .Concat(UnicodeTrendPhrases)
            .Select(NormalizeText)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    public static bool LooksLikeMonthlyActivityTrendQuery(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return false;
        // A validated product slot belongs to the product-aware V2 capability.  Do not let the
        // broad company trend phrase consume it before product resolution has run.
        if (MonthlyProductTrendIntentRules.LooksLikeMonthlyProductTrendQuery(query)) return false;
        var normalized = NormalizeText(query);
        return NormalizedTrendPhrases.Any(phrase =>
            normalized.Contains(phrase, StringComparison.OrdinalIgnoreCase));
    }

    public static string? ExtractCompanySymbol(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return null;

        var normalized = NormalizeText(query);

        // A labeled company/symbol entity is stronger evidence than nearby metric,
        // period, chart, or calculation words. Prefer that slot before scanning the
        // remaining natural-language text for ticker-like tokens.
        foreach (var marker in new[] { "\u0646\u0645\u0627\u062f", "\u0634\u0631\u06a9\u062a", "\u0633\u0647\u0645" })
        {
            var markerIndex = normalized.IndexOf(marker, StringComparison.Ordinal);
            if (markerIndex < 0) continue;
            var afterMarker = normalized[(markerIndex + marker.Length)..];
            var explicitCandidates = ExtractCandidateTokens(afterMarker);
            var explicitCandidate = SelectBestCandidate(explicitCandidates);
            if (explicitCandidate is not null) return explicitCandidate;
        }

        // Strip the matched trend phrase to reduce noise before symbol extraction.
        var matchedPhrase = NormalizedTrendPhrases
            .OrderByDescending(p => p.Length)
            .FirstOrDefault(p => normalized.Contains(p, StringComparison.OrdinalIgnoreCase));

        var stripped = matchedPhrase is null
            ? normalized
            : RemoveFirst(normalized, matchedPhrase);

        // NormalizeText maps ZWNJ to a space for phrase matching. For a symbol
        // containing a ZWNJ, preserve the original token first so it is not
        // truncated into two plausible-looking candidates.
        if (query.Contains('\u200C'))
        {
            var joinedCandidates = ExtractCandidateTokens(query);
            var joinedCandidate = SelectBestCandidate(joinedCandidates);
            if (joinedCandidate is not null) return joinedCandidate;
        }

        var candidates = ExtractCandidateTokens(stripped);
        var candidate = SelectBestCandidate(candidates);
        if (candidate is not null) return candidate;

        // Fallback to original if stripping removed too much context.
        candidates = ExtractCandidateTokens(normalized);
        candidate = SelectBestCandidate(candidates);
        if (candidate is not null) return candidate;

        return null;
    }

    public static string NormalizeText(string text) =>
        text.Trim()
            .Replace('ك', 'ک')
            .Replace('ي', 'ی')
            .Replace('‌', ' ')
            .ToLowerInvariant();

    private static string RemoveFirst(string source, string value)
    {
        var index = source.IndexOf(value, StringComparison.OrdinalIgnoreCase);
        return index < 0 ? source : source.Remove(index, value.Length);
    }

    /// <summary>
    /// Words of this route that the shared question vocabulary
    /// (<see cref="DeterministicCapabilityInterpreter.IsNonEntityWord"/>) does not hold yet. Add a general question
    /// word there, not here (BUG-105: one owner for "this word is never a company").
    /// </summary>
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "تا", "هر", "اگر", "چه", "کی", "کو", "اما", "ولی", "پس", "نه", "بله", "خیر",
        "شد", "کرد", "داد", "دارن", "دارند", "ندارد", "بگیر", "نده",
        "فقط", "اول", "آخر", "کجا", "نسبت", "دوازده"
    };

    /// <summary>
    /// BUG-105: the question vocabulary shared with the understanding step (one owner), plus this route's own words.
    /// </summary>
    private static bool IsNonCompanyWord(string token) =>
        StopWords.Contains(token) || DeterministicCapabilityInterpreter.IsNonEntityWord(token);

    private static List<string> ExtractCandidateTokens(string normalized)
    {
        var candidates = new List<string>();
        var i = 0;
        while (i < normalized.Length)
        {
            var c = normalized[i];
            var isSymbolCharacter = IsSymbolCharacter(c);
            if (isSymbolCharacter)
            {
                var start = i;
                while (i < normalized.Length && IsSymbolCharacter(normalized[i]))
                    i++;
                var len = i - start;
                var rawToken = normalized.Substring(start, len);
                var token = NormalizeSymbolToken(rawToken);
                var maxLength = ContainsJoiner(rawToken)
                    ? MaxCompoundSymbolCandidateLength
                    : MaxSingleTokenSymbolCandidateLength;
                if (token.Length >= 2 && token.Length <= maxLength && !IsNonCompanyWord(token))
                    candidates.Add(token);
            }
            else
            {
                i++;
            }
        }
        return candidates;
    }

    private static string? SelectBestCandidate(IReadOnlyList<string> candidates)
    {
        if (candidates.Count == 0)
            return null;

        // Some TSE tickers are written as two visible words, while resolver-side
        // normalization removes whitespace/ZWNJ. Preserve that two-word surface
        // form instead of truncating to the first short token, e.g. "فن افزار".
        if (candidates.Count >= 2 && candidates[0].Length <= 2)
        {
            var combinedNormalizedLength = candidates[0].Length + candidates[1].Length;
            if (combinedNormalizedLength <= MaxCompoundSymbolCandidateLength)
                return $"{candidates[0]} {candidates[1]}";
        }

        return candidates[0];
    }

    private static bool IsSymbolCharacter(char value) =>
        char.IsLetter(value)
        || value is '\u200C' or '\u200D' or '\u0640';

    private static bool ContainsJoiner(string value) =>
        value.IndexOf('\u200C') >= 0 || value.IndexOf('\u200D') >= 0 || value.IndexOf('\u0640') >= 0;

    private static string NormalizeSymbolToken(string value) =>
        value
            .Replace('ك', 'ک')
            .Replace('ي', 'ی')
            .Replace('\u200C', '\0')
            .Replace('\u200D', '\0')
            .Replace('\u0640', '\0')
            .Replace("\0", string.Empty)
            .ToLowerInvariant();
}
