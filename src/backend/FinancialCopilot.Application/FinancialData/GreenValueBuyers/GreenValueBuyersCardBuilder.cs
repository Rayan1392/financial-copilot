using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.Shareholders;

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
                    buyers.Sum(buyer => buyer.NetAmount ?? 0m), buyers);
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
                    bought.Sum(share => share.NetAmount ?? 0m), bought);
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

    /// <summary>
    /// Requirement 7: each green share's newest list against the window's base (Feature 182 rules: the base is the list
    /// in force N days before the newest session; for the latest change, no change when the latest session confirmed the
    /// list unchanged), valued with today's price. Shares with fewer than two lists, or whose lists are gone, are left out.
    /// </summary>
    public static IReadOnlyList<GreenHolderComparison> CompareHolders(
        GreenValuationScreenResult screen, IReadOnlyList<GreenHolderLists> lists, ShareholdingWindow window)
    {
        var shareByIsin = screen.Shares.ToDictionary(share => share.Isin, StringComparer.Ordinal);
        var comparisons = new List<GreenHolderComparison>();
        foreach (var item in lists)
        {
            if (!shareByIsin.TryGetValue(item.Isin, out var share) || item.SnapshotDays.Count == 0) continue;
            var byDay = item.Snapshots.GroupBy(snapshot => snapshot.ObservedOn).ToDictionary(group => group.Key, group => group.First());
            if (!byDay.TryGetValue(item.SnapshotDays.Max(), out var newest) || newest.Holdings.Count == 0) continue;
            if (ShareholdingWindowBases.Choose(item.SnapshotDays, window, newest.ConfirmedThrough) is not { } chosen) continue;
            if (window == ShareholdingWindow.Latest && !newest.Dates.ChangedOnLatestSession)
                chosen = new ShareholdingWindowBase(newest.ObservedOn, false);
            if (!byDay.TryGetValue(chosen.Date, out var @base)) continue;
            var changes = ShareholdingChangeSet.Build(window, chosen, newest.ObservedOn, @base.Holdings, newest.Holdings, share.Price);
            comparisons.Add(new GreenHolderComparison(share, changes, newest.Dates.AsOf.Date));
        }

        return comparisons;
    }

    /// <summary>
    /// Requirements 7–8: a holder buys a share when it entered the list or raised its holding (in a capital change, its
    /// percent). Value = shares bought × today's price, in rial; none for an entry or a capital change. Holders are one
    /// row per folded name key. Ordered by total value, then buyer count, then symbol; holders likewise.
    /// </summary>
    public static GreenValueBuyersCard BuildForHolders(
        GreenValuationScreenResult screen, IReadOnlyList<GreenHolderComparison> comparisons, ShareholdingWindow window)
    {
        var buys = comparisons
            .SelectMany(comparison => comparison.Changes.Items
                .Where(item => item.Kind is HolderChangeKind.Entered or HolderChangeKind.Increased)
                .Select(item => (comparison.Share, Item: item)))
            .ToArray();

        var shares = buys.GroupBy(buy => buy.Share.Isin, StringComparer.Ordinal)
            .Select(group =>
            {
                var share = group.First().Share;
                var buyers = group
                    .Select(buy => new GreenValueShareBuyer(buy.Item.Key, buy.Item.Name, null, Rial(buy.Item), Fraction(buy.Item.CurrentPercent),
                        Change(buy.Item), buy.Item.Kind == HolderChangeKind.Entered ? null : buy.Item.PercentDelta))
                    .OrderByDescending(buyer => buyer.NetAmount ?? 0m).ThenByDescending(buyer => buyer.PercentDelta ?? 0m)
                    .ThenByDescending(buyer => buyer.EndingWeight ?? 0m).ThenBy(buyer => buyer.Key, StringComparer.Ordinal)
                    .ToArray();
                return new GreenValueShareRow(share.Symbol, share.CompanyName, share.Isin, Gauges(share), buyers.Length,
                    buyers.Sum(buyer => buyer.NetAmount ?? 0m), buyers);
            })
            .OrderByDescending(row => row.NetAmount).ThenByDescending(row => row.BuyerCount).ThenBy(row => row.Symbol, StringComparer.Ordinal)
            .ToArray();

        // An unnamed individual («شخص حقیقی») is a different person in each row (BUG-149: its row key is unique in the share):
        // one row per individual per share, named with the share.
        var holders = buys.GroupBy(buy => ShareholderName.IsUnnamedIndividual(buy.Item.Key) ? $"{buy.Item.Key}:{buy.Share.Isin}" : buy.Item.Key,
                StringComparer.Ordinal)
            .Select(group =>
            {
                var bought = group
                    .Select(buy => new GreenValueBuyerShare(buy.Share.Symbol, Rial(buy.Item), Fraction(buy.Item.CurrentPercent), Change(buy.Item),
                        buy.Item.Kind == HolderChangeKind.Entered ? null : buy.Item.PercentDelta))
                    .OrderByDescending(share => share.NetAmount ?? 0m).ThenBy(share => share.Symbol, StringComparer.Ordinal)
                    .ToArray();
                var first = group.First();
                var name = ShareholderName.IsUnnamedIndividual(first.Item.Key) ? $"{first.Item.Name} ({first.Share.Symbol})" : first.Item.Name;
                return new GreenValueBuyerRow(group.Key, name, null, bought.Length, bought.Sum(share => share.NetAmount ?? 0m), bought);
            })
            .OrderByDescending(row => row.NetAmount).ThenByDescending(row => row.ShareCount).ThenBy(row => row.Key, StringComparer.Ordinal)
            .ToArray();

        var asOf = comparisons.Count == 0 ? (DateOnly?)null : comparisons.Max(comparison => comparison.AsOf);
        return new GreenValueBuyersCard(
            GreenValueBuyersCard.CurrentSchemaVersion,
            GreenValueBuyerKinds.MajorHolders,
            asOf,
            asOf is { } day ? Ingestion.ShamsiMonthCalculator.FormatJalaliDate(day) : null,
            screen.ValuedAtUtc,
            TehranJalaliDay(screen.ValuedAtUtc),
            screen.GaugesFetchedAtUtc,
            new GreenValueTiles(screen.Shares.Count, shares.Length, holders.Length, shares.Sum(row => row.NetAmount)),
            screen.Coverage,
            comparisons.Count,
            0,
            shares.Take(ListLimit).ToArray(),
            Math.Max(0, shares.Length - ListLimit),
            holders.Take(ListLimit).ToArray(),
            Math.Max(0, holders.Length - ListLimit),
            ShareholdingWindows.Code(window),
            screen.Shares.Count - comparisons.Count,
            comparisons.Count(comparison => comparison.Changes.Partial));
    }

    private const decimal RialPerToman = 10m;

    private static decimal? Rial(ShareholdingChangeItem item) => item.ValueToman * RialPerToman;

    private static decimal? Fraction(decimal? percent) => percent / 100m;

    private static string Change(ShareholdingChangeItem item) =>
        item.Kind == HolderChangeKind.Entered ? GreenValueHolderChanges.Entered : GreenValueHolderChanges.Increased;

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
