using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.Holders;

namespace FinancialCopilot.Infrastructure.Financial.GreenValueBuyers;

/// <summary>
/// Feature 184 requirements 3–4: the latest report month's lines of the all-green shares, through the Feature 180 rules
/// (one share = every ordinary-share board of its issuer and company; governed mappings applied; rights left out;
/// purchases without bonus lines). Only the funds that filed that month are returned. Read only.
/// </summary>
public sealed class EfCoreGreenValueFundBuyersQuery(EfCoreFundShareInstruments instruments, IFundHoldersQuery holders)
    : IGreenValueFundBuyersQuery
{
    public async Task<GreenFundBuyersSource> ReadAsync(IReadOnlyCollection<string> isins, CancellationToken cancellationToken)
    {
        var byIsin = await instruments.FindByIsinsAsync(isins, cancellationToken);
        var isinOf = new Dictionary<Guid, string>();
        foreach (var (isin, ids) in byIsin.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            foreach (var id in ids)
                isinOf.TryAdd(id, isin);

        // One report month: the newest full month (BUG-169: a thin newer month, still being filed, does not stand for it).
        var source = await holders.ReadAsync(isinOf.Keys.ToArray(), 1, cancellationToken);
        if (source.Months.Count == 0) return new GreenFundBuyersSource(null, [], [], 0);

        var month = source.Months.FirstOrDefault(item => !item.IsPartial) ?? source.Months[0];
        var filed = source.ReportsByFund.Where(pair => pair.Value.Contains(month.PeriodEndDate)).Select(pair => pair.Key).ToHashSet();
        var lines = source.Lines
            .Where(line => filed.Contains(line.FundId) && line.InstrumentId is { } id && isinOf.ContainsKey(id))
            .Select(line => new GreenFundBuyLine(line.FundId, isinOf[line.InstrumentId!.Value], line.PurchaseAmount, line.SaleAmount, line.EndingWeight))
            .ToArray();
        return new GreenFundBuyersSource(
            month,
            source.Funds.Where(fund => filed.Contains(fund.FundId)).ToArray(),
            lines,
            source.UnresolvedNotCounted);
    }
}
