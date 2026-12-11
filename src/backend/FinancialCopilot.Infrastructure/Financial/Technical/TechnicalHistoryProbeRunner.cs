using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Technical.HistoryProbe;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>
/// Feature 199 phase 0: runs one history probe at a time in the background of the API process (a run takes
/// minutes, longer than an HTTP request should wait). The latest report is kept in memory only; the final report is
/// also written to the log as JSON so it survives a restart. Stopping the host cancels the run.
/// </summary>
public sealed class TechnicalHistoryProbeRunner(
    IServiceScopeFactory scopeFactory,
    IHostApplicationLifetime lifetime,
    IOptions<TsetmcWebServiceOptions> tsetmcOptions,
    ILogger<TechnicalHistoryProbeRunner> logger) : ITechnicalHistoryProbeRunner
{
    private static readonly JsonSerializerOptions LogJson = new() { WriteIndented = false };

    private readonly Lock _gate = new();
    private Task? _run;
    private CancellationTokenSource? _cancellation;
    private TechnicalHistoryProbeReport? _report;
    private string? _error;

    public TechnicalHistoryProbeStatus Status
    {
        get
        {
            lock (_gate)
                return new TechnicalHistoryProbeStatus(_run is { IsCompleted: false }, _report, _error);
        }
    }

    public (TechnicalHistoryProbeStartOutcome Outcome, string? Reason) Start(TechnicalHistoryProbeRequest request, string actor)
    {
        if (TechnicalHistoryProbe.Validate(request) is { } invalid)
            return (TechnicalHistoryProbeStartOutcome.Invalid, invalid);
        var options = tsetmcOptions.Value;
        if (!options.Enabled || string.IsNullOrWhiteSpace(options.UserName))
            return (TechnicalHistoryProbeStartOutcome.NotOperational, "TsetmcWebService is not enabled or has no credentials.");

        lock (_gate)
        {
            if (_run is { IsCompleted: false })
                return (TechnicalHistoryProbeStartOutcome.AlreadyRunning, null);

            _cancellation?.Dispose();
            _cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
            _report = null;
            _error = null;
            var token = _cancellation.Token;
            _run = Task.Run(() => RunAsync(request, actor, token), CancellationToken.None);
            return (TechnicalHistoryProbeStartOutcome.Started, null);
        }
    }

    /// <summary>Requests cancellation of the running probe; its partial report stays readable.</summary>
    public bool Cancel()
    {
        lock (_gate)
        {
            if (_run is not { IsCompleted: false } || _cancellation is null)
                return false;
            _cancellation.Cancel();
            return true;
        }
    }

    private async Task RunAsync(TechnicalHistoryProbeRequest request, string actor, CancellationToken cancellationToken)
    {
        logger.LogInformation("Technical history probe started by {Actor}: {Request}.", actor, JsonSerializer.Serialize(request, LogJson));
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var probe = scope.ServiceProvider.GetRequiredService<TechnicalHistoryProbe>();
            var report = await probe.RunAsync(request, Publish, cancellationToken);
            logger.LogInformation(
                "Technical history probe finished: {Calls} calls, earliest trades {EarliestTrades}, earliest OHLC {EarliestOhlc}, " +
                "earliest indices {EarliestIndices}, call limit reached {LimitReached}, cancelled {Cancelled}. Report: {Report}",
                report.CallsMade, report.EarliestDateWithTrades, report.EarliestDateWithOhlc, report.EarliestDateWithIndices,
                report.StoppedAtCallLimit, report.Cancelled, JsonSerializer.Serialize(report with { Dates = [] }, LogJson));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Technical history probe failed.");
            lock (_gate)
                _error = $"{ex.GetType().Name}: {ex.Message}";
        }
    }

    private void Publish(TechnicalHistoryProbeReport report)
    {
        lock (_gate)
            _report = report;
    }
}
