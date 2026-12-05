using System.Globalization;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>
/// Change portfolio-accuracy (BUG-107): the one wording of fund amounts and weights in text answers. The web card has the
/// same rules in <c>src/frontend/src/lib/format/fund-portfolio.ts</c>; both are tested against
/// <c>tests/fixtures/fund-amount-format.json</c>. Amounts are rial in and toman out, in the largest unit of «میلیارد»,
/// «میلیون», «هزار» that is at least one: below 10 with two decimals, below 100 with one, else whole. A non-zero amount
/// is never «۰»; a positive weight below 0.1% reads «کمتر از ۰٫۱٪». Rounding happens only here.
/// </summary>
public static class FundAmountFormat
{
    public const string LessThanOneToman = "کمتر از ۱";
    public const string LessThanATenthPercent = "کمتر از ۰٫۱٪";

    private static readonly (decimal Size, string Unit)[] Units =
    [
        (1_000_000_000m, "میلیارد تومان"),
        (1_000_000m, "میلیون تومان"),
        (1_000m, "هزار تومان")
    ];

    /// <summary>Rial → («۳٫۵۵», «میلیارد تومان»); null → («—», «»).</summary>
    public static (string Value, string Unit) Amount(decimal? rial)
    {
        if (rial is not { } amount) return ("—", string.Empty);
        if (amount == 0m) return ("۰", "تومان");
        var toman = amount / 10m;
        var magnitude = Math.Abs(toman);
        var sign = toman < 0 ? "−" : string.Empty;
        foreach (var (size, unit) in Units)
            if (magnitude >= size)
                return (sign + Number(magnitude / size), unit);
        return magnitude < 1m ? (LessThanOneToman, "تومان") : (sign + Number(magnitude), "تومان");
    }

    /// <summary>Rial → «۳٫۵۵ میلیارد تومان».</summary>
    public static string AmountText(decimal? rial)
    {
        var (value, unit) = Amount(rial);
        return unit.Length == 0 ? value : $"{value} {unit}";
    }

    /// <summary>A fraction of total assets (0.149) → «۱۴٫۹٪»; 0 &lt; weight &lt; 0.001 → «کمتر از ۰٫۱٪».</summary>
    public static string Weight(decimal? fraction)
    {
        if (fraction is not { } value) return "—";
        if (value > 0m && value < 0.001m) return LessThanATenthPercent;
        return Digits(Math.Round(value * 100m, 1, MidpointRounding.AwayFromZero).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', '٫')) + "٪";
    }

    private static string Number(decimal value)
    {
        var decimals = value < 10m ? 2 : value < 100m ? 1 : 0;
        var rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
        return Digits(rounded.ToString(decimals switch { 2 => "#,##0.##", 1 => "#,##0.#", _ => "#,##0" }, CultureInfo.InvariantCulture)
            .Replace('.', '٫').Replace(',', '٬'));
    }

    private static string Digits(string text) =>
        string.Concat(text.Select(character => character is >= '0' and <= '9' ? (char)('۰' + character - '0') : character));
}
