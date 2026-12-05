using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.GreenValueBuyers;

/// <summary>
/// Feature 184 requirement 2: one shared copy of the screen for <see cref="Lifetime"/>. Gauges change twice a day and
/// prices during the session, so a ten-minute copy is fresh enough; one load at a time. A failed load is not cached.
/// </summary>
public sealed class GreenValuationScreenCache(TimeProvider timeProvider)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private (DateTimeOffset LoadedAt, GreenValuationScreenResult Result)? _entry;

    public async Task<GreenValuationScreenResult> GetAsync(
        Func<CancellationToken, Task<GreenValuationScreenResult>> load, CancellationToken cancellationToken)
    {
        if (Fresh() is { } cached) return cached;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (Fresh() is { } loaded) return loaded;
            var result = await load(cancellationToken);
            _entry = (timeProvider.GetUtcNow(), result);
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private GreenValuationScreenResult? Fresh() =>
        _entry is { } entry && timeProvider.GetUtcNow() - entry.LoadedAt < Lifetime ? entry.Result : null;
}

/// <summary>The screen the answer uses: <see cref="GreenValuationScreen"/> through the shared ten-minute copy.</summary>
public sealed class CachedGreenValuationScreen(GreenValuationScreen inner, GreenValuationScreenCache cache, ILogger<CachedGreenValuationScreen> logger)
    : IGreenValuationScreen
{
    public Task<GreenValuationScreenResult> ReadAsync(CancellationToken cancellationToken) =>
        cache.GetAsync(async token =>
        {
            var result = await inner.ReadAsync(token);
            var coverage = result.Coverage;
            logger.LogInformation(
                "Green valuation screen read. Tickers={Tickers} Unmatched={Unmatched} MissingGauge={MissingGauge} NoPrice={NoPrice} NotGreen={NotGreen} Green={Green} GaugesFetchedAtUtc={GaugesFetchedAtUtc}",
                coverage.TickersRead, coverage.Unmatched, coverage.MissingGauge, coverage.NoPrice, coverage.NotGreen, coverage.Green,
                result.GaugesFetchedAtUtc);
            return result;
        }, cancellationToken);
}

/// <summary>Feature 184 requirement 14: one structured log line per answer; no user text.</summary>
internal sealed class GreenValueBuyersTelemetry(ILogger<GreenValueBuyersTelemetry> logger) : IGreenValueBuyersObserver
{
    public void Answered(GreenValueBuyersAnswerLog answer) =>
        logger.LogInformation(
            "Green value buyers answered. Capability={Capability} Kind={Kind} Period={Period} GreenShares={GreenShares} Buyers={Buyers} Rows={Rows} Outcome={Outcome} DurationMs={DurationMs} CorrelationId={CorrelationId}",
            GreenValueFundBuyersCapability.Code, answer.Kind, answer.Period, answer.GreenShares, answer.Buyers, answer.Rows,
            answer.Outcome, answer.DurationMs, answer.CorrelationId);
}
