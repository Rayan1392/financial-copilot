using System.Text.Json;
using FinancialCopilot.Application.FinancialData.FundPortfolio;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

/// <summary>
/// Feature 206: reads for «نگاشت صندوق‌ها» over the stored monthly-import lines, and the one transaction that applies a
/// security-name decision to every stored row of the names it reaches. Shares the backfill's advisory lock, so a decision
/// and «تطبیق اقلام بی‌نماد» never write at the same time.
/// </summary>
public sealed class EfCoreFundMappingAdminStore(FinancialProviderDbContext db) : IFundMappingAdminStore
{
    private const string Provider = FundMonthlyDisclosureProfile.ProviderName;

    public async Task<IReadOnlyList<FundSecurityLineGroup>> GetLineGroupsAsync(string? name, CancellationToken cancellationToken)
    {
        var rows = await ActiveLines(name)
            .GroupBy(row => new { row.NormalizedSecurityName, row.TradingInstrumentId, row.SecurityType })
            .Select(group => new
            {
                group.Key.NormalizedSecurityName, group.Key.TradingInstrumentId, group.Key.SecurityType,
                Lines = group.Count(), Raw = group.Min(row => row.RawSecurityName), Latest = group.Max(row => row.PeriodEndDate)
            })
            .ToListAsync(cancellationToken);
        var jalali = await JalaliByDateAsync(cancellationToken);
        return rows.Where(row => row.NormalizedSecurityName.Length > 0)
            .Select(row => new FundSecurityLineGroup(row.NormalizedSecurityName, row.Raw ?? row.NormalizedSecurityName, row.TradingInstrumentId, row.SecurityType, row.Lines,
                row.Latest, row.Latest is { } date ? jalali.GetValueOrDefault(date) : null))
            .ToArray();
    }

    public async Task<IReadOnlyDictionary<string, int>> GetFundCountsAsync(string? name, CancellationToken cancellationToken) =>
        await ActiveLines(name)
            .Select(row => new { row.NormalizedSecurityName, row.FundId }).Distinct()
            .GroupBy(row => row.NormalizedSecurityName)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Key, row => row.Count, StringComparer.Ordinal, cancellationToken);

    public async Task<IReadOnlyDictionary<string, FundSecurityDecisionRecord>> GetDecisionsAsync(CancellationToken cancellationToken)
    {
        var rows = await db.FundPortfolioGovernedMappings.AsNoTracking()
            .Where(row => row.MappingType == FundPortfolioMappingReviewType.SecurityNameMapping && row.IsApproved)
            .Select(row => new { row.RawValue, row.ResolutionJson, row.ResolvedByActorId, row.ResolvedAtUtc })
            .ToListAsync(cancellationToken);
        var result = new Dictionary<string, FundSecurityDecisionRecord>(StringComparer.Ordinal);
        foreach (var row in rows)
            if (EfCoreFundPortfolioImportStore.ReadMapping(row.RawValue, row.ResolutionJson) is { } mapping)
                result[row.RawValue] = new FundSecurityDecisionRecord(mapping, row.ResolvedByActorId, row.ResolvedAtUtc);
        return result;
    }

    public async Task<IReadOnlyList<FundSecurityHolder>> GetHoldersAsync(string name, int limit, CancellationToken cancellationToken)
    {
        var rows = await (from line in db.FundEquityPeriodActivities.AsNoTracking()
                          join report in db.FundPortfolioReports.AsNoTracking() on line.ReportId equals report.Id
                          join fund in db.InvestmentFunds.AsNoTracking() on line.FundId equals fund.Id
                          where report.ProviderName == Provider && line.NormalizedSecurityName == name
                          group line by new
                          {
                              line.FundId, fund.FundName, fund.FundSymbol, line.ReportId, report.PeriodEndJalali, report.PeriodEndDate,
                              report.IsActive, line.TradingInstrumentId
                          }
                          into grouped
                          select new
                          {
                              grouped.Key.FundId, grouped.Key.FundName, grouped.Key.FundSymbol, grouped.Key.ReportId, grouped.Key.PeriodEndJalali,
                              grouped.Key.PeriodEndDate, grouped.Key.IsActive, grouped.Key.TradingInstrumentId, Lines = grouped.Count()
                          })
            .OrderByDescending(row => row.PeriodEndDate).ThenByDescending(row => row.IsActive).ThenBy(row => row.FundName)
            .Take(Math.Clamp(limit, 1, 1000))
            .ToListAsync(cancellationToken);
        return rows.Select(row => new FundSecurityHolder(row.FundId, row.FundName, row.FundSymbol, row.ReportId, row.PeriodEndJalali, row.IsActive,
            row.TradingInstrumentId, null, row.Lines)).ToArray();
    }

    public async Task<IReadOnlyList<string>> GetNamesStartingWithAsync(string prefix, CancellationToken cancellationToken)
    {
        if (prefix.Length == 0) return [];
        return await db.FundEquityPeriodActivities.AsNoTracking()
            .Where(row => ReportIds().Contains(row.ReportId) && row.NormalizedSecurityName.StartsWith(prefix))
            .Select(row => row.NormalizedSecurityName).Distinct().Take(500)
            .ToListAsync(cancellationToken);
    }

    public async Task<(FundSecurityChangeCounts Counts, IReadOnlyList<(Guid? From, Guid? To, int Lines)> Groups)> CountChangesAsync(
        IReadOnlyDictionary<string, Guid?> targets, CancellationToken cancellationToken)
    {
        var reportIds = ReportIds();
        var groups = new List<(Guid? From, Guid? To, int Lines)>();
        var lines = 0;
        var snapshots = 0;
        var reports = new HashSet<Guid>();
        var funds = new HashSet<Guid>();
        foreach (var (name, target) in targets)
        {
            var changing = await ChangingLines(reportIds, name, target)
                .Select(row => new { row.TradingInstrumentId, row.ReportId, row.FundId })
                .ToListAsync(cancellationToken);
            lines += changing.Count;
            reports.UnionWith(changing.Select(row => row.ReportId));
            funds.UnionWith(changing.Select(row => row.FundId));
            groups.AddRange(changing.GroupBy(row => row.TradingInstrumentId).Select(group => (group.Key, target, group.Count())));
            var snapshotRows = await ChangingSnapshots(reportIds, name, target)
                .Select(row => new { row.ReportId, row.FundId }).ToListAsync(cancellationToken);
            snapshots += snapshotRows.Count;
            reports.UnionWith(snapshotRows.Select(row => row.ReportId));
            funds.UnionWith(snapshotRows.Select(row => row.FundId));
        }

        var merged = groups.GroupBy(group => (group.From, group.To)).Select(group => (group.Key.From, group.Key.To, group.Sum(item => item.Lines)))
            .OrderByDescending(group => group.Item3).ToArray();
        return (new FundSecurityChangeCounts(lines, snapshots, reports.Count, funds.Count), merged);
    }

    public async Task<FundSecurityChangeCounts> ApplyDecisionAsync(FundSecurityDecisionWrite write, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            var previousTimeout = db.Database.GetCommandTimeout();
            db.Database.SetCommandTimeout(EfCoreFundSymbolBackfillStore.ApplyCommandTimeout);
            try
            {
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                var locked = await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({EfCoreFundSymbolBackfillStore.LockKey}) AS \"Value\"")
                    .SingleAsync(cancellationToken);
                if (!locked) throw new FundSymbolBackfillBusyException("تطبیق اقلام بی‌نماد یا تغییر نگاشت دیگری هم‌اکنون در حال اجراست؛ کمی بعد دوباره امتحان کنید.");

                var row = await db.FundPortfolioGovernedMappings
                    .Where(item => item.MappingType == FundPortfolioMappingReviewType.SecurityNameMapping && item.RawValue == write.Name)
                    .FirstOrDefaultAsync(cancellationToken);
                var current = row is { IsApproved: true } ? FundMappingRules.VersionOf(row.ResolvedAtUtc) : 0;
                if (current != write.ExpectedVersion)
                    throw new FundSecurityDecisionConflictException("این نگاشت را مدیر دیگری تغییر داده است؛ صفحه را تازه کنید.");

                var reportIds = ReportIds();
                var lines = 0;
                var snapshots = 0;
                var reports = new HashSet<Guid>();
                var funds = new HashSet<Guid>();
                foreach (var (name, target) in write.Targets)
                {
                    var touched = await ChangingLines(reportIds, name, target).Select(item => new { item.ReportId, item.FundId })
                        .Concat(ChangingSnapshots(reportIds, name, target).Select(item => new { item.ReportId, item.FundId }))
                        .Distinct().ToListAsync(cancellationToken);
                    reports.UnionWith(touched.Select(item => item.ReportId));
                    funds.UnionWith(touched.Select(item => item.FundId));
                    lines += await ChangingLines(reportIds, name, target)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.TradingInstrumentId, target), cancellationToken);
                    var status = target is null ? FundSecurityResolutionStatus.Unresolved : FundSecurityResolutionStatus.Resolved;
                    snapshots += await ChangingSnapshots(reportIds, name, target)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(item => item.TradingInstrumentId, target)
                            .SetProperty(item => item.ResolutionStatus, status), cancellationToken);
                }

                if (write.Decision is null)
                {
                    if (row is not null) db.FundPortfolioGovernedMappings.Remove(row);
                }
                else
                {
                    if (row is null)
                    {
                        row = new FundPortfolioGovernedMappingRow
                        {
                            Id = Guid.NewGuid(), MappingType = FundPortfolioMappingReviewType.SecurityNameMapping, RawValue = write.Name
                        };
                        db.FundPortfolioGovernedMappings.Add(row);
                    }

                    row.NormalizedValue = write.Decision.Symbol ?? write.Name;
                    row.ResolutionJson = JsonSerializer.Serialize(
                        EfCoreFundPortfolioImportStore.MappingJson.Of(write.Decision), EfCoreFundPortfolioImportStore.Json);
                    row.IsApproved = true;
                    row.ResolvedByActorId = Truncate(write.ActorId, 256);
                    // Strictly later than the version the admin read, so a second admin holding the old version is refused.
                    row.ResolvedAtUtc = write.NowUtc.UtcTicks > current ? write.NowUtc : new DateTimeOffset(current + 10, TimeSpan.Zero);
                }

                var counts = new FundSecurityChangeCounts(lines, snapshots, reports.Count, funds.Count);
                db.FundPortfolioOperationAudits.Add(new FundPortfolioOperationAuditRow
                {
                    Id = Guid.NewGuid(), EventType = "security-mapping-changed", ActorId = Truncate(write.ActorId, 256),
                    CorrelationId = Truncate(write.CorrelationId, 128), CreatedAtUtc = write.NowUtc,
                    Summary = Truncate($"{write.AuditSummary}; lines={lines}; snapshots={snapshots}; reports={reports.Count}; funds={funds.Count}", 1000)
                });
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return counts;
            }
            finally
            {
                db.Database.SetCommandTimeout(previousTimeout);
            }
        });
    }

    public async Task WriteAuditAsync(string eventType, string actorId, string correlationId, string summary, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        db.FundPortfolioOperationAudits.Add(new FundPortfolioOperationAuditRow
        {
            Id = Guid.NewGuid(), EventType = eventType, ActorId = Truncate(actorId, 256), CorrelationId = Truncate(correlationId, 128),
            CreatedAtUtc = nowUtc, Summary = Truncate(summary, 1000)
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Lines of active monthly-import reports, of one name when given.</summary>
    private IQueryable<FundEquityPeriodActivityRow> ActiveLines(string? name)
    {
        var active = db.FundPortfolioReports.Where(report => report.ProviderName == Provider && report.IsActive).Select(report => report.Id);
        var lines = db.FundEquityPeriodActivities.AsNoTracking().Where(row => active.Contains(row.ReportId));
        return name is null ? lines : lines.Where(row => row.NormalizedSecurityName == name);
    }

    // Every revision, so re-activating an older revision does not bring back the old link (user-story assumption).
    private IQueryable<Guid> ReportIds() =>
        db.FundPortfolioReports.Where(report => report.ProviderName == Provider).Select(report => report.Id);

    private IQueryable<FundEquityPeriodActivityRow> ChangingLines(IQueryable<Guid> reportIds, string name, Guid? target) =>
        target is { } id
            ? db.FundEquityPeriodActivities.Where(row => reportIds.Contains(row.ReportId) && row.NormalizedSecurityName == name &&
                                                         (row.TradingInstrumentId == null || row.TradingInstrumentId != id))
            : db.FundEquityPeriodActivities.Where(row => reportIds.Contains(row.ReportId) && row.NormalizedSecurityName == name && row.TradingInstrumentId != null);

    private IQueryable<FundEquityPositionSnapshotRow> ChangingSnapshots(IQueryable<Guid> reportIds, string name, Guid? target) =>
        target is { } id
            ? db.FundEquityPositionSnapshots.Where(row => reportIds.Contains(row.ReportId) && row.NormalizedSecurityName == name &&
                                                          (row.TradingInstrumentId == null || row.TradingInstrumentId != id ||
                                                           row.ResolutionStatus != FundSecurityResolutionStatus.Resolved))
            : db.FundEquityPositionSnapshots.Where(row => reportIds.Contains(row.ReportId) && row.NormalizedSecurityName == name &&
                                                          (row.TradingInstrumentId != null || row.ResolutionStatus == FundSecurityResolutionStatus.Resolved));

    private async Task<Dictionary<DateOnly, string>> JalaliByDateAsync(CancellationToken cancellationToken) =>
        (await db.FundPortfolioReports.AsNoTracking()
            .Where(report => report.ProviderName == Provider && report.PeriodEndDate != null && report.PeriodEndJalali != null)
            .Select(report => new { Date = report.PeriodEndDate!.Value, report.PeriodEndJalali }).Distinct()
            .ToListAsync(cancellationToken))
        .GroupBy(row => row.Date).ToDictionary(group => group.Key, group => group.First().PeriodEndJalali!);

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];
}
