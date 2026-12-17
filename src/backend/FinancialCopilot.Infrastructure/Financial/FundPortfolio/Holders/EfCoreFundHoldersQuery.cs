using FinancialCopilot.Application.FinancialData.FundPortfolio;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.Holders;

/// <summary>
/// Feature 180: the lines of one share in the active monthly reports of the window (BUG-169: the asked months back from
/// the newest full month, plus any newer partial month; see <see cref="FundReportMonthCoverage"/>). Bounded
/// reads: the month list, the reports of the window, the share's activities and snapshots by instrument id (index
/// <c>TradingInstrumentId, PeriodEndDate</c>) or by a mapped name, the funds, and the count of unresolved names.
/// </summary>
public sealed class EfCoreFundHoldersQuery(FinancialProviderDbContext db) : IFundHoldersQuery
{
    private const string Provider = FundMonthlyDisclosureProfile.ProviderName;

    public async Task<FundHoldersSource> ReadAsync(IReadOnlyCollection<Guid> instrumentIds, int months, CancellationToken cancellationToken)
    {
        var reports = db.FundPortfolioReports.AsNoTracking()
            .Where(row => row.ProviderName == Provider && row.IsActive && row.PeriodEndDate != null);

        // Report months: the Jalali month of the period end; one date stands for each month.
        var periods = await reports.Select(row => new { PeriodEndDate = row.PeriodEndDate!.Value, row.PeriodEndJalali })
            .Distinct().ToListAsync(cancellationToken);
        var monthsOnFile = periods
            .GroupBy(period => MonthKey(period.PeriodEndDate, period.PeriodEndJalali))
            .Select(group => group.OrderByDescending(period => period.PeriodEndDate).First())
            .OrderByDescending(period => period.PeriodEndDate)
            .ToArray();

        // BUG-169: funds per month over the newest report months, so a thin newest month (still being filed) is marked
        // partial and the window reaches back to the newest full month.
        var counted = monthsOnFile.Take(FundHoldersWindow.MaximumMonths * 2).ToArray();
        var fundsPerMonth = new Dictionary<string, int>(StringComparer.Ordinal);
        if (counted.Length > 0)
        {
            var countedKeys = counted.Select(period => MonthKey(period.PeriodEndDate, period.PeriodEndJalali)).ToHashSet(StringComparer.Ordinal);
            var countedSince = periods.Where(period => countedKeys.Contains(MonthKey(period.PeriodEndDate, period.PeriodEndJalali)))
                .Min(period => period.PeriodEndDate);
            var filings = await reports.Where(row => row.PeriodEndDate >= countedSince)
                .Select(row => new { row.FundId, PeriodEndDate = row.PeriodEndDate!.Value, row.PeriodEndJalali })
                .Distinct().ToListAsync(cancellationToken);
            fundsPerMonth = filings
                .GroupBy(row => MonthKey(row.PeriodEndDate, row.PeriodEndJalali), StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Select(row => row.FundId).Distinct().Count(), StringComparer.Ordinal);
        }

        var window = FundReportMonthCoverage.Window(
                counted.Select(period => new FundReportMonthCoverage.MonthFunds<FundHoldersMonth>(
                    new FundHoldersMonth(period.PeriodEndDate, period.PeriodEndJalali),
                    fundsPerMonth.GetValueOrDefault(MonthKey(period.PeriodEndDate, period.PeriodEndJalali)))).ToArray(),
                months)
            .Select(item => item.Month with { IsPartial = item.IsPartial })
            .ToArray();
        if (window.Length == 0) return new FundHoldersSource([], [], new Dictionary<Guid, IReadOnlyList<DateOnly>>(), [], 0);

        var monthOf = window.ToDictionary(month => MonthKey(month.PeriodEndDate, month.PeriodEndJalali), month => month.PeriodEndDate);
        var since = periods.Where(period => monthOf.ContainsKey(MonthKey(period.PeriodEndDate, period.PeriodEndJalali)))
            .Min(period => period.PeriodEndDate);
        var windowReports = (await reports.Where(row => row.PeriodEndDate >= since)
                .Select(row => new { row.Id, row.FundId, PeriodEndDate = row.PeriodEndDate!.Value, row.PeriodEndJalali })
                .ToListAsync(cancellationToken))
            .Select(row => (row.Id, row.FundId, Month: monthOf.GetValueOrDefault(MonthKey(row.PeriodEndDate, row.PeriodEndJalali))))
            .Where(row => row.Month != default)
            .ToDictionary(row => row.Id);

        var ids = instrumentIds.Distinct().ToArray();

        // Names stored without an instrument in the window's reports, and the admin's saved decisions for them, read
        // as the import reads them (full name, then the name without parentheses, BUG-095).
        var unresolvedLines = (await db.FundEquityPeriodActivities.AsNoTracking()
                .Where(row => row.PeriodEndDate >= since && row.TradingInstrumentId == null &&
                              row.SecurityType != FundEquitySecurityType.PreemptiveRight)
                .Select(row => new { row.ReportId, row.NormalizedSecurityName, row.SecurityType })
                .ToListAsync(cancellationToken))
            .Where(row => windowReports.ContainsKey(row.ReportId))
            .ToArray();
        var mappings = await EfCoreFundPortfolioImportStore.ReadMappingsAsync(
            db, unresolvedLines.Select(row => row.NormalizedSecurityName).Distinct(StringComparer.Ordinal).ToArray(), cancellationToken);
        var idSet = ids.ToHashSet();
        var mappedNames = mappings.Where(pair => pair.Value.TradingInstrumentId is { } mapped && idSet.Contains(mapped))
            .Select(pair => pair.Key).ToArray();
        var unresolvedNotCounted = unresolvedLines
            .Where(row => row.SecurityType is FundEquitySecurityType.OrdinaryEquity or FundEquitySecurityType.Unresolved)
            .Select(row => row.NormalizedSecurityName)
            .Distinct(StringComparer.Ordinal)
            .Count(name => !mappings.ContainsKey(name));

        var activities = (await db.FundEquityPeriodActivities.AsNoTracking()
                .Where(row => row.PeriodEndDate >= since && row.SecurityType != FundEquitySecurityType.PreemptiveRight &&
                              (row.TradingInstrumentId != null && ids.Contains(row.TradingInstrumentId.Value) ||
                               row.TradingInstrumentId == null && mappedNames.Contains(row.NormalizedSecurityName)))
                .Select(row => new
                {
                    row.ReportId, row.SourceSheetId, row.SourceLogicalRow, row.PurchasedQuantity, row.PurchaseCostAmount,
                    row.SaleProceedsAmount, row.TradingInstrumentId, row.NormalizedSecurityName
                })
                .ToListAsync(cancellationToken))
            .Where(row => windowReports.ContainsKey(row.ReportId))
            .ToArray();
        var snapshots = (await db.FundEquityPositionSnapshots.AsNoTracking()
                .Where(row => row.PeriodEndDate >= since && row.SecurityType != FundEquitySecurityType.PreemptiveRight &&
                              (row.TradingInstrumentId != null && ids.Contains(row.TradingInstrumentId.Value) ||
                               row.TradingInstrumentId == null && mappedNames.Contains(row.NormalizedSecurityName)))
                .Select(row => new
                {
                    row.ReportId, row.SourceSheetId, row.SourceLogicalRow, row.PositionState, row.Quantity, row.MarketOrNetSaleValue,
                    row.WeightOfTotalAssetsPercentage
                })
                .ToListAsync(cancellationToken))
            .Where(row => windowReports.ContainsKey(row.ReportId))
            .GroupBy(row => (row.ReportId, row.SourceSheetId, row.SourceLogicalRow, row.PositionState))
            .ToDictionary(group => group.Key, group => group.First());

        var lines = activities.Select(row =>
        {
            var report = windowReports[row.ReportId];
            snapshots.TryGetValue((row.ReportId, row.SourceSheetId, row.SourceLogicalRow, FundPositionState.Beginning), out var beginning);
            snapshots.TryGetValue((row.ReportId, row.SourceSheetId, row.SourceLogicalRow, FundPositionState.Ending), out var ending);
            var purchase = FundHoldingChange.IsBonusShares(row.PurchasedQuantity ?? 0m, row.PurchaseCostAmount ?? 0m) ? 0m : row.PurchaseCostAmount ?? 0m;
            return new FundHoldersLine(
                report.FundId, report.Month, window.First(month => month.PeriodEndDate == report.Month).PeriodEndJalali,
                beginning?.Quantity ?? 0m, ending?.Quantity ?? 0m, ending?.WeightOfTotalAssetsPercentage / 100m,
                ending?.MarketOrNetSaleValue, purchase, row.SaleProceedsAmount ?? 0m,
                row.TradingInstrumentId ?? mappings.GetValueOrDefault(row.NormalizedSecurityName)?.TradingInstrumentId);
        }).ToArray();

        var fundIds = windowReports.Values.Select(row => row.FundId).Distinct().ToArray();
        var funds = await db.InvestmentFunds.AsNoTracking().Where(row => fundIds.Contains(row.Id))
            .Select(row => new FundHoldersFundRef(row.Id, row.FundName, row.FundSymbol, row.OfficialName))
            .ToListAsync(cancellationToken);
        var reportsByFund = windowReports.Values.GroupBy(row => row.FundId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<DateOnly>)group.Select(row => row.Month).Distinct().ToArray());

        return new FundHoldersSource(window, funds, reportsByFund, lines, unresolvedNotCounted);
    }

    private static string MonthKey(DateOnly periodEnd, string? jalali) =>
        FundJalaliMonth.Parse(jalali) is { } month ? $"j:{month.Year}/{month.Month}" : $"g:{periodEnd.Year}/{periodEnd.Month}";
}
