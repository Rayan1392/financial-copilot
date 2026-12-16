using System.Text.Json;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Application.Scanner.Evaluation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.Scanner;

/// <summary>
/// Feature 204 phase 4 task 11: runs one chat-screener eval at a time in the background of the API process. The latest
/// report is kept in memory and the final one is logged as JSON; stopping the host cancels the run.
/// </summary>
public sealed class ChatScreenerEvalRunner(
    IServiceScopeFactory scopeFactory,
    ChatScreenerOptions options,
    IHostApplicationLifetime lifetime,
    ILogger<ChatScreenerEvalRunner> logger) : IChatScreenerEvalRunner
{
    private static readonly JsonSerializerOptions LogJson = new()
    {
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly Lock _gate = new();
    private Task? _run;
    private CancellationTokenSource? _cancellation;
    private ChatScreenerEvalReport? _report;
    private string? _error;

    public ChatScreenerEvalStatus Status
    {
        get
        {
            lock (_gate)
                return new ChatScreenerEvalStatus(_run is { IsCompleted: false }, _report, _error);
        }
    }

    public (ChatScreenerEvalStartOutcome Outcome, string? Reason) Start(ChatScreenerEvalRequest request, Guid tenantId, string actor)
    {
        if (ChatScreenerEvaluation.Validate(request, options) is { } invalid)
            return (ChatScreenerEvalStartOutcome.Invalid, invalid);

        lock (_gate)
        {
            if (_run is { IsCompleted: false })
                return (ChatScreenerEvalStartOutcome.AlreadyRunning, null);

            _cancellation?.Dispose();
            _cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
            _report = null;
            _error = null;
            var token = _cancellation.Token;
            _run = Task.Run(() => RunAsync(request, tenantId, actor, token), CancellationToken.None);
            return (ChatScreenerEvalStartOutcome.Started, null);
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

    private async Task RunAsync(ChatScreenerEvalRequest request, Guid tenantId, string actor, CancellationToken cancellationToken)
    {
        logger.LogInformation("Chat screener eval started by {Actor}: {Count} questions.", actor, request.Questions?.Count ?? 0);
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var evaluation = scope.ServiceProvider.GetRequiredService<ChatScreenerEvaluation>();
            var report = await evaluation.RunAsync(request, tenantId, Publish, cancellationToken);
            logger.LogInformation(
                "Chat screener eval finished: {Done}/{Requested} questions, {Calls} model calls, valid {Valid}%, " +
                "p95 {P95} ms, call limit reached {Limit}, cancelled {Cancelled}. Items: {Items}",
                report.Done, report.Requested, report.ModelCalls, report.ValidPercent, report.P95Ms,
                report.StoppedAtCallLimit, report.Cancelled, JsonSerializer.Serialize(report.Items, LogJson));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Chat screener eval failed.");
            lock (_gate)
                _error = $"{ex.GetType().Name}: {ex.Message}";
        }
    }

    private void Publish(ChatScreenerEvalReport report)
    {
        lock (_gate)
            _report = report;
    }
}
