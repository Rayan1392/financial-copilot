using System.Globalization;

namespace FinancialCopilot.Application.FinancialData.ProductionSales;

/// <summary>
/// Every Persian sentence of the production and sales quantity answer that is not a figure. No sentence states anything
/// about inventory and none gives advice.
/// </summary>
public static class ProductionSalesNotes
{
    private const int MaximumNamedItems = 4;

    private static readonly string[] MonthNames =
        ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];

    public static string MonthName(int month) => MonthNames[month - 1];

    public static (string? Notice, IReadOnlyList<string> Notes) Compose(
        string unit,
        IReadOnlyList<ProductionSalesExcludedUnit> excluded,
        IReadOnlyList<ProductionSalesMonth> missing,
        int productCount,
        bool requestedMonthsNotSupported)
    {
        var notes = new List<string>();
        string? notice = null;
        if (requestedMonthsNotSupported)
            notes.Add("این نمودار حداکثر ۱۲ ماه اخیر را نشان می‌دهد؛ به‌جای آن سال جاری در کنار سال قبل آمده است.");

        if (excluded.Count > 0)
        {
            var share = excluded.Sum(item => item.SharePercent);
            var names = Join(excluded.Select(item => $"«{item.Unit}»").ToArray());
            var text = $"فقط مقدارهای با واحد «{unit}» جمع شده‌اند. ردیف‌های با واحد {names} با سهم {Share(share)} از مبلغ فروش در جمع نیامده‌اند.";
            if (share >= ProductionSalesQuantityPolicy.MaterialExcludedSharePercent) notice = text;
            else notes.Add(text);
        }

        if (missing.Count > 0)
        {
            var names = Join(missing.Select(month => $"{MonthName(month.Month)} {Digits(Invariant(month.Year))}").ToArray());
            notes.Add($"برای {names} مقدار تولید یا فروش با این واحد ثبت نشده است؛ درصد تغییر و نسبت دوره فقط با دادهٔ کامل همهٔ ماه‌ها نشان داده می‌شود.");
        }

        if (productCount > 1)
            notes.Add("تولید، جمع همهٔ محصولات با این واحد است و ممکن است محصولی را هم بشمارد که مادهٔ اولیهٔ محصول دیگر شرکت است.");

        return (notice, notes);
    }

    public static string Unavailable(ProductionSalesTrendUnavailable unavailable) => unavailable.Status switch
    {
        ProductionSalesStatus.NoProductionQuantity =>
            $"در گزارش‌های ماهانهٔ {unavailable.CompanySymbol} مقدار تولید ثبت نشده است؛ برای همین نمودار مقدار تولید و فروش ندارد.",
        ProductionSalesStatus.NoUsableUnit =>
            $"گزارش‌های ماهانهٔ {unavailable.CompanySymbol} مقداری با واحد قابل جمع ندارد؛ برای همین نمودار مقدار تولید و فروش ندارد.",
        _ =>
            $"گزارش ماهانهٔ {unavailable.CompanySymbol} از نوع خدمات است و مقدار تولید ندارد."
    };

    public static string Digits(string value) =>
        string.Concat(value.Select(character => character is >= '0' and <= '9' ? (char)('۰' + character - '0') : character));

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Share(decimal percent)
    {
        var rounded = Math.Round(percent, percent < 1m ? 2 : 1, MidpointRounding.AwayFromZero);
        return rounded == 0m && percent > 0m
            ? "کمتر از ۰٫۰۱٪"
            : Digits(rounded.ToString("0.##", CultureInfo.InvariantCulture)).Replace('.', '٫') + "٪";
    }

    private static string Join(IReadOnlyList<string> names)
    {
        if (names.Count == 1) return names[0];
        return names.Count > MaximumNamedItems
            ? $"{string.Join("، ", names.Take(MaximumNamedItems))} و {Digits(Invariant(names.Count - MaximumNamedItems))} مورد دیگر"
            : $"{string.Join("، ", names.Take(names.Count - 1))} و {names[^1]}";
    }
}
