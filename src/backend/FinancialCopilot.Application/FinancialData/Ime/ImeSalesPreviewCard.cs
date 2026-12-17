using System.Globalization;
using System.Text;
using FinancialCopilot.Application.FinancialData.ProductionSales;
using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Application.FinancialData.Ime;

/// <summary>One month of the card's history: IME value (spot + export + forward) and Codal sales, thousand rial.</summary>
public sealed record ImeSalesPreviewHistoryPoint(int YearMonth, string MonthLabelFa, decimal ImeValue, decimal? CodalSales, decimal? SharePercent);

/// <summary>
/// Feature 205 Slice C (FR-9, FR-11): the chat card of one company's month on the commodity exchange. Money is in
/// thousand rial (the unit of <c>ImeTrades.ValueThousandRial</c>); the frontend and the text show billion toman.
/// </summary>
public sealed record ImeSalesPreviewCard(
    string Symbol,
    string CompanyName,
    int YearMonth,
    string MonthLabelFa,
    bool MonthClosed,
    int ElapsedTradingDays,
    int PreviousMonthTradingDays,
    decimal SpotValue,
    decimal ExportValue,
    decimal ForwardValue,
    decimal SpotQuantity,
    string? Unit,
    decimal? AveragePriceThousandRial,
    decimal? PreviousAveragePriceThousandRial,
    ImePeriodComparison? VersusPreviousMonth,
    string? PreviousMonthLabelFa,
    ImePeriodComparison? VersusSameMonthLastYear,
    string? SameMonthLastYearLabelFa,
    decimal? ProjectedValue,
    ImeSalesEstimate? Estimate,
    string? EstimateBlock,
    string? EstimateBlockFa,
    decimal? CoverageSharePercent,
    int CalibrationMonths,
    decimal? CodalSales,
    IReadOnlyList<ImeSalesPreviewHistoryPoint> History,
    string DisclaimerFa,
    string? CoverageLineFa)
{
    /// <summary>BUG-168: every market and contract type, سلف included (as <see cref="ImeSalesPreviewRow.SalesValue"/>).</summary>
    public decimal SalesValue => SpotValue + ExportValue + ForwardValue;

    /// <summary>A card that shows an IME sale; anything else is a one-sentence, free reply.</summary>
    public bool HasRows() => SalesValue > 0m;
}

/// <summary>
/// FR-10: the one row under the monthly sales answer for the month after the latest Codal report. Money in thousand rial.
/// </summary>
public sealed record ImeMonthlyPreviewRow(
    int YearMonth,
    string MonthLabelFa,
    bool MonthClosed,
    int ElapsedTradingDays,
    decimal SalesValue,
    decimal SpotQuantity,
    string? Unit,
    decimal? AveragePriceChangePercent,
    string? PreviousMonthLabelFa,
    ImeSalesEstimate? Estimate,
    string TextFa,
    string DisclaimerFa,
    string? CoverageLineFa);

public enum ImeSalesPreviewFailure
{
    None,
    /// <summary>The share has no company mapped to an IME producer, or no IME sale in the last year.</summary>
    NoImeSales
}

public sealed record ImeSalesPreviewCardResult(ImeSalesPreviewCard? Card, ImeSalesPreviewFailure Failure);

/// <summary>The chat card and the monthly-answer row of Feature 205 Slice C.</summary>
public interface IGetImeSalesPreviewCardUseCase
{
    /// <param name="yearMonth">A named Shamsi month (yyyyMM); null for the latest month with IME sales.</param>
    /// <param name="historyMonths">Past months in the card's history, 1–12 (the chat shows 6).</param>
    Task<ImeSalesPreviewCardResult> ExecuteAsync(string symbol, int? yearMonth, CancellationToken cancellationToken, int historyMonths = 6);

    /// <summary>The FR-10 row for the month after <paramref name="latestCodalYearMonth"/>; null when it has no IME sale.</summary>
    Task<ImeMonthlyPreviewRow?> RowAfterAsync(string symbol, int latestCodalYearMonth, CancellationToken cancellationToken);
}

public sealed class GetImeSalesPreviewCardUseCase(
    IImeSalesPreviewReader reader,
    ImeSalesPreviewQuery query,
    TimeProvider timeProvider) : IGetImeSalesPreviewCardUseCase
{
    public async Task<ImeSalesPreviewCardResult> ExecuteAsync(string symbol, int? yearMonth, CancellationToken cancellationToken, int historyMonths = 6)
    {
        var companyId = await reader.FindCompanyAsync(symbol, cancellationToken);
        if (companyId is not { } id) return new(null, ImeSalesPreviewFailure.NoImeSales);

        var current = ImeShamsiDate.YearMonthOf(ImeSchedule.TehranDate(timeProvider.GetUtcNow()));
        var month = yearMonth is { } named && ImeShamsiDate.IsValidYearMonth(named) && named <= current ? named : current;
        var detail = await query.GetAsync(id, month, cancellationToken);
        // Early in a month the company may not have sold yet: the latest month with a sale answers instead.
        if (yearMonth is null && detail is { Row: var row } && row.SalesValue == 0m)
        {
            var previous = ImeShamsiDate.PreviousMonth(month);
            var earlier = await query.GetAsync(id, previous, cancellationToken);
            if (earlier is { Row: var earlierRow } && earlierRow.SalesValue > 0m)
                detail = earlier;
        }

        if (detail is null) return new(null, ImeSalesPreviewFailure.NoImeSales);
        var card = ImeSalesPreviewCardBuilder.Build(detail, symbol, Math.Clamp(historyMonths, 1, 12));
        return card.HasRows() || card.History.Any(point => point.ImeValue > 0m)
            ? new(card, ImeSalesPreviewFailure.None)
            : new(null, ImeSalesPreviewFailure.NoImeSales);
    }

    public async Task<ImeMonthlyPreviewRow?> RowAfterAsync(string symbol, int latestCodalYearMonth, CancellationToken cancellationToken)
    {
        if (!ImeShamsiDate.IsValidYearMonth(latestCodalYearMonth)) return null;
        var target = ImeSalesPreviewCalculator.AddMonths(latestCodalYearMonth, 1);
        var current = ImeShamsiDate.YearMonthOf(ImeSchedule.TehranDate(timeProvider.GetUtcNow()));
        if (target > current) return null;
        if (await reader.FindCompanyAsync(symbol, cancellationToken) is not { } id) return null;

        var detail = await query.GetAsync(id, target, cancellationToken);
        // AC-8: only while the month has IME trades and no Codal report yet.
        if (detail is null || detail.Row.SalesValue <= 0m || detail.Row.CodalSales is not null) return null;
        return ImeSalesPreviewCardBuilder.Row(ImeSalesPreviewCardBuilder.Build(detail, symbol));
    }
}

/// <summary>Detail → card, and card → FR-10 row; pure.</summary>
public static class ImeSalesPreviewCardBuilder
{
    /// <summary>FR-11, adjusted after Slice A2: export trades on the exchange are counted too.</summary>
    public const string DisclaimerFa =
        "فقط فروش از طریق بورس کالا (نقدی، نسیه، سلف و صادراتی)؛ سلف در ماهِ معامله شمرده می‌شود و فروش مستقیم و خارج از بورس در این عدد نیست. تخمین است، نه گزارش رسمی.";

    public static ImeSalesPreviewCard Build(ImeSalesPreviewDetail detail, string requestedSymbol, int historyMonths = 6)
    {
        var row = detail.Row;
        var preview = row.Preview;
        var month = detail.Month;
        // Quantity and average price come from the company's main domestic channel this month: spot, or سلف when that is
        // larger (BUG-168: فولاد sells only by سلف).
        var mainGroup = row.ForwardValue > row.SpotValue ? ImeSalesGroup.Forward : ImeSalesGroup.Spot;
        var spot = detail.History.FirstOrDefault(item => item.YearMonth == month.YearMonth && item.Group == mainGroup);
        var previousMonth = ImeShamsiDate.PreviousMonth(month.YearMonth);
        var previousSpot = detail.History.FirstOrDefault(item => item.YearMonth == previousMonth && item.Group == mainGroup);
        // The average price is compared only in the same unit.
        var previousPrice = previousSpot is not null && string.Equals(previousSpot.Unit, spot?.Unit, StringComparison.Ordinal)
            ? previousSpot.AveragePriceThousandRial
            : null;
        var coverage = preview.MedianShare is { } median ? Math.Round(median * 100m, 1, MidpointRounding.AwayFromZero) : (decimal?)null;

        var history = detail.History
            .Where(item => item.Group is ImeSalesGroup.Spot or ImeSalesGroup.Export or ImeSalesGroup.Forward && item.YearMonth < month.YearMonth)
            .GroupBy(item => item.YearMonth)
            .OrderByDescending(group => group.Key)
            .Take(historyMonths)
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var value = group.Sum(item => item.ValueThousandRial);
                decimal? codal = detail.CodalHistory.TryGetValue(group.Key, out var sales) ? sales : null;
                decimal? share = codal is > 0m ? Math.Round(value / codal.Value * 100m, 1, MidpointRounding.AwayFromZero) : null;
                return new ImeSalesPreviewHistoryPoint(group.Key, ImeFa.Month(group.Key), value, codal, share);
            })
            .ToList();

        return new ImeSalesPreviewCard(
            row.Company.CompanySymbol ?? requestedSymbol,
            row.Company.Name,
            month.YearMonth,
            ImeFa.Month(month.YearMonth),
            month.MonthClosed,
            month.ElapsedTradingDays,
            month.PreviousMonthTradingDays,
            row.SpotValue,
            row.ExportValue,
            row.ForwardValue,
            spot?.Quantity ?? 0m,
            spot?.Unit,
            spot?.AveragePriceThousandRial,
            previousPrice,
            detail.VersusPreviousMonth,
            detail.VersusPreviousMonth is { } previous ? ImeFa.Month(previous.YearMonth) : null,
            detail.VersusSameMonthLastYear,
            detail.VersusSameMonthLastYear is { } lastYear ? ImeFa.Month(lastYear.YearMonth) : null,
            preview.ProjectedValue,
            preview.Estimate,
            preview.Block == ImeEstimateBlock.None ? null : preview.Block.ToString(),
            preview.Block == ImeEstimateBlock.None ? null : ImeFa.BlockReason(preview.Block),
            coverage,
            preview.CalibrationUsed.Count,
            row.CodalSales,
            history,
            DisclaimerFa,
            coverage is { } percent
                ? $"سهم بورس کالا از فروش این شرکت در {ImeFa.Integer(preview.CalibrationUsed.Count)} ماه گذشته: حدود {ImeFa.Percent(percent)}"
                : null);
    }

    public static ImeMonthlyPreviewRow Row(ImeSalesPreviewCard card)
    {
        decimal? priceChange = card.AveragePriceThousandRial is { } price && card.PreviousAveragePriceThousandRial is { } previous && previous > 0m
            ? Math.Round((price / previous - 1m) * 100m, 1, MidpointRounding.AwayFromZero)
            : null;
        var previousLabel = priceChange is null ? null : ImeFa.Month(ImeShamsiDate.PreviousMonth(card.YearMonth));

        var text = new StringBuilder();
        text.Append("پیش‌نمایش ").Append(card.MonthLabelFa).Append(" از بورس کالا: ");
        if (card.SpotQuantity > 0m && card.Unit is { } unit)
            text.Append(ProductionSalesTrendTextComposer.Quantity(card.SpotQuantity)).Append(' ').Append(unit).Append("، ");
        text.Append(ImeFa.BillionToman(card.SalesValue)).Append(" میلیارد تومان");
        if (priceChange is { } change && previousLabel is not null)
            text.Append("، میانگین قیمت ").Append(ImeFa.SignedPercent(change)).Append(" نسبت به ").Append(previousLabel);
        if (!card.MonthClosed)
            text.Append(" (").Append(ImeFa.Integer(card.ElapsedTradingDays)).Append(" روز معاملاتی)");
        if (card.Estimate is { } estimate)
            text.Append("\nتخمین فروش گزارش ").Append(card.MonthLabelFa).Append(": ")
                .Append(ImeFa.BillionToman(estimate.Low)).Append(" تا ").Append(ImeFa.BillionToman(estimate.High)).Append(" میلیارد تومان");

        return new ImeMonthlyPreviewRow(
            card.YearMonth, card.MonthLabelFa, card.MonthClosed, card.ElapsedTradingDays, card.SalesValue, card.SpotQuantity,
            card.Unit, priceChange, previousLabel, card.Estimate, text.ToString(), card.DisclaimerFa, card.CoverageLineFa);
    }
}

/// <summary>The one text rendering of the chat card: API text, stored message and Telegram reply.</summary>
public static class ImeSalesPreviewTextComposer
{
    public const string NoImeSalesFa = "این شرکت در بورس کالا فروشی ثبت نکرده یا هنوز به نماد وصل نشده.";

    public static string Compose(ImeSalesPreviewCard card)
    {
        var text = new StringBuilder();
        text.Append("فروش ").Append(card.Symbol).Append(" در بورس کالا — ").Append(card.MonthLabelFa);
        text.Append(card.MonthClosed ? "\n" : $" (تا امروز، {ImeFa.Integer(card.ElapsedTradingDays)} روز معاملاتی)\n");

        text.Append("\n• فروش در بورس کالا: ").Append(ImeFa.BillionToman(card.SalesValue)).Append(" میلیارد تومان");
        if (card.SpotQuantity > 0m && card.Unit is { } unit)
            text.Append(" (").Append(ProductionSalesTrendTextComposer.Quantity(card.SpotQuantity)).Append(' ').Append(unit).Append(')');
        var parts = new List<string>(3);
        if (card.SpotValue > 0m) parts.Add("نقدی و نسیه " + ImeFa.BillionToman(card.SpotValue));
        if (card.ForwardValue > 0m) parts.Add("سلف " + ImeFa.BillionToman(card.ForwardValue));
        if (card.ExportValue > 0m) parts.Add("صادراتی " + ImeFa.BillionToman(card.ExportValue));
        if (parts.Count > 1) text.Append("\n  ").Append(string.Join(" · ", parts));

        AppendComparison(text, card.VersusPreviousMonth, card.PreviousMonthLabelFa);
        AppendComparison(text, card.VersusSameMonthLastYear, card.SameMonthLastYearLabelFa);

        if (card.Estimate is { } estimate)
            text.Append("\n\nتخمین فروش گزارش ماهانهٔ ").Append(card.MonthLabelFa).Append(": حدود ")
                .Append(ImeFa.BillionToman(estimate.Mid)).Append(" میلیارد تومان (")
                .Append(ImeFa.BillionToman(estimate.Low)).Append(" تا ").Append(ImeFa.BillionToman(estimate.High)).Append(')');
        else if (card.EstimateBlockFa is { } reason)
            text.Append("\n\nتخمین فروش گزارش ماهانه: ").Append(reason);

        if (card.CodalSales is { } codal)
            text.Append("\nفروش گزارش‌شده در کدال برای این ماه: ").Append(ImeFa.BillionToman(codal)).Append(" میلیارد تومان");

        if (card.CoverageLineFa is { } coverage) text.Append("\n\n").Append(coverage);
        text.Append("\n\n").Append(card.DisclaimerFa);
        return text.ToString();
    }

    private static void AppendComparison(StringBuilder text, ImePeriodComparison? comparison, string? label)
    {
        if (comparison?.ValueChangePercent is not { } change || label is null) return;
        text.Append("\n• نسبت به ").Append(label);
        if (!comparison.WholeMonthUsed)
            text.Append(" (").Append(ImeFa.Integer(comparison.TradingDaysCompared)).Append(" روز اول)");
        text.Append(": ").Append(ImeFa.SignedPercent(change));
    }
}

/// <summary>Persian rendering shared by the card, the row and the text.</summary>
public static class ImeFa
{
    public static string Month(int yearMonth) =>
        $"{ProductionSalesNotes.MonthName(yearMonth % 100)} {Integer(yearMonth / 100)}";

    public static string Integer(int value) => ProductionSalesNotes.Digits(value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Thousand rial → billion toman, with thousands separators and no decimals from 100 up.</summary>
    public static string BillionToman(decimal thousandRial)
    {
        var value = thousandRial / 10_000_000m;
        var rounded = Math.Round(value, Math.Abs(value) >= 100m ? 0 : 1, MidpointRounding.AwayFromZero);
        return ProductionSalesNotes.Digits(rounded.ToString("#,##0.#", CultureInfo.InvariantCulture).Replace('.', '٫').Replace(',', '٬'));
    }

    public static string Percent(decimal value) => ProductionSalesTrendTextComposer.Percent(value);

    public static string SignedPercent(decimal value)
    {
        var magnitude = Math.Round(Math.Abs(value), 1, MidpointRounding.AwayFromZero);
        if (magnitude == 0m) return "بدون تغییر";
        return (value > 0m ? "+" : "−") + Percent(magnitude);
    }

    public static string BlockReason(ImeEstimateBlock block) => block switch
    {
        ImeEstimateBlock.NoImeSales => "در این ماه فروشی در بورس کالا ثبت نشده است.",
        ImeEstimateBlock.TooFewElapsedTradingDays => "هنوز روزهای معاملاتی کافی (۵ روز) از ماه نگذشته است.",
        ImeEstimateBlock.TooFewCalibrationMonths => "کمتر از ۳ ماه سابقهٔ هم‌زمان بورس کالا و کدال وجود دارد.",
        ImeEstimateBlock.UnstableShare => "سهم بورس کالا از فروش این شرکت در ماه‌های گذشته ثابت نبوده است.",
        _ => string.Empty
    };
}
