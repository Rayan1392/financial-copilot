using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>One stored line of an active monthly report, as the reprocess compares it with the re-read workbook.</summary>
public sealed record FundStoredReportLine(
    Guid ActivityId,
    int SheetIndex,
    string SheetName,
    int SourceRow,
    string RawName,
    string NormalizedName,
    FundEquitySecurityType Kind,
    Guid? TradingInstrumentId,
    decimal BeginningQuantity,
    decimal PurchasedQuantity,
    decimal SoldQuantity,
    decimal EndingQuantity,
    decimal? CapitalIncreaseQuantity,
    decimal? ReconciliationDifference);

/// <summary>An active monthly report and the workbook it was read from.</summary>
public sealed record FundStoredReport(Guid ReportId, Guid FundId, string FundName, string? PeriodEndJalali, string FileSha256, string ParserProfileVersion);

/// <summary>
/// The derived values of one stored line after the reprocess. Raw names, quantities and amounts are never part of it.
/// </summary>
public sealed record FundStoredLineCorrection(
    Guid ActivityId,
    int SheetIndex,
    int SourceRow,
    FundEquitySecurityType Kind,
    Guid? TradingInstrumentId,
    decimal? CapitalIncreaseQuantity,
    decimal ReconciliationDifference,
    FundHoldingChangeKind Change,
    bool IsRetiredSymbol);

public sealed record FundReprocessChange(
    Guid ReportId,
    string FundName,
    string? Month,
    string Sheet,
    int Row,
    string Name,
    string Field,
    string? Before,
    string? After);

public sealed record FundReprocessReviewItem(Guid ReportId, string FundName, string? Month, string? Sheet, int? Row, string Name, string Reason);

/// <summary>
/// The result of one run. <see cref="Mode"/> is «dry-run» (nothing written) or «apply».
/// <see cref="RowsChanged"/> counts lines with at least one changed field.
/// </summary>
public sealed record FundReprocessResult(
    string Mode,
    int Reports,
    int ReportsChanged,
    int RowsChanged,
    IReadOnlyList<FundReprocessChange> Changes,
    IReadOnlyList<FundReprocessReviewItem> NeedsReview);

/// <summary>Change portfolio-accuracy: the reads and the one write of the stored-report reprocess (FinancialProviderDbContext).</summary>
public interface IFundReportReprocessStore
{
    Task<IReadOnlyList<FundStoredReport>> GetActiveMonthlyReportsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<FundStoredReportLine>> GetLinesAsync(Guid reportId, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the corrections of one report in one transaction under an advisory lock, with one audit row
    /// («StoredReportReprocessed») that carries the counts and the changed fields. Updates
    /// <c>FundEquityPeriodActivities</c> and both <c>FundEquityPositionSnapshots</c> of each line.
    /// </summary>
    Task ApplyAsync(
        FundStoredReport report,
        IReadOnlyList<FundStoredLineCorrection> corrections,
        string summary,
        string actorId,
        string correlationId,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken);
}

public interface IReprocessStoredFundReportsUseCase
{
    Task<FundReprocessResult> ExecuteAsync(bool apply, string actorId, string correlationId, CancellationToken cancellationToken);
}

/// <summary>
/// Change portfolio-accuracy (BUG-107): re-reads every active monthly report from its stored workbook with today's
/// reader and identity rules, and corrects the derived values of its stored lines: kind, instrument (only where the
/// stored one breaks an identity rule or is missing), capital increase, reconciliation and classification.
/// A line whose raw name or quantities read differently today is left as it is and listed for review; so is a line
/// whose stored instrument differs from today's match for another reason. Admin mappings are read, never written.
/// A second run finds nothing to change.
/// </summary>
public sealed class ReprocessStoredFundReportsUseCase(
    IFundReportReprocessStore reprocessStore,
    IFundPortfolioImportStore importStore,
    IFundSecurityCatalog catalog,
    IFundMonthlyDisclosureReader reader,
    IFundPortfolioChangeNotifier notifier,
    TimeProvider clock) : IReprocessStoredFundReportsUseCase
{
    public const string DryRunMode = "dry-run";
    public const string ApplyMode = "apply";

    public async Task<FundReprocessResult> ExecuteAsync(bool apply, string actorId, string correlationId, CancellationToken cancellationToken)
    {
        var reports = await reprocessStore.GetActiveMonthlyReportsAsync(cancellationToken);
        var changes = new List<FundReprocessChange>();
        var review = new List<FundReprocessReviewItem>();
        var rowsChanged = 0;
        var reportsChanged = 0;
        foreach (var report in reports)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var outcome = await PlanAsync(report, cancellationToken);
            review.AddRange(outcome.Review);
            if (outcome.Corrections.Count == 0) continue;

            reportsChanged++;
            rowsChanged += outcome.Corrections.Count;
            changes.AddRange(outcome.Changes);
            if (apply)
            {
                var summary = $"rows={outcome.Corrections.Count}; " + string.Join("; ", outcome.Changes
                    .GroupBy(change => change.Field).Select(group => $"{group.Key}={group.Count()}"));
                await reprocessStore.ApplyAsync(report, outcome.Corrections, summary, actorId, correlationId, clock.GetUtcNow(), cancellationToken);
            }
        }

        if (apply && reportsChanged > 0) notifier.FundsChanged();
        return new(apply ? ApplyMode : DryRunMode, reports.Count, reportsChanged, rowsChanged, changes, review);
    }

    private async Task<(IReadOnlyList<FundStoredLineCorrection> Corrections, IReadOnlyList<FundReprocessChange> Changes,
        IReadOnlyList<FundReprocessReviewItem> Review)> PlanAsync(FundStoredReport report, CancellationToken cancellationToken)
    {
        var review = new List<FundReprocessReviewItem>();
        FundReprocessReviewItem Review(string reason, FundStoredReportLine? line = null) =>
            new(report.ReportId, report.FundName, report.PeriodEndJalali, line?.SheetName, line?.SourceRow, line?.RawName ?? string.Empty, reason);

        var content = await importStore.GetWorkbookFileAsync(report.FileSha256, cancellationToken);
        if (content is null) return ([], [], [Review("workbook-missing")]);
        FundMonthlyDisclosure disclosure;
        try { disclosure = reader.Read(content, report.FileSha256 + (FundWorkbookFormat.Extension(content) ?? ".xlsx")); }
        catch (InvalidDataException) { return ([], [], [Review("workbook-unreadable")]); }

        var lines = await reprocessStore.GetLinesAsync(report.ReportId, cancellationToken);
        var read = disclosure.Lines.ToDictionary(line => (line.SheetIndex, line.SourceRow));
        var (mappings, instruments) = await FundLineResolution.ResolveAsync(
            lines.Select(line => line.NormalizedName), importStore, catalog, cancellationToken);
        var storedIds = lines.Select(line => line.TradingInstrumentId).OfType<Guid>().Distinct().ToArray();
        var catalogRows = storedIds.Length == 0 ? new Dictionary<Guid, FundInstrumentRef>() : await catalog.GetManyAsync(storedIds, cancellationToken);

        var corrections = new List<FundStoredLineCorrection>();
        var changes = new List<FundReprocessChange>();
        foreach (var stored in lines)
        {
            if (!read.TryGetValue((stored.SheetIndex, stored.SourceRow), out var line) || !SameSource(stored, line))
            {
                review.Add(Review("source-differs", stored));
                continue;
            }

            var instrument = DesiredInstrument(stored, line, instruments, catalogRows, out var reason);
            if (reason is not null) review.Add(Review(reason, stored));
            if (mappings.TryGetValue(stored.NormalizedName, out var mapping) && mapping.TradingInstrumentId is { } mapped &&
                line.Kind == FundEquitySecurityType.PreemptiveRight && catalogRows.TryGetValue(mapped, out var mappedRow) &&
                !FundIdentityGuard.IsRightsRow(mappedRow))
                review.Add(Review("mapping-conflict", stored));

            var capitalIncrease = line.CapitalIncreaseQuantity == 0 ? (decimal?)null : line.CapitalIncreaseQuantity;
            var lineChanges = new List<FundReprocessChange>();
            void Compare(string field, string? before, string? after)
            {
                if (!string.Equals(before, after, StringComparison.Ordinal))
                    lineChanges.Add(new(report.ReportId, report.FundName, report.PeriodEndJalali, stored.SheetName, stored.SourceRow, stored.RawName,
                        field, before, after));
            }

            Compare("kind", stored.Kind.ToString(), line.Kind.ToString());
            Compare("instrument", stored.TradingInstrumentId?.ToString("D"), instrument?.ToString("D"));
            Compare("capitalIncrease", Number(stored.CapitalIncreaseQuantity), Number(capitalIncrease));
            Compare("reconciliation", Number(stored.ReconciliationDifference ?? 0m), Number(line.ReconciliationDifference));
            if (lineChanges.Count == 0) continue;

            changes.AddRange(lineChanges);
            corrections.Add(new(stored.ActivityId, stored.SheetIndex, stored.SourceRow, line.Kind, instrument, capitalIncrease,
                line.ReconciliationDifference, line.Change, FundSecurityNameRules.Clean(stored.NormalizedName).IsRetiredSymbol));
        }

        return (corrections, changes, review);
    }

    /// <summary>
    /// The instrument a line should carry. A missing one is filled; a stored one is replaced only when it breaks an
    /// identity rule (a rights line on a share, or a retired-symbol line matched by name). Any other difference is
    /// left as it is and reported.
    /// </summary>
    private static Guid? DesiredInstrument(
        FundStoredReportLine stored,
        FundDisclosureLine line,
        IReadOnlyDictionary<string, Guid> resolved,
        IReadOnlyDictionary<Guid, FundInstrumentRef> catalogRows,
        out string? reviewReason)
    {
        reviewReason = null;
        var today = resolved.TryGetValue(stored.NormalizedName, out var id) ? id : (Guid?)null;
        if (stored.TradingInstrumentId is not { } current) return today;
        if (today == current) return current;

        var breaksRule = catalogRows.TryGetValue(current, out var row) && !FundIdentityGuard.MayTake(stored.NormalizedName, row) ||
                         line.Kind == FundEquitySecurityType.PreemptiveRight && row is not null && !FundIdentityGuard.IsRightsRow(row);
        if (breaksRule) return today;
        if (today is not null) reviewReason = "instrument-differs";
        return current;
    }

    private static bool SameSource(FundStoredReportLine stored, FundDisclosureLine line) =>
        string.Equals(stored.RawName.Trim(), line.RawName.Trim(), StringComparison.Ordinal) &&
        stored.BeginningQuantity == line.BeginningQuantity && stored.PurchasedQuantity == line.PurchasedQuantity &&
        stored.SoldQuantity == line.SoldQuantity && stored.EndingQuantity == line.EndingQuantity;

    private static string? Number(decimal? value) => value?.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
}
