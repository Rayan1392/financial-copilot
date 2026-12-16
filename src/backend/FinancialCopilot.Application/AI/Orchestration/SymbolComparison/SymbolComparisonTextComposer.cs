using System.Globalization;
using System.Text;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>Feature 212: plain-text form of the comparison (Telegram, Bale and the stored message text), one block per symbol.</summary>
public static class SymbolComparisonTextComposer
{
    public const string OverflowIntro =
        "کارت مقایسه حداکثر سه نماد را کنار هم نشان می‌دهد. سه نماد را انتخاب کنید یا کارت هر نماد را جداگانه ببینید.";

    public static string Intro(IReadOnlyList<string> symbols, bool hasData)
    {
        var names = JoinFa(symbols.Select(symbol => $"«{symbol}»").ToArray());
        return hasData
            ? $"مقایسهٔ آخرین داده‌های {names}. برای جزئیات هر نماد، نامش را از پیشنهادهای زیر بزنید."
            : $"برای {names} فعلاً داده‌ای برای نمایش وجود ندارد.";
    }

    /// <summary>«الف و ب» or «الف، ب و ج».</summary>
    public static string JoinFa(IReadOnlyList<string> items) => items.Count switch
    {
        0 => string.Empty,
        1 => items[0],
        _ => string.Join("، ", items.Take(items.Count - 1)) + " و " + items[^1]
    };

    public static string Compose(SymbolComparisonCard card)
    {
        if (card.IsOverflow || !card.HasData())
            return card.IntroFa;

        var builder = new StringBuilder();
        builder.AppendLine(card.IntroFa);
        foreach (var column in card.Columns)
            AppendColumn(builder, column);
        return builder.ToString().TrimEnd();
    }

    private static void AppendColumn(StringBuilder builder, SymbolComparisonColumn column)
    {
        var snapshot = column.Snapshot;
        builder.AppendLine().Append("■ ").Append(snapshot.Symbol);
        if (!string.IsNullOrWhiteSpace(snapshot.CompanyName))
            builder.Append(" — ").Append(snapshot.CompanyName);
        builder.AppendLine();

        if (snapshot.Price is { Status: SymbolSnapshotSectionStatus.Available } price)
        {
            builder.Append("آخرین قیمت: ").Append(SymbolSnapshotTextComposer.Number(price.LatestPrice)).Append(" ریال");
            if (price.DailyChangePercent is { } change)
                builder.Append(" (").Append(SymbolSnapshotTextComposer.Percent(change)).Append(')');
            builder.AppendLine();
            SymbolSnapshotTextComposer.AppendMarketValue(builder, price);
        }

        if (snapshot.Technical is { Status: SymbolSnapshotSectionStatus.Available } technical)
            builder.Append("تکنیکال روزانه: ").Append(SymbolSnapshotTextComposer.GaugeLabel(technical.Summary))
                .Append(" (اسیلاتورها ").Append(SymbolSnapshotTextComposer.GaugeLabel(technical.Oscillators))
                .Append("، میانگین‌ها ").Append(SymbolSnapshotTextComposer.GaugeLabel(technical.MovingAverages)).AppendLine(")");

        if (column.Pe is { Status: SymbolSnapshotSectionStatus.Available, Current: { } pe })
        {
            builder.Append("P/E: ").Append(Ratio(pe));
            if (Decimal(column.Pe.DistanceToAveragePercent) is { } distance && distance != 0)
                builder.Append(" (").Append(SymbolSnapshotTextComposer.Digits(Math.Abs(distance).ToString("0.#", CultureInfo.InvariantCulture)).Replace('.', '٫'))
                    .Append(distance < 0 ? "٪ زیر میانگین)" : "٪ بالای میانگین)");
            builder.AppendLine();
        }

        if (snapshot.MonthlySales is { Status: SymbolSnapshotSectionStatus.Available } monthly)
        {
            builder.Append("فروش ").Append(SymbolSnapshotTextComposer.Digits(monthly.PeriodLabelFa ?? string.Empty)).Append(": ")
                .Append(SymbolSnapshotTextComposer.Number(monthly.SalesAmount)).Append(' ').Append(monthly.UnitLabelFa);
            if (monthly.YearOverYearPercent is { } yearOverYear)
                builder.Append(" (نسبت به سال قبل ").Append(SymbolSnapshotTextComposer.Percent(yearOverYear)).Append(')');
            builder.AppendLine();
        }

        if (snapshot.QuarterlyReport is { Status: SymbolSnapshotSectionStatus.Available } quarterly)
        {
            var rows = quarterly.Rows ?? [];
            var netProfit = rows.FirstOrDefault(row => row.ItemId == SymbolSnapshotUseCase.NetProfitItem);
            var eps = rows.FirstOrDefault(row => row.ItemId == SymbolSnapshotUseCase.EpsItem);
            if (netProfit is { Value: not null })
            {
                builder.Append("سود خالص ").Append(SymbolSnapshotTextComposer.Digits(quarterly.PeriodLabelFa ?? string.Empty)).Append(": ")
                    .Append(SymbolSnapshotTextComposer.Number(netProfit.Value)).Append(' ').Append(netProfit.UnitLabelFa);
                if (netProfit.YearOverYearPercent is { } growth)
                    builder.Append(" (نسبت به سال قبل ").Append(SymbolSnapshotTextComposer.Percent(growth)).Append(')');
                builder.AppendLine();
            }

            if (eps is { Value: not null })
                builder.Append("EPS: ").Append(SymbolSnapshotTextComposer.Number(eps.Value)).Append(' ').AppendLine(eps.UnitLabelFa);
        }
    }

    private static decimal? Decimal(string? value) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static string Ratio(string value) =>
        Decimal(value) is { } number
            ? SymbolSnapshotTextComposer.Digits(Math.Round(number, 2).ToString("0.##", CultureInfo.InvariantCulture)).Replace('.', '٫')
            : value;
}
