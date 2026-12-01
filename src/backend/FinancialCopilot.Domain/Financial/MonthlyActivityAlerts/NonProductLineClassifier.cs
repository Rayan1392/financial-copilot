using System.Text;

namespace FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;

/// <summary>
/// Decides which lines of a monthly production and sales report are not products (Feature 175, design D3).
/// The provider appends the report category to the title, so the category is read from the title:
/// service income («… درآمد ارائه خدمات», which also holds «سود سرمایه گذاریها»), sales returns
/// («… برگشت از فروش»), investment profit and other income. Export lines («… فروش صادراتی») and toll
/// manufacturing («… کارمزدی») are real production and sales and stay. «سود سوزآور» (caustic soda) is a product.
/// </summary>
public static class NonProductLineClassifier
{
    private const string ServiceIncome = "ارایه خدمات";
    private const string SalesReturn = "برگشت از فروش";
    private const string InvestmentProfit = "سود سرمایه";
    private const string IncomeFrom = "درامد حاصل از";
    private const string OtherIncome = "سایر درامد";

    public static bool IsNonProductLine(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return false;
        var text = Fold(title);
        return text.Contains(ServiceIncome, StringComparison.Ordinal)
               || text.EndsWith(SalesReturn, StringComparison.Ordinal)
               || text.StartsWith(InvestmentProfit, StringComparison.Ordinal)
               || text.Contains(IncomeFrom, StringComparison.Ordinal)
               || text.Contains(OtherIncome, StringComparison.Ordinal);
    }

    /// <summary>Folds the letter variants that differ between reports and collapses white space.</summary>
    private static string Fold(string value)
    {
        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var raw in value.Normalize(NormalizationForm.FormC))
        {
            var character = raw switch
            {
                'ي' or 'ى' or 'ئ' => 'ی',
                'ك' => 'ک',
                'آ' or 'أ' or 'إ' => 'ا',
                '‌' or '‏' or '‎' => ' ',
                _ => raw
            };
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }
}
