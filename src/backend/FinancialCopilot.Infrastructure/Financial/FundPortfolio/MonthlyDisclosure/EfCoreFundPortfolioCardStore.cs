using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

/// <summary>
/// Feature 179 slice 2: the reads of the fund card. One report is a few hundred lines, read in four bounded queries
/// (activities, snapshots, deposits, one issue count).
/// </summary>
public sealed partial class EfCoreFundPortfolioImportStore : IFundPortfolioCardStore
{
    private const string PreviousMonthMismatchCode = "PREVIOUS_MONTH_MISMATCH";

    public async Task<IReadOnlyList<FundPortfolioMonthRef>> GetActiveMonthsAsync(Guid fundId, CancellationToken cancellationToken) =>
        await Reports().Where(row => row.FundId == fundId && row.IsActive)
            .OrderByDescending(row => row.PeriodEndDate)
            .Select(row => new FundPortfolioMonthRef(row.Id, row.PeriodEndDate!.Value, row.PeriodEndJalali))
            .ToListAsync(cancellationToken);

    public async Task<FundPortfolioCardSource?> GetReportSourceAsync(Guid reportId, CancellationToken cancellationToken)
    {
        var report = await Reports().Where(row => row.Id == reportId)
            .Select(row => new { row.Id, row.PeriodEndDate, row.PeriodEndJalali, row.PeriodStartJalali, row.ImportedAtUtc, row.TotalAssetsAmount })
            .FirstOrDefaultAsync(cancellationToken);
        if (report is null) return null;

        var activities = await db.FundEquityPeriodActivities.AsNoTracking().Where(row => row.ReportId == reportId)
            .OrderBy(row => row.SourceSheetId).ThenBy(row => row.SourceLogicalRow)
            .Select(row => new
            {
                row.SourceSheetId, row.SourceLogicalRow, row.RawSecurityName, row.NormalizedSecurityName, row.SecurityType,
                row.TradingInstrumentId, row.PurchasedQuantity, row.PurchaseCostAmount, row.SoldQuantity, row.SaleProceedsAmount,
                row.KnownCorporateActionAdjustment
            })
            .ToListAsync(cancellationToken);
        var snapshots = (await db.FundEquityPositionSnapshots.AsNoTracking().Where(row => row.ReportId == reportId)
                .Select(row => new
                {
                    row.SourceSheetId, row.SourceLogicalRow, row.PositionState, row.Quantity, row.MarketOrNetSaleValue,
                    row.WeightOfTotalAssetsPercentage
                })
                .ToListAsync(cancellationToken))
            .ToDictionary(row => (row.SourceSheetId, row.SourceLogicalRow, row.PositionState));
        var deposits = await db.FundBankDepositPositions.AsNoTracking().Where(row => row.ReportId == reportId)
            .Select(row => row.WeightOfTotalAssetsPercentage).ToListAsync(cancellationToken);
        var mismatches = await db.FundPortfolioExtractionIssues.AsNoTracking()
            .CountAsync(row => row.ReportId == reportId && row.IssueCode == PreviousMonthMismatchCode, cancellationToken);
        var completeness = await db.FundPortfolioExtractionIssues.AsNoTracking()
            .Where(row => row.ReportId == reportId && FundDisclosureIssueCodes.Completeness.Contains(row.IssueCode))
            .Select(row => row.IssueCode).Distinct().ToListAsync(cancellationToken);

        var lines = activities.Select(row =>
        {
            snapshots.TryGetValue((row.SourceSheetId, row.SourceLogicalRow, FundPositionState.Beginning), out var beginning);
            snapshots.TryGetValue((row.SourceSheetId, row.SourceLogicalRow, FundPositionState.Ending), out var ending);
            return new FundPortfolioStoredLine(
                row.RawSecurityName, row.NormalizedSecurityName, row.SecurityType, row.TradingInstrumentId,
                beginning?.Quantity ?? 0m, row.PurchasedQuantity ?? 0m, row.PurchaseCostAmount, row.SoldQuantity ?? 0m,
                row.SaleProceedsAmount, ending?.Quantity ?? 0m, ending?.MarketOrNetSaleValue,
                ending?.WeightOfTotalAssetsPercentage / 100m, Math.Abs(row.KnownCorporateActionAdjustment ?? 0m));
        }).ToArray();

        return new FundPortfolioCardSource(
            report.Id, report.PeriodEndDate!.Value, report.PeriodEndJalali, report.PeriodStartJalali, report.ImportedAtUtc,
            report.TotalAssetsAmount, lines, deposits.Select(weight => weight / 100m).ToArray(), mismatches, completeness);
    }
}
