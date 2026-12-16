using System.Globalization;
using System.Text;
using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.MarketFilters;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 204 phase 4 task 8 (AC-9): the Persian lines under the screener's count sentence when the plan carries a Market
/// Filter Expression: how the question was read (expression, day, price basis, universe, fundamental conditions) and how
/// many symbols could not be judged and why. Like the count sentence it never lists symbols; the table carries them.
/// </summary>
public static class MarketScreenTextComposer
{
    public static bool Applies(ScannerQueryPlan plan) => plan.ExpressionConditions is { Count: > 0 };

    public static string Interpretation(ScannerQueryPlan plan, ScannerTableResult table)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(table);
        var expressions = plan.ExpressionConditions ?? [];
        var text = new StringBuilder();

        text.AppendLine("برداشت من از پرسش:");
        foreach (var condition in expressions)
        {
            text.Append("• عبارت بازار: `").Append(condition.Expression).AppendLine("`");
            // BUG-167: a fixed reading of vague words is stated in plain Persian, so the user sees its numbers.
            foreach (var reading in MarketExpressionReadings.FoundIn(condition.Expression))
                text.Append("• ").AppendLine(reading.LineFa);
        }
        foreach (var line in FundamentalConditionText.Lines(plan))
            text.Append("• ").AppendLine(line);
        var first = expressions.First();
        var day = table.Rows.SelectMany(row => row.ExpressionExplanations ?? []).Select(item => (DateOnly?)item.AsOf).FirstOrDefault()
                  ?? first.AsOf;
        text.Append("• روز مبنا: ").AppendLine(day is { } date ? Digits(MarketAsOfResolver.ToJalali(date)) : "آخرین روز معاملاتی ثبت‌شده");
        text.Append("• قیمت‌ها: ").AppendLine(first.PriceBasis == PriceAdjustmentBasis.Adjusted
            ? "تعدیل‌شده برای افزایش سرمایه و سود نقدی"
            : "خام (تعدیل‌نشده)");
        text.Append("• دامنه: ").AppendLine(UniverseName(first.Universe));

        var excluded = table.ExecutionFacts.ExcludedByReason?.Where(pair => pair.Value > 0).ToList() ?? [];
        if (excluded.Count > 0)
        {
            text.Append(Digits(excluded.Sum(pair => pair.Value).ToString(CultureInfo.InvariantCulture)))
                .Append(" نماد بررسی نشد: ")
                .AppendLine(string.Join("، ", excluded.Select(pair => $"{ReasonName(pair.Key)} {Digits(pair.Value.ToString(CultureInfo.InvariantCulture))}")));
        }

        return text.ToString().TrimEnd();
    }

    public static string UniverseName(string code) => code switch
    {
        "etfs" => "صندوق‌های قابل معامله",
        "all_traded" => "همهٔ نمادهای معامله‌شده",
        _ => "سهام بورس و فرابورس"
    };

    public static string ReasonName(string reason) => reason switch
    {
        FilterUnknownReasons.MissingData => "دادهٔ ناقص",
        FilterUnknownReasons.InsufficientHistory => "سابقهٔ کوتاه",
        FilterUnknownReasons.PriceAdjustmentInWindow => "افزایش سرمایه یا سود نقدی در بازه",
        FilterUnknownReasons.DivisionByZero => "تقسیم بر صفر",
        FilterUnknownReasons.NoAdjustedBars => "بدون قیمت تعدیل‌شده",
        FilterUnknownReasons.NoTradesInWindow => "بدون معامله در بازه",
        _ => "دلایل دیگر"
    };

    private static string Digits(string text) => string.Concat(text.Select(character => character switch
    {
        >= '0' and <= '9' => (char)('۰' + (character - '0')),
        '.' => '٫',
        ',' => '٬',
        '-' => '−',
        _ => character
    }));
}
