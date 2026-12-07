using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Domain.Financial.Valuation;

namespace FinancialCopilot.Application.FinancialData.GreenValuationRanking;

/// <summary>
/// Feature 190 requirements 2, 4 and 7: orders today's all-green shares by the requested discount (biggest first, ties
/// by symbol) and keeps at most <see cref="ListLimit"/> rows. Every row carries all five discounts so the card can be
/// re-sorted on the client.
/// </summary>
public static class GreenValuationRankingCardBuilder
{
    public const int ListLimit = 100;

    public static GreenValuationRankingCard Build(GreenValuationScreenResult screen, GreenRankingRequest request)
    {
        var ordered = Order(screen.Shares, request.Order);
        var rows = ordered
            .Take(ListLimit)
            .Select((entry, index) => Row(index + 1, entry.Share, entry.Discount))
            .ToArray();
        return new GreenValuationRankingCard(
            GreenValuationRankingCard.CurrentSchemaVersion,
            GreenRankingOrders.Code(request.Order),
            GreenRankingRequest.Clamp(request.Count),
            screen.ValuedAtUtc,
            GreenValueBuyersCardBuilder.TehranJalaliDay(screen.ValuedAtUtc),
            screen.GaugesFetchedAtUtc,
            screen.Shares.Count,
            screen.Coverage,
            rows,
            Math.Max(0, ordered.Count - rows.Length));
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
