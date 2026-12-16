using System.Text;
using FinancialCopilot.Application.DataTools;

namespace FinancialCopilot.Application.Scanner;

/// <summary>
/// Feature 204 phase 4 task 2: the part of the scanner parser's prompt that teaches the Market Filter Expression. It is
/// built from the <c>describe_filter_language</c> reference (fields from <see cref="Domain.Financial.MarketFilters.FilterLanguage"/>,
/// <c>ta.*</c> meanings from the TA_* registry), so the chat and the MCP tools describe one language.
/// </summary>
public static class MarketExpressionPromptGuide
{
    /// <summary>What each universe code means to a Persian reader of the question.</summary>
    public static IReadOnlyDictionary<string, string> UniverseWords { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["shares"] = "shares «سهم/سهام/نماد» on TSE and IFB (the default; use null)",
        ["etfs"] = "exchange-traded funds «صندوق/صندوق‌ها/ای‌تی‌اف»",
        ["all_traded"] = "every traded instrument «همه نمادها/کل بازار» (shares, funds, rights…)"
    };

    public static string Build(FilterLanguageReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var text = new StringBuilder();
        text.AppendLine("Market Filter Expression (marketExpression):");
        text.AppendLine("- Use it for conditions on end-of-day market data: price, daily change, volume, traded value, trades, " +
                        "highs/lows, averages over past days, and technical indicators (ta.*). Put fundamental metrics " +
                        "(P/E, P/S, EPS, margins, sales growth, dividends) in conditions, never in the expression.");
        text.AppendLine("- Write ONE expression joining all market conditions with and/or; use only the names below. " +
                        "Leave marketExpression null when the question has no market-data condition.");
        text.AppendLine("- Never invent a threshold the user did not give; if a needed number is missing, set " +
                        "clarificationRequired=true and say which number is missing.");
        text.AppendLine("- Fixed readings (the only exceptions to the rule above; use exactly these, joined with and, when the " +
                        "user uses the words without numbers):");
        foreach (var reading in MarketExpressionReadings.All)
            text.Append("  ").Append(reading.Words).Append(" → ").AppendLine(reading.Expression);
        text.AppendLine("- Money is in rials: «۵ میلیارد تومان» = 5e10 rials, «۵ میلیارد ریال» = 5e9.");
        text.AppendLine("- asOf: null for today or the latest day; the date exactly as the user wrote it (1405/09/22 or " +
                        "2026-12-13); the word yesterday for «دیروز».");
        text.AppendLine("- priceBasis: null (adjusted prices) unless the user asks for unadjusted «قیمت خام/تعدیل‌نشده» → raw.");
        text.AppendLine("Fields:");
        foreach (var (name, meaning) in reference.Fields)
            text.Append("  ").Append(name).Append(": ").AppendLine(meaning);
        text.AppendLine("Functions:");
        foreach (var (name, meaning) in reference.Functions)
            text.Append("  ").Append(name).Append(": ").AppendLine(meaning);
        text.Append("Operators: ").AppendLine(string.Join(' ', reference.Operators));
        text.AppendLine("Rules:");
        foreach (var rule in reference.Rules)
            text.Append("  - ").AppendLine(rule);
        text.AppendLine("Universe:");
        foreach (var code in reference.Universes)
            text.Append("  ").Append(code).Append(": ").AppendLine(UniverseWords.GetValueOrDefault(code, code));
        text.AppendLine("Examples:");
        foreach (var example in reference.Examples)
            text.Append("  «").Append(example.Question).Append("» → ").AppendLine(example.Expression);
        return text.ToString();
    }
}
