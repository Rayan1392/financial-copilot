using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Technical.BookProbe;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>
/// Feature 199 phase 0: runs one order-book history probe at a time in the background of the API process. The latest
/// report is kept in memory; the final report is also logged as JSON so it survives a restart. Stopping the host
/// cancels the run.
/// </summary>
public sealed class BookHistoryProbeRunner(
    IServiceScopeFactory scopeFactory,
    IHostApplicationLifetime lifetime,
    ILogger<BookHistoryProbeRunner> logger) : IBookHistoryProbeRunner
{
    private static readonly JsonSerializerOptions LogJson = new() { WriteIndented = false };

    private readonly Lock _gate = new();
    private Task? _run;
    private CancellationTokenSource? _cancellation;
    private BookHistoryProbeReport? _report;
    private string? _error;

    public BookHistoryProbeStatus Status
    {
        get
        {
            lock (_gate)
                return new BookHistoryProbeStatus(_run is { IsCompleted: false }, _report, _error);
        }
    }

    public (BookHistoryProbeStartOutcome Outcome, string? Reason) Start(BookHistoryProbeRequest request, string actor)
    {
        if (BookHistoryProbe.Validate(request) is { } invalid)
            return (BookHistoryProbeStartOutcome.Invalid, invalid);

        lock (_gate)
        {
            if (_run is { IsCompleted: false })
                return (BookHistoryProbeStartOutcome.AlreadyRunning, null);

            _cancellation?.Dispose();
            _cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
            _report = null;
            _error = null;
            var token = _cancellation.Token;
            _run = Task.Run(() => RunAsync(request, actor, token), CancellationToken.None);
            return (BookHistoryProbeStartOutcome.Started, null);
        }
    }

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

    private async Task RunAsync(BookHistoryProbeRequest request, string actor, CancellationToken cancellationToken)
    {
        logger.LogInformation("Book history probe started by {Actor}: {Request}.", actor, JsonSerializer.Serialize(request, LogJson));
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var probe = scope.ServiceProvider.GetRequiredService<BookHistoryProbe>();
            var report = await probe.RunAsync(request, Publish, cancellationToken);
            logger.LogInformation(
                "Book history probe finished: {Calls} calls, earliest book {EarliestBook}, earliest threshold {EarliestThreshold}, " +
                "call limit reached {LimitReached}, cancelled {Cancelled}. Ages: {Ages}",
                report.CallsMade, report.EarliestDateWithBook, report.EarliestDateWithThreshold,
                report.StoppedAtCallLimit, report.Cancelled, JsonSerializer.Serialize(report.Ages, LogJson));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Book history probe failed.");
            lock (_gate)
                _error = $"{ex.GetType().Name}: {ex.Message}";
        }
    }

    private void Publish(BookHistoryProbeReport report)
    {
        lock (_gate)
            _report = report;
    }
}
