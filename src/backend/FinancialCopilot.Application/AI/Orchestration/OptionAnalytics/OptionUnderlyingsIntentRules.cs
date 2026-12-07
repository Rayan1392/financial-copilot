using FinancialCopilot.Application.FinancialData.Options.Analytics;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 188 part A: questions about which symbols have listed options. Two forms:
/// <list type="bullet">
/// <item>the list: an option phrase with a list or possession word and no symbol («نمادهای دارای اختیار فروش»،
/// «کدام سهم‌ها اختیار معامله دارند؟»، «فهرست نمادهای آپشن‌دار»);</item>
/// <item>one symbol: a symbol, an option phrase and a possession verb («آیا شگل اختیار فروش دارد؟»، «اخابر آپشن داره؟»).</item>
/// </list>
/// Advice, alert and screen wordings, numbers and contract symbols are left to their own routes; «اختیار فروش اخابر»
/// (no possession or list word) stays with Feature 168.
/// </summary>
public static class OptionUnderlyingsIntentRules
{
    public const int MaxMessageLength = 100;
    private const int MaxSymbolTokens = 3;

    private static readonly HashSet<string> OptionWords = new(StringComparer.Ordinal)
    {
        "اختیار", "اختیارهای", "اختیارات", "آپشن", "اپشن", "آپشنهای", "اپشنهای", "option", "options", "آپشندار", "اپشندار"
    };

    private static readonly HashSet<string> CallWords = new(StringComparer.Ordinal) { "خرید", "call", "calls", "کال" };
    private static readonly HashSet<string> PutWords = new(StringComparer.Ordinal) { "فروش", "put", "puts", "پوت" };

    /// <summary>«معامله» completes «اختیار معامله» (either side).</summary>
    private static readonly HashSet<string> AnySideWords = new(StringComparer.Ordinal) { "معامله", "معاملهی" };

    /// <summary>Possession verbs: «دارد»، «داره»، «دارند»، «دارن»، «has».</summary>
    private static readonly HashSet<string> PossessionWords = new(StringComparer.Ordinal)
    {
        "دارد", "داره", "دارند", "دارن", "دارند؟", "دارای", "has", "have", "with", "دار"
    };

    /// <summary>List words: the question is about the market, not one symbol.</summary>
    private static readonly HashSet<string> ListWords = new(StringComparer.Ordinal)
    {
        "نمادهای", "نمادها", "نمادهایی", "سهمهای", "سهمها", "سهمهایی", "سهامی", "شرکتهای", "شرکتها", "کدام", "کدوم", "کدامیک",
        "چه", "چی", "فهرست", "لیست", "list", "which", "symbols", "stocks", "همه", "تمام", "پایههای", "داراییهای", "نماد", "سهم",
        "سهام", "پایه", "ها", "های", "هایی", "underlyings", "underlying"
    };

    /// <summary>Words that carry no meaning here.</summary>
    private static readonly HashSet<string> Fillers = new(StringComparer.Ordinal)
    {
        "آیا", "ایا", "را", "رو", "به", "از", "در", "برای", "بده", "بدهید", "بگو", "بگید", "نشان", "نمایش", "ببینم", "میخواهم",
        "میخوام", "لطفا", "لطفاً", "please", "show", "me", "the", "of", "do", "does", "هست", "است", "هستند", "ی", "و", "and", "اند",
        "الان", "فعلا", "فعال", "فعالی"
    };

    /// <summary>Wordings that belong to other routes (advice, alerts, screens, analytics, hedging).</summary>
    private static readonly HashSet<string> RejectWords = new(StringComparer.Ordinal)
    {
        "بخرم", "بفروشم", "بخریم", "بفروشیم", "بخر", "بفروش", "توصیه", "سیگنال", "پیشنهاد", "بهترین", "مناسب", "buy", "sell",
        "خبر", "خبرم", "هشدار", "وقتی", "هروقت", "زمانی", "اطلاع", "alert", "notify", "تحلیل", "نوسان", "دلتا", "اسپرد",
        "کمتر", "بیشتر", "بالای", "زیر", "مرتب", "سود", "زیان", "سناریو", "پوشش", "بیمه", "هج", "hedge", "قیمت", "ارزان", "گران",
        "سررسید", "قرارداد", "قراردادهای", "زنجیره"
    };

    public static OptionUnderlyingsMatch? TryMatch(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength)
            return null;
        var tokens = OptionComparisonIntentRules.Tokens(message);
        if (tokens.Count == 0 || tokens.Any(RejectWords.Contains) || tokens.Any(token => token.Any(char.IsAsciiDigit)))
            return null;

        var consumed = new bool[tokens.Count];
        var hasOptionWord = false;
        var side = OptionUnderlyingsSide.Any;
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            if (!OptionWords.Contains(token)) continue;
            hasOptionWord = true;
            consumed[index] = true;
            if (index + 1 >= tokens.Count) continue;
            var next = tokens[index + 1];
            if (PutWords.Contains(next)) { side = Combine(side, OptionUnderlyingsSide.Puts); consumed[++index] = true; }
            else if (CallWords.Contains(next)) { side = Combine(side, OptionUnderlyingsSide.Calls); consumed[++index] = true; }
            else if (AnySideWords.Contains(next)) consumed[++index] = true;
        }

        // «پوت‌دار»، «put options»: a side word on its own also names the option.
        for (var index = 0; index < tokens.Count; index++)
        {
            if (consumed[index]) continue;
            if (tokens[index] is "پوت" or "put" or "puts") { hasOptionWord = true; side = Combine(side, OptionUnderlyingsSide.Puts); consumed[index] = true; }
            else if (tokens[index] is "کال" or "call" or "calls") { hasOptionWord = true; side = Combine(side, OptionUnderlyingsSide.Calls); consumed[index] = true; }
        }

        if (!hasOptionWord)
            return null;

        var hasPossession = false;
        var hasList = false;
        for (var index = 0; index < tokens.Count; index++)
        {
            if (consumed[index]) continue;
            var token = tokens[index];
            if (PossessionWords.Contains(token)) { hasPossession = true; consumed[index] = true; }
            else if (ListWords.Contains(token)) { hasList = true; consumed[index] = true; }
            else if (Fillers.Contains(token)) consumed[index] = true;
        }

        var rest = tokens.Where((_, index) => !consumed[index]).ToArray();
        // «نمادهای دارای اختیار فروش»، «کدام سهم‌ها اختیار معامله دارند»: the whole market.
        if (rest.Length == 0)
            return hasList || hasPossession ? new OptionUnderlyingsMatch(side, null) : null;

        // «آیا شگل اختیار فروش دارد؟»: one symbol and a possession verb.
        if (hasPossession && rest.Length <= MaxSymbolTokens && !rest.Any(OptionAnalyticsIntentRules.IsContractLike))
            return new OptionUnderlyingsMatch(side, string.Join(' ', rest));

        return null;
    }

    public static OptionAnalyticsRequest ToRequest(OptionUnderlyingsMatch match) =>
        new(OptionAnalyticsKind.Underlyings, match.SymbolText ?? string.Empty, UnderlyingsSide: match.Side);

    private static OptionUnderlyingsSide Combine(OptionUnderlyingsSide current, OptionUnderlyingsSide next) =>
        current == OptionUnderlyingsSide.Any || current == next ? next : OptionUnderlyingsSide.Any;
}

/// <param name="SymbolText">The symbol as written, or null for the whole market.</param>
public sealed record OptionUnderlyingsMatch(OptionUnderlyingsSide Side, string? SymbolText);
