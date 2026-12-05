using System.Globalization;
using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>What the rebuild needs of a stored report besides its lines: the file it came from and its counts.</summary>
public sealed record FundStoredReportFile(
    Guid ReportId,
    DateOnly PeriodEndDate,
    int Revision,
    string OriginalFileName,
    long SizeBytes,
    int DepositCount,
    decimal EndingValue);

/// <summary>BUG-110: the reads of the full rebuild that the stored-report reprocess store does not give.</summary>
public interface IFundReportRebuildStore
{
    Task<FundStoredReportFile?> GetReportFileAsync(Guid reportId, CancellationToken cancellationToken);
}

/// <summary>
/// One report the rebuild would change (dry-run) or changed (apply). Amounts are rial: Σ month-end value of the
/// holdings lines before and after. <see cref="SheetsAdded"/> names the sheets read today that gave no stored line.
/// </summary>
public sealed record FundRebuildItem(
    Guid ReportId,
    string FundName,
    string? Month,
    int LinesBefore,
    int LinesAfter,
    decimal ValueBefore,
    decimal ValueAfter,
    int DepositsBefore,
    int DepositsAfter,
    IReadOnlyList<string> SheetsAdded,
    IReadOnlyList<string> NewIssueCodes,
    Guid? NewReportId);

public sealed record FundRebuildResult(
    string Mode,
    int Reports,
    int ReportsChanged,
    IReadOnlyList<FundRebuildItem> Items,
    IReadOnlyList<FundReprocessReviewItem> NeedsReview);

public interface IRebuildStoredFundReportsUseCase
{
    Task<FundRebuildResult> ExecuteAsync(bool apply, string actorId, string correlationId, CancellationToken cancellationToken);
}

/// <summary>
/// BUG-110 (OQ-370): re-reads every active monthly report from its stored workbook with today's reader. A report whose
/// lines (sheet, row, name, quantities, month-end value) or deposits read differently today, for example the pages of a
/// multi-sheet table that the old reader skipped, is rebuilt on apply as a new revision of the same fund and month that
/// supersedes the active one, through the import's own commit. Instruments come from today's resolution (saved mappings
/// and manual choices first); a name it cannot resolve keeps the instrument it had. A second run finds nothing to do.
/// Unlike the BUG-107 reprocess, which corrects derived values of existing lines, this one can add and remove lines.
/// </summary>
public sealed class RebuildStoredFundReportsUseCase(
    IFundReportReprocessStore reprocessStore,
    IFundReportRebuildStore rebuildStore,
    IFundPortfolioImportStore importStore,
    IFundSecurityCatalog catalog,
    IFundMonthlyDisclosureReader reader,
    IFundPortfolioChangeNotifier notifier,
    TimeProvider clock) : IRebuildStoredFundReportsUseCase
{
    public const string DryRunMode = "dry-run";
    public const string ApplyMode = "apply";

    public async Task<FundRebuildResult> ExecuteAsync(bool apply, string actorId, string correlationId, CancellationToken cancellationToken)
    {
        var reports = await reprocessStore.GetActiveMonthlyReportsAsync(cancellationToken);
        var funds = (await importStore.GetFundsAsync(cancellationToken)).ToDictionary(fund => fund.FundId);
        var items = new List<FundRebuildItem>();
        var review = new List<FundReprocessReviewItem>();
        foreach (var report in reports)
        {
            cancellationToken.ThrowIfCancellationRequested();
            FundReprocessReviewItem Review(string reason) => new(report.ReportId, report.FundName, report.PeriodEndJalali, null, null, string.Empty, reason);

            var file = await rebuildStore.GetReportFileAsync(report.ReportId, cancellationToken);
            var content = await importStore.GetWorkbookFileAsync(report.FileSha256, cancellationToken);
            if (file is null || content is null)
            {
                review.Add(Review("workbook-missing"));
                continue;
            }

            FundMonthlyDisclosure disclosure;
            try { disclosure = reader.Read(content, file.OriginalFileName); }
            catch (InvalidDataException) { review.Add(Review("workbook-unreadable")); continue; }

            var stored = await reprocessStore.GetLinesAsync(report.ReportId, cancellationToken);
            if (Same(stored, file, disclosure)) continue;
            if (disclosure.IsBlocked || disclosure.PeriodEndDate != file.PeriodEndDate || !funds.TryGetValue(report.FundId, out var fund))
            {
                review.Add(Review(disclosure.IsBlocked ? "blocked-today" : "period-or-fund-differs"));
                continue;
            }

            var storedSheets = stored.Select(line => line.SheetIndex).ToHashSet();
            var sheetsAdded = disclosure.Lines.Where(line => !storedSheets.Contains(line.SheetIndex)).Select(line => line.SheetName)
                .Distinct(StringComparer.Ordinal).ToArray();
            var newCodes = disclosure.Issues.Where(issue => issue.Severity >= FundDisclosureIssueSeverity.Error).Select(issue => issue.Code)
                .Distinct(StringComparer.Ordinal).ToArray();
            Guid? newReportId = null;
            if (apply)
            {
                newReportId = Guid.NewGuid();
                await CommitAsync(report, file, fund, disclosure, stored, newReportId.Value, actorId, correlationId, cancellationToken);
            }

            items.Add(new(report.ReportId, report.FundName, report.PeriodEndJalali, stored.Count, disclosure.Lines.Count,
                file.EndingValue, disclosure.Lines.Sum(line => line.EndingValue ?? 0m), file.DepositCount, disclosure.Deposits.Count,
                sheetsAdded, newCodes, newReportId));
        }

        if (apply && items.Count > 0) notifier.FundsChanged();
        return new(apply ? ApplyMode : DryRunMode, reports.Count, items.Count, items, review);
    }

    /// <summary>The stored lines and deposits are what today's reader reads from the same file.</summary>
    private static bool Same(IReadOnlyList<FundStoredReportLine> stored, FundStoredReportFile file, FundMonthlyDisclosure disclosure)
    {
        if (stored.Count != disclosure.Lines.Count || file.DepositCount != disclosure.Deposits.Count) return false;
        var today = disclosure.Lines.Select(line => Key(line.SheetIndex, line.SourceRow, line.RawName, line.BeginningQuantity,
            line.PurchasedQuantity, line.SoldQuantity, line.EndingQuantity)).ToHashSet(StringComparer.Ordinal);
        if (!stored.All(line => today.Contains(Key(line.SheetIndex, line.SourceRow, line.RawName, line.BeginningQuantity,
                line.PurchasedQuantity, line.SoldQuantity, line.EndingQuantity))))
            return false;
        var value = disclosure.Lines.Sum(line => line.EndingValue ?? 0m);
        return Math.Abs(value - file.EndingValue) <= Math.Max(1m, Math.Abs(value) * 0.000001m);
    }

    private static string Key(int sheet, int row, string name, decimal begin, decimal bought, decimal sold, decimal end) =>
        string.Join('|', sheet.ToString(CultureInfo.InvariantCulture), row.ToString(CultureInfo.InvariantCulture), name.Trim(),
            Number(begin), Number(bought), Number(sold), Number(end));

    private static string Number(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    private async Task CommitAsync(
        FundStoredReport report,
        FundStoredReportFile file,
        FundIdentity fund,
        FundMonthlyDisclosure disclosure,
        IReadOnlyList<FundStoredReportLine> stored,
        Guid newReportId,
        string actorId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var (mappings, resolved) = await FundLineResolution.ResolveAsync(disclosure, importStore, catalog, cancellationToken);
        var instruments = new Dictionary<string, Guid>(resolved, StringComparer.Ordinal);
        foreach (var line in stored)
            if (line.TradingInstrumentId is { } kept && !instruments.ContainsKey(line.NormalizedName) && !mappings.ContainsKey(line.NormalizedName))
                instruments[line.NormalizedName] = kept;

        var issues = disclosure.Issues.ToList();
        if (await importStore.GetPreviousMonthAsync(fund.FundId, file.PeriodEndDate, cancellationToken) is { } prior)
            issues.AddRange(await FundPreviousMonthCheck.CompareAsync(disclosure, prior.Report, prior.Positions, mappings, instruments, importStore, cancellationToken));
        var revision = await importStore.GetLatestRevisionAsync(fund.FundId, file.PeriodEndDate, cancellationToken) + 1;
        await importStore.CommitImportAsync(new FundPortfolioImportCommit(
            Guid.Empty, newReportId, fund, false, disclosure, report.FileSha256, file.OriginalFileName, file.SizeBytes, revision,
            report.ReportId, actorId, clock.GetUtcNow(), correlationId, instruments, [], issues, IsRebuild: true), cancellationToken);
    }
}
