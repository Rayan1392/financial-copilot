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
    bool HasPortfolio);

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
    public const int CurrentSchemaVersion = 1;

    public bool HasRows() => Rows.Count > 0;
}

/// <summary>Builds the card from the catalog; no I/O.</summary>
public static class FundCategoryListCardBuilder
{
    public const int PageSize = 30;
    public const string GuidePath = "/funds-guide";

    public static FundCategoryListCard Build(FundCategory category, IReadOnlyList<FundCategoryMember> members)
    {
        var rows = members
            .Where(member => member.Category == category)
            .OrderByDescending(member => member.MarketValue.HasValue)
            .ThenByDescending(member => member.MarketValue ?? 0m)
            .ThenBy(member => member.Symbol ?? member.Name, StringComparer.Ordinal)
            .Select(member => new FundCategoryListRow(member.Symbol, member.Name, member.LastPrice, member.ChangePercent,
                member.MarketValue, member.HasPortfolio))
            .ToList();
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
            $"{GuidePath}#{FundCategories.Code(category)}");
    }
}

/// <summary>Feature 187: the one text of the answer (stored message text, API text and Telegram reply).</summary>
public static class FundCategoryListTextComposer
{
    /// <summary>Telegram and the stored text name this many funds; the web card shows them all.</summary>
    public const int NamedFunds = 30;

    public const string NoAdviceLine = "این فهرست توصیهٔ خرید یا فروش نیست.";
    public const string GuideLine = "توضیح هر دسته در صفحهٔ «راهنمای انواع صندوق‌ها» در ساپیو آمده است.";

    public static string Compose(FundCategoryListCard card)
    {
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

    private static string Integer(int value) => Digits(value.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', '٬'));

    private static string Digits(string text) =>
        string.Concat(text.Select(character => character is >= '0' and <= '9' ? (char)('۰' + character - '0') : character));
}

/// <summary>Reads the catalog and builds the card.</summary>
public interface IGetFundCategoryListCardUseCase
{
    Task<FundCategoryListResult> ExecuteAsync(FundCategory category, CancellationToken cancellationToken);
}

public sealed record FundCategoryListResult(FundCategoryListCard? Card, bool CatalogEmpty);

public sealed class GetFundCategoryListCardUseCase(IFundCategoryCatalogReader reader) : IGetFundCategoryListCardUseCase
{
    public async Task<FundCategoryListResult> ExecuteAsync(FundCategory category, CancellationToken cancellationToken)
    {
        var members = await reader.ReadAsync(cancellationToken);
        if (members.Count == 0) return new FundCategoryListResult(null, CatalogEmpty: true);
        var card = FundCategoryListCardBuilder.Build(category, members);
        return new FundCategoryListResult(card.HasRows() ? card : null, CatalogEmpty: false);
    }
}
