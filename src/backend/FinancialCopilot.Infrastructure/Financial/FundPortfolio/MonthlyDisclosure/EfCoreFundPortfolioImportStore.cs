using System.Text.Json;
using FinancialCopilot.Application.FinancialData.FundPortfolio;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

/// <summary>
/// Feature 179: persistence of the monthly import in the fund tables of specs 100/102 (FinancialProviderDbContext).
/// Only funds and reports of provider «MonthlyDisclosure» are read or written; the v1 rows are left alone.
/// </summary>
public sealed partial class EfCoreFundPortfolioImportStore(FinancialProviderDbContext db) : IFundPortfolioImportStore
{
    private const string Provider = FundMonthlyDisclosureProfile.ProviderName;
    private const string XlsxMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private static readonly TimeSpan ConfirmedPreviewRetention = TimeSpan.FromDays(1);
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task SaveWorkbookFileAsync(string fileSha256, byte[] content, string originalFileName, string contentType, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var name = Truncate(originalFileName, 512);
        var type = Truncate(string.IsNullOrWhiteSpace(contentType) ? XlsxMime : contentType, 256);
        // Same bytes, same row: a second upload of one file keeps the first copy.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "FundPortfolioWorkbookFiles" ("FileSha256", "Content", "SizeBytes", "ContentType", "OriginalFileName", "CreatedAtUtc")
            VALUES ({fileSha256}, {content}, {content.LongLength}, {type}, {name}, {nowUtc})
            ON CONFLICT ("FileSha256") DO NOTHING
            """, cancellationToken);
    }

    public async Task<byte[]?> GetWorkbookFileAsync(string fileSha256, CancellationToken cancellationToken) =>
        await db.FundPortfolioWorkbookFiles.AsNoTracking().Where(row => row.FileSha256 == fileSha256)
            .Select(row => row.Content).FirstOrDefaultAsync(cancellationToken);

    public async Task CreatePreviewAsync(FundPortfolioImportPreviewRecord preview, CancellationToken cancellationToken)
    {
        db.FundPortfolioImportPreviews.Add(new FundPortfolioImportPreviewRow
        {
            Id = preview.Id, FileSha256 = preview.FileSha256, OriginalFileName = Truncate(preview.OriginalFileName, 512),
            SizeBytes = preview.SizeBytes, ActorId = Truncate(preview.ActorId, 256), ParserProfileVersion = FundMonthlyDisclosureProfile.Version,
            CreatedAtUtc = preview.CreatedAtUtc, ExpiresAtUtc = preview.ExpiresAtUtc, Status = preview.Status
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<FundPortfolioImportPreviewRecord?> GetPreviewAsync(Guid previewId, CancellationToken cancellationToken) =>
        await db.FundPortfolioImportPreviews.AsNoTracking().Where(row => row.Id == previewId)
            .Select(row => new FundPortfolioImportPreviewRecord(row.Id, row.FileSha256, row.OriginalFileName, row.SizeBytes, row.ActorId,
                row.CreatedAtUtc, row.ExpiresAtUtc, row.Status, row.ConfirmedReportId, row.ConfirmedOutcome))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task MarkPreviewConfirmedAsync(Guid previewId, Guid reportId, string outcome, CancellationToken cancellationToken) =>
        await db.FundPortfolioImportPreviews.Where(row => row.Id == previewId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.Status, FundImportPreviewStatus.Confirmed)
                .SetProperty(row => row.ConfirmedReportId, reportId)
                .SetProperty(row => row.ConfirmedOutcome, outcome), cancellationToken);

    public async Task<int> DeleteExpiredPreviewsAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var confirmedBefore = nowUtc - ConfirmedPreviewRetention;
        var deleted = await db.FundPortfolioImportPreviews
            .Where(row => (row.Status == FundImportPreviewStatus.Open && row.ExpiresAtUtc <= nowUtc) ||
                          (row.Status == FundImportPreviewStatus.Confirmed && row.CreatedAtUtc <= confirmedBefore))
            .ExecuteDeleteAsync(cancellationToken);
        await db.FundPortfolioWorkbookFiles
            .Where(file => !db.FundPortfolioImportPreviews.Any(preview => preview.FileSha256 == file.FileSha256) &&
                           !db.FundPortfolioReports.Any(report => report.ProviderName == Provider && report.FileSha256 == file.FileSha256))
            .ExecuteDeleteAsync(cancellationToken);
        return deleted;
    }

    public async Task<IReadOnlyList<FundIdentity>> GetFundsAsync(CancellationToken cancellationToken)
    {
        var rows = await db.InvestmentFunds.AsNoTracking().Where(row => row.ProviderName == Provider && row.IsActive)
            .OrderBy(row => row.FundName).ToListAsync(cancellationToken);
        return rows.Select(ToIdentity).ToArray();
    }

    public async Task<FundIdentity?> GetFundAsync(Guid fundId, CancellationToken cancellationToken)
    {
        var row = await db.InvestmentFunds.AsNoTracking().FirstOrDefaultAsync(row => row.Id == fundId && row.ProviderName == Provider, cancellationToken);
        return row is null ? null : ToIdentity(row);
    }

    public async Task UpdateFundIdentityAsync(FundIdentity identity, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var row = await db.InvestmentFunds.FirstOrDefaultAsync(row => row.Id == identity.FundId && row.ProviderName == Provider, cancellationToken)
            ?? throw new InvalidOperationException("Fund not found.");
        row.FundSymbol = identity.Symbol;
        row.TradingInstrumentId = identity.TradingInstrumentId;
        // Feature 206: unlinking a fund keeps its old symbol as the Codal symbol; other callers pass it through unchanged.
        row.CodalSymbol = string.IsNullOrWhiteSpace(identity.CodalSymbol) ? null : Truncate(identity.CodalSymbol.Trim(), 40);
        row.OfficialName = identity.OfficialName is null ? null : Truncate(identity.OfficialName, 512);
        row.AliasesJson = JsonSerializer.Serialize(identity.Aliases, Json);
        row.UpdatedAtUtc = nowUtc;
        await SaveOrConflictAsync("نماد یا نام صندوق هم‌زمان برای صندوق دیگری ثبت شد.", cancellationToken);
    }

    /// <summary>
    /// The saved mapping of each name: the one saved for the name itself, else the one saved for its
    /// <see cref="FundSecurityName.BaseName"/> (BUG-095: a mapping saved for «ملی صنایع مس ایران» serves
    /// «ملی صنایع مس ایران (فملی)»). Every reader of saved mappings goes through this method.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, FundSecurityMapping>> GetMappingsAsync(IReadOnlyCollection<string> normalizedNames, CancellationToken cancellationToken)
    {
        if (normalizedNames.Count == 0) return new Dictionary<string, FundSecurityMapping>(StringComparer.Ordinal);
        return await ReadMappingsAsync(db, normalizedNames, cancellationToken);
    }

    /// <summary>Shared with the Feature 180 holders query, so both read mappings the same way.</summary>
    internal static async Task<Dictionary<string, FundSecurityMapping>> ReadMappingsAsync(
        FinancialProviderDbContext context,
        IReadOnlyCollection<string> normalizedNames,
        CancellationToken cancellationToken)
    {
        var names = normalizedNames.Where(name => name.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        var bases = names.ToDictionary(name => name, FundSecurityName.BaseName, StringComparer.Ordinal);
        var keys = names.Concat(bases.Values).Where(name => name.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        var rows = keys.Length == 0
            ? []
            : await context.FundPortfolioGovernedMappings.AsNoTracking()
                .Where(row => row.MappingType == FundPortfolioMappingReviewType.SecurityNameMapping && row.IsApproved && keys.Contains(row.RawValue))
                .ToListAsync(cancellationToken);
        var saved = new Dictionary<string, FundSecurityMapping>(StringComparer.Ordinal);
        foreach (var row in rows)
            if (ReadMapping(row.RawValue, row.ResolutionJson) is { } mapping) saved[row.RawValue] = mapping;

        var result = new Dictionary<string, FundSecurityMapping>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            if (saved.TryGetValue(name, out var own)) result[name] = own;
            // The line keeps its own name; only the decision comes from the base name. A rights line («آریا دانا (تقدم)»)
            // or a retired symbol is another security than its base name, so it never takes the base name's decision
            // (change unresolved-backfill, 2026-12-05: «آریا دانا (تقدم)» took «آریا دانا» → ولانا).
            else if (saved.TryGetValue(bases[name], out var fromBase) && !QualifiesIdentity(name)) result[name] = fromBase with { NormalizedName = name };
        }

        return result;
    }

    /// <summary>Whether the name's parentheses or prefix make it another security than its base name (rights, retired symbol).</summary>
    private static bool QualifiesIdentity(string name) =>
        FundSecurityNameRules.Clean(name) is { IsRights: true } or { IsRetiredSymbol: true };

    /// <summary>
    /// BUG-110: a rebuild revision shares the file of the revision it supersedes, so the active one is preferred, then
    /// the newest.
    /// </summary>
    public async Task<StoredFundReportRef?> FindReportByFileAsync(string fileSha256, CancellationToken cancellationToken) =>
        await Reports().Where(row => row.FileSha256 == fileSha256).OrderByDescending(row => row.IsActive).ThenByDescending(row => row.ImportedAtUtc)
            .Select(ToRef()).FirstOrDefaultAsync(cancellationToken);

    public async Task<StoredFundReportRef?> GetActiveReportAsync(Guid fundId, DateOnly periodEndDate, CancellationToken cancellationToken) =>
        await Reports().Where(row => row.FundId == fundId && row.PeriodEndDate == periodEndDate && row.IsActive)
            .Select(ToRef()).FirstOrDefaultAsync(cancellationToken);

    public async Task<int> GetLatestRevisionAsync(Guid fundId, DateOnly periodEndDate, CancellationToken cancellationToken) =>
        await Reports().Where(row => row.FundId == fundId && row.PeriodEndDate == periodEndDate)
            .MaxAsync(row => (int?)row.SourceRevision, cancellationToken) ?? 0;

    public async Task<(StoredFundReportRef Report, IReadOnlyList<FundStoredPosition> Positions)?> GetPreviousMonthAsync(
        Guid fundId, DateOnly periodEndDate, CancellationToken cancellationToken)
    {
        var report = await Reports().Where(row => row.FundId == fundId && row.IsActive && row.PeriodEndDate < periodEndDate)
            .OrderByDescending(row => row.PeriodEndDate).Select(ToRef()).FirstOrDefaultAsync(cancellationToken);
        if (report is null) return null;
        var positions = await db.FundEquityPositionSnapshots.AsNoTracking()
            .Where(row => row.ReportId == report.ReportId && row.PositionState == FundPositionState.Ending)
            .Select(row => new FundStoredPosition(row.NormalizedSecurityName, row.TradingInstrumentId, row.Quantity ?? 0m))
            .ToListAsync(cancellationToken);
        return (report, positions);
    }

    public async Task CommitImportAsync(FundPortfolioImportCommit commit, CancellationToken cancellationToken)
    {
        var disclosure = commit.Disclosure;
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (commit.IsNewFund)
                db.InvestmentFunds.Add(new InvestmentFundRow
                {
                    Id = commit.Fund.FundId, FundName = Truncate(commit.Fund.NameInReports, 512),
                    NormalizedFundName = Truncate(FundSecurityName.Normalize(commit.Fund.NameInReports), 512),
                    FundSymbol = commit.Fund.Symbol, ProviderName = Provider, IsActive = true,
                    TradingInstrumentId = commit.Fund.TradingInstrumentId, OfficialName = commit.Fund.OfficialName is null ? null : Truncate(commit.Fund.OfficialName, 512),
                    AliasesJson = JsonSerializer.Serialize(commit.Fund.Aliases, Json),
                    CodalSymbol = string.IsNullOrWhiteSpace(commit.Fund.CodalSymbol) ? null : Truncate(commit.Fund.CodalSymbol, 40),
                    CreatedAtUtc = commit.ImportedAtUtc, UpdatedAtUtc = commit.ImportedAtUtc
                });

            if (commit.SupersedesReportId is { } superseded)
            {
                var previous = await db.FundPortfolioReports.FirstAsync(row => row.Id == superseded, cancellationToken);
                previous.IsActive = false;
                previous.ParseStatus = FundPortfolioParseStatus.Superseded;
                // The old revision must stop being active before the new one is inserted (filtered unique index).
                await SaveOrConflictAsync("گزارش این ماه هم‌زمان تغییر کرد.", cancellationToken);
                db.FundPortfolioReportStatusHistory.Add(History(superseded, FundPortfolioParseStatus.Superseded,
                    commit.IsRebuild ? RebuildSupersededEvent : "MonthlyImportSuperseded", commit));
            }

            var hasErrors = commit.Issues.Any(issue => issue.Severity >= FundDisclosureIssueSeverity.Error);
            var status = hasErrors ? FundPortfolioParseStatus.NeedsReview : FundPortfolioParseStatus.Parsed;
            db.FundPortfolioReports.Add(new FundPortfolioReportRow
            {
                Id = commit.ReportId, FundId = commit.Fund.FundId, ProviderName = Provider, ReportType = FundPortfolioReportType.MonthlyPortfolio,
                PeriodStartJalali = disclosure.PeriodStartJalali, PeriodEndJalali = disclosure.PeriodEndJalali,
                PeriodStartDate = disclosure.PeriodStartDate, PeriodEndDate = disclosure.PeriodEndDate,
                OriginalFileName = Truncate(commit.OriginalFileName, 512), FileSha256 = commit.FileSha256,
                RawStorageKey = $"db:{commit.FileSha256}", RawFileSizeBytes = commit.SizeBytes, RawMimeType = XlsxMime,
                ParserProfileVersion = FundMonthlyDisclosureProfile.Version, ParseStatus = status, SourceRevision = commit.Revision,
                ImportedAtUtc = commit.ImportedAtUtc, CorrelationId = Truncate(commit.CorrelationId, 128), SupersedesReportId = commit.SupersedesReportId,
                TotalAssetsAmount = disclosure.TotalAssets, TotalAssetsSource = disclosure.TotalAssetsSource?.ToString(),
                IsActive = true, ImportedByActorId = Truncate(commit.ActorId, 256)
            });

            var sheetIds = new Dictionary<int, Guid>();
            foreach (var sheet in disclosure.Sheets)
            {
                var id = Guid.NewGuid();
                sheetIds[sheet.Index] = id;
                db.FundPortfolioReportSheets.Add(new FundPortfolioReportSheetRow
                {
                    Id = id, ReportId = commit.ReportId, OriginalSheetName = Truncate(sheet.Name, 256),
                    NormalizedSheetName = Truncate(FundSecurityName.Normalize(sheet.Name), 256), LogicalSheetType = SheetType(sheet.Role),
                    SheetIndex = sheet.Index, ClassificationConfidence = sheet.Role == "Other" ? 0m : 1m,
                    HeaderFingerprint = $"role:{sheet.Role}", ParserProfileVersion = FundMonthlyDisclosureProfile.Version
                });
            }

            foreach (var line in disclosure.Lines) AddLine(commit, line, sheetIds[line.SheetIndex]);
            foreach (var deposit in disclosure.Deposits) AddDeposit(commit, deposit, sheetIds[deposit.SheetIndex]);
            foreach (var issue in commit.Issues)
                db.FundPortfolioExtractionIssues.Add(new FundPortfolioExtractionIssueRow
                {
                    Id = Guid.NewGuid(), ReportId = commit.ReportId,
                    SheetId = issue.SheetName is null ? null : disclosure.Sheets.Where(sheet => sheet.Name == issue.SheetName).Select(sheet => (Guid?)sheetIds[sheet.Index]).FirstOrDefault(),
                    Severity = issue.Severity switch
                    {
                        FundDisclosureIssueSeverity.Info => FundExtractionIssueSeverity.Info,
                        FundDisclosureIssueSeverity.Warning => FundExtractionIssueSeverity.Warning,
                        FundDisclosureIssueSeverity.Error => FundExtractionIssueSeverity.Error,
                        _ => FundExtractionIssueSeverity.Fatal
                    },
                    IssueCode = Truncate(issue.Code, 128), SourceAddress = issue.Address, RawValue = issue.RawValue is null ? null : Truncate(issue.RawValue, 2000),
                    Message = Truncate(issue.Message, 2000), ParserProfileVersion = FundMonthlyDisclosureProfile.Version, CreatedAtUtc = commit.ImportedAtUtc
                });

            await UpsertMappingsAsync(commit, cancellationToken);
            db.FundPortfolioReportStatusHistory.Add(History(commit.ReportId, status,
                commit.IsRebuild ? RebuildEvent : commit.SupersedesReportId is null ? "MonthlyImportConfirmed" : "MonthlyImportReplaced", commit));

            var preview = await db.FundPortfolioImportPreviews.FirstOrDefaultAsync(row => row.Id == commit.PreviewId, cancellationToken);
            if (preview is not null)
            {
                preview.Status = FundImportPreviewStatus.Confirmed;
                preview.ConfirmedReportId = commit.ReportId;
                preview.ConfirmedOutcome = commit.SupersedesReportId is null ? nameof(FundImportOutcome.Imported) : nameof(FundImportOutcome.Replaced);
            }

            await SaveOrConflictAsync("گزارش این صندوق و ماه هم‌زمان ثبت شد.", cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    public async Task<IReadOnlyList<FundAdminSummary>> ListFundSummariesAsync(CancellationToken cancellationToken)
    {
        var funds = await GetFundsAsync(cancellationToken);
        var reports = await Reports().Where(row => row.IsActive)
            .Select(row => new { row.Id, row.FundId, row.PeriodEndDate, row.PeriodEndJalali }).ToListAsync(cancellationToken);
        var lastReportIds = reports.GroupBy(row => row.FundId)
            .Select(group => group.OrderByDescending(row => row.PeriodEndDate).First().Id).ToArray();
        var unresolved = await UnresolvedCountsAsync(lastReportIds, cancellationToken);
        return funds.Select(fund =>
        {
            var own = reports.Where(row => row.FundId == fund.FundId).OrderByDescending(row => row.PeriodEndDate).ToArray();
            var last = own.FirstOrDefault();
            return new FundAdminSummary(fund, own.Length, last?.PeriodEndDate, last?.PeriodEndJalali,
                last is null ? 0 : unresolved.GetValueOrDefault(last.Id));
        }).ToArray();
    }

    public async Task<IReadOnlyList<FundAdminReport>> ListReportsAsync(Guid fundId, CancellationToken cancellationToken)
    {
        var reports = await Reports().Where(row => row.FundId == fundId)
            .OrderByDescending(row => row.PeriodEndDate).ThenByDescending(row => row.SourceRevision)
            .ToListAsync(cancellationToken);
        var ids = reports.Select(row => row.Id).ToArray();
        var lineCounts = await db.FundEquityPeriodActivities.AsNoTracking().Where(row => ids.Contains(row.ReportId))
            .GroupBy(row => row.ReportId).Select(group => new { group.Key, Count = group.Count() }).ToDictionaryAsync(row => row.Key, row => row.Count, cancellationToken);
        var issueCounts = await db.FundPortfolioExtractionIssues.AsNoTracking().Where(row => ids.Contains(row.ReportId))
            .GroupBy(row => row.ReportId).Select(group => new { group.Key, Count = group.Count() }).ToDictionaryAsync(row => row.Key, row => row.Count, cancellationToken);
        // BUG-110: a report whose items do not add up to the workbook's totals («جمع نمی‌خواند»).
        var incomplete = (await db.FundPortfolioExtractionIssues.AsNoTracking()
            .Where(row => ids.Contains(row.ReportId) && FundDisclosureIssueCodes.Completeness.Contains(row.IssueCode))
            .Select(row => row.ReportId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        var unresolved = await UnresolvedCountsAsync(ids, cancellationToken);
        return reports.Select(row => new FundAdminReport(row.Id, row.PeriodEndDate ?? default, row.PeriodEndJalali, row.SourceRevision, row.IsActive,
            row.OriginalFileName, row.ImportedByActorId, row.ImportedAtUtc, lineCounts.GetValueOrDefault(row.Id), issueCounts.GetValueOrDefault(row.Id),
            unresolved.GetValueOrDefault(row.Id), incomplete.Contains(row.Id))).ToArray();
    }

    public async Task<FundDeletedReport?> DeleteReportAsync(
        Guid fundId, Guid reportId, string actorId, string correlationId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var report = await Reports().FirstOrDefaultAsync(row => row.Id == reportId && row.FundId == fundId, cancellationToken);
            if (report is null) return null;
            var lineCount = await db.FundEquityPeriodActivities.CountAsync(row => row.ReportId == reportId, cancellationToken);

            // Signals hang on the analytics snapshots of the report, not on the report itself.
            var snapshots = db.FundPortfolioAnalyticsSnapshots.Where(row => row.ReportId == reportId).Select(row => row.Id);
            await db.FundPortfolioSignals.Where(row => snapshots.Contains(row.SnapshotId)).ExecuteDeleteAsync(cancellationToken);
            foreach (var table in ReportOwnedTables(db))
            {
                // The table name comes from the EF model, never from input; the id is a parameter.
                var sql = string.Concat("DELETE FROM ", table, " WHERE \"ReportId\" = {0}");
                await db.Database.ExecuteSqlRawAsync(sql, [reportId], cancellationToken);
            }

            // Rows that only point at the report keep living without the pointer.
            await db.FundPortfolioAnalyticsSnapshots.Where(row => row.PreviousComparableReportId == reportId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.PreviousComparableReportId, (Guid?)null), cancellationToken);
            await db.FundPortfolioReports.Where(row => row.SupersedesReportId == reportId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.SupersedesReportId, (Guid?)null), cancellationToken);
            await db.FundPortfolioImportItems.Where(row => row.ReportId == reportId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ReportId, (Guid?)null), cancellationToken);
            await db.FundPortfolioImportPreviews.Where(row => row.ConfirmedReportId == reportId).ExecuteDeleteAsync(cancellationToken);
            await db.FundPortfolioReports.Where(row => row.Id == reportId).ExecuteDeleteAsync(cancellationToken);

            var deleted = new FundDeletedReport(report.Id, report.FundId, report.PeriodEndDate, report.PeriodEndJalali, report.SourceRevision,
                report.IsActive, report.OriginalFileName, lineCount);
            db.FundPortfolioOperationAudits.Add(new FundPortfolioOperationAuditRow
            {
                Id = Guid.NewGuid(), EventType = "MonthlyReportDeleted", ActorId = Truncate(actorId, 256), ReportId = reportId,
                CorrelationId = Truncate(correlationId, 128), CreatedAtUtc = nowUtc,
                Summary = Truncate(
                    $"fund={report.FundId:D}; month={report.PeriodEndJalali}; revision={report.SourceRevision}; active={report.IsActive}; " +
                    $"lines={lineCount}; file={report.OriginalFileName}", 1000)
            });
            await db.SaveChangesAsync(cancellationToken);

            // The workbook bytes go once no report and no preview uses them.
            await db.FundPortfolioWorkbookFiles
                .Where(file => file.FileSha256 == report.FileSha256 &&
                               !db.FundPortfolioImportPreviews.Any(preview => preview.FileSha256 == file.FileSha256) &&
                               !db.FundPortfolioReports.Any(other => other.FileSha256 == file.FileSha256))
                .ExecuteDeleteAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return deleted;
        });
    }

    /// <summary>
    /// The quoted tables of every entity with a non-null <c>ReportId</c>: the rows a report owns. Read from the EF model, so a
    /// table added later is deleted with its report too. Rows with a nullable <c>ReportId</c> (audits, older pipeline items)
    /// only point at a report and are not owned by it.
    /// </summary>
    internal static IReadOnlyList<string> ReportOwnedTables(FinancialProviderDbContext context) =>
        context.Model.GetEntityTypes()
            .Where(entity => entity.FindProperty("ReportId")?.ClrType == typeof(Guid) && entity.GetTableName() is not null)
            .Select(entity => entity.GetSchema() is { } schema
                ? $"\"{schema}\".\"{entity.GetTableName()}\""
                : $"\"{entity.GetTableName()}\"")
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    /// <summary>Distinct line names per report with no instrument at import and no saved mapping now.</summary>
    private async Task<Dictionary<Guid, int>> UnresolvedCountsAsync(IReadOnlyCollection<Guid> reportIds, CancellationToken cancellationToken)
    {
        if (reportIds.Count == 0) return [];
        var lines = await db.FundEquityPeriodActivities.AsNoTracking()
            .Where(row => reportIds.Contains(row.ReportId) && row.TradingInstrumentId == null)
            .Select(row => new { row.ReportId, row.NormalizedSecurityName }).Distinct().ToListAsync(cancellationToken);
        var mapped = await GetMappingsAsync(lines.Select(line => line.NormalizedSecurityName).Distinct().ToArray(), cancellationToken);
        return lines.Where(line => !(mapped.TryGetValue(line.NormalizedSecurityName, out var mapping) && mapping.Settles))
            .GroupBy(line => line.ReportId).ToDictionary(group => group.Key, group => group.Count());
    }

    private void AddLine(FundPortfolioImportCommit commit, FundDisclosureLine line, Guid sheetId)
    {
        var instrumentId = commit.ResolvedInstruments.TryGetValue(line.NormalizedName, out var id) ? id : (Guid?)null;
        var resolution = instrumentId is null ? FundSecurityResolutionStatus.Unresolved : FundSecurityResolutionStatus.Resolved;
        var raw = Truncate(line.RawName, 1000);
        var normalized = Truncate(line.NormalizedName, 1000);
        var address = $"{line.SheetName}!{line.SourceRow}";
        var evidence = JsonSerializer.Serialize(new
        {
            section = line.Section.ToString(), sheet = line.SheetName, row = line.SourceRow, bonusShares = line.IsBonusShares,
            capitalIncrease = line.CapitalIncreaseQuantity, isRights = line.Kind == FundEquitySecurityType.PreemptiveRight,
            isRetiredSymbol = FundSecurityNameRules.Clean(line.NormalizedName).IsRetiredSymbol
        }, Json);

        FundEquityPositionSnapshotRow Snapshot(FundPositionState state) => new()
        {
            Id = Guid.NewGuid(), ReportId = commit.ReportId, FundId = commit.Fund.FundId, PeriodContext = FundWorkbookPeriodContext.CurrentPeriod,
            PeriodEndDate = commit.Disclosure.PeriodEndDate, PositionState = state, SecurityType = line.Kind, TradingInstrumentId = instrumentId,
            RawSecurityName = raw, NormalizedSecurityName = normalized, ResolutionStatus = resolution, SourceLogicalRow = line.SourceRow,
            SourceSheetId = sheetId, SourceAddress = Truncate(address, 1000), SourceRevision = commit.Revision, ImportedAtUtc = commit.ImportedAtUtc,
            ParserProfileVersion = FundMonthlyDisclosureProfile.Version, SourceEvidenceJson = evidence
        };

        var beginning = Snapshot(FundPositionState.Beginning);
        beginning.Quantity = line.BeginningQuantity;
        beginning.CostAmount = line.BeginningCost;
        beginning.MarketOrNetSaleValue = line.BeginningValue;
        var ending = Snapshot(FundPositionState.Ending);
        ending.Quantity = line.EndingQuantity;
        ending.UnitMarketPrice = line.EndingPrice;
        ending.CostAmount = line.EndingCost;
        ending.MarketOrNetSaleValue = line.EndingValue;
        ending.WeightOfTotalAssetsPercentage = line.EndingWeight * 100m;
        db.FundEquityPositionSnapshots.AddRange(beginning, ending);

        db.FundEquityPeriodActivities.Add(new FundEquityPeriodActivityRow
        {
            Id = Guid.NewGuid(), ReportId = commit.ReportId, FundId = commit.Fund.FundId, PeriodContext = FundWorkbookPeriodContext.CurrentPeriod,
            PeriodEndDate = commit.Disclosure.PeriodEndDate, SecurityType = line.Kind, TradingInstrumentId = instrumentId,
            RawSecurityName = raw, NormalizedSecurityName = normalized, PurchasedQuantity = line.PurchasedQuantity, PurchaseCostAmount = line.PurchaseCost,
            SoldQuantity = line.SoldQuantity, SaleProceedsAmount = line.SaleProceeds,
            ActivityClassification = line.ReconciliationDifference != 0 ? FundEquityActivityClassification.Unreconciled : line.Change switch
            {
                FundHoldingChangeKind.NewEntry => FundEquityActivityClassification.NewPosition,
                FundHoldingChangeKind.FullExit => FundEquityActivityClassification.FullExit,
                FundHoldingChangeKind.Increase => FundEquityActivityClassification.Increased,
                FundHoldingChangeKind.Decrease => FundEquityActivityClassification.Reduced,
                FundHoldingChangeKind.Unchanged => FundEquityActivityClassification.Unchanged,
                _ => FundEquityActivityClassification.Unknown
            },
            QuantityReconciliationDifference = line.ReconciliationDifference,
            KnownCorporateActionAdjustment = line.CapitalIncreaseQuantity == 0 ? null : line.CapitalIncreaseQuantity,
            ReconciliationStatus = line.ReconciliationDifference == 0 ? FundEquityReconciliationStatus.Reconciled : FundEquityReconciliationStatus.Unreconciled,
            SourceLogicalRow = line.SourceRow, SourceSheetId = sheetId, SourceAddress = Truncate(address, 1000), SourceRevision = commit.Revision,
            ImportedAtUtc = commit.ImportedAtUtc, ParserProfileVersion = FundMonthlyDisclosureProfile.Version, SourceEvidenceJson = evidence
        });
    }

    private void AddDeposit(FundPortfolioImportCommit commit, FundDisclosureDeposit deposit, Guid sheetId)
    {
        var difference = deposit is { Beginning: { } b, Ending: { } e } ? b + (deposit.Increase ?? 0m) - (deposit.Decrease ?? 0m) - e : (decimal?)null;
        db.FundBankDepositPositions.Add(new FundBankDepositPositionRow
        {
            Id = Guid.NewGuid(), ReportId = commit.ReportId, FundId = commit.Fund.FundId, PeriodContext = FundWorkbookPeriodContext.CurrentPeriod,
            PeriodEndDate = commit.Disclosure.PeriodEndDate, RawBankName = Truncate(deposit.RawName, 1000), NormalizedBankName = Truncate(deposit.NormalizedName, 1000),
            BeginningBalance = deposit.Beginning, IncreaseAmount = deposit.Increase, DecreaseAmount = deposit.Decrease, EndingBalance = deposit.Ending,
            WeightOfTotalAssetsPercentage = deposit.EndingWeight * 100m, BalanceReconciliationDifference = difference,
            ReconciliationStatus = difference is null ? FundNonEquityReconciliationStatus.UnknownInputs
                : Math.Abs(difference.Value) < 1m ? FundNonEquityReconciliationStatus.Reconciled : FundNonEquityReconciliationStatus.Unreconciled,
            ResolutionStatus = FundNonEquityResolutionStatus.NotApplicable, SourceLogicalRow = deposit.SourceRow, SourceSheetId = sheetId,
            SourceAddress = $"{deposit.SheetName}!{deposit.SourceRow}", SourceRevision = commit.Revision, ImportedAtUtc = commit.ImportedAtUtc,
            ParserProfileVersion = FundMonthlyDisclosureProfile.Version
        });
    }

    private async Task UpsertMappingsAsync(FundPortfolioImportCommit commit, CancellationToken cancellationToken)
    {
        if (commit.NewMappings.Count == 0) return;
        var names = commit.NewMappings.Select(mapping => mapping.NormalizedName).ToArray();
        var existing = await db.FundPortfolioGovernedMappings
            .Where(row => row.MappingType == FundPortfolioMappingReviewType.SecurityNameMapping && names.Contains(row.RawValue))
            .ToDictionaryAsync(row => row.RawValue, StringComparer.Ordinal, cancellationToken);
        foreach (var mapping in commit.NewMappings)
        {
            if (!existing.TryGetValue(mapping.NormalizedName, out var row))
            {
                row = new FundPortfolioGovernedMappingRow { Id = Guid.NewGuid(), MappingType = FundPortfolioMappingReviewType.SecurityNameMapping, RawValue = mapping.NormalizedName };
                db.FundPortfolioGovernedMappings.Add(row);
            }

            row.NormalizedValue = mapping.LinkedName ?? mapping.Symbol ?? mapping.NormalizedName;
            row.ResolutionJson = JsonSerializer.Serialize(
                MappingJson.Of(mapping), Json);
            row.IsApproved = true;
            row.ResolvedByActorId = Truncate(commit.ActorId, 256);
            row.ResolvedAtUtc = commit.ImportedAtUtc;
        }
    }

    /// <summary>The saved decision; <c>NoListedSymbol</c> is null unless true, so older rows read the same.</summary>
    internal sealed record MappingJson(Guid? TradingInstrumentId, string? Symbol, string? LinkedName, bool? NoListedSymbol = null, bool? Unmapped = null)
    {
        /// <summary>Flags are written only when true, so older rows and readers see the same JSON.</summary>
        public static MappingJson Of(FundSecurityMapping mapping) =>
            new(mapping.TradingInstrumentId, mapping.Symbol, mapping.LinkedName, mapping.NoListedSymbol ? true : null, mapping.Unmapped ? true : null);
    }

    internal static FundSecurityMapping? ReadMapping(string name, string json)
    {
        try
        {
            var value = JsonSerializer.Deserialize<MappingJson>(json, Json);
            if (value is null) return null;
            if (value.Unmapped == true && value.TradingInstrumentId is null)
                return FundSecurityMapping.UnmappedOf(name);
            if (value.NoListedSymbol == true && value.TradingInstrumentId is null)
                return new FundSecurityMapping(name, null, null, null, NoListedSymbol: true);
            return value.TradingInstrumentId is null && string.IsNullOrWhiteSpace(value.LinkedName)
                ? null
                : new FundSecurityMapping(name, value.TradingInstrumentId, value.Symbol, value.LinkedName);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static FundIdentity ToIdentity(InvestmentFundRow row)
    {
        IReadOnlyList<string> aliases;
        try { aliases = JsonSerializer.Deserialize<string[]>(row.AliasesJson, Json) ?? []; }
        catch (JsonException) { aliases = []; }
        return new FundIdentity(row.Id, row.FundName, row.OfficialName, row.FundSymbol, row.TradingInstrumentId, aliases, row.CodalSymbol);
    }

    private IQueryable<FundPortfolioReportRow> Reports() =>
        db.FundPortfolioReports.AsNoTracking().Where(row => row.ProviderName == Provider && row.PeriodEndDate != null);

    private static System.Linq.Expressions.Expression<Func<FundPortfolioReportRow, StoredFundReportRef>> ToRef() =>
        row => new StoredFundReportRef(row.Id, row.FundId, row.PeriodEndDate!.Value, row.PeriodEndJalali, row.SourceRevision, row.IsActive, row.FileSha256);

    private static FundPortfolioReportStatusHistoryRow History(Guid reportId, FundPortfolioParseStatus status, string eventType, FundPortfolioImportCommit commit) => new()
    {
        Id = Guid.NewGuid(), ReportId = reportId, Status = status, EventType = eventType, CorrelationId = Truncate(commit.CorrelationId, 128),
        Details = JsonSerializer.Serialize(new { actorId = commit.ActorId, previewId = commit.PreviewId, revision = commit.Revision, file = commit.OriginalFileName }, Json),
        CreatedAtUtc = commit.ImportedAtUtc
    };

    private static FundWorkbookLogicalSheetType SheetType(string role) => role switch
    {
        "Cover" => FundWorkbookLogicalSheetType.ReportCover,
        "Equity" => FundWorkbookLogicalSheetType.EquityPortfolioCurrent,
        "Deposits" => FundWorkbookLogicalSheetType.BankDepositPositions,
        "Derivatives" => FundWorkbookLogicalSheetType.DerivativePositions,
        "Income" => FundWorkbookLogicalSheetType.InvestmentIncomeSummary,
        _ => FundWorkbookLogicalSheetType.Unclassified
    };

    private async Task SaveOrConflictAsync(string message, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new FundPortfolioImportConflictException(message, exception);
        }
    }

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];
}
