using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Technical.Coverage;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>Feature 199 C1 inputs over the adjusted-bar store and the backfill tables. Read-only.</summary>
public sealed class EfCoreTechnicalCoverageSource(FinancialIngestionDbContext dbContext) : ITechnicalCoverageSource
{
    public async Task<IReadOnlyList<CoverageInstrumentInfo>> ListBuiltInstrumentsAsync(CancellationToken cancellationToken)
    {
        var built = await dbContext.AdjustedBarGenerations.AsNoTracking()
            .Where(row => row.SupersededAt == null)
            .Select(row => row.InsCode)
            .ToListAsync(cancellationToken);
        var codes = built.ToHashSet();

        var catalogue = (await dbContext.TradingInstruments.AsNoTracking()
                .Where(row => codes.Contains(row.InstrumentCode))
                .Select(row => new { row.InstrumentCode, row.Symbol, row.MarketCode, row.InstrumentKind, row.InstrumentIsin, row.IsActive, row.LastSynchronizedAt })
                .ToListAsync(cancellationToken))
            .GroupBy(row => row.InstrumentCode)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(row => row.IsActive).ThenByDescending(row => row.InstrumentIsin.Length).ThenByDescending(row => row.LastSynchronizedAt).First());

        return built
            .Order()
            .Select(code => catalogue.TryGetValue(code, out var row)
                ? new CoverageInstrumentInfo(code, row.Symbol, Clean(row.MarketCode), Clean(row.InstrumentKind), Prefix(row.InstrumentIsin), row.IsActive)
                : new CoverageInstrumentInfo(code, string.Empty, "(unknown)", "(unknown)", "(unknown)", false))
            .ToList();
    }

    public async Task<IReadOnlyDictionary<long, IReadOnlyList<CoverageBarRow>>> ReadBarsAsync(IReadOnlyCollection<long> insCodes, CancellationToken cancellationToken)
    {
        var codes = insCodes.ToArray();
        var rows = await (from bar in dbContext.AdjustedDailyBars.AsNoTracking()
                          join generation in dbContext.AdjustedBarGenerations.AsNoTracking()
                              on new { bar.InsCode, bar.Generation } equals new { generation.InsCode, generation.Generation }
                          where generation.SupersededAt == null && codes.Contains(bar.InsCode)
                          select new { bar.InsCode, bar.TradingDate, bar.FactFlags, bar.DefectFlags })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(row => row.InsCode)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<CoverageBarRow>)group
                    .OrderBy(row => row.TradingDate)
                    .Select(row => new CoverageBarRow(row.TradingDate, (BarFactFlags)row.FactFlags, (BarDefectFlags)row.DefectFlags))
                    .ToList());
    }

    public async Task<IReadOnlyDictionary<string, int>> AdjustmentEventStatusCountsAsync(CancellationToken cancellationToken) =>
        (await dbContext.PriceAdjustmentEvents.AsNoTracking()
            .GroupBy(row => row.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken))
        .OrderBy(item => item.Status, StringComparer.Ordinal)
        .ToDictionary(item => item.Status, item => item.Count);

    public async Task<CalendarCoverage> CalendarAsync(CancellationToken cancellationToken)
    {
        var days = await dbContext.MarketCalendarDays.AsNoTracking()
            .Select(row => new { row.TradingDate, row.HasTrades })
            .ToListAsync(cancellationToken);
        var (closures, missing) = CalendarClosures.Find(days
            .GroupBy(day => day.TradingDate)
            .ToDictionary(group => group.Key, group => group.Any(day => day.HasTrades)));
        return new CalendarCoverage(
            days.Count,
            days.Count(day => day.HasTrades),
            days.Count(day => !day.HasTrades),
            days.Count == 0 ? null : days.Min(day => day.TradingDate),
            days.Count == 0 ? null : days.Max(day => day.TradingDate),
            closures,
            missing);
    }

    public async Task<IReadOnlyDictionary<string, int>> InsCodeLinkStatusCountsAsync(CancellationToken cancellationToken) =>
        (await dbContext.InsCodeLinks.AsNoTracking()
            .GroupBy(row => row.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken))
        .OrderBy(item => item.Status, StringComparer.Ordinal)
        .ToDictionary(item => item.Status, item => item.Count);

    private static string Clean(string value) => string.IsNullOrWhiteSpace(value) ? "(empty)" : value.Trim();

    private static string Prefix(string isin) =>
        string.IsNullOrWhiteSpace(isin) ? "(empty)" : isin.Trim()[..Math.Min(4, isin.Trim().Length)].ToUpperInvariant();
}

/// <summary>
/// Feature 199 C1: one coverage build at a time in the background of the API process. The report is kept in memory;
/// a summary is logged when it finishes. Stopping the host cancels the build.
/// </summary>
public sealed class TechnicalCoverageRunner(
    IServiceScopeFactory scopeFactory,
    IHostApplicationLifetime lifetime,
    ILogger<TechnicalCoverageRunner> logger) : ITechnicalCoverageRunner
{
    private static readonly JsonSerializerOptions LogJson = new() { WriteIndented = false };

    private readonly Lock _gate = new();
    private Task? _run;
    private TechnicalCoverageProgress? _progress;
    private TechnicalCoverageReport? _report;
    private string? _error;

    public TechnicalCoverageStatus Status
    {
        get
        {
            lock (_gate)
                return new TechnicalCoverageStatus(_run is { IsCompleted: false }, _progress, _report, _error);
        }
    }

    public (TechnicalCoverageStartOutcome Outcome, string? Reason) Start(TechnicalCoverageRequest request, string actor)
    {
        if (request.Validate() is { } invalid)
            return (TechnicalCoverageStartOutcome.Invalid, invalid);

        lock (_gate)
        {
            if (_run is { IsCompleted: false })
                return (TechnicalCoverageStartOutcome.AlreadyRunning, null);
            _progress = null;
            _error = null;
            var token = lifetime.ApplicationStopping;
            _run = Task.Run(() => RunAsync(request, actor, token), CancellationToken.None);
            return (TechnicalCoverageStartOutcome.Started, null);
        }
    }

    private async Task RunAsync(TechnicalCoverageRequest request, string actor, CancellationToken cancellationToken)
    {
        logger.LogInformation("Technical coverage report started by {Actor}.", actor);
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var reporter = scope.ServiceProvider.GetRequiredService<TechnicalCoverageReporter>();
            var report = await reporter.RunAsync(request, progress => { lock (_gate) _progress = progress; }, cancellationToken);
            lock (_gate)
                _report = report;
            logger.LogInformation(
                "Technical coverage report finished: {Instruments} instruments, {Groups} groups. Votes: {Votes}",
                report.InstrumentsBuilt, report.Groups.Count, JsonSerializer.Serialize(report.VoteAvailability, LogJson));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Technical coverage report failed.");
            lock (_gate)
                _error = $"{ex.GetType().Name}: {ex.Message}";
        }
    }
}
