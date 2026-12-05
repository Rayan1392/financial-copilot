using System.Text.Json;
using System.Text.Json.Nodes;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

/// <summary>
/// Change portfolio-accuracy (BUG-107): the reads and the per-report write of the stored-report reprocess. Only the
/// derived columns of a line change; raw names, quantities and amounts are never written.
/// </summary>
public sealed partial class EfCoreFundPortfolioImportStore : IFundReportReprocessStore, IFundReportRebuildStore
{
    public const string ReprocessAuditEvent = "StoredReportReprocessed";

    /// <summary>BUG-110: status history of a revision written by «بازخوانی کامل» and of the one it superseded.</summary>
    public const string RebuildEvent = "StoredReportRebuilt";

    public const string RebuildSupersededEvent = "StoredReportRebuildSuperseded";

    public async Task<FundStoredReportFile?> GetReportFileAsync(Guid reportId, CancellationToken cancellationToken)
    {
        var report = await Reports().Where(row => row.Id == reportId)
            .Select(row => new { row.Id, row.PeriodEndDate, row.SourceRevision, row.OriginalFileName, row.RawFileSizeBytes })
            .FirstOrDefaultAsync(cancellationToken);
        if (report?.PeriodEndDate is not { } periodEnd) return null;
        var deposits = await db.FundBankDepositPositions.AsNoTracking().CountAsync(row => row.ReportId == reportId, cancellationToken);
        var value = await db.FundEquityPositionSnapshots.AsNoTracking()
            .Where(row => row.ReportId == reportId && row.PositionState == FundPositionState.Ending)
            .SumAsync(row => row.MarketOrNetSaleValue ?? 0m, cancellationToken);
        return new FundStoredReportFile(report.Id, periodEnd, report.SourceRevision, report.OriginalFileName, report.RawFileSizeBytes, deposits, value);
    }

    public async Task<IReadOnlyList<FundStoredReport>> GetActiveMonthlyReportsAsync(CancellationToken cancellationToken) =>
        await (from report in Reports().Where(row => row.IsActive)
               join fund in db.InvestmentFunds.AsNoTracking() on report.FundId equals fund.Id
               orderby fund.FundName, report.PeriodEndDate
               select new FundStoredReport(report.Id, report.FundId, fund.FundSymbol ?? fund.FundName, report.PeriodEndJalali, report.FileSha256,
                   report.ParserProfileVersion))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<FundStoredReportLine>> GetLinesAsync(Guid reportId, CancellationToken cancellationToken)
    {
        var sheets = await db.FundPortfolioReportSheets.AsNoTracking().Where(row => row.ReportId == reportId)
            .ToDictionaryAsync(row => row.Id, row => (row.SheetIndex, row.OriginalSheetName), cancellationToken);
        var snapshots = (await db.FundEquityPositionSnapshots.AsNoTracking().Where(row => row.ReportId == reportId)
                .Select(row => new { row.SourceSheetId, row.SourceLogicalRow, row.PositionState, row.Quantity })
                .ToListAsync(cancellationToken))
            .ToDictionary(row => (row.SourceSheetId, row.SourceLogicalRow, row.PositionState), row => row.Quantity ?? 0m);
        var activities = await db.FundEquityPeriodActivities.AsNoTracking().Where(row => row.ReportId == reportId)
            .OrderBy(row => row.SourceSheetId).ThenBy(row => row.SourceLogicalRow)
            .Select(row => new
            {
                row.Id, row.SourceSheetId, row.SourceLogicalRow, row.RawSecurityName, row.NormalizedSecurityName, row.SecurityType,
                row.TradingInstrumentId, row.PurchasedQuantity, row.SoldQuantity, row.KnownCorporateActionAdjustment,
                row.QuantityReconciliationDifference
            })
            .ToListAsync(cancellationToken);

        return activities.Where(row => sheets.ContainsKey(row.SourceSheetId)).Select(row => new FundStoredReportLine(
                row.Id, sheets[row.SourceSheetId].SheetIndex, sheets[row.SourceSheetId].OriginalSheetName, row.SourceLogicalRow,
                row.RawSecurityName, row.NormalizedSecurityName, row.SecurityType, row.TradingInstrumentId,
                snapshots.GetValueOrDefault((row.SourceSheetId, row.SourceLogicalRow, FundPositionState.Beginning)),
                row.PurchasedQuantity ?? 0m, row.SoldQuantity ?? 0m,
                snapshots.GetValueOrDefault((row.SourceSheetId, row.SourceLogicalRow, FundPositionState.Ending)),
                row.KnownCorporateActionAdjustment, row.QuantityReconciliationDifference))
            .ToArray();
    }

    public async Task ApplyAsync(
        FundStoredReport report,
        IReadOnlyList<FundStoredLineCorrection> corrections,
        string summary,
        string actorId,
        string correlationId,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        if (corrections.Count == 0) return;
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            // One reprocess of a report at a time; a double click waits and then finds nothing left to change.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({"fund-report-reprocess:" + report.ReportId.ToString("N")}, 0))", cancellationToken);

            var byId = corrections.ToDictionary(item => item.ActivityId);
            var activities = await db.FundEquityPeriodActivities.Where(row => row.ReportId == report.ReportId && byId.Keys.Contains(row.Id))
                .ToListAsync(cancellationToken);
            var keys = activities.Select(row => (row.SourceSheetId, row.SourceLogicalRow)).ToHashSet();
            var snapshots = (await db.FundEquityPositionSnapshots.Where(row => row.ReportId == report.ReportId).ToListAsync(cancellationToken))
                .Where(row => keys.Contains((row.SourceSheetId, row.SourceLogicalRow)))
                .ToLookup(row => (row.SourceSheetId, row.SourceLogicalRow));

            foreach (var activity in activities)
            {
                var correction = byId[activity.Id];
                activity.SecurityType = correction.Kind;
                activity.TradingInstrumentId = correction.TradingInstrumentId;
                activity.KnownCorporateActionAdjustment = correction.CapitalIncreaseQuantity;
                activity.QuantityReconciliationDifference = correction.ReconciliationDifference;
                activity.ReconciliationStatus = correction.ReconciliationDifference == 0
                    ? FundEquityReconciliationStatus.Reconciled
                    : FundEquityReconciliationStatus.Unreconciled;
                activity.ActivityClassification = Classification(correction);
                activity.SourceEvidenceJson = WithEvidence(activity.SourceEvidenceJson, correction);
                activity.ParserProfileVersion = FundMonthlyDisclosureProfile.Version;
                foreach (var snapshot in snapshots[(activity.SourceSheetId, activity.SourceLogicalRow)])
                {
                    snapshot.SecurityType = correction.Kind;
                    snapshot.TradingInstrumentId = correction.TradingInstrumentId;
                    snapshot.ResolutionStatus = correction.TradingInstrumentId is null
                        ? FundSecurityResolutionStatus.Unresolved
                        : FundSecurityResolutionStatus.Resolved;
                    snapshot.SourceEvidenceJson = WithEvidence(snapshot.SourceEvidenceJson, correction);
                    snapshot.ParserProfileVersion = FundMonthlyDisclosureProfile.Version;
                }
            }

            db.FundPortfolioOperationAudits.Add(new FundPortfolioOperationAuditRow
            {
                Id = Guid.NewGuid(), EventType = ReprocessAuditEvent, ActorId = Truncate(actorId, 256), ReportId = report.ReportId,
                CorrelationId = Truncate(correlationId, 128), CreatedAtUtc = nowUtc,
                Summary = Truncate($"fund={report.FundId:D}; month={report.PeriodEndJalali}; {summary}", 1000)
            });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    private static FundEquityActivityClassification Classification(FundStoredLineCorrection correction) =>
        correction.ReconciliationDifference != 0 ? FundEquityActivityClassification.Unreconciled : correction.Change switch
        {
            FundHoldingChangeKind.NewEntry => FundEquityActivityClassification.NewPosition,
            FundHoldingChangeKind.FullExit => FundEquityActivityClassification.FullExit,
            FundHoldingChangeKind.Increase => FundEquityActivityClassification.Increased,
            FundHoldingChangeKind.Decrease => FundEquityActivityClassification.Reduced,
            FundHoldingChangeKind.Unchanged => FundEquityActivityClassification.Unchanged,
            _ => FundEquityActivityClassification.Unknown
        };

    /// <summary>Adds the keys this change writes at import to an older evidence object; the old keys stay.</summary>
    private static string WithEvidence(string? json, FundStoredLineCorrection correction)
    {
        JsonObject evidence;
        try { evidence = JsonNode.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json) as JsonObject ?? new JsonObject(); }
        catch (JsonException) { evidence = new JsonObject { ["previous"] = json }; }
        evidence["capitalIncrease"] = correction.CapitalIncreaseQuantity ?? 0m;
        evidence["isRights"] = correction.Kind == FundEquitySecurityType.PreemptiveRight;
        evidence["isRetiredSymbol"] = correction.IsRetiredSymbol;
        evidence["reprocessedBy"] = FundMonthlyDisclosureProfile.Version;
        return evidence.ToJsonString(Json);
    }
}
