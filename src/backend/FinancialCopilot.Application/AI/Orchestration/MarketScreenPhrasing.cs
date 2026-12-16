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
        "گپ", "ریزش", "روز منفی", "روز مثبت", "مثبت بسته", "منفی بسته", "درصد تغییر", "انحراف معیار"
    ];

    /// <summary>Questions other answers own: options, fund portfolios and holders, monthly sales.</summary>
    public static IReadOnlyList<string> ExcludedTerms { get; } =
    [
        "اختیار", "آپشن", "قرارداد", "خریده", "خرید کرده", "فروش", "سود", "پرتفو", "پورتفو", "سهامدار",
        "گزارش ماهانه", "option", "portfolio", "shareholder"
    ];

    public static bool Matches(string? message)
    {
        var text = QueryNormalization.Normalize(message);
        return text.Length > 0 &&
               ContainsAny(text, ListWords) &&
               ContainsAny(text, MarketTerms) &&
               !ContainsAny(text, ExcludedTerms);
    }

    private static bool ContainsAny(string normalized, IEnumerable<string> words) =>
        words.Any(word => normalized.Contains(QueryNormalization.Normalize(word), StringComparison.OrdinalIgnoreCase));
}
