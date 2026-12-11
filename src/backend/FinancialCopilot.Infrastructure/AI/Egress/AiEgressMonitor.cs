using System.Net.Sockets;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.AI.Egress;

/// <summary>
/// Feature 201 FR-7: probes the tunnel's proxy port every <see cref="Interval"/> and logs only state changes,
/// so an outage gives one warning and one recovery line instead of a line per failed AI call.
/// </summary>
public sealed class AiEgressMonitor(
    IOptions<AiEgressOptions> options,
    AiEgressState state,
    TimeProvider time,
    ILogger<AiEgressMonitor> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Value.ProxyUri is not { } proxy)
            return;

        using var timer = new PeriodicTimer(Interval, time);
        do
        {
            await ProbeOnceAsync(proxy, stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task ProbeOnceAsync(Uri proxy, CancellationToken cancellationToken)
    {
        string? error = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ProbeTimeout);
            using var client = new TcpClient();
            await client.ConnectAsync(proxy.Host, proxy.Port, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            error = "connect timed out";
        }
        catch (SocketException ex)
        {
            error = ex.SocketErrorCode.ToString();
        }

        var reachable = error is null;
        if (!state.Record(reachable, error, time.GetUtcNow()))
            return;

        if (reachable)
            logger.LogInformation("AI egress tunnel reachable at {ProxyHost}:{ProxyPort}", proxy.Host, proxy.Port);
        else
            logger.LogWarning("AI egress tunnel unreachable at {ProxyHost}:{ProxyPort}: {Error}",
                proxy.Host, proxy.Port, error);
    }
}
