using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Domain.Financial.Valuation;

namespace FinancialCopilot.Application.FinancialData.GreenValuationRanking;

/// <summary>
/// Feature 190 requirements 2, 4 and 7, change «paged-paid-list»: orders today's all-green shares by the requested
/// discount (biggest first, ties by symbol) and keeps only the requested page, with ranks in the whole list. The other
/// rows never leave the server, so a later page is always a new (paid) question.
/// </summary>
public static class GreenValuationRankingCardBuilder
{
    public static readonly IReadOnlyList<ValuationDiscountOrder> ChipOrders =
    [
        ValuationDiscountOrder.Average, ValuationDiscountOrder.Weakest, ValuationDiscountOrder.Pe,
        ValuationDiscountOrder.Ps, ValuationDiscountOrder.Equilibrium
    ];

    public static GreenValuationRankingCard Build(GreenValuationScreenResult screen, GreenRankingRequest request)
    {
        var ordered = Order(screen.Shares, request.Order);
        var rows = ordered
            .Skip(request.Offset)
            .Take(GreenRankingRequest.ClampSize(request.Size))
            .Select((entry, index) => Row(request.Offset + index + 1, entry.Share, entry.Discount))
            .ToArray();
        var shown = request.Offset + rows.Length;
        var next = rows.Length > 0 && shown < ordered.Count
            ? GreenRankingQuestions.Page(request.Order, shown + 1, shown + GreenRankingRequest.PageSize)
            : null;
        return new GreenValuationRankingCard(
            GreenValuationRankingCard.CurrentSchemaVersion,
            GreenRankingOrders.Code(request.Order),
            request.Offset,
            screen.ValuedAtUtc,
            GreenValueBuyersCardBuilder.TehranJalaliDay(screen.ValuedAtUtc),
            screen.GaugesFetchedAtUtc,
            screen.Shares.Count,
            screen.Coverage,
            rows,
            next,
            ChipOrders
                .Select(order => new GreenRankingOrderChoice(
                    GreenRankingOrders.Code(order),
                    GreenRankingOrders.LabelFa(order),
                    GreenRankingQuestions.Page(order, 1, GreenRankingRequest.PageSize)))
                .ToArray(),
            GreenValuationRankingPricing.CreditsPerPage);
    }

    /// <summary>The shares with their discounts, in the order: biggest discount first, then symbol (ordinal).</summary>
    public static IReadOnlyList<(GreenValuationShare Share, ValuationDiscount Discount)> Order(
        IEnumerable<GreenValuationShare> shares, ValuationDiscountOrder order) =>
        shares
            .Select(share => (Share: share, Discount: DiscountOf(share)))
            .OrderByDescending(entry => entry.Discount.By(order))
            .ThenBy(entry => entry.Share.Symbol, StringComparer.Ordinal)
            .ToArray();

    /// <summary>A screened share is all-green by construction (Feature 184 screen), so its verdict is rebuilt as green.</summary>
    public static ValuationDiscount DiscountOf(GreenValuationShare share) =>
        ValuationDiscount.Create(
            new ValuationVerdict(GaugeVerdict.Green, GaugeVerdict.Green, GaugeVerdict.Green),
            share.PeToday, share.PeMean, share.PsToday, share.PsMean, share.Price, share.EquilibriumMedian);

    private static GreenValuationRankingRow Row(int rank, GreenValuationShare share, ValuationDiscount discount) =>
        new(rank,
            share.Symbol,
            share.CompanyName,
            share.Isin,
            new GreenValueGauges(share.PeToday, share.PeMean, share.PsToday, share.PsMean, share.Price, share.EquilibriumMedian),
            share.PriceDate,
            discount.Pe,
            discount.Ps,
            discount.Equilibrium,
            discount.Average,
            discount.Weakest);
}
