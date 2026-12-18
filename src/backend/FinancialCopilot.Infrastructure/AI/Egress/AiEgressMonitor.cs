using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.AI.Egress;

/// <summary>
/// Feature 201 FR-7: probes the AI egress path every <see cref="Interval"/> and logs only state changes, so an outage
/// gives one warning and one recovery line instead of a line per failed AI call. BUG-171: for a SOCKS5 proxy the probe
/// walks the real path (proxy port → SOCKS CONNECT to the first AI host on 443 → TLS handshake with it); a tunnel whose
/// port is open but carries nothing is no longer reported reachable. No HTTP request is sent and no key is used. An
/// HTTP proxy keeps the port-only check.
/// </summary>
public sealed class AiEgressMonitor(
    IOptions<AiEgressOptions> options,
    AiEgressState state,
    TimeProvider time,
    ILogger<AiEgressMonitor> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan DefaultProbeTimeout = TimeSpan.FromSeconds(10);

    /// <summary>The whole probe's limit; shorter in tests.</summary>
    internal TimeSpan ProbeTimeout { get; init; } = DefaultProbeTimeout;

    /// <summary>Steps of the path probe, named in the health message and the admin status.</summary>
    public static class Steps
    {
        public const string ProxyConnect = "proxy_connect";
        public const string SocksConnect = "socks_connect";
        public const string Tls = "tls";
    }

    /// <summary>Tests only: accepts the fake TLS endpoint's certificate.</summary>
    internal RemoteCertificateValidationCallback? CertificateValidation { get; init; }

    /// <summary>Tests only: the port the SOCKS CONNECT asks for.</summary>
    internal int TargetPort { get; init; } = 443;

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
        var started = time.GetTimestamp();
        var step = Steps.ProxyConnect;
        string? error = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ProbeTimeout);
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(proxy.Host, proxy.Port, timeout.Token);
            if (proxy.Scheme == "socks5" && options.Value.HostList is [var host, ..])
            {
                var stream = client.GetStream();
                step = Steps.SocksConnect;
                await Socks5ConnectAsync(stream, host, TargetPort, timeout.Token);
                step = Steps.Tls;
                await using var tls = new SslStream(stream, leaveInnerStreamOpen: true, CertificateValidation);
                await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, timeout.Token);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            error = $"{step}: timed out";
        }
        catch (SocketException ex)
        {
            error = $"{step}: {ex.SocketErrorCode}";
        }
        catch (Exception ex) when (ex is IOException or AuthenticationException or EgressProbeException)
        {
            error = $"{step}: {Describe(ex)}";
        }

        var reachable = error is null;
        var latency = time.GetElapsedTime(started);
        if (!state.Record(reachable, error, time.GetUtcNow(), latency))
            return;

        if (reachable)
            logger.LogInformation("AI egress path reachable via {ProxyHost}:{ProxyPort} in {LatencyMs} ms",
                proxy.Host, proxy.Port, (long)latency.TotalMilliseconds);
        else
            logger.LogWarning("AI egress path unreachable via {ProxyHost}:{ProxyPort}: {Error}",
                proxy.Host, proxy.Port, error);
    }

    /// <summary>RFC 1928: no-auth greeting, then CONNECT by domain name; only the reply code is kept.</summary>
    private static async Task Socks5ConnectAsync(Stream stream, string host, int port, CancellationToken cancellationToken)
    {
        await stream.WriteAsync(new byte[] { 5, 1, 0 }, cancellationToken);
        var greeting = new byte[2];
        await stream.ReadExactlyAsync(greeting, cancellationToken);
        if (greeting[0] != 5 || greeting[1] != 0)
            throw new EgressProbeException("proxy refused the greeting");

        var name = Encoding.ASCII.GetBytes(host);
        var request = new byte[7 + name.Length];
        request[0] = 5;
        request[1] = 1;
        request[3] = 3;
        request[4] = (byte)name.Length;
        name.CopyTo(request, 5);
        request[^2] = (byte)(port >> 8);
        request[^1] = (byte)port;
        await stream.WriteAsync(request, cancellationToken);

        var head = new byte[4];
        await stream.ReadExactlyAsync(head, cancellationToken);
        if (head[1] != 0)
            throw new EgressProbeException($"connect refused (reply {head[1]})");
        var rest = head[3] switch
        {
            1 => 4 + 2,
            4 => 16 + 2,
            3 => await ReadByteAsync(stream, cancellationToken) + 2,
            _ => throw new EgressProbeException("bad reply")
        };
        await stream.ReadExactlyAsync(new byte[rest], cancellationToken);
    }

    private static async Task<int> ReadByteAsync(Stream stream, CancellationToken cancellationToken)
    {
        var one = new byte[1];
        await stream.ReadExactlyAsync(one, cancellationToken);
        return one[0];
    }

    private static string Describe(Exception ex) => ex switch
    {
        EgressProbeException probe => probe.Message,
        EndOfStreamException => "connection closed",
        AuthenticationException => "handshake failed",
        _ => "connection failed"
    };

    private sealed class EgressProbeException(string message) : Exception(message);
}
