using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;

/// <summary>
/// Feature 180 requirements 6–8: the one computation of the fund holders card from the lines of one share. Each fund and
/// month is classified by <see cref="FundHoldingChange.Classify"/>; a month the fund filed without a line of the share
/// counts as not held. Every fund is judged by its own newest report in the window (BUG-169): a fund that did not file
/// the newest month counts with its older report, and a fund that filed a newer partial month counts with that report.
/// </summary>
public static class FundHoldersCardBuilder
{
    /// <summary>At most this many rows per list in the payload; the full count is in <see cref="FundHoldersCard.Counts"/>.</summary>
    public const int ListLimit = 300;

    public static FundHoldersCard Build(
        FundShareRef share,
        FundHoldersRequest request,
        FundHoldersSource source)
    {
        var window = request.Window;
        var monthsOldestFirst = source.Months.Reverse().ToArray();
        // BUG-169: "the latest month" is the newest full month; a newer partial month does not stand for it.
        var latestMonth = FundHoldersWindowMonths.LatestFull(monthsOldestFirst)?.PeriodEndDate;
        var lineByFundMonth = source.Lines
            .GroupBy(line => (line.FundId, line.PeriodEndDate))
            .ToDictionary(group => group.Key, group => Sum(group.ToArray()));
        var fundsWithLines = source.Lines.Select(line => line.FundId).ToHashSet();

        var histories = source.Funds
            .Where(fund => fundsWithLines.Contains(fund.FundId))
            .Select(fund => (Fund: fund, History: History(fund.FundId, source, monthsOldestFirst, lineByFundMonth)))
            .Where(item => item.History.Count > 0)
            .ToArray();

        FundHoldersFund Row(FundHoldersFundRef fund, IReadOnlyList<FundHoldersFundMonth> history, FundHoldersFundMonth? @event)
        {
            var latest = history[^1];
            return new FundHoldersFund(
                fund.FundId, fund.FundName, fund.Symbol, fund.OfficialName,
                latest.PeriodEndDate, latest.PeriodEndJalali, latest.PeriodEndDate >= latestMonth,
                latest.EndingQuantity, latest.EndingWeight, latest.EndingValue, latest.Change,
                @event?.PeriodEndDate, @event?.PeriodEndJalali, @event?.EndingWeight,
                history.Sum(month => month.PurchaseAmount), history.Sum(month => month.SaleAmount),
                history);
        }

        FundHoldersFundMonth? Newest(IReadOnlyList<FundHoldersFundMonth> history, params FundHoldingChangeKind[] kinds) =>
            history.LastOrDefault(month => kinds.Any(kind => month.Change == kind.ToString()));

        var holders = histories.Where(item => item.History[^1].EndingQuantity > 0)
            .Select(item => Row(item.Fund, item.History, null));
        IOrderedEnumerable<FundHoldersFund> ordered = request.Order switch
        {
            FundHoldersOrder.Value => holders.OrderByDescending(row => row.EndingValue ?? -1m).ThenByDescending(row => row.EndingWeight ?? -1m),
            FundHoldersOrder.Quantity => holders.OrderByDescending(row => row.EndingQuantity).ThenByDescending(row => row.EndingWeight ?? -1m),
            _ => holders.OrderByDescending(row => row.EndingWeight ?? -1m).ThenByDescending(row => row.EndingValue ?? -1m)
        };
        var holderRows = ordered.ThenBy(row => row.FundName, StringComparer.Ordinal).ToArray();

        var entries = histories
            .Select(item => (item, Event: Newest(item.History, FundHoldingChangeKind.NewEntry)))
            .Where(pair => pair.Event is not null)
            .Select(pair => Row(pair.item.Fund, pair.item.History, pair.Event))
            .OrderByDescending(row => row.EventPeriodEnd).ThenByDescending(row => row.EventWeight ?? -1m)
            .ThenBy(row => row.FundName, StringComparer.Ordinal).ToArray();
        var exits = histories
            .Select(item => (item, Event: Newest(item.History, FundHoldingChangeKind.FullExit)))
            .Where(pair => pair.Event is not null)
            .Select(pair => Row(pair.item.Fund, pair.item.History, pair.Event))
            .OrderByDescending(row => row.EventPeriodEnd).ThenByDescending(row => row.SaleAmount)
            .ThenBy(row => row.FundName, StringComparer.Ordinal).ToArray();
        var buyers = histories
            .Where(item => Newest(item.History, FundHoldingChangeKind.NewEntry, FundHoldingChangeKind.Increase) is not null)
            .Select(item => Row(item.Fund, item.History, null))
            .OrderByDescending(row => row.PurchaseAmount).ThenBy(row => row.FundName, StringComparer.Ordinal).ToArray();
        var sellers = histories
            .Where(item => Newest(item.History, FundHoldingChangeKind.FullExit, FundHoldingChangeKind.Decrease) is not null)
            .Select(item => Row(item.Fund, item.History, null))
            .OrderByDescending(row => row.SaleAmount).ThenBy(row => row.FundName, StringComparer.Ordinal).ToArray();

        var perMonth = monthsOldestFirst.Select(month =>
        {
            var filed = source.ReportsByFund.Count(pair => pair.Value.Contains(month.PeriodEndDate));
            var lines = source.Lines.Where(line => line.PeriodEndDate == month.PeriodEndDate).ToArray();
            var held = lines.GroupBy(line => line.FundId).Count(group => group.Sum(line => line.EndingQuantity) > 0);
            return new FundHoldersMonthCount(month.PeriodEndDate, month.PeriodEndJalali, filed, held,
                lines.Sum(line => line.PurchaseAmount) - lines.Sum(line => line.SaleAmount), month.IsPartial);
        }).ToArray();

        // BUG-169: the basis of the answer, each fund counted once in the month of its newest report in the window.
        var newestReport = source.ReportsByFund.Values
            .Select(dates => dates.Where(date => monthsOldestFirst.Any(month => month.PeriodEndDate == date)).DefaultIfEmpty().Max())
            .Where(date => date != default)
            .GroupBy(date => date)
            .ToDictionary(group => group.Key, group => group.Count());
        var basis = monthsOldestFirst
            .Select(month => new FundHoldersBasisMonth(month.PeriodEndDate, month.PeriodEndJalali, month.IsPartial,
                newestReport.GetValueOrDefault(month.PeriodEndDate)))
            .ToArray();

        var holdersAtStart = histories.Count(item => item.History[0].BeginningQuantity > 0);
        return new FundHoldersCard(
            share.Symbol,
            share.CompanyName,
            FundHoldersMeasures.Code(request.Measure),
            request.Order.ToString().ToLowerInvariant(),
            monthsOldestFirst,
            window.RequestedMonths,
            window.Capped,
            source.Funds.Count,
            latestMonth is { } latest ? source.ReportsByFund.Count(pair => pair.Value.Contains(latest)) : 0,
            source.UnresolvedNotCounted,
            new FundHoldersTiles(holderRows.Length, holdersAtStart, entries.Length, exits.Length,
                source.Lines.Sum(line => line.PurchaseAmount) - source.Lines.Sum(line => line.SaleAmount)),
            perMonth,
            new FundHoldersListCounts(holderRows.Length, entries.Length, exits.Length, buyers.Length, sellers.Length),
            holderRows.Take(ListLimit).ToArray(),
            entries.Take(ListLimit).ToArray(),
            exits.Take(ListLimit).ToArray(),
            buyers.Take(ListLimit).ToArray(),
            sellers.Take(ListLimit).ToArray(),
            basis);
    }

    /// <summary>The months the fund filed in the window, oldest first, each with the share's lines added together.</summary>
    private static IReadOnlyList<FundHoldersFundMonth> History(
        Guid fundId,
        FundHoldersSource source,
        IReadOnlyList<FundHoldersMonth> monthsOldestFirst,
        IReadOnlyDictionary<(Guid, DateOnly), FundHoldersLine> lineByFundMonth)
    {
        var filed = source.ReportsByFund.TryGetValue(fundId, out var dates) ? dates : [];
        return monthsOldestFirst
            .Where(month => filed.Contains(month.PeriodEndDate))
            .Select(month =>
            {
                lineByFundMonth.TryGetValue((fundId, month.PeriodEndDate), out var line);
                var beginning = line?.BeginningQuantity ?? 0m;
                var ending = line?.EndingQuantity ?? 0m;
                return new FundHoldersFundMonth(
                    month.PeriodEndDate, month.PeriodEndJalali, beginning, ending,
                    line?.EndingWeight is { } weight ? Math.Round(weight, 6) : null, line?.EndingValue,
                    line?.PurchaseAmount ?? 0m, line?.SaleAmount ?? 0m,
                    FundHoldingChange.Classify(beginning, ending).ToString());
            })
            .ToArray();
    }

    private static FundHoldersLine Sum(IReadOnlyList<FundHoldersLine> lines)
    {
        var first = lines[0];
        return lines.Count == 1
            ? first
            : first with
            {
                BeginningQuantity = lines.Sum(line => line.BeginningQuantity),
                EndingQuantity = lines.Sum(line => line.EndingQuantity),
                EndingWeight = SumOrNull(lines.Select(line => line.EndingWeight)),
                EndingValue = SumOrNull(lines.Select(line => line.EndingValue)),
                PurchaseAmount = lines.Sum(line => line.PurchaseAmount),
                SaleAmount = lines.Sum(line => line.SaleAmount)
            };
    }

    private static decimal? SumOrNull(IEnumerable<decimal?> values)
    {
        decimal? total = null;
        foreach (var value in values)
            if (value is { } amount) total = (total ?? 0m) + amount;
        return total;
    }
}

/// <summary>Feature 180 requirement 10: the share's instruments, the reports in the window, the card or a typed no-data reason.</summary>
public sealed class GetFundHoldersCardUseCase(
    IFundShareInstruments instruments,
    IFundHoldersQuery query) : IGetFundHoldersCardUseCase
{
    public async Task<FundHoldersResult> ExecuteAsync(Guid? companyId, string symbol, FundHoldersRequest request, CancellationToken cancellationToken)
    {
        var window = request.Window;
        var share = await instruments.FindAsync(companyId, symbol, cancellationToken);
        if (share is null || share.InstrumentIds.Count == 0) return new(null, FundHoldersFailure.NotAListedShare, window);

        var source = await query.ReadAsync(share.InstrumentIds, window.Months, cancellationToken);
        if (source.Months.Count == 0) return new(null, FundHoldersFailure.NoReports, window);

        var card = FundHoldersCardBuilder.Build(share, request, source);
        var months = card.Months;
        var monthsRead = card.FullWindowMonths();
        return card.HasRows()
            ? new(card, FundHoldersFailure.None, window, source.Funds.Count, monthsRead, months)
            : new(null, FundHoldersFailure.NoFundHolds, window, source.Funds.Count, monthsRead, months);
    }
}
