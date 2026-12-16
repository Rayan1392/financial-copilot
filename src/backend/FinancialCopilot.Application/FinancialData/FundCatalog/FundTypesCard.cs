using System.Text;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundCatalog;

namespace FinancialCopilot.Application.FinancialData.FundCatalog;

/// <summary>
/// Feature 211: how the types list groups the fund types for a reader. A presentation grouping of this answer, not the
/// domain <see cref="FundCategoryFamily"/>: mixed and capital-protected funds sit with fixed income here.
/// </summary>
public enum FundTypeGroup
{
    Equity,
    FixedIncomeAndMixed,
    Commodity,
    Other
}

/// <summary>Feature 211: the groups of the types list, in display order.</summary>
public static class FundTypeGroups
{
    public static readonly IReadOnlyList<FundTypeGroup> Ordered =
        [FundTypeGroup.Equity, FundTypeGroup.FixedIncomeAndMixed, FundTypeGroup.Commodity, FundTypeGroup.Other];

    public static FundTypeGroup Of(FundCategory category) => category switch
    {
        FundCategory.EquityActive or FundCategory.EquityIndex or FundCategory.EquitySector or FundCategory.Leveraged =>
            FundTypeGroup.Equity,
        FundCategory.FixedIncome or FundCategory.Mixed or FundCategory.CapitalProtected => FundTypeGroup.FixedIncomeAndMixed,
        FundCategory.Gold or FundCategory.Silver or FundCategory.OtherCommodity => FundTypeGroup.Commodity,
        _ => FundTypeGroup.Other
    };

    public static string Title(FundTypeGroup group) => group switch
    {
        FundTypeGroup.Equity => "سهامی",
        FundTypeGroup.FixedIncomeAndMixed => "درآمد ثابت و مختلط",
        FundTypeGroup.Commodity => "کالایی",
        _ => "سایر"
    };

    public static string Code(FundTypeGroup group) => group switch
    {
        FundTypeGroup.Equity => "equity",
        FundTypeGroup.FixedIncomeAndMixed => "fixed-income-mixed",
        FundTypeGroup.Commodity => "commodity",
        _ => "other"
    };
}

/// <summary>One type title of the types list («اهرمی», code «leveraged»).</summary>
public sealed record FundTypeTitle(string Code, string Label);

/// <summary>The titles of one group («سهامی»: سهامی عادی، سهامی شاخصی، بخشی، اهرمی).</summary>
public sealed record FundTypeGroupTitles(string Code, string Title, IReadOnlyList<FundTypeTitle> Types);

/// <summary>
/// One type of the comparison: the Feature 209 sum of its funds (rial), its share of the compared total (0.48 = 48%),
/// and how many of its funds the sum covers.
/// </summary>
public sealed record FundTypesComparisonRow(
    string Code,
    string Label,
    decimal TotalAssets,
    decimal Share,
    int IncludedCount,
    int FundCount,
    string NewestPeriodEndJalali,
    string OldestIncludedPeriodEndJalali);

/// <summary>
/// Feature 211: the types side by side, largest total assets first. <see cref="FundCount"/> counts every fund of the
/// compared types, those without a report included; <see cref="WithoutReports"/> names the types that have funds but no
/// report in their window.
/// </summary>
public sealed record FundTypesComparison(
    bool AllTypes,
    decimal TotalAssets,
    int IncludedCount,
    int FundCount,
    string? NewestPeriodEndJalali,
    string? OldestIncludedPeriodEndJalali,
    IReadOnlyList<FundTypesComparisonRow> Rows,
    IReadOnlyList<FundCategoryCount> WithoutReports);

/// <summary>Feature 211: builds the types and comparison cards from the catalog; no I/O.</summary>
public static class FundTypesCardBuilder
{
    public static FundCategoryListCard BuildTypes(IReadOnlyList<FundCategoryMember> members, FundTypeGroup? group)
    {
        var present = members.Select(member => member.Category).ToHashSet();
        var groups = FundTypeGroups.Ordered
            .Where(item => group is null || item == group)
            .Select(item => new FundTypeGroupTitles(
                FundTypeGroups.Code(item),
                FundTypeGroups.Title(item),
                FundCategories.Listed
                    .Where(category => FundTypeGroups.Of(category) == item && present.Contains(category))
                    .Select(category => new FundTypeTitle(FundCategories.Code(category), FundCategories.Label(category)))
                    .ToList()))
            .Where(item => item.Types.Count > 0)
            .ToList();
        return Card(FundCategoryListCard.TypesView, group is { } only ? FundTypeGroups.Title(only) : string.Empty,
                groups.Sum(item => item.Types.Count)) with { Types = groups };
    }

    /// <summary>
    /// Each type's sum is <see cref="FundCategoryListCardBuilder.Build(FundCategory, IReadOnlyList{FundCategoryMember}, FundCategoryView)"/>'s
    /// assets summary, so a bar equals the one-type answer (OQ-563). An empty <paramref name="categories"/> compares
    /// every listed type that has a fund.
    /// </summary>
    public static FundCategoryListCard BuildComparison(IReadOnlyList<FundCategoryMember> members, IReadOnlyList<FundCategory> categories)
    {
        var allTypes = categories.Count == 0;
        var compared = (allTypes ? FundCategories.Listed : FundCategories.Listed.Where(categories.Contains))
            .Select(category => (Category: category, Count: members.Count(member => member.Category == category)))
            .Where(item => item.Count > 0 || !allTypes)
            .ToList();
        var sums = compared
            .Select(item => (item.Category, item.Count,
                Assets: item.Count == 0 ? null : FundCategoryListCardBuilder.Build(item.Category, members, FundCategoryView.Assets).Assets))
            .ToList();
        var withSum = sums.Where(item => item.Assets is not null).ToList();
        var total = withSum.Sum(item => item.Assets!.TotalAssets);
        var rows = withSum
            .OrderByDescending(item => item.Assets!.TotalAssets)
            .ThenBy(item => FundCategories.Code(item.Category), StringComparer.Ordinal)
            .Select(item => new FundTypesComparisonRow(
                FundCategories.Code(item.Category),
                FundCategories.Label(item.Category),
                item.Assets!.TotalAssets,
                total > 0m ? Math.Round(item.Assets.TotalAssets / total, 6, MidpointRounding.AwayFromZero) : 0m,
                item.Assets.IncludedCount,
                item.Assets.FundCount,
                item.Assets.NewestPeriodEndJalali,
                item.Assets.OldestIncludedPeriodEndJalali))
            .ToList();
        var without = sums.Where(item => item.Assets is null)
            .Select(item => new FundCategoryCount(FundCategories.Code(item.Category), FundCategories.Label(item.Category), item.Count))
            .ToList();
        var comparison = compared.Count == 0
            ? null
            : new FundTypesComparison(
                allTypes,
                total,
                rows.Sum(row => row.IncludedCount),
                sums.Sum(item => item.Count),
                rows.Count == 0 ? null : rows.Select(row => row.NewestPeriodEndJalali).Max(StringComparer.Ordinal),
                rows.Count == 0 ? null : rows.Select(row => row.OldestIncludedPeriodEndJalali).Min(StringComparer.Ordinal),
                rows,
                without);
        return Card(FundCategoryListCard.ComparisonView,
                allTypes ? string.Empty : string.Join("، ", compared.Select(item => FundCategories.Label(item.Category))),
                rows.Count) with { Comparison = comparison };
    }

    private static FundCategoryListCard Card(string view, string label, int total) =>
        new(FundCategoryListCard.CurrentSchemaVersion, view, label, string.Empty, total, [], [], null,
            FundCategoryListCardBuilder.PageSize, FundCategoryListCardBuilder.GuidePath)
        {
            View = view
        };
}

/// <summary>Feature 211: the stored and Telegram text of the types and comparison answers.</summary>
public static class FundTypesTextComposer
{
    public const string TypesHintLine = "برای دیدن صندوق‌های هر نوع بپرسید: «فهرست صندوق‌های اهرمی». برای مقایسهٔ اندازهٔ انواع: «مقایسه جمع دارایی انواع صندوق‌ها».";

    public static string ComposeTypes(FundCategoryListCard card)
    {
        var builder = new StringBuilder();
        builder.Append(card.CategoryLabel.Length > 0 ? $"انواع صندوق‌های {card.CategoryLabel}" : "انواع صندوق‌ها")
            .Append(" (").Append(FundCategoryListTextComposer.Integer(card.Total)).Append(" نوع)").Append('\n');
        foreach (var group in card.Types ?? [])
            builder.Append('\n').Append(group.Title).Append(": ").Append(string.Join("، ", group.Types.Select(type => type.Label)));
        builder.Append('\n').Append('\n').Append(TypesHintLine).Append('\n');
        builder.Append(FundCategoryListTextComposer.GuideLine);
        return builder.ToString();
    }

    public static string ComposeComparison(FundTypesComparison comparison)
    {
        var builder = new StringBuilder();
        builder.Append(comparison.AllTypes
            ? "مقایسهٔ جمع دارایی انواع صندوق‌ها"
            : "مقایسهٔ جمع دارایی صندوق‌های " + string.Join("، ", comparison.Rows.Select(row => row.Label)
                .Concat(comparison.WithoutReports.Select(item => item.Label)))).Append('\n');
        if (comparison.Rows.Count > 0)
        {
            builder.Append(comparison.AllTypes ? "جمع همهٔ انواع: " : "جمع: ")
                .Append(FundPortfolioTextComposer.BillionToman(comparison.TotalAssets)).Append(" میلیارد تومان · ")
                .Append(FundCategoryListTextComposer.Integer(comparison.IncludedCount)).Append(" از ")
                .Append(FundCategoryListTextComposer.Integer(comparison.FundCount)).Append(" صندوق · گزارش ماهانهٔ ")
                .Append(Period(comparison)).Append('\n').Append('\n');
            var rank = 0;
            foreach (var row in comparison.Rows)
                builder.Append(FundCategoryListTextComposer.Integer(++rank)).Append(". ").Append(row.Label).Append(" · ")
                    .Append(FundPortfolioTextComposer.BillionToman(row.TotalAssets)).Append(" میلیارد تومان (")
                    .Append(FundCategoryListTextComposer.Share(row.Share)).Append(") · ")
                    .Append(FundCategoryListTextComposer.Integer(row.IncludedCount)).Append(" از ")
                    .Append(FundCategoryListTextComposer.Integer(row.FundCount)).Append(" صندوق").Append('\n');
        }

        if (comparison.WithoutReports.Count > 0)
            builder.Append("بدون گزارش ماهانه در ساپیو: ")
                .Append(string.Join("، ", comparison.WithoutReports.Select(item =>
                    $"{item.Label} ({FundCategoryListTextComposer.Integer(item.Count)} صندوق)"))).Append('\n');
        builder.Append(FundCategoryListTextComposer.AssetsSourceLine).Append('\n');
        builder.Append(FundCategoryListTextComposer.NoAdviceLine);
        return builder.ToString();
    }

    /// <summary>«آبان ۱۴۰۵», or «آبان تا آذر ۱۴۰۵» when the compared reports span months.</summary>
    public static string Period(FundTypesComparison comparison)
    {
        var newest = FundPortfolioTextComposer.MonthLabel(comparison.NewestPeriodEndJalali);
        var oldest = FundPortfolioTextComposer.MonthLabel(comparison.OldestIncludedPeriodEndJalali);
        return oldest == newest ? newest : $"{oldest} تا {newest}";
    }
}
