using System.Globalization;
using System.Text;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Domain.Financial.FundCatalog;

namespace FinancialCopilot.Application.FinancialData.FundCatalog;

/// <summary>One fund row of the list. Amounts are rial; the change is a percent (1.4 = 1.4%).</summary>
public sealed record FundCategoryListRow(
    string? Symbol,
    string Name,
    decimal? LastPrice,
    decimal? ChangePercent,
    decimal? MarketValue,
    bool HasPortfolio)
{
    /// <summary>Feature 209: total assets of the latest Codal monthly report, rial; null without one.</summary>
    public decimal? TotalAssets { get; init; }

    /// <summary>Feature 209: that report's period end («۱۴۰۵/۰۸/۳۰» as 1405/08/30).</summary>
    public string? TotalAssetsPeriodEndJalali { get; init; }

    /// <summary>Feature 209 assets view: the fund is counted in the sum.</summary>
    public bool InSum { get; init; }

    /// <summary>Feature 209 assets view: total assets ÷ the sum (0.098 = 9.8%); null outside the sum.</summary>
    public decimal? ShareOfSum { get; init; }
}

/// <summary>Which answer a category question asks for (Feature 209).</summary>
public enum FundCategoryView
{
    /// <summary>Feature 187: the funds, largest market value first.</summary>
    List = 0,

    /// <summary>Feature 209: the sum of the funds' total assets and each fund's share.</summary>
    Assets,

    /// <summary>Feature 211: the titles of the fund types, grouped.</summary>
    Types,

    /// <summary>Feature 211: the Feature 209 sum of every type (or of the named types), side by side.</summary>
    Comparison
}

/// <summary>
/// Feature 209: the sum of the latest Codal total assets of a category's funds. Only reports ending within
/// <see cref="FundCategoryListCardBuilder.SumWindowDays"/> days of the newest one are summed (OQ-548).
/// </summary>
public sealed record FundCategoryAssetsSummary(
    decimal TotalAssets,
    int IncludedCount,
    int FundCount,
    string NewestPeriodEndJalali,
    string OldestIncludedPeriodEndJalali);

/// <summary>Another category of the same family and how many funds it has («سهامی شاخصی ۲۴»).</summary>
public sealed record FundCategoryCount(string Code, string Label, int Count);

/// <summary>
/// Feature 187 requirement 9: the funds of one category, sorted by market value. The web card shows
/// <see cref="FundCategoryListCardBuilder.PageSize"/> rows at a time; Telegram gets the text of
/// <see cref="FundCategoryListTextComposer"/>.
/// </summary>
public sealed record FundCategoryListCard(
    int SchemaVersion,
    string CategoryCode,
    string CategoryLabel,
    string FamilyCode,
    int Total,
    IReadOnlyList<FundCategoryListRow> Rows,
    IReadOnlyList<FundCategoryCount> RelatedCategories,
    string? PricesAsOfJalali,
    int PageSize,
    string GuideUrl)
{
    /// <summary>
    /// 2 since Feature 209 (view, assets summary and row totals); 3 since Feature 211 (types and comparison views).
    /// Older cards still parse.
    /// </summary>
    public const int CurrentSchemaVersion = 3;

    public const string ListView = "list";
    public const string AssetsView = "assets";
    public const string TypesView = "types";
    public const string ComparisonView = "comparison";

    /// <summary>«list» or «assets» (Feature 209).</summary>
    public string View { get; init; } = ListView;

    /// <summary>Feature 209: the sum; set in the assets view when at least one fund has a report.</summary>
    public FundCategoryAssetsSummary? Assets { get; init; }

    /// <summary>Feature 211: the type titles (types view).</summary>
    public IReadOnlyList<FundTypeGroupTitles>? Types { get; init; }

    /// <summary>Feature 211: the sums of the types (comparison view).</summary>
    public FundTypesComparison? Comparison { get; init; }

    public bool IsAssetsView => View == AssetsView;

    public bool IsTypesView => View == TypesView;

    public bool IsComparisonView => View == ComparisonView;

    /// <summary>The card has something to show: funds, type titles or compared types.</summary>
    public bool HasRows() => Rows.Count > 0 || Types is { Count: > 0 } || Comparison is { Rows.Count: > 0 };
}

/// <summary>Builds the card from the catalog; no I/O.</summary>
public static class FundCategoryListCardBuilder
{
    public const int PageSize = 30;
    public const string GuidePath = "/funds-guide";

    /// <summary>OQ-548: a report ending more than this many days before the category's newest report is outside the sum.</summary>
    public const int SumWindowDays = 62;

    public static FundCategoryListCard Build(FundCategory category, IReadOnlyList<FundCategoryMember> members) =>
        Build(category, members, FundCategoryView.List);

    public static FundCategoryListCard Build(FundCategory category, IReadOnlyList<FundCategoryMember> members, FundCategoryView view)
    {
        var inCategory = members.Where(member => member.Category == category).ToList();
        var newest = inCategory.Where(HasTotal).Select(member => member.TotalAssetsPeriodEnd!.Value).DefaultIfEmpty().Max();
        bool InSum(FundCategoryMember member) =>
            view == FundCategoryView.Assets && HasTotal(member) && member.TotalAssetsPeriodEnd!.Value.DayNumber >= newest.DayNumber - SumWindowDays;
        var included = inCategory.Where(InSum).ToList();
        var sum = included.Sum(member => member.TotalAssets!.Value);

        var ordered = view == FundCategoryView.Assets
            ? inCategory
                .OrderByDescending(InSum)
                .ThenByDescending(member => InSum(member) ? member.TotalAssets!.Value : 0m)
                .ThenByDescending(member => member.MarketValue.HasValue)
                .ThenByDescending(member => member.MarketValue ?? 0m)
            : inCategory
                .OrderByDescending(member => member.MarketValue.HasValue)
                .ThenByDescending(member => member.MarketValue ?? 0m);
        var rows = ordered
            .ThenBy(member => member.Symbol ?? member.Name, StringComparer.Ordinal)
            .Select(member => new FundCategoryListRow(member.Symbol, member.Name, member.LastPrice, member.ChangePercent,
                member.MarketValue, member.HasPortfolio)
            {
                TotalAssets = HasTotal(member) ? member.TotalAssets : null,
                TotalAssetsPeriodEndJalali = HasTotal(member) ? ShamsiMonthCalculator.FormatJalaliDate(member.TotalAssetsPeriodEnd!.Value) : null,
                InSum = InSum(member),
                ShareOfSum = InSum(member) && sum > 0m ? Math.Round(member.TotalAssets!.Value / sum, 6, MidpointRounding.AwayFromZero) : null
            })
            .ToList();
        var assets = view == FundCategoryView.Assets && included.Count > 0
            ? new FundCategoryAssetsSummary(sum, included.Count, inCategory.Count,
                ShamsiMonthCalculator.FormatJalaliDate(newest),
                ShamsiMonthCalculator.FormatJalaliDate(included.Min(member => member.TotalAssetsPeriodEnd!.Value)))
            : null;
        var family = FundCategories.Family(category);
        var related = family is FundCategoryFamily.Equity or FundCategoryFamily.Commodity
            ? FundCategories.Listed
                .Where(other => other != category && FundCategories.Family(other) == family)
                .Select(other => new FundCategoryCount(FundCategories.Code(other), FundCategories.Label(other),
                    members.Count(member => member.Category == other)))
                .Where(count => count.Count > 0)
                .ToList()
            : [];
        var asOf = members.Where(member => member.Category == category && member.TradingDate is not null)
            .Select(member => member.TradingDate!.Value).DefaultIfEmpty().Max();
        return new FundCategoryListCard(
            FundCategoryListCard.CurrentSchemaVersion,
            FundCategories.Code(category),
            FundCategories.Label(category),
            family.ToString(),
            rows.Count,
            rows,
            related,
            asOf == default ? null : ShamsiMonthCalculator.FormatJalaliDate(asOf),
            PageSize,
            $"{GuidePath}#{FundCategories.Code(category)}")
        {
            View = view == FundCategoryView.Assets ? FundCategoryListCard.AssetsView : FundCategoryListCard.ListView,
            Assets = assets
        };
    }

    private static bool HasTotal(FundCategoryMember member) => member.TotalAssets is > 0m && member.TotalAssetsPeriodEnd is not null;
}

/// <summary>Feature 187: the one text of the answer (stored message text, API text and Telegram reply).</summary>
public static class FundCategoryListTextComposer
{
    /// <summary>Telegram and the stored text name this many funds; the web card shows them all.</summary>
    public const int NamedFunds = 30;

    public const string NoAdviceLine = "این فهرست توصیهٔ خرید یا فروش نیست.";
    public const string GuideLine = "توضیح هر دسته در صفحهٔ «راهنمای انواع صندوق‌ها» در ساپیو آمده است.";

    public const string AssetsSourceLine = "منبع: آخرین گزارش ماهانهٔ پرتفوی هر صندوق در کدال؛ وضعیت لحظه‌ای نیست.";

    public static string Compose(FundCategoryListCard card)
    {
        if (card.IsTypesView) return FundTypesTextComposer.ComposeTypes(card);
        if (card.IsComparisonView && card.Comparison is { } comparison) return FundTypesTextComposer.ComposeComparison(comparison);
        if (card.IsAssetsView && card.Assets is { } assets) return ComposeAssets(card, assets);
        var builder = new StringBuilder();
        builder.Append("صندوق‌های ").Append(card.CategoryLabel).Append(" — ").Append(Integer(card.Total)).Append(" صندوق").Append('\n');
        if (card.PricesAsOfJalali is { } asOf)
            builder.Append("قیمت‌ها: ").Append(Digits(asOf)).Append(" · ترتیب: ارزش بازار").Append('\n');
        builder.Append('\n');

        var rank = 0;
        foreach (var row in card.Rows.Take(NamedFunds))
        {
            builder.Append(Integer(++rank)).Append(". ").Append(row.Symbol ?? row.Name);
            if (row.Symbol is not null) builder.Append(" (").Append(row.Name).Append(')');
            if (row.ChangePercent is { } change) builder.Append(" · ").Append(Change(change));
            if (row.MarketValue is { } value) builder.Append(" · ").Append(FundPortfolioTextComposer.BillionToman(value)).Append(" میلیارد تومان");
            builder.Append('\n');
        }

        var more = card.Rows.Count - NamedFunds;
        if (more > 0) builder.Append("و ").Append(Integer(more)).Append(" صندوق دیگر").Append('\n');
        if (card.RelatedCategories.Count > 0)
            builder.Append("دسته‌های هم‌خانواده: ")
                .Append(string.Join("، ", card.RelatedCategories.Select(item => $"{item.Label} ({Integer(item.Count)})"))).Append('\n');
        builder.Append(GuideLine).Append('\n');
        builder.Append(NoAdviceLine);
        return builder.ToString();
    }

    /// <summary>Feature 209 requirement 5: the sum, the coverage, then the funds by total assets with their share.</summary>
    private static string ComposeAssets(FundCategoryListCard card, FundCategoryAssetsSummary assets)
    {
        var builder = new StringBuilder();
        builder.Append("جمع دارایی صندوق‌های ").Append(card.CategoryLabel).Append(": ")
            .Append(FundPortfolioTextComposer.BillionToman(assets.TotalAssets)).Append(" میلیارد تومان").Append('\n');
        builder.Append(Integer(assets.IncludedCount)).Append(" از ").Append(Integer(assets.FundCount)).Append(" صندوق · گزارش ماهانهٔ ")
            .Append(Period(assets)).Append('\n').Append('\n');

        var rank = 0;
        foreach (var row in card.Rows.Where(row => row.InSum).Take(NamedFunds))
        {
            builder.Append(Integer(++rank)).Append(". ").Append(row.Symbol ?? row.Name);
            if (row.Symbol is not null) builder.Append(" (").Append(row.Name).Append(')');
            builder.Append(" · ").Append(FundPortfolioTextComposer.BillionToman(row.TotalAssets!.Value)).Append(" میلیارد تومان");
            if (row.ShareOfSum is { } share) builder.Append(" · ").Append(Share(share));
            builder.Append('\n');
        }

        var more = card.Rows.Count(row => row.InSum) - NamedFunds;
        if (more > 0) builder.Append("و ").Append(Integer(more)).Append(" صندوق دیگر").Append('\n');
        var outside = card.Rows.Where(row => !row.InSum).Select(row => row.Symbol ?? row.Name).ToList();
        if (outside.Count > 0)
            builder.Append("بدون گزارش ماهانه یا با گزارش قدیمی (در جمع نیامده): ")
                .Append(string.Join("، ", outside.Take(NamedFunds)))
                .Append(outside.Count > NamedFunds ? $" و {Integer(outside.Count - NamedFunds)} صندوق دیگر" : string.Empty).Append('\n');
        builder.Append(AssetsSourceLine).Append('\n');
        builder.Append(NoAdviceLine);
        return builder.ToString();
    }

    /// <summary>Feature 209 requirement 6: the free reply when no fund of the category has a monthly report.</summary>
    public static string NoAssetsText(FundCategory category) =>
        $"برای صندوق‌های {FundCategories.Label(category)} هنوز گزارش ماهانه‌ای در ساپیو نداریم؛ فهرست این صندوق‌ها را می‌توانید ببینید.";

    /// <summary>«آبان ۱۴۰۵», or «مهر تا آبان ۱۴۰۵» when the summed reports span two months.</summary>
    public static string Period(FundCategoryAssetsSummary assets)
    {
        var newest = FundPortfolioTextComposer.MonthLabel(assets.NewestPeriodEndJalali);
        var oldest = FundPortfolioTextComposer.MonthLabel(assets.OldestIncludedPeriodEndJalali);
        return oldest == newest ? newest : $"{oldest} تا {newest}";
    }

    internal static string Share(decimal share)
    {
        var percent = Math.Round(share * 100m, 1, MidpointRounding.AwayFromZero);
        return Digits(percent.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', '٫')) + "٪";
    }

    /// <summary>The free one-sentence reply when a category has no fund yet.</summary>
    public static string EmptyText(FundCategory category) =>
        $"هنوز صندوقی در دستهٔ «{FundCategories.Label(category)}» در ساپیو ثبت نشده است.";

    /// <summary>The free reply when the catalog has not been built yet.</summary>
    public const string NotReadyText = "دسته‌بندی صندوق‌ها هنوز آماده نیست.";

    private static string Change(decimal percent)
    {
        var rounded = Math.Round(percent, 2, MidpointRounding.AwayFromZero);
        var text = Digits(Math.Abs(rounded).ToString("0.##", CultureInfo.InvariantCulture).Replace('.', '٫')) + "٪";
        return rounded > 0 ? "+" + text : rounded < 0 ? "−" + text : text;
    }

    internal static string Integer(int value) => Digits(value.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', '٬'));

    internal static string Digits(string text) =>
        string.Concat(text.Select(character => character is >= '0' and <= '9' ? (char)('۰' + character - '0') : character));
}

/// <summary>Reads the catalog and builds the card.</summary>
public interface IGetFundCategoryListCardUseCase
{
    Task<FundCategoryListResult> ExecuteAsync(FundCategory category, CancellationToken cancellationToken);

    /// <summary>Feature 209: the list or the assets view.</summary>
    Task<FundCategoryListResult> ExecuteAsync(FundCategory category, FundCategoryView view, CancellationToken cancellationToken) =>
        ExecuteAsync(category, cancellationToken);

    /// <summary>Feature 211: the type titles (one group or all).</summary>
    Task<FundCategoryListResult> ExecuteTypesAsync(FundTypeGroup? group, CancellationToken cancellationToken) =>
        Task.FromResult(new FundCategoryListResult(null, CatalogEmpty: false));

    /// <summary>Feature 211: the sums of the given types; an empty list compares every type.</summary>
    Task<FundCategoryListResult> ExecuteComparisonAsync(IReadOnlyList<FundCategory> categories, CancellationToken cancellationToken) =>
        Task.FromResult(new FundCategoryListResult(null, CatalogEmpty: false));
}

public sealed record FundCategoryListResult(FundCategoryListCard? Card, bool CatalogEmpty);

public sealed class GetFundCategoryListCardUseCase(IFundCategoryCatalogReader reader) : IGetFundCategoryListCardUseCase
{
    public Task<FundCategoryListResult> ExecuteAsync(FundCategory category, CancellationToken cancellationToken) =>
        ExecuteAsync(category, FundCategoryView.List, cancellationToken);

    public async Task<FundCategoryListResult> ExecuteAsync(FundCategory category, FundCategoryView view, CancellationToken cancellationToken)
    {
        var members = await reader.ReadAsync(cancellationToken);
        if (members.Count == 0) return new FundCategoryListResult(null, CatalogEmpty: true);
        var card = FundCategoryListCardBuilder.Build(category, members, view);
        return new FundCategoryListResult(card.HasRows() ? card : null, CatalogEmpty: false);
    }

    public async Task<FundCategoryListResult> ExecuteTypesAsync(FundTypeGroup? group, CancellationToken cancellationToken)
    {
        var members = await reader.ReadAsync(cancellationToken);
        if (members.Count == 0) return new FundCategoryListResult(null, CatalogEmpty: true);
        var card = FundTypesCardBuilder.BuildTypes(members, group);
        return new FundCategoryListResult(card.HasRows() ? card : null, CatalogEmpty: false);
    }

    public async Task<FundCategoryListResult> ExecuteComparisonAsync(IReadOnlyList<FundCategory> categories, CancellationToken cancellationToken)
    {
        var members = await reader.ReadAsync(cancellationToken);
        if (members.Count == 0) return new FundCategoryListResult(null, CatalogEmpty: true);
        var card = FundTypesCardBuilder.BuildComparison(members, categories);
        // A comparison with no type that has a report still answers: the card names the types without reports.
        return new FundCategoryListResult(card.Comparison is null ? null : card, CatalogEmpty: false);
    }
}
