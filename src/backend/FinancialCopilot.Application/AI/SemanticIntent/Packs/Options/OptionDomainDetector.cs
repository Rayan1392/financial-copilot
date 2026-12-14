using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;

/// <summary>
/// Feature 196 design §3.1–3.2: whether a message is an option question (entry 1a) and whether it needs more than a
/// fixed rule (complexity signal). Deterministic and cheap; word tables live here, thresholds in options.
/// </summary>
public static class OptionDomainDetector
{
    /// <summary>The longest message the fixed option rules accept (Feature 168); a longer one is complex.</summary>
    public const int GateMessageLength = 100;

    public const int FollowUpMaxLength = 160;

    private static readonly HashSet<string> StandaloneOptionWords = new(StringComparer.Ordinal)
    {
        "آپشن", "اپشن", "آپشنهای", "اپشنهای", "آپشنها", "اپشنها", "کال", "کالها", "پوت", "پوتها", "کاورد", "کاوردکال",
        "اختیارهای", "اختیارخرید", "اختیارفروش", "option", "options", "put", "puts", "calls", "covered"
    };

    private static readonly HashSet<string> OptionNextWords = new(StringComparer.Ordinal)
    {
        "خرید", "فروش", "معامله", "خریدی", "فروشی", "معاملهی", "معاملات"
    };

    /// <summary>«کدام اختیار»، «زنجیره اختیار»: in a market question the word before makes «اختیار» an option.</summary>
    private static readonly HashSet<string> OptionPreviousWords = new(StringComparer.Ordinal)
    {
        "خرید", "فروش", "قرارداد", "قراردادهای", "کدام", "کدوم", "کدامیک", "زنجیره", "زنجیرهی", "جدول", "لیست", "فهرست"
    };

    /// <summary>Words after a number that make it a count, not money («۱ میلیون و ۹۰۰ هزار سهم»).</summary>
    private static readonly HashSet<string> CountUnits = new(StringComparer.Ordinal)
    {
        "سهم", "برگه", "قرارداد", "قراردادی", "واحد", "عدد", "تا", "share", "shares", "contracts"
    };

    private static readonly HashSet<string> CurrencyWords = new(StringComparer.Ordinal)
    {
        "تومان", "تومن", "ریال", "تومانی", "ریالی", "همت", "سرمایه", "بودجه", "بودجهی", "پول"
    };

    /// <summary>«در اختیار دارم»: the everyday word, not an option.</summary>
    private static readonly HashSet<string> EverydayAfter = new(StringComparer.Ordinal)
    {
        "دارم", "داریم", "دارد", "داره", "دارند", "گذاشتم", "بگذارم", "بذارم", "کامل", "تام", "داشتن", "شما", "من"
    };

    private static readonly HashSet<string> OptionTerms = new(StringComparer.Ordinal)
    {
        "هج", "هجینگ", "hedge", "hedging", "دلتا", "دلتای", "گاما", "تتا", "وگا", "یونانی", "یونانیها", "greeks", "delta",
        "سربسر", "breakeven"
    };

    /// <summary>
    /// «میخوام بیمه کنم» (prod question 2026-12-09): insuring a holding is a hedge. «بیمه» alone is also an industry
    /// («سهام بیمه»، «بیمه البرز»), so it counts only before a verb of doing or with a possessive ending.
    /// </summary>
    private static readonly HashSet<string> InsureVerbs = new(StringComparer.Ordinal)
    {
        "کنم", "کنیم", "کنید", "کن", "کرد", "کردن", "کردم", "کنه", "کند", "بکنم", "بکنیم", "شود", "شه", "بشه", "بشود", "میکنم",
        "میشه", "میشود"
    };

    private static readonly HashSet<string> InsureWithEnding = new(StringComparer.Ordinal)
    {
        "بیمهاش", "بیمهش", "بیمهشون", "بیمهشان", "بیمهکنم", "بیمهکردن"
    };

    private static readonly HashSet<string> NotContractPrefixes = new(StringComparer.Ordinal)
    {
        "سال", "ماه", "فصل", "دوره", "سری", "نسخه", "فاز", "q", "fy", "v"
    };

    private static readonly HashSet<string> FollowUpCues = new(StringComparer.Ordinal)
    {
        "حالا", "همین", "همان", "بعدی", "اگر", "اگه", "بقیه", "فرض", "سررسید", "جای", "بجای", "عوض", "همینو", "همینرو"
    };

    private static readonly HashSet<string> MoneyWords = new(StringComparer.Ordinal)
    {
        "میلیارد", "ملیارد", "میلیون", "ملیون", "تومان", "تومن", "ریال", "تومانی", "ریالی", "همت", "سرمایه", "بودجه", "بودجهی", "پول"
    };

    private static readonly HashSet<string> DecisionWords = new(StringComparer.Ordinal)
    {
        "کدام", "کدوم", "کدامیک", "پیشنهاد", "پیشنهادی", "مناسب", "مناسبتر", "مناسبترین", "بهترین", "بهتر", "بخرم", "بفروشم",
        "بخریم", "بفروشیم", "بخرم؟", "انتخاب", "توصیه", "چندتا", "چند", "which", "best", "suggest", "recommend"
    };

    private static readonly HashSet<string> RiskWords = new(StringComparer.Ordinal)
    {
        "ریسکپذیری", "پذیری", "تحمل", "حداکثر", "زیان", "ضرر", "risk"
    };

    private static readonly HashSet<string> MoveWords = new(StringComparer.Ordinal)
    {
        "رشد", "افت", "برسد", "برسه", "ریزش", "افزایش", "کاهش", "اگر", "اگه", "صعود", "نزول"
    };

    private static readonly (string Group, string[] Words)[] CapabilityGroups =
    [
        ("chain", ["زنجیره", "جدول", "لیست"]),
        ("scenario", ["سود", "زیان", "سناریو", "برسد", "اگر"]),
        ("hedge", ["پوشش", "هج", "بیمه", "محافظت"]),
        ("covered", ["کاورد", "کاوردکال"]),
        ("volatility", ["نوسان", "iv", "hv"]),
        ("screen", ["فیلتر", "غربال", "بالای", "زیر"]),
        ("valuation", ["ارزان", "گران", "ارزانتر", "نظری", "بلک"]),
        ("selection", ["کدام", "کدوم", "پیشنهاد", "مناسب", "بهترین"]),
        ("sizing", ["چند", "چندتا", "تعداد"]),
        ("exercise", ["اعمال"])
    ];

    public static IReadOnlyList<string> Tokens(string? message) =>
        IntentEvidence.Normalize(message).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>A contract symbol («ضهرم9012»): letters then digits; common period words («سال1403») are not.</summary>
    public static bool IsContractToken(string token)
    {
        if (!OptionAnalyticsIntentRules.IsContractLike(token))
            return false;
        var letters = new string(token.TakeWhile(char.IsLetter).ToArray());
        var digits = token.Length - letters.Length;
        return !NotContractPrefixes.Contains(letters) && letters.Length >= 2 && digits is >= 3 and <= 6;
    }

    public static bool HasOptionWord(IReadOnlyList<string> tokens)
    {
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            if (StandaloneOptionWords.Contains(token))
                return true;
            if (token is not ("اختیار" or "اختیارات"))
                continue;
            var next = index + 1 < tokens.Count ? tokens[index + 1] : null;
            var previous = index > 0 ? tokens[index - 1] : null;
            // «در اختیار دارم» is the everyday phrase; «در اختیار خرید اهرم» (BUG-140) is an option.
            if (next is not null && EverydayAfter.Contains(next) ||
                previous == "در" && (next is null || !OptionNextWords.Contains(next)))
                continue;
            if (next is not null && OptionNextWords.Contains(next) || previous is not null && OptionPreviousWords.Contains(previous))
                return true;
        }

        return tokens.Count > 1 && tokens.Zip(tokens.Skip(1)).Any(pair =>
            pair.First is "call" or "put" && pair.Second is "option" or "options");
    }

    public static IntentDetection Detect(IntentTurnContext turn)
    {
        var tokens = Tokens(turn.Message);
        var signals = new List<string>();
        if (HasOptionWord(tokens)) signals.Add("option_word");
        if (tokens.Any(IsContractToken)) signals.Add("contract");
        if (tokens.Any(OptionTerms.Contains) || HasPair(tokens, "پوشش", "ریسک") || HasPair(tokens, "نوسان", "ضمنی") ||
            HasPair(tokens, "اعمال", "فیزیکی") || HasPair(tokens, "اعمال", "اختیار") || IsInsuring(tokens) ||
            tokens.Contains("سررسید") && (tokens.Contains("اعمال") || tokens.Any(token => token.StartsWith("قرارداد", StringComparison.Ordinal))))
            signals.Add("option_term");

        var entry = IntentEntry.Detector;
        // Inside an option task a short message with a follow-up cue, an amount or a percentage continues it.
        var followUp = IsOptionCapability(turn.ActiveCapability) && turn.Message.Length <= FollowUpMaxLength &&
                       (tokens.Any(FollowUpCues.Contains) || tokens.Any(MoneyWords.Contains) ||
                        tokens.Any(token => token is "درصد" or "درصدی" or "%") || turn.Message.Contains('٪'));
        if (signals.Count == 0 && followUp)
        {
            signals.Add("follow_up");
            entry = IntentEntry.FollowUp;
        }

        if (turn.Handover)
        {
            signals.Add("handover");
            entry = IntentEntry.Handover;
        }

        if (signals.Count == 0)
            return IntentDetection.None;

        var complex = Complexity(turn.Message, tokens, entry == IntentEntry.FollowUp, signals);
        return new IntentDetection(true, complex, entry, signals);
    }

    /// <summary>«بیمه کنم»، «بیمه‌اش کنم»: insuring a position, not the insurance industry.</summary>
    public static bool IsInsuring(IReadOnlyList<string> tokens)
    {
        for (var index = 0; index < tokens.Count; index++)
        {
            if (InsureWithEnding.Contains(tokens[index]))
                return true;
            if (tokens[index] is not ("بیمه" or "بیمهی") || index + 1 >= tokens.Count)
                continue;
            // «بیمه‌اش کنم» splits at the zero-width joiner: «بیمه اش کنم».
            var next = tokens[index + 1] is "اش" or "ش" or "شون" or "شان" && index + 2 < tokens.Count ? tokens[index + 2] : tokens[index + 1];
            if (InsureVerbs.Contains(next))
                return true;
        }

        return false;
    }

    /// <summary>Design §3.2. Any signal sends the question to the extractor even when a fixed rule matched.</summary>
    private static bool Complexity(string message, IReadOnlyList<string> tokens, bool followUp, List<string> signals)
    {
        var before = signals.Count;
        if (HasMoney(tokens)) signals.Add("money");
        if (tokens.Any(token => token is "درصد" or "%" or "درصدی" or "percent") || message.Contains('٪') || message.Contains('%'))
            signals.Add("percent");
        // BUG-151: «اختیار خرید بگیرم» states a decision the fixed rules cannot read; the model reads it (no fast path).
        if (tokens.Any(DecisionWords.Contains) || OptionTradeVerbs.Any(tokens)) signals.Add("decision");
        if (tokens.Any(RiskWords.Contains)) signals.Add("risk");
        if (tokens.Any(MoveWords.Contains)) signals.Add("move");
        if (CapabilityGroups.Count(group => group.Words.Any(tokens.Contains)) >= 2) signals.Add("several_capabilities");
        if (message.Length > GateMessageLength) signals.Add("long");
        if (followUp && (tokens.Any(token => token.Any(char.IsAsciiDigit)) || tokens.Any(IntentValueParsers.JalaliMonths.ContainsKey) ||
                         tokens.Contains("بعدی") || tokens.Contains("بقیه")))
            signals.Add("follow_up_change");
        return signals.Count > before;
    }

    /// <summary>A currency or budget word, or a scaled number that is not a count of shares or contracts.</summary>
    private static bool HasMoney(IReadOnlyList<string> tokens)
    {
        if (tokens.Any(CurrencyWords.Contains))
            return true;
        var values = IntentValueParsers.Tokens(string.Join(' ', tokens));
        return IntentValueParsers.NumberPhrases(values).Any(phrase =>
            values.Skip(phrase.Start).Take(phrase.End - phrase.Start).Any(MoneyWords.Contains) &&
            !(phrase.End < values.Count && CountUnits.Contains(values[phrase.End])));
    }

    public static bool IsOptionCapability(string? code) =>
        OptionAnalyticsCapability.IsAnalyticsCode(code) || code == OptionComparisonCapability.Code || code == OptionsDomainHandover.Code ||
        code == OptionsDomainHandover.SelectionCode;

    private static bool HasPair(IReadOnlyList<string> tokens, string first, string second) =>
        tokens.Zip(tokens.Skip(1)).Any(pair => pair.First == first && pair.Second.StartsWith(second, StringComparison.Ordinal));
}
