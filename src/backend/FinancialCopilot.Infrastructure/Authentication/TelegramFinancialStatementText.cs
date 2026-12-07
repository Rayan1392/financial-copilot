using System.Text;
using System.Text.RegularExpressions;
using FinancialCopilot.Application.FinancialData.BalanceSheetReport;
using FinancialCopilot.Application.FinancialData.CashFlowReport;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.Telegram;

namespace FinancialCopilot.Infrastructure.Authentication;

/// <summary>
/// Feature 191: the short caption under a statement picture (title, period, unit) and the readable text sent
/// when the picture cannot be made. Telegram has no tables, so the fallback never sends `|` rows or `&lt;br&gt;`.
/// </summary>
internal static partial class TelegramFinancialStatementText
{
    private const string MillionRial = "میلیون ریال";

    internal static string Caption(FinancialStatementTableResult result, FinancialStatementImageKind kind)
    {
        var lines = kind switch
        {
            FinancialStatementImageKind.Quarterly => QuarterlyCaption(result.QuarterlyResult!),
            FinancialStatementImageKind.BalanceSheet => BalanceSheetCaption(result.BalanceSheetReport!),
            _ => CashFlowCaption(result.CashFlowReport!)
        };
        return string.Join("\n", lines.Where(line => !string.IsNullOrWhiteSpace(line)));
    }

    private static IEnumerable<string> QuarterlyCaption(QuarterlyFinancialReportTableResult result)
    {
        yield return $"📊 گزارش فصلی {Company(result.CompanyName, result.CompanySymbol)}";
        if (result.PeriodsNewestFirst.Count > 0)
        {
            var latest = result.PeriodsNewestFirst[0];
            yield return $"آخرین دوره: فصل {QuarterName(latest.Quarter)} سال مالی {Digits(latest.FiscalYear.ToString())}";
        }
        yield return $"واحد مبالغ: {MillionRial}";
    }

    private static IEnumerable<string> BalanceSheetCaption(BalanceSheetReportResult result)
    {
        yield return $"📊 {result.Title} — {Company(result.Company.Name, result.Company.Symbol)}";
        if (result.AnchorStatementId is { } anchorId && result.Snapshots.TryGetValue(anchorId, out var anchor))
            yield return $"تاریخ: {Digits(anchor.Statement.JalaliPeriodEnd)}";
        yield return $"واحد مبالغ: {MillionRial}";
    }

    private static IEnumerable<string> CashFlowCaption(CashFlowReportResult result)
    {
        yield return $"📊 صورت جریان وجوه نقد — {Company(result.Company.Name, result.Company.Symbol ?? string.Empty)}";
        if (result.Metadata is { } metadata)
        {
            yield return string.IsNullOrWhiteSpace(metadata.JalaliPeriodEnd)
                ? metadata.ViewLabel
                : $"{metadata.ViewLabel} | آخرین دوره: {Digits(metadata.JalaliPeriodEnd)}";
            yield return $"واحد مبالغ: {metadata.Unit}";
        }
        else
        {
            yield return $"واحد مبالغ: {MillionRial}";
        }
    }

    /// <summary>
    /// The text answer without markdown tables: each table row becomes "label: value، value، …" under one line naming
    /// the columns; `&lt;br&gt;` becomes a space and heading marks are dropped.
    /// </summary>
    internal static string PlainText(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return string.Empty;
        var builder = new StringBuilder();
        string[]? header = null;
        foreach (var rawLine in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var line = LineBreakTag().Replace(rawLine, " ").Trim();
            if (line.StartsWith('|'))
            {
                var cells = line.Trim('|').Split('|').Select(cell => Spaces().Replace(cell.Trim(), " ")).ToArray();
                if (cells.All(cell => SeparatorCell().IsMatch(cell))) continue;
                if (header is null)
                {
                    header = cells;
                    if (cells.Length > 1)
                        builder.AppendLine($"ستون‌ها: {string.Join("، ", cells.Skip(1))}");
                    continue;
                }
                var values = cells.Skip(1).Where(cell => cell.Length > 0);
                builder.AppendLine($"• {cells[0]}: {string.Join("، ", values)}");
                continue;
            }

            header = null;
            builder.AppendLine(HeadingMark().Replace(line, string.Empty));
        }
        return MultipleBlankLines().Replace(builder.ToString().Trim(), "\n\n");
    }

    private static string Company(string? name, string symbol) =>
        string.IsNullOrWhiteSpace(name) || name == symbol ? symbol : $"{name} ({symbol})";

    private static string QuarterName(int quarter) => quarter switch
    {
        1 => "اول", 2 => "دوم", 3 => "سوم", 4 => "چهارم", _ => Digits(quarter.ToString())
    };

    private static string Digits(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
            builder.Append(character is >= '0' and <= '9' ? (char)('۰' + (character - '0')) : character);
        return builder.ToString();
    }

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreakTag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^:?-{2,}:?$|^$")]
    private static partial Regex SeparatorCell();

    [GeneratedRegex(@"^#{1,6}\s*")]
    private static partial Regex HeadingMark();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex MultipleBlankLines();
}
