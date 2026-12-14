using System.Text.Json;
using FinancialCopilot.Application.FinancialData.FundPortfolio;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

/// <summary>
/// Change unresolved-backfill: the stored lines of monthly-import reports that have no instrument, and the one transaction
/// that fills them. Only null instruments are written; an instrument already set is never overwritten.
/// </summary>
public sealed class EfCoreFundSymbolBackfillStore(FinancialProviderDbContext db) : IFundSymbolBackfillStore
{
    private const string Provider = FundMonthlyDisclosureProfile.ProviderName;

    /// <summary>The Postgres advisory lock key of the apply step; a fixed number owned by this job.</summary>
    internal const long LockKey = 0x0F_0179_B0_00;

    internal static readonly TimeSpan ApplyCommandTimeout = TimeSpan.FromSeconds(120);

    public async Task<IReadOnlyList<FundBackfillName>> GetUnresolvedNamesAsync(CancellationToken cancellationToken)
    {
        var reportIds = ReportIds();
        var snapshots = await db.FundEquityPositionSnapshots.AsNoTracking()
            .Where(row => reportIds.Contains(row.ReportId) && row.TradingInstrumentId == null)
            .GroupBy(row => new { row.NormalizedSecurityName, row.SecurityType })
            .Select(group => new { group.Key.NormalizedSecurityName, group.Key.SecurityType, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var lines = await db.FundEquityPeriodActivities.AsNoTracking()
            .Where(row => reportIds.Contains(row.ReportId) && row.TradingInstrumentId == null)
            .GroupBy(row => new { row.NormalizedSecurityName, row.SecurityType })
            .Select(group => new { group.Key.NormalizedSecurityName, group.Key.SecurityType, Count = group.Count() })
            .ToListAsync(cancellationToken);

        var names = snapshots.Select(row => row.NormalizedSecurityName).Concat(lines.Select(row => row.NormalizedSecurityName))
            .Where(name => name.Length > 0).Distinct(StringComparer.Ordinal);
        return names.Select(name =>
        {
            var ownLines = lines.Where(row => row.NormalizedSecurityName == name).ToArray();
            var ownSnapshots = snapshots.Where(row => row.NormalizedSecurityName == name).ToArray();
            // The kind most rows of the name carry.
            var kind = ownLines.Select(row => (row.SecurityType, row.Count)).Concat(ownSnapshots.Select(row => (row.SecurityType, row.Count)))
                .GroupBy(row => row.SecurityType).OrderByDescending(group => group.Sum(row => row.Count)).Select(group => (FundEquitySecurityType?)group.Key)
                .FirstOrDefault();
            return new FundBackfillName(name, kind, ownLines.Sum(row => row.Count), ownSnapshots.Sum(row => row.Count));
        }).ToArray();
    }

    public async Task<IReadOnlyList<string>> GetMappingNamesWithoutInstrumentAsync(CancellationToken cancellationToken)
    {
        var rows = await db.FundPortfolioGovernedMappings.AsNoTracking()
            .Where(row => row.MappingType == FundPortfolioMappingReviewType.SecurityNameMapping && row.IsApproved)
            .Select(row => new { row.RawValue, row.ResolutionJson })
            .ToListAsync(cancellationToken);
        return rows.Where(row => EfCoreFundPortfolioImportStore.ReadMapping(row.RawValue, row.ResolutionJson) is { TradingInstrumentId: null })
            .Select(row => row.RawValue).Distinct(StringComparer.Ordinal).ToArray();
    }

    public Task<FundBackfillApplyOutcome> ApplyAsync(
        IReadOnlyList<FundBackfillWrite> writes,
        string actorId,
        string correlationId,
        string auditSummary,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken) =>
        ApplyCoreAsync(writes, [], BackfillFundSecuritySymbolsUseCase.ActorId, "SymbolBackfillApplied", actorId, correlationId, auditSummary, nowUtc, cancellationToken);

    public Task<FundBackfillApplyOutcome> ApplyChoicesAsync(
        IReadOnlyList<FundBackfillWrite> writes,
        IReadOnlyList<string> noListedSymbolNames,
        string actorId,
        string correlationId,
        string auditSummary,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken) =>
        ApplyCoreAsync(writes, noListedSymbolNames, actorId, "SymbolBackfillChoicesApplied", actorId, correlationId, auditSummary, nowUtc, cancellationToken);

    private async Task<FundBackfillApplyOutcome> ApplyCoreAsync(
        IReadOnlyList<FundBackfillWrite> writes,
        IReadOnlyList<string> noListedSymbolNames,
        string mappingActorId,
        string eventType,
        string actorId,
        string correlationId,
        string auditSummary,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            var previousTimeout = db.Database.GetCommandTimeout();
            db.Database.SetCommandTimeout(ApplyCommandTimeout);
            try
            {
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                var locked = await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({LockKey}) AS \"Value\"")
                    .SingleAsync(cancellationToken);
                if (!locked) throw new FundSymbolBackfillBusyException("تطبیق اقلام بی‌نماد هم‌اکنون در حال اجراست؛ کمی بعد دوباره امتحان کنید.");

                var reportIds = ReportIds();
                var written = new Dictionary<string, FundBackfillWritten>(StringComparer.Ordinal);
                foreach (var write in writes)
                {
                    var id = (Guid?)write.TradingInstrumentId;
                    var lineCount = await db.FundEquityPeriodActivities
                        .Where(row => reportIds.Contains(row.ReportId) && row.NormalizedSecurityName == write.NormalizedName && row.TradingInstrumentId == null)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.TradingInstrumentId, id), cancellationToken);
                    var snapshotCount = await db.FundEquityPositionSnapshots
                        .Where(row => reportIds.Contains(row.ReportId) && row.NormalizedSecurityName == write.NormalizedName && row.TradingInstrumentId == null)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(row => row.TradingInstrumentId, id)
                            .SetProperty(row => row.ResolutionStatus, FundSecurityResolutionStatus.Resolved), cancellationToken);
                    written[write.NormalizedName] = new FundBackfillWritten(lineCount, snapshotCount);
                }

                // A snapshot that carries an instrument is resolved, whatever an older import wrote.
                var statusFixed = await db.FundEquityPositionSnapshots
                    .Where(row => reportIds.Contains(row.ReportId) && row.TradingInstrumentId != null && row.ResolutionStatus == FundSecurityResolutionStatus.Unresolved)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ResolutionStatus, FundSecurityResolutionStatus.Resolved), cancellationToken);

                await SaveMappingsAsync(writes.Where(write => write.SaveMapping).ToArray(), noListedSymbolNames, mappingActorId, nowUtc, cancellationToken);
                db.FundPortfolioOperationAudits.Add(new FundPortfolioOperationAuditRow
                {
                    Id = Guid.NewGuid(), EventType = eventType, ActorId = Truncate(actorId, 256),
                    CorrelationId = Truncate(correlationId, 128), CreatedAtUtc = nowUtc,
                    Summary = Truncate($"names={writes.Count}; no-listed-symbol={noListedSymbolNames.Count}; lines={written.Values.Sum(item => item.Lines)}; " +
                                       $"snapshots={written.Values.Sum(item => item.SnapshotRows)}; status-fixed={statusFixed}; {auditSummary}", 1000)
                });
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new FundBackfillApplyOutcome(written, statusFixed);
            }
            finally
            {
                db.Database.SetCommandTimeout(previousTimeout);
            }
        });
    }

    private async Task SaveMappingsAsync(
        IReadOnlyList<FundBackfillWrite> writes,
        IReadOnlyList<string> noListedSymbolNames,
        string mappingActorId,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        if (writes.Count == 0 && noListedSymbolNames.Count == 0) return;
        var names = writes.Select(write => write.NormalizedName).Concat(noListedSymbolNames).Distinct(StringComparer.Ordinal).ToArray();
        var existing = await db.FundPortfolioGovernedMappings
            .Where(row => row.MappingType == FundPortfolioMappingReviewType.SecurityNameMapping && names.Contains(row.RawValue))
            .ToListAsync(cancellationToken);
        foreach (var write in writes)
        {
            var row = existing.FirstOrDefault(item => item.RawValue == write.NormalizedName);
            var saved = row is null ? null : EfCoreFundPortfolioImportStore.ReadMapping(row.RawValue, row.ResolutionJson);
            // The admin's decisions win: an instrument or «نماد بورسی ندارد» already saved is kept.
            if (saved is { TradingInstrumentId: not null } or { NoListedSymbol: true }) continue;
            if (row is null)
            {
                row = new FundPortfolioGovernedMappingRow
                {
                    Id = Guid.NewGuid(), MappingType = FundPortfolioMappingReviewType.SecurityNameMapping, RawValue = write.NormalizedName
                };
                db.FundPortfolioGovernedMappings.Add(row);
                existing.Add(row);
            }

            var linked = saved?.LinkedName ?? write.LinkedName;
            row.NormalizedValue = linked ?? write.Symbol;
            row.ResolutionJson = JsonSerializer.Serialize(
                new EfCoreFundPortfolioImportStore.MappingJson(write.TradingInstrumentId, write.Symbol, linked), EfCoreFundPortfolioImportStore.Json);
            row.IsApproved = true;
            row.ResolvedByActorId = Truncate(mappingActorId, 256);
            row.ResolvedAtUtc = nowUtc;
        }

        // Change manual-choices: «نماد بورسی ندارد» chosen by the admin; a name already saved to an instrument keeps it.
        foreach (var name in noListedSymbolNames.Distinct(StringComparer.Ordinal))
        {
            var row = existing.FirstOrDefault(item => item.RawValue == name);
            var saved = row is null ? null : EfCoreFundPortfolioImportStore.ReadMapping(row.RawValue, row.ResolutionJson);
            if (saved is { TradingInstrumentId: not null } or { NoListedSymbol: true }) continue;
            if (row is null)
            {
                row = new FundPortfolioGovernedMappingRow
                {
                    Id = Guid.NewGuid(), MappingType = FundPortfolioMappingReviewType.SecurityNameMapping, RawValue = name
                };
                db.FundPortfolioGovernedMappings.Add(row);
                existing.Add(row);
            }

            row.NormalizedValue = name;
            row.ResolutionJson = JsonSerializer.Serialize(new EfCoreFundPortfolioImportStore.MappingJson(null, null, null, true), EfCoreFundPortfolioImportStore.Json);
            row.IsApproved = true;
            row.ResolvedByActorId = Truncate(mappingActorId, 256);
            row.ResolvedAtUtc = nowUtc;
        }
    }

    private IQueryable<Guid> ReportIds() =>
        db.FundPortfolioReports.Where(report => report.ProviderName == Provider).Select(report => report.Id);

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];
}
