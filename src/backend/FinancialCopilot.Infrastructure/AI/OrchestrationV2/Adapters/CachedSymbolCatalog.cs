using System.Diagnostics;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;

/// <summary>Maps a stored company to its catalog form. The one place provider tiers are decided for the catalog.</summary>
public static class SymbolCatalogCompanyMapper
{
    public const string CanonicalProvider = "NoavaranCurrentApi";

    public static SymbolCatalogCompany FromRow(NormalizedCompanyRow row) =>
        new(row.Id,
            row.ExternalCompanyId,
            row.Name,
            ProviderTier(row),
            row.ProviderName == CanonicalProvider,
            row.Ticker,
            row.NameEnglish,
            row.TseSymbol,
            row.CompanySymbol,
            row.EnTicker,
            row.CompanySymbolEnglish,
            row.CompanySymbolPinglish);

    /// <summary>Feature 158: eligible Noavaran companies first, then the rest of that provider, then other providers.</summary>
    public static int ProviderTier(NormalizedCompanyRow row) =>
        NoavaranCompanyScope.IsEligible(row, CanonicalProvider) ? 0
        : row.ProviderName == CanonicalProvider ? 1
        : 2;
}

/// <summary>Reads every company for one catalog load.</summary>
public interface ISymbolCatalogLoader
{
    Task<IReadOnlyList<SymbolCatalogCompany>> LoadAsync(CancellationToken cancellationToken);
}

public sealed class EfCoreSymbolCatalogLoader(IServiceScopeFactory scopeFactory) : ISymbolCatalogLoader
{
    public async Task<IReadOnlyList<SymbolCatalogCompany>> LoadAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
        var rows = await dbContext.Companies.AsNoTracking().ToArrayAsync(cancellationToken);
        return rows.Select(SymbolCatalogCompanyMapper.FromRow).ToArray();
    }
}

/// <summary>
/// Feature 178: the symbol catalog, held in memory. It is reloaded when older than the refresh interval; callers
/// that arrive during a load share it. When a reload fails or returns nothing, the last good snapshot keeps
/// serving until the stale limit, and the next reload waits a short back-off.
/// </summary>
public sealed class CachedSymbolCatalog(
    ISymbolCatalogLoader loader,
    IOptions<CanonicalEntityResolutionOptions> options,
    TimeProvider timeProvider,
    ILogger<CachedSymbolCatalog> logger) : ISymbolCatalog
{
    private static readonly TimeSpan FailureBackOff = TimeSpan.FromSeconds(30);
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private SymbolCatalogSnapshot? _snapshot;
    private long _nextAttemptUtcTicks;

    public async ValueTask<SymbolCatalogSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        var current = _snapshot;
        if (current is not null && !IsDue(current))
            return current;

        await _loadGate.WaitAsync(cancellationToken);
        try
        {
            // Another caller may have finished the load while this one waited.
            current = _snapshot;
            if (current is not null && !IsDue(current))
                return current;
            return await ReloadAsync(current, cancellationToken);
        }
        finally
        {
            _loadGate.Release();
        }
    }

    private bool IsDue(SymbolCatalogSnapshot snapshot)
    {
        var now = timeProvider.GetUtcNow();
        return now - snapshot.LoadedAt >= TimeSpan.FromMinutes(options.Value.CatalogRefreshMinutes) &&
               now.UtcTicks >= Interlocked.Read(ref _nextAttemptUtcTicks);
    }

    private async Task<SymbolCatalogSnapshot> ReloadAsync(SymbolCatalogSnapshot? previous, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            var companies = await loader.LoadAsync(cancellationToken);
            if (companies.Count == 0 && previous is { Entries.Count: > 0 })
            {
                logger.LogError(
                    "Symbol catalog reload returned no company; keeping the snapshot of {PreviousCount} companies loaded at {LoadedAt}.",
                    previous.Entries.Count, previous.LoadedAt);
                return ServeStale(previous, null);
            }

            var snapshot = new SymbolCatalogSnapshot(companies, timeProvider.GetUtcNow());
            _snapshot = snapshot;
            logger.LogInformation(
                "Symbol catalog loaded. Companies={Count} TradingSymbols={TradingSymbols} DurationMs={DurationMs}",
                snapshot.Entries.Count, snapshot.TradingSymbols.Count, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return snapshot;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            if (previous is null)
                throw;
            logger.LogWarning(exception,
                "Symbol catalog reload failed; serving the snapshot loaded at {LoadedAt} ({AgeMinutes:F0} minutes old).",
                previous.LoadedAt, (timeProvider.GetUtcNow() - previous.LoadedAt).TotalMinutes);
            return ServeStale(previous, exception);
        }
    }

    private SymbolCatalogSnapshot ServeStale(SymbolCatalogSnapshot previous, Exception? cause)
    {
        var now = timeProvider.GetUtcNow();
        Interlocked.Exchange(ref _nextAttemptUtcTicks, (now + FailureBackOff).UtcTicks);
        if (now - previous.LoadedAt > TimeSpan.FromMinutes(options.Value.CatalogMaxStaleMinutes))
            throw new InvalidOperationException(
                $"The symbol catalog could not be reloaded and its last snapshot is older than {options.Value.CatalogMaxStaleMinutes} minutes.",
                cause);
        return previous;
    }
}
