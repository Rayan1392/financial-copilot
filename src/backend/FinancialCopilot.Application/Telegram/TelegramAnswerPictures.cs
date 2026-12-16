using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.FinancialData.GreenValuationRanking;
using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Application.FinancialData.ValuationGauges;

namespace FinancialCopilot.Application.Telegram;

/// <summary>
/// Feature 191 changes «valuation-gauge-images» and «answer-card-images»: the answers Telegram sends as the web share
/// picture of their card. The names are the page's request kinds.
/// </summary>
public enum AnswerPictureKind
{
    ValuationGauges,
    FundPortfolio,
    FundHolders,
    MajorShareholders,
    ShareholderHoldings,
    GreenValueBuyers,
    GreenValuationRanking,
    FundCategoryList,
    TechnicalOverview,
    SymbolSnapshot,
    ImeCompanyProducts
}

/// <summary>One answer card to draw: its kind, the typed card as the API sends it to the web, and a name for the file.</summary>
public sealed record AnswerPicture(AnswerPictureKind Kind, object Card, string Name)
{
    /// <summary>
    /// The card of this response that the web shows as a card with a share picture; null when the web shows text.
    /// Gauges need a displayable card and the list cards a row, as on the web.
    /// </summary>
    public static AnswerPicture? Select(AiQueryResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (response.ValuationGaugeCards is { } gauges)
            return gauges.HasDisplayableData() ? new(AnswerPictureKind.ValuationGauges, gauges, gauges.Symbol) : null;
        // Feature 209: the one-fund total assets answer is a sentence, not a picture.
        if (response.FundPortfolioCard is { } portfolio)
            return portfolio.TotalAssetsOnly ? null : new(AnswerPictureKind.FundPortfolio, portfolio, portfolio.Symbol ?? portfolio.FundName);
        if (response.FundHoldersCard is { } fundHolders)
            return new(AnswerPictureKind.FundHolders, fundHolders, fundHolders.Symbol);
        if (response.MajorShareholdersCard is { } shareholders)
            return new(AnswerPictureKind.MajorShareholders, shareholders, shareholders.Symbol);
        if (response.ShareholderHoldingsCard is { } holdings)
            return holdings.HasRows() ? new(AnswerPictureKind.ShareholderHoldings, holdings, holdings.Holders[0].Name) : null;
        if (response.GreenValueBuyersCard is { } buyers)
            return new(AnswerPictureKind.GreenValueBuyers, buyers, buyers.BuyerKind);
        if (response.GreenValuationRankingCard is { } ranking)
            return new(AnswerPictureKind.GreenValuationRanking, ranking, "green-ranking");
        if (response.FundCategoryListCard is { } categoryList)
            // Feature 211: the types list goes as text; the comparison as its picture.
            return categoryList.HasRows() && !categoryList.IsTypesView
                ? new(AnswerPictureKind.FundCategoryList, categoryList, categoryList.CategoryCode)
                : null;
        // Feature 199 phase 1 D3: the daily overview card.
        if (response.TechnicalOverviewCard is { } technical)
            return new(AnswerPictureKind.TechnicalOverview, technical, technical.Symbol);
        // Feature 214 (AC-9): the company products card goes as its picture; the 208 trend and list stay text.
        if (response.ImeProductPriceCard is { Mode: ImeProductPriceCardMode.CompanyProducts } imeProducts)
            return imeProducts.HasRows() ? new(AnswerPictureKind.ImeCompanyProducts, imeProducts, imeProducts.Symbol) : null;
        // Change «symbol-card-enrich» (owner, 2026-12-16): the symbol-only card goes as its picture, like the web share.
        if (response.SymbolSnapshotResult is { } snapshot)
            return snapshot.HasData() ? new(AnswerPictureKind.SymbolSnapshot, snapshot, snapshot.Symbol) : null;
        return null;
    }
}

public interface ITelegramAnswerPictureRenderer
{
    /// <summary>
    /// Draws the web share picture of the answer card (light theme). Throws when the picture cannot be made, or is too
    /// large for a photo while file delivery is off; the caller then sends the answer's text.
    /// </summary>
    TelegramAssistantMediaAttachment Render(AnswerPicture picture);
}

/// <summary>
/// The caption under an answer card picture: the card's title and its data date only (the picture carries every
/// fact); a holder search with more matches says how many. Titles follow the web cards.
/// </summary>
public static class TelegramAnswerPictureCaption
{
    public static string Compose(AnswerPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (picture.Card is ValuationGaugeCardsResult gauges)
            return ValuationGaugeTextComposer.PictureCaption(gauges);

        var (title, date) = picture.Card switch
        {
            FundPortfolioCard portfolio => ($"پرتفوی صندوق {portfolio.Symbol ?? portfolio.OfficialName ?? portfolio.FundName}",
                Line("ماه گزارش", portfolio.PeriodEndJalali)),
            FundHoldersCard holders => ($"صندوق‌ها و {holders.Symbol}",
                Line("آخرین ماه", holders.Months.Count == 0 ? null : holders.Months[^1].PeriodEndJalali)),
            MajorShareholdersCard shareholders => ($"سهامداران عمدهٔ {shareholders.Symbol}", Line("تاریخ", shareholders.AsOf.Jalali)),
            ShareholderHoldingsCard holdings => ($"سهم‌های {holdings.Holders[0].Name}", Line("تاریخ", holdings.Holders[0].AsOf.Jalali)),
            GreenValueBuyersCard buyers => (buyers.BuyerKind == "major_holders"
                    ? "سهامداران عمدهٔ خریدار سهام سه‌سبز"
                    : "صندوق‌های خریدار سهام سه‌سبز",
                Line("ارزش‌گذاری", buyers.ValuedOnJalali)),
            GreenValuationRankingCard ranking => ("سهام سه‌سبز امروز", Line("ارزش‌گذاری", ranking.ValuedOnJalali)),
            FundCategoryListCard { Comparison: { } comparison } => (comparison.AllTypes
                    ? "مقایسهٔ جمع دارایی انواع صندوق‌ها"
                    : $"مقایسهٔ جمع دارایی صندوق‌های {string.Join("، ", comparison.Rows.Select(row => row.Label))}",
                Line("گزارش ماهانه", FundTypesTextComposer.Period(comparison))),
            FundCategoryListCard categoryList => ($"صندوق‌های {categoryList.CategoryLabel}", Line("قیمت‌ها", categoryList.PricesAsOfJalali)),
            TechnicalOverviewCard technical => ($"خلاصهٔ تکنیکال {technical.Symbol}",
                "پس از معاملات " + TechnicalFa.Date(technical.TradingDate) + "\n" + technical.Disclaimer),
            SymbolSnapshotResult snapshot => ($"خلاصهٔ نماد {snapshot.Symbol}",
                Line("تاریخ معامله", snapshot.Price.TradingDateJalali)),
            ImeProductPriceCard { CompanyProducts: { } products } ime => ($"محصولات {ime.Symbol} در بورس کالا",
                $"{ime.FromLabelFa} تا {ime.ToLabelFa}\n" + ImeCompanyProductsCardBuilder.PictureCaptionLine(products)),
            _ => throw new ArgumentException($"No caption for {picture.Kind}.", nameof(picture))
        };
        var builder = new StringBuilder("📊 ").Append(title);
        if (date is not null)
            builder.AppendLine().Append(date);
        if (picture.Card is ShareholderHoldingsCard { } matched && OtherHolders(matched) is > 0 and var others)
            builder.AppendLine().Append(Digits(others.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                .Append(" سهامدار دیگر هم با این نام پیدا شد.");
        return builder.ToString();
    }

    private static int OtherHolders(ShareholderHoldingsCard card) => card.Holders.Count - 1 + card.MoreHolders;

    private static string? Line(string label, string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : $"{label}: {Digits(value)}";

    private static string Digits(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
            builder.Append(character is >= '0' and <= '9' ? (char)('۰' + (character - '0')) : character);
        return builder.ToString();
    }
}
