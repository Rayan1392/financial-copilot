using System.Text.RegularExpressions;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 204 phase 4 task 7: a list question over end-of-day market data («سهم‌هایی که حجمشان دو برابر میانگین ۲۰
/// روزه است», «کدام نمادها سقف ۲۰ روزه را شکسته‌اند») goes to the stock screener, whose parser turns it into a Market
/// Filter Expression. Only while <c>ChatScreener:ExpressionsEnabled</c> is on; the F199 technical screen rules run before
/// the interpreter and keep their phrasings.
/// </summary>
public static class MarketScreenPhrasing
{
    public const string Evidence = "feature-204-market-expression-screen";

    /// <summary>Words that ask for a list of instruments.</summary>
    public static IReadOnlyList<string> ListWords { get; } =
    [
        "سهم‌هایی", "سهمهایی", "سهام‌هایی", "نمادهایی", "نماد‌هایی", "کدام سهم", "کدوم سهم", "کدام نماد", "کدوم نماد",
        "کدام صندوق", "صندوق‌هایی", "صندوقهایی", "صندوق‌های", "صندوقهای", "سهام با", "سهام که", "سهامی که", "لیست سهم", "لیست نماد", "فهرست سهم", "فهرست نماد", "سهم‌های", "نمادهای",
        "stocks with", "stocks that", "symbols with", "symbols that", "which stocks"
    ];

    /// <summary>End-of-day market data terms the expression language covers.</summary>
    public static IReadOnlyList<string> MarketTerms { get; } =
    [
        "حجم", "ارزش معاملات", "ارزش معامله", "تعداد معاملات", "سقف", "کف", "میانگین", "روزه", "روز پیاپی", "روز متوالی",
        "درصد رشد", "درصد افت", "درصد مثبت", "درصد منفی", "رشد کرده", "افت کرده", "مثبت بوده", "منفی بوده", "قیمت پایانی",
        "آخرین قیمت", "بیشترین قیمت", "کمترین قیمت", "دامنه نوسان", "نوسان روزانه", "rsi", "volume", "traded value",
        "moving average", "day high", "day low",
        // 2026-12-16 live eval: phrasings that missed the rule.
        "گپ", "ریزش", "روز منفی", "روز مثبت", "مثبت بسته", "منفی بسته", "درصد تغییر", "انحراف معیار",
        // BUG-167: «بعد رشد شارپ، اصلاح قیمتی کرده و rsi الان در اشباع فروش».
        "اصلاح", "پولبک", "رشد شارپ", "رشد تند", "اشباع فروش", "اشباع خرید"
    ];

    /// <summary>
    /// BUG-167: technical phrases that contain an excluded word («فروش», «خرید») but are not about sales or buying; they
    /// are left out before the exclusion check.
    /// </summary>
    private static readonly string[] TechnicalPhrases = ["اشباع فروش", "اشباع خرید"];

    /// <summary>Questions other answers own: options, fund portfolios and holders, monthly sales.</summary>
    public static IReadOnlyList<string> ExcludedTerms { get; } =
    [
        "اختیار", "آپشن", "قرارداد", "خریده", "خرید کرده", "فروش", "سود", "پرتفو", "پورتفو", "سهامدار",
        "گزارش ماهانه", "option", "portfolio", "shareholder"
    ];

    /// <summary>Comparison words of a bare condition list.</summary>
    public static IReadOnlyList<string> ComparisonWords { get; } =
        ["بیش از", "بیشتر از", "کمتر از", "بالای", "زیر", "بالاتر از", "پایین‌تر از", "برابر", "more than", "less than", "above", "below"];

    private static readonly Regex Number = new(@"\d+", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static bool Matches(string? message)
    {
        var text = QueryNormalization.Normalize(message);
        var withoutTechnical = TechnicalPhrases.Aggregate(text,
            (current, phrase) => current.Replace(QueryNormalization.Normalize(phrase), " ", StringComparison.OrdinalIgnoreCase));
        if (text.Length == 0 || ContainsAny(withoutTechnical, ExcludedTerms))
            return false;
        return ContainsAny(text, ListWords) && ContainsAny(text, MarketTerms) || IsBareConditionList(text);
    }

    /// <summary>
    /// 2026-12-16 live test: the owner's golden question «حجم بیش از دو برابر میانگین ۲۰ روزه، دیروز بیش از ۱٪ رشد، امروز
    /// مثبت، ارزش بالای ۵ میلیارد ریال» has no list word and went to the general agent (66 s, no answer). A message made
    /// only of conditions — at least two market terms, a comparison word and at least two numbers — is a screen too. A
    /// question about one symbol rarely carries two numbers and two market terms («حجم معاملات فولاد» does not match).
    /// </summary>
    private static bool IsBareConditionList(string normalized) =>
        MarketTerms.Count(term => normalized.Contains(QueryNormalization.Normalize(term), StringComparison.OrdinalIgnoreCase)) >= 2 &&
        ContainsAny(normalized, ComparisonWords) &&
        Number.Matches(normalized).Count >= 2;

    private static bool ContainsAny(string normalized, IEnumerable<string> words) =>
        words.Any(word => normalized.Contains(QueryNormalization.Normalize(word), StringComparison.OrdinalIgnoreCase));
}
