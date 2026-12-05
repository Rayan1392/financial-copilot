using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.Application.FinancialData.GreenValueBuyers;

/// <summary>
/// Feature 184 requirements 4–5 and 9: the card from today's green shares and the latest month's fund lines. Pure.
/// A fund buys a share when its purchases (bonus shares left out) minus its sales of that share, over all the share's
/// boards, are above zero. Shares are ordered by total net buy (OQ-378), then buyer count, then symbol; funds likewise.
/// </summary>
public static class GreenValueBuyersCardBuilder
{
    public const int ListLimit = 50;

    public static GreenValueBuyersCard BuildForFunds(GreenValuationScreenResult screen, GreenFundBuyersSource source)
    {
        var filed = source.FundsFiled.ToDictionary(fund => fund.FundId);
        var shareByIsin = screen.Shares.ToDictionary(share => share.Isin, StringComparer.Ordinal);

        // One net figure per fund and share; the month-end weight is the sum of the share's boards.
        var buys = source.Lines
            .Where(line => filed.ContainsKey(line.FundId) && shareByIsin.ContainsKey(line.Isin))
            .GroupBy(line => (line.FundId, line.Isin))
            .Select(group => (
                group.Key.FundId,
                group.Key.Isin,
                Net: group.Sum(line => line.PurchaseAmount - line.SaleAmount),
                Weight: group.Any(line => line.EndingWeight is not null) ? group.Sum(line => line.EndingWeight ?? 0m) : (decimal?)null))
            .Where(buy => buy.Net > 0m)
            .ToArray();

        var shares = buys.GroupBy(buy => buy.Isin)
            .Select(group =>
            {
                var share = shareByIsin[group.Key];
                var buyers = group
                    .Select(buy => FundBuyer(filed[buy.FundId], buy.Net, buy.Weight))
                    .OrderByDescending(buyer => buyer.NetAmount).ThenBy(buyer => buyer.Name, StringComparer.Ordinal)
                    .ToArray();
                return new GreenValueShareRow(share.Symbol, share.CompanyName, share.Isin, Gauges(share), buyers.Length,
                    buyers.Sum(buyer => buyer.NetAmount), buyers);
            })
            .OrderByDescending(row => row.NetAmount).ThenByDescending(row => row.BuyerCount).ThenBy(row => row.Symbol, StringComparer.Ordinal)
            .ToArray();

        var funds = buys.GroupBy(buy => buy.FundId)
            .Select(group =>
            {
                var fund = filed[group.Key];
                var bought = group
                    .Select(buy => new GreenValueBuyerShare(shareByIsin[buy.Isin].Symbol, buy.Net, buy.Weight))
                    .OrderByDescending(share => share.NetAmount).ThenBy(share => share.Symbol, StringComparer.Ordinal)
                    .ToArray();
                return new GreenValueBuyerRow(fund.FundId.ToString("D"), FundName(fund), fund.Symbol, bought.Length,
                    bought.Sum(share => share.NetAmount), bought);
            })
            .OrderByDescending(row => row.NetAmount).ThenByDescending(row => row.ShareCount).ThenBy(row => row.Name, StringComparer.Ordinal)
            .ToArray();

        return new GreenValueBuyersCard(
            GreenValueBuyersCard.CurrentSchemaVersion,
            GreenValueBuyerKinds.Funds,
            source.Month?.PeriodEndDate,
            source.Month?.PeriodEndJalali,
            screen.ValuedAtUtc,
            TehranJalaliDay(screen.ValuedAtUtc),
            screen.GaugesFetchedAtUtc,
            new GreenValueTiles(screen.Shares.Count, shares.Length, funds.Length, shares.Sum(row => row.NetAmount)),
            screen.Coverage,
            source.FundsFiled.Count,
            source.UnresolvedNotCounted,
            shares.Take(ListLimit).ToArray(),
            Math.Max(0, shares.Length - ListLimit),
            funds.Take(ListLimit).ToArray(),
            Math.Max(0, funds.Length - ListLimit));
    }

    /// <summary>The Tehran calendar day of an instant, as «1405/09/14».</summary>
    public static string TehranJalaliDay(DateTimeOffset instant) =>
        Ingestion.ShamsiMonthCalculator.FormatJalaliDate(
            DateOnly.FromDateTime(instant.ToOffset(ValuationGauges.ValuationGaugeQuoteSelection.TehranOffset).DateTime));

    private static GreenValueShareBuyer FundBuyer(FundPortfolio.Holders.FundHoldersFundRef fund, decimal net, decimal? weight) =>
        new(fund.FundId.ToString("D"), FundName(fund), fund.Symbol, net, weight);

    private static string FundName(FundPortfolio.Holders.FundHoldersFundRef fund) =>
        FundPortfolioTextComposer.FundName(fund.Symbol, fund.OfficialName, fund.FundName);

    private static GreenValueGauges Gauges(GreenValuationShare share) =>
        new(share.PeToday, share.PeMean, share.PsToday, share.PsMean, share.Price, share.EquilibriumMedian);
}
