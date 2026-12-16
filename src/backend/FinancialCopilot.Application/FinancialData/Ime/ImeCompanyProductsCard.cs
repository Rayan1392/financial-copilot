using System.Text;
using FinancialCopilot.Application.FinancialData.ProductionSales;

namespace FinancialCopilot.Application.FinancialData.Ime;

/// <summary>
/// Feature 214 switch <c>ImeCompanyProducts:Enabled</c> (<c>IME_COMPANY_PRODUCTS_ENABLED</c>). Off: «محصولات X در بورس
/// کالا» keeps the Feature 208 free product list (AC-15).
/// </summary>
public sealed record ImeCompanyProductsSettings(bool Enabled)
{
    public const string SectionName = "ImeCompanyProducts";
}

/// <summary>Feature 214 A4: the products view → the chat card and its Persian text (Telegram, history, copy).</summary>
public static class ImeCompanyProductsCardBuilder
{
    /// <summary>Rows of the text answer (AC-9).</summary>
    public const int TextRows = 8;

    public static ImeProductPriceCard Card(string symbol, string companyName, ImeCompanyProductsView view, int? widenedFromDays)
    {
        var note = widenedFromDays is { } days
            ? $"در {ImeFa.Integer(days)} روز اخیر معامله‌ای در بورس کالا ثبت نشده است؛ ۱۲ ماه اخیر:"
            : null;
        return new ImeProductPriceCard(
            ImeProductPriceCardMode.CompanyProducts,
            symbol,
            companyName,
            view.From,
            view.To,
            view.FromLabelFa,
            view.ToLabelFa,
            null,
            [],
            null,
            [],
            null,
            [],
            null,
            null,
            [],
            note,
            ImeProductPriceCardBuilder.DisclaimerFa,
            view);
    }

    /// <summary>«۶ ماه» → 183 days, «۱۲ ماه» / «یک سال» → 365.</summary>
    public static int DaysOfMonths(int months) =>
        Math.Clamp((int)Math.Round(months * 365m / 12m, MidpointRounding.AwayFromZero), 1, GetImeCompanyProductsUseCase.MaxDays);

    /// <summary>The window as the card's switch and the text call it: «۹۰ روز», «۱۲ ماه».</summary>
    public static string WindowFa(int days) => days == GetImeCompanyProductsUseCase.YearDays
        ? "۱۲ ماه"
        : $"{ImeFa.Integer(days)} روز";

    public static string Text(ImeProductPriceCard card)
    {
        var view = card.CompanyProducts;
        var text = new StringBuilder();
        text.Append("محصولات ").Append(card.Symbol).Append(" در بورس کالا (").Append(card.FromLabelFa).Append(" تا ")
            .Append(card.ToLabelFa).Append(')');
        if (card.NoteFa is { } note) text.Append("\n\n").Append(note);
        if (view is null || !view.HasRows()) return text.ToString();

        var totals = view.AllTotals;
        text.Append("\n\n• ارزش فروش: ").Append(ImeFa.BillionToman(totals.ValueThousandRial)).Append(" میلیارد تومان");
        if (view.ChangePercent is { } change)
            text.Append(" (").Append(ImeFa.SignedPercent(change)).Append(" نسبت به ").Append(WindowFa(view.Days)).Append(" قبل)");
        if (totals.SoldOfOfferedPercent is { } soldOfOffered)
            text.Append("\n• فروش رفته از عرضه: ").Append(ImeFa.Percent(soldOfOffered));
        if (view.ExportSharePercent is > 0m and var export)
            text.Append("\n• سهم صادراتی: ").Append(ImeFa.Percent(export));
        if (view.ForwardSharePercent is > 0m and var forward)
            text.Append("\n• سهم سلف: ").Append(ImeFa.Percent(forward));

        var sold = view.Products.Where(row => row.All.ValueThousandRial > 0).ToList();
        var offerOnly = view.Products.Where(row => row.All.ValueThousandRial <= 0).ToList();
        var index = 0;
        foreach (var row in sold.Take(TextRows))
        {
            index++;
            text.Append("\n\n").Append(ImeFa.Integer(index)).Append(". ").Append(row.Label).Append(": ").Append(Line(row.All));
        }

        if (sold.Count > TextRows)
            text.Append("\n\nو ").Append(ImeFa.Integer(sold.Count - TextRows)).Append(" محصول دیگر.");
        foreach (var row in offerOnly.Take(Math.Max(0, TextRows - Math.Min(sold.Count, TextRows))))
        {
            text.Append("\n\n• ").Append(row.Label).Append(": فروش نرفت");
            if (row.All.UnsoldOffers > 0) text.Append(" (").Append(ImeFa.Integer(row.All.UnsoldOffers)).Append(" عرضهٔ بی‌خریدار)");
        }

        if (sold.FirstOrDefault() is { } first)
            text.Append("\n\nبرای روند قیمت هر محصول بپرسید: «روند قیمت ").Append(first.Label).Append(' ').Append(card.Symbol).Append(" در بورس کالا»");
        text.Append("\n\n").Append(card.DisclaimerFa);
        return text.ToString();
    }

    /// <summary>The caption's figure line under the Telegram picture: value, change and the top product.</summary>
    public static string PictureCaptionLine(ImeCompanyProductsView view)
    {
        var line = new StringBuilder("ارزش فروش ").Append(ImeFa.BillionToman(view.AllTotals.ValueThousandRial)).Append(" میلیارد تومان");
        if (view.ChangePercent is { } change)
            line.Append(" (").Append(ImeFa.SignedPercent(change)).Append(" نسبت به ").Append(WindowFa(view.Days)).Append(" قبل)");
        line.Append("\n").Append(ImeProductPriceCardBuilder.DisclaimerFa);
        return line.ToString();
    }

    private static string Line(ImeCompanyProductFigures figures)
    {
        var parts = new List<string>
        {
            ImeFa.BillionToman(figures.ValueThousandRial) + " میلیارد تومان" +
            (figures.SharePercent is { } share ? $" ({ImeFa.Percent(share)})" : string.Empty)
        };
        if (figures.LastPrice is { } price && figures.PriceUnit is { } unit)
        {
            var priceText = "آخرین نرخ " + ImeProductPriceTextComposer.Price(price) + " " + unit;
            if (figures.MonthChangePercent is { } monthChange) priceText += $" (ماه: {ImeFa.SignedPercent(monthChange)})";
            parts.Add(priceText);
        }

        if (figures.SoldQuantity > 0 && figures.QuantityUnit is { } quantityUnit)
            parts.Add(ProductionSalesTrendTextComposer.Quantity(Math.Round(figures.SoldQuantity)) + " " + quantityUnit);
        if (figures.CompetitionPercent is { } competition) parts.Add("رقابت " + ImeFa.SignedPercent(competition));
        if (figures.DemandToSupply is { } ratio)
            parts.Add("تقاضا به عرضه " + ProductionSalesTrendTextComposer.Quantity(Math.Round(ratio, 2)));
        if (figures.LastTradeDateFa is { } date) parts.Add("آخرین معامله " + date);
        return string.Join("، ", parts);
    }
}
