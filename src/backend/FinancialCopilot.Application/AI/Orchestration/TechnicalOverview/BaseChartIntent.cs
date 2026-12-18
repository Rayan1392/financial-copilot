using System.Text.RegularExpressions;
using FinancialCopilot.Application.FinancialData.Technical.Chart;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Application.AI.Orchestration;

public sealed record BaseChartIntent(string Symbol, TechnicalTimeframe Frame)
{
    private static readonly Regex Pattern = new(
        @"^(?:لطفا\s+)?(?:چارت|نمودار)(?:\s+(?:قیمت|تکنیکال|کندلی))?(?:\s+(?<tf>روزانه|هفتگی|ماهانه))?\s+(?:نماد\s+)?(?<symbol>[\p{L}\d]+)(?:\s+(?<tf>روزانه|هفتگی|ماهانه))?(?:\s+(?:را|رو))?(?:\s+(?:نشان بده|نشون بده|بکش|رسم کن|بفرست|بده))?$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static BaseChartIntent? Parse(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > 160) return null;
        var match = Pattern.Match(TechnicalScreenIntentRules.Fold(message).Trim().TrimEnd('؟','?','.','!'));
        var symbol = match.Groups["symbol"].Value;
        if (!match.Success || match.Groups["tf"].Captures.Count > 1 ||
            symbol is "فروش" or "سود" or "درآمد" or "قیمت" or "شاخص" or "روزانه" or "هفتگی" or "ماهانه") return null;
        return new(symbol, match.Groups["tf"].Value switch
        {
            "هفتگی" => TechnicalTimeframe.Weekly,
            "ماهانه" => TechnicalTimeframe.Monthly,
            _ => TechnicalTimeframe.Daily
        });
    }
}

public sealed record BaseChartAnswer(ChartBarsPage Page)
{
    public string Caption => $"نمودار {Page.Instrument.Symbol}، {FrameName} تعدیل‌شده تا {Page.Bars[^1].ShamsiDate}، قیمت بسته‌شدن {Page.Bars[^1].Close:N0}";
    private string FrameName => Page.Timeframe switch
    {
        TechnicalTimeframe.Weekly => "هفتگی",
        TechnicalTimeframe.Monthly => "ماهانه",
        _ => "روزانه"
    };
}
