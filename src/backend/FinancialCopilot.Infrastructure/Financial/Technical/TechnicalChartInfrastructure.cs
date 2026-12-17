using FinancialCopilot.Application.FinancialData.Technical.Chart;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using Microsoft.Extensions.Caching.Memory;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>Feature 215 settings, section <c>TechnicalChart</c> (.env <c>TECHNICAL_CHART_AUDIENCE</c>).</summary>
public sealed class TechnicalChartOptions
{
    public const string SectionName = "TechnicalChart";

    /// <summary>Off (default), Admins (data admins only) or All (every signed-in user).</summary>
    public ChartAudience Audience { get; init; } = ChartAudience.Off;

    public int DefaultDailyBars { get; init; } = 500;
    public int DefaultWeeklyBars { get; init; } = 260;
    public int DefaultMonthlyBars { get; init; } = 120;
    public int MaxBars { get; init; } = 1500;
    public int CacheMinutes { get; init; } = 5;

    /// <summary>Instruments whose series are kept in memory at once (each is at most a few thousand bars).</summary>
    public int CacheInstruments { get; init; } = 300;

    public ChartSettings ToSettings() =>
        new(Audience, DefaultDailyBars, DefaultWeeklyBars, DefaultMonthlyBars, MaxBars, CacheMinutes);

    public bool IsValid => ToSettings().IsValid && CacheInstruments is > 0 and <= 5000;
}

/// <summary>
/// Feature 215: a private, size-bounded memory cache of loaded engine inputs (one entry per instrument, size 1), so a
/// burst of chart pages does not re-read thousands of rows each time. Concurrent misses of one instrument may both load;
/// that is cheap and bounded by the rate limit.
/// </summary>
public sealed class MemoryChartSeriesCache : IChartSeriesCache, IDisposable
{
    private readonly MemoryCache _cache;
    private readonly TimeSpan _lifetime;

    public MemoryChartSeriesCache(TechnicalChartOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = options.CacheInstruments });
        _lifetime = TimeSpan.FromMinutes(options.CacheMinutes);
    }

    public async Task<TechnicalInput?> GetOrLoadAsync(
        long insCode,
        Func<CancellationToken, Task<TechnicalInput?>> load,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(load);
        if (_lifetime > TimeSpan.Zero && _cache.TryGetValue(insCode, out TechnicalInput? cached))
            return cached;

        var loaded = await load(cancellationToken);
        if (loaded is not null && _lifetime > TimeSpan.Zero)
            _cache.Set(insCode, loaded, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = _lifetime });
        return loaded;
    }

    public void Dispose() => _cache.Dispose();
}
