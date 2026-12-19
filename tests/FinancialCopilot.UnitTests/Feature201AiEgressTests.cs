using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using FinancialCopilot.Infrastructure.AI.Egress;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 201: AI calls to foreign providers leave through the ai-egress tunnel (SOCKS5 proxy).</summary>
public sealed class Feature201AiEgressTests
{
    // ---- options (AC-03) ----

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("socks5://ai-egress:1080")]
    [InlineData("http://127.0.0.1:3128")]
    public void Options_accept_empty_or_socks5_or_http(string? proxyUrl)
    {
        Assert.Null(new AiEgressOptions { ProxyUrl = proxyUrl }.Validate());
    }

    [Theory]
    [InlineData("ai-egress:1080")]
    [InlineData("https://ai-egress:1080")]
    [InlineData("socks4://ai-egress:1080")]
    [InlineData("not a url")]
    public void Options_reject_other_proxy_urls(string proxyUrl)
    {
        Assert.NotNull(new AiEgressOptions { ProxyUrl = proxyUrl }.Validate());
    }

    [Fact]
    public void Options_reject_empty_hosts_when_proxy_set_and_bad_timeout()
    {
        Assert.NotNull(new AiEgressOptions { ProxyUrl = "socks5://ai-egress:1080", Hosts = " , " }.Validate());
        Assert.NotNull(new AiEgressOptions { ConnectTimeoutSeconds = 0 }.Validate());
        Assert.Null(new AiEgressOptions { Hosts = "" }.Validate());
    }

    [Fact]
    public void Invalid_options_fail_on_start()
    {
        using var provider = BuildProvider(new() { ["AiEgress:ProxyUrl"] = "ftp://x:1" });

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<AiEgressOptions>>().Value);
    }

    // ---- host matching (FR-2) ----

    [Fact]
    public void Proxy_is_used_only_for_listed_hosts()
    {
        var proxy = new AiEgressProxy(new Uri("socks5://ai-egress:1080"), ["api.openai.com", "api.anthropic.com"]);

        Assert.Equal(new Uri("socks5://ai-egress:1080"), proxy.GetProxy(new Uri("https://API.OpenAI.com/v1/responses")));
        Assert.Equal(new Uri("socks5://ai-egress:1080"), proxy.GetProxy(new Uri("https://api.anthropic.com/v1/messages")));
        Assert.True(proxy.IsBypassed(new Uri("https://api.arvancloudai.ir/v1/chat/completions")));
        Assert.True(proxy.IsBypassed(new Uri("https://evil-api.openai.com.example/")));
        Assert.Null(proxy.GetProxy(new Uri("https://cdn.tsetmc.com/api")));
    }

    // ---- handler (AC-01, AC-04) ----

    [Fact]
    public void Handler_without_proxy_uses_no_proxy_and_the_connect_limit()
    {
        using var handler = AiEgressHandlerFactory.Create(new AiEgressOptions { ConnectTimeoutSeconds = 4 });

        Assert.False(handler.UseProxy);
        Assert.Null(handler.Proxy);
        Assert.Equal(TimeSpan.FromSeconds(4), handler.ConnectTimeout);
    }

    [Fact]
    public async Task Ai_clients_send_listed_hosts_to_the_socks_proxy_and_others_direct()
    {
        using var socks = new FakeSocksListener();
        using var provider = BuildProvider(new() { ["AiEgress:ProxyUrl"] = $"socks5://127.0.0.1:{socks.Port}" });
        var factory = provider.GetRequiredService<IHttpClientFactory>();

        foreach (var name in AiEgressServiceCollectionExtensions.AiHttpClientNames)
        {
            using var client = factory.CreateClient(name);
            client.Timeout = TimeSpan.FromSeconds(5);
            var before = socks.Greetings;
            // The fake proxy rejects the method, so the call fails, but only after it reached the proxy.
            await Assert.ThrowsAnyAsync<Exception>(() => client.GetAsync("https://api.openai.com/v1/models"));
            Assert.True(socks.Greetings > before, $"{name} did not use the SOCKS proxy for api.openai.com");
        }

        // A non-listed host on the same client never touches the proxy (unresolvable name → direct DNS failure).
        using var gateway = factory.CreateClient(AiEgressServiceCollectionExtensions.AiHttpClientNames[1]);
        gateway.Timeout = TimeSpan.FromSeconds(5);
        var count = socks.Greetings;
        await Assert.ThrowsAnyAsync<Exception>(() => gateway.GetAsync("https://arvan.invalid/v1/models"));
        Assert.Equal(count, socks.Greetings);
    }

    [Fact]
    public async Task Unreachable_proxy_fails_fast()
    {
        var deadPort = FreePort();
        using var provider = BuildProvider(new()
        {
            ["AiEgress:ProxyUrl"] = $"socks5://127.0.0.1:{deadPort}",
            ["AiEgress:ConnectTimeoutSeconds"] = "2"
        });
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("OpenAiHostedAiModelTransport");
        client.Timeout = TimeSpan.FromSeconds(60);

        var watch = Stopwatch.StartNew();
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://api.openai.com/v1/models"));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"took {watch.Elapsed}");
    }

    // ---- monitor (AC-06) ----

    [Fact]
    public async Task Monitor_logs_only_when_the_state_changes()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        // An HTTP proxy keeps the port-only probe; the SOCKS path probe is covered by HelpTunnelTimeoutBug171Tests.
        var proxy = new Uri($"http://127.0.0.1:{port}");
        var logger = new ListLogger();
        var state = new AiEgressState();
        var monitor = new AiEgressMonitor(
            Options.Create(new AiEgressOptions { ProxyUrl = proxy.ToString() }), state, TimeProvider.System, logger);

        await monitor.ProbeOnceAsync(proxy, CancellationToken.None);
        await monitor.ProbeOnceAsync(proxy, CancellationToken.None);
        Assert.Equal([LogLevel.Information], logger.Levels);
        Assert.True(state.Current.Reachable);

        listener.Stop();
        await monitor.ProbeOnceAsync(proxy, CancellationToken.None);
        await monitor.ProbeOnceAsync(proxy, CancellationToken.None);
        Assert.Equal([LogLevel.Information, LogLevel.Warning], logger.Levels);
        Assert.False(state.Current.Reachable);
    }

    // ---- helpers ----

    private static ServiceProvider BuildProvider(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddAiEgress();
        return services.BuildServiceProvider();
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    /// <summary>Counts SOCKS5 greetings (first byte 0x05) and refuses every method.</summary>
    private sealed class FakeSocksListener : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private int _greetings;

        public FakeSocksListener()
        {
            _listener.Start();
            _ = Task.Run(AcceptLoopAsync);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public int Greetings => Volatile.Read(ref _greetings);

        private async Task AcceptLoopAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
                catch { return; }

                using (client)
                {
                    var stream = client.GetStream();
                    var buffer = new byte[16];
                    var read = await stream.ReadAsync(buffer, _stop.Token);
                    if (read > 0 && buffer[0] == 0x05)
                        Interlocked.Increment(ref _greetings);
                    await stream.WriteAsync(new byte[] { 0x05, 0xFF }, _stop.Token); // no acceptable method
                }
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
        }
    }

    private sealed class ListLogger : ILogger<AiEgressMonitor>
    {
        public List<LogLevel> Levels { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Levels.Add(logLevel);
    }
}
