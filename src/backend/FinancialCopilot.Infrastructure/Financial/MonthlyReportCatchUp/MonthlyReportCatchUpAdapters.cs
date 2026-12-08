using System.Globalization;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Domain.Financial.MonthlyReportCatchUp;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinancialCopilot.Infrastructure.Financial.MonthlyReportCatchUp;

/// <summary>BUG-133: Codal monthly activity letters and the catch-up stop point.</summary>
public sealed class EfCoreMonthlyReportPublicationRepository(FinancialIngestionDbContext dbContext) : IMonthlyReportPublicationRepository
{
    public async Task<MonthlyReportCatchUpState> GetStateAsync(CancellationToken cancellationToken)
    {
        var row = await dbContext.MonthlyReportCatchUpStates.AsNoTracking()
            .FirstOrDefaultAsync(state => state.Id == MonthlyReportCatchUpStateRow.SingletonId, cancellationToken);
        return row is null ? new MonthlyReportCatchUpState(null, false) : new MonthlyReportCatchUpState(row.LastPublishKey, row.InitialPassDone);
    }

    public async Task SaveStateAsync(MonthlyReportCatchUpState state, DateTimeOffset passAtUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        var row = await dbContext.MonthlyReportCatchUpStates
            .FirstOrDefaultAsync(item => item.Id == MonthlyReportCatchUpStateRow.SingletonId, cancellationToken);
        if (row is null)
        {
            row = new MonthlyReportCatchUpStateRow { Id = MonthlyReportCatchUpStateRow.SingletonId };
            dbContext.MonthlyReportCatchUpStates.Add(row);
        }

        row.LastPublishKey = state.LastPublishKey;
        row.InitialPassDone = state.InitialPassDone;
        row.LastPassAtUtc = passAtUtc;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<long>> GetKnownAsync(IReadOnlyCollection<long> tracingNos, CancellationToken cancellationToken)
    {
        if (tracingNos.Count == 0) return new HashSet<long>();
        var known = await dbContext.MonthlyReportPublications.AsNoTracking()
            .Where(row => tracingNos.Contains(row.CodalTracingNo))
            .Select(row => row.CodalTracingNo)
            .ToListAsync(cancellationToken);
        return known.ToHashSet();
    }

    public async Task<bool> TryAddAsync(MonthlyReportPublication letter, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(letter);
        var row = new MonthlyReportPublicationRow { Id = Guid.NewGuid(), CodalTracingNo = letter.TracingNo, CreatedAtUtc = nowUtc };
        Copy(letter, row, nowUtc);
        dbContext.MonthlyReportPublications.Add(row);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            dbContext.Entry(row).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<IReadOnlyList<MonthlyReportPublication>> GetDueAsync(DateTimeOffset nowUtc, int take, CancellationToken cancellationToken)
    {
        var open = new[] { nameof(MonthlyReportPublicationStatus.Pending), nameof(MonthlyReportPublicationStatus.Waiting) };
        var rows = await dbContext.MonthlyReportPublications.AsNoTracking()
            .Where(row => open.Contains(row.Status) && row.NextAttemptAtUtc != null && row.NextAttemptAtUtc <= nowUtc)
            .OrderBy(row => row.PublishedAtUtc)
            .ThenBy(row => row.CodalTracingNo)
            .Take(take)
            .ToListAsync(cancellationToken);
        return rows.Select(ToDomain).ToArray();
    }

    public async Task SaveAsync(MonthlyReportPublication letter, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(letter);
        var row = await dbContext.MonthlyReportPublications
            .FirstAsync(item => item.CodalTracingNo == letter.TracingNo, cancellationToken);
        Copy(letter, row, nowUtc);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<(int Count, DateTimeOffset? OldestPublishedAtUtc)> GetOpenSummaryAsync(CancellationToken cancellationToken)
    {
        var open = new[] { nameof(MonthlyReportPublicationStatus.Pending), nameof(MonthlyReportPublicationStatus.Waiting) };
        var query = dbContext.MonthlyReportPublications.AsNoTracking().Where(row => open.Contains(row.Status));
        var count = await query.CountAsync(cancellationToken);
        var oldest = count == 0 ? null : await query.MinAsync(row => (DateTimeOffset?)row.PublishedAtUtc, cancellationToken);
        return (count, oldest);
    }

    private static void Copy(MonthlyReportPublication letter, MonthlyReportPublicationRow row, DateTimeOffset nowUtc)
    {
        row.Symbol = letter.Symbol;
        row.CompanyName = letter.CompanyName;
        row.ExternalCompanyId = letter.ExternalCompanyId;
        row.JalaliYear = letter.Period.Year;
        row.JalaliMonth = letter.Period.Month;
        row.IsCorrection = letter.IsCorrection;
        row.PublishedAtUtc = letter.PublishedAtUtc;
        row.Status = letter.Status.ToString();
        row.Attempts = letter.Attempts;
        row.NextAttemptAtUtc = letter.NextAttemptAtUtc;
        row.LastError = letter.LastError;
        row.UpdatedAtUtc = nowUtc;
    }

    private static MonthlyReportPublication ToDomain(MonthlyReportPublicationRow row) =>
        MonthlyReportPublication.Restore(
            row.CodalTracingNo, row.Symbol, row.CompanyName, row.ExternalCompanyId,
            new JalaliReportMonth(row.JalaliYear, row.JalaliMonth), row.IsCorrection, row.PublishedAtUtc,
            Enum.Parse<MonthlyReportPublicationStatus>(row.Status), row.Attempts, row.NextAttemptAtUtc, row.LastError);
}

/// <summary>
/// BUG-133: whether a letter's report is stored. NoavaranCurrentApi ProductSales, output type 0 (the one Feature 175
/// evaluates), period end inside the letter's Jalali month. An original letter is satisfied by any accepted report of
/// the month; a correction only by a revision received at or after its publication (revisions are never updated in place).
/// </summary>
public sealed class EfCoreStoredMonthlyReportProbe(FinancialIngestionDbContext dbContext) : IStoredMonthlyReportProbe
{
    private const string ProductSales = "ProductSales";
    private static readonly PersianCalendar Jalali = new();

    public Task<bool> HasReportAsync(MonthlyReportPublication letter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(letter);
        var (from, to) = GregorianRange(letter.Period);
        var reports = dbContext.MonthlyReports.AsNoTracking()
            .Where(report => report.ProviderName == ProviderSources.NoavaranCurrentApiName
                             && report.ReportType == ProductSales && report.OutputType == 0
                             && report.ExternalCompanyId == letter.ExternalCompanyId
                             && report.PeriodEnd >= from && report.PeriodEnd <= to);
        return letter.IsCorrection
            ? reports.AnyAsync(report => report.LastSynchronizedAt >= letter.PublishedAtUtc, cancellationToken)
            : reports.AnyAsync(report => report.IsAccepted, cancellationToken);
    }

    public static (DateOnly From, DateOnly To) GregorianRange(JalaliReportMonth month)
    {
        var first = Jalali.ToDateTime(month.Year, month.Month, 1, 0, 0, 0, 0);
        var last = Jalali.ToDateTime(month.Year, month.Month, Jalali.GetDaysInMonth(month.Year, month.Month), 0, 0, 0, 0);
        return (DateOnly.FromDateTime(first), DateOnly.FromDateTime(last));
    }
}

/// <summary>BUG-133: a Codal symbol to our company, eligible only inside the Noavaran scope (the Feature 133 rule).</summary>
public sealed class MonthlyReportCompanyResolver(
    ICompanyResolverService companies,
    FinancialIngestionDbContext dbContext) : IMonthlyReportCompanyResolver
{
    public async Task<MonthlyReportCompany> ResolveAsync(string symbol, CancellationToken cancellationToken)
    {
        var company = await companies.ResolveBySymbolAsync(symbol, cancellationToken);
        if (company is null || !int.TryParse(company.ExternalCompanyId, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            return new MonthlyReportCompany(MonthlyReportCompanyResolution.Unresolved, null);

        var eligible = await dbContext.NoavaranEligibleCompanies.AsNoTracking()
            .AnyAsync(row => row.ExternalCompanyId == company.ExternalCompanyId, cancellationToken);
        return new MonthlyReportCompany(
            eligible ? MonthlyReportCompanyResolution.Eligible : MonthlyReportCompanyResolution.NotEligible,
            company.ExternalCompanyId);
    }
}

/// <summary>BUG-133: fetches one company's month through the direct single-company ingestion (the Feature 133 path).</summary>
public sealed class SingleCompanyMonthlyReportFetcher(ISingleCompanyMonthlyIngestionService ingestion) : IMonthlyReportFetcher
{
    public async Task<string?> FetchAsync(string externalCompanyId, JalaliReportMonth period, CancellationToken cancellationToken)
    {
        var companyId = int.Parse(externalCompanyId, NumberStyles.None, CultureInfo.InvariantCulture);
        var result = await ingestion.ExecuteDirectAsync(
            new SingleCompanyMonthlyDirectIngestionRequest(companyId, period.Year, period.Month), cancellationToken);
        var run = result.Run;
        return run.Status == DataSyncRunStatus.Completed && run.ErrorCount == 0
            ? null
            : $"{run.Status}: {run.ErrorMessage}";
    }
}
