using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Options.Hedging;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using FinancialCopilot.HedgeSolver.Contracts;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.Options.Hedging;

/// <summary>
/// Circuit of the hedge solver service: after <see cref="FailureThreshold"/> failures in a row the service is skipped for
/// <see cref="OpenDuration"/>; then one call may try it again. A busy answer (503) is load shedding, not a failure.
/// </summary>
public sealed class HedgeSolverCircuit(TimeProvider clock)
{
    public const int FailureThreshold = 3;
    public static readonly TimeSpan OpenDuration = TimeSpan.FromSeconds(30);

    private readonly Lock _gate = new();
    private int _failures;
    private DateTimeOffset _openUntil = DateTimeOffset.MinValue;

    public bool AllowsCall()
    {
        lock (_gate)
        {
            if (_failures < FailureThreshold)
            {
                return true;
            }

            if (clock.GetUtcNow() < _openUntil)
            {
                return false;
            }

            // Half open: let this call try; another failure opens the circuit again.
            _openUntil = clock.GetUtcNow() + OpenDuration;
            return true;
        }
    }

    public void Succeeded()
    {
        lock (_gate)
        {
            _failures = 0;
            _openUntil = DateTimeOffset.MinValue;
        }
    }

    public void Failed()
    {
        lock (_gate)
        {
            _failures++;
            if (_failures >= FailureThreshold)
            {
                _openUntil = clock.GetUtcNow() + OpenDuration;
            }
        }
    }
}

/// <summary>
/// Adapter (Feature 188, OQ-412): plans in the separate CP-SAT solver service. The whole input travels in one POST body
/// (never in the URL or a log) with a time budget; the call is abandoned after the budget plus a transport margin. An
/// open circuit, a busy service, a timeout, an error status or an answer that does not match the input's items falls
/// back to the in-process planner with its own budget, so the user always gets an answer. Logs carry only the reason and
/// the latency.
/// </summary>
public sealed class RemoteHedgePlanner(
    HttpClient http,
    LocalHedgePlanner local,
    OptionHedgeOptions options,
    HedgeSolverCircuit circuit,
    ILogger<RemoteHedgePlanner> logger) : IHedgePlanner
{
    public async Task<HedgePlan> PlanAsync(HedgePlanningInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!circuit.AllowsCall())
        {
            logger.LogWarning("Hedge solver service skipped: circuit open; planning in process");
            return await local.PlanAsync(input, cancellationToken);
        }

        var started = Stopwatch.GetTimestamp();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(options.SolverServiceTimeBudgetMilliseconds + options.SolverServiceTimeoutMarginMilliseconds));
        string reason;
        try
        {
            var body = HedgePlanWireMapper.ToWire(input, options.SolverServiceTimeBudgetMilliseconds);
            using var response = await http.PostAsJsonAsync(HedgePlanWire.PlanPath, body, HedgePlanWire.JsonOptions, timeout.Token);
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                logger.LogWarning("Hedge solver service busy after {ElapsedMs} ms; planning in process", Elapsed(started));
                return await local.PlanAsync(input, cancellationToken);
            }

            if (response.IsSuccessStatusCode)
            {
                var dto = await response.Content.ReadFromJsonAsync<HedgePlanResponseDto>(HedgePlanWire.JsonOptions, timeout.Token)
                    ?? throw new HedgePlanWireException("Empty answer.");
                var plan = HedgePlanWireMapper.FromWire(dto, input);
                circuit.Succeeded();
                logger.LogInformation(
                    "Hedge solver service planned in {ElapsedMs} ms ({Nodes} nodes, guard {GuardFired})", Elapsed(started), plan.NodesUsed, plan.GuardFired);
                return plan;
            }

            reason = "status " + (int)response.StatusCode;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            reason = "timeout";
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or HedgePlanWireException or NotSupportedException)
        {
            reason = exception.GetType().Name;
        }

        circuit.Failed();
        logger.LogWarning("Hedge solver service failed ({Reason}) after {ElapsedMs} ms; planning in process", reason, Elapsed(started));
        return await local.PlanAsync(input, cancellationToken);
    }

    private static long Elapsed(long started) => (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
}
