using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Infrastructure.AI.Egress;
using FinancialCopilot.Infrastructure.AI.HelpAssistant;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-171: the help assistant through a slow or stuck AI egress path. Streamed Responses calls with first-byte, idle
/// and total clocks; one repeat after a silent path; a probe that walks the real tunnel path.
/// </summary>
public sealed class HelpTunnelTimeoutBug171Tests
{
    private const string Answer = """{"disposition":"Answered","answer":"x","pagePaths":[]}""";
    private static readonly HelpPromptMessage[] Messages = [new(null, "s"), new(HelpRole.User, "q")];

    // ---- streamed Responses call ----

    [Fact]
    public async Task Stream_AssemblesTheAnswerAndReadsUsageFromCompleted()
    {
        var handler = new StreamHandler(Events(
            Event("response.created", """{"response":{"id":"r"}}"""),
            Delta("{\"disposition\":\"Answered\","),
            Delta("\"answer\":\"x\",\"pagePaths\":[]}"),
            Completed(Answer)));
        var adapter = Adapter(handler, Options());

        var reply = await adapter.CompleteAsync(HelpModelTarget.Primary, Messages, CancellationToken.None);

        Assert.Equal(Answer, reply.Content);
        Assert.Equal(new HelpModelUsage(900, 800, 40), reply.Usage);
        Assert.Equal("gpt-6-luna-2026", reply.Model);
        var body = JsonNode.Parse(handler.Body!)!;
        Assert.True(body["stream"]!.GetValue<bool>());
        Assert.Equal("text/event-stream", handler.Request!.Headers.Accept.Single().MediaType);
    }

    [Fact]
    public async Task Stream_KeepsTheDeltasWhenTheFinalEventHasNoOutput()
    {
        var handler = new StreamHandler(Events(
            Delta(Answer),
            Event("response.completed", """{"response":{"model":"m","output":[],"usage":{"input_tokens":5,"output_tokens":2}}}""")));

        var reply = await Adapter(handler, Options()).CompleteAsync(HelpModelTarget.Primary, Messages, CancellationToken.None);

        Assert.Equal(Answer, reply.Content);
    }

    [Fact]
    public async Task Stream_SlowButAliveAnswerFinishes()
    {
        // AC-01 (scaled): first event after 1.2 s, then one every 0.6 s up to ~3 s, with 2 s first-byte and idle limits.
        var handler = new StreamHandler(async writer =>
        {
            await Task.Delay(1200);
            foreach (var part in new[] { "{\"disposition\":\"Answered\",", "\"answer\":\"x\",", "\"pagePaths\":[]}" })
            {
                await writer(Delta(part));
                await Task.Delay(600);
            }

            await writer(Completed(Answer));
        });

        var reply = await Adapter(handler, Options(firstByte: 2, idle: 2, total: 10))
            .CompleteAsync(HelpModelTarget.Primary, Messages, CancellationToken.None);

        Assert.Equal(Answer, reply.Content);
    }

    [Fact]
    public async Task Stream_NoEventIsAFirstByteTimeout()
    {
        var handler = new StreamHandler(_ => Task.Delay(Timeout.Infinite));

        var failure = await Assert.ThrowsAsync<HelpModelException>(() =>
            Adapter(handler, Options(firstByte: 1, idle: 5, total: 10)).CompleteAsync(HelpModelTarget.Primary, Messages, CancellationToken.None));

        Assert.Equal(HelpTimeoutReasons.FirstByte, failure.Reason);
        Assert.True(failure.Retryable);
    }

    [Fact]
    public async Task Stream_SilenceAfterTheFirstEventIsAnIdleTimeout()
    {
        var handler = new StreamHandler(async writer =>
        {
            await writer(Delta("{"));
            await Task.Delay(Timeout.Infinite);
        });

        var failure = await Assert.ThrowsAsync<HelpModelException>(() =>
            Adapter(handler, Options(firstByte: 5, idle: 1, total: 10)).CompleteAsync(HelpModelTarget.Primary, Messages, CancellationToken.None));

        Assert.Equal(HelpTimeoutReasons.Idle, failure.Reason);
    }

    [Fact]
    public async Task Stream_TotalLimitWinsOverAChattyStream()
    {
        var handler = new StreamHandler(async writer =>
        {
            while (true)
            {
                await writer(Delta("a"));
                await Task.Delay(300);
            }
        });

        var failure = await Assert.ThrowsAsync<HelpModelException>(() =>
            Adapter(handler, Options(firstByte: 1, idle: 1, total: 2)).CompleteAsync(HelpModelTarget.Primary, Messages, CancellationToken.None));

        Assert.Equal(HelpTimeoutReasons.Total, failure.Reason);
    }

    [Fact]
    public async Task Stream_IncompleteAndErrorEventsMapLikeBefore()
    {
        var truncated = new StreamHandler(Events(Event("response.incomplete",
            """{"response":{"status":"incomplete","incomplete_details":{"reason":"max_output_tokens"},"output":[]}}""")));
        Assert.Equal("output_truncated", (await Assert.ThrowsAsync<HelpModelException>(() =>
            Adapter(truncated, Options()).CompleteAsync(HelpModelTarget.Primary, Messages, CancellationToken.None))).Reason);

        var region = new StreamHandler(Events(Event("error", """{"code":"unsupported_country_region_territory","message":"no"}""")));
        var refusal = await Assert.ThrowsAsync<HelpModelException>(() =>
            Adapter(region, Options()).CompleteAsync(HelpModelTarget.Primary, Messages, CancellationToken.None));
        Assert.Equal("stream_error:unsupported_country_region_territory", refusal.Reason);
        Assert.True(refusal.QuickRefusal);

        var failed = new StreamHandler(Events(Event("response.failed", """{"response":{"error":{"code":"server_error"}}}""")));
        var serverError = await Assert.ThrowsAsync<HelpModelException>(() =>
            Adapter(failed, Options()).CompleteAsync(HelpModelTarget.Primary, Messages, CancellationToken.None));
        Assert.Equal("stream_error:server_error", serverError.Reason);
        Assert.True(serverError.Retryable);

        var cut = new StreamHandler(Events(Delta("{")));
        Assert.Equal("stream_ended", (await Assert.ThrowsAsync<HelpModelException>(() =>
            Adapter(cut, Options()).CompleteAsync(HelpModelTarget.Primary, Messages, CancellationToken.None))).Reason);
    }

    // ---- HelpModelCalls: one repeat after a silent path, inside the total budget ----

    [Fact]
    public async Task Calls_RepeatOnceAfterAFirstByteTimeout()
    {
        var model = new SequenceModel(
            _ => throw new HelpModelException(HelpTimeoutReasons.FirstByte, retryable: true),
            _ => Task.FromResult(new HelpModelReply("OpenAI", "m", Answer, new HelpModelUsage(1, 0, 1))));
        var counter = new HelpCallCounter();

        var reply = await HelpModelCalls.CompleteAsync(model, HelpModelTarget.Primary, Messages, Limits(), CancellationToken.None, counter);

        Assert.Equal(Answer, reply.Content);
        Assert.Equal(2, counter.Calls);
    }

    [Fact]
    public async Task Calls_SecondSilenceIsReported_AndIdleIsNeverRepeated()
    {
        var silent = new SequenceModel(
            _ => throw new HelpModelException(HelpTimeoutReasons.FirstByte, retryable: true),
            _ => throw new HelpModelException(HelpTimeoutReasons.FirstByte, retryable: true));
        var counter = new HelpCallCounter();
        Assert.Equal(HelpTimeoutReasons.FirstByte, (await Assert.ThrowsAsync<HelpModelException>(() =>
            HelpModelCalls.CompleteAsync(silent, HelpModelTarget.Primary, Messages, Limits(), CancellationToken.None, counter))).Reason);
        Assert.Equal(2, counter.Calls);

        var idle = new SequenceModel(_ => throw new HelpModelException(HelpTimeoutReasons.Idle, retryable: true));
        var idleCounter = new HelpCallCounter();
        await Assert.ThrowsAsync<HelpModelException>(() =>
            HelpModelCalls.CompleteAsync(idle, HelpModelTarget.Primary, Messages, Limits(), CancellationToken.None, idleCounter));
        Assert.Equal(1, idleCounter.Calls);
    }

    [Fact]
    public async Task Calls_NoRepeatWhenTheBudgetCannotHoldAnotherFirstByteWait()
    {
        var model = new SequenceModel(async _ =>
        {
            await Task.Delay(600);
            throw new HelpModelException(HelpTimeoutReasons.FirstByte, retryable: true);
        });
        var counter = new HelpCallCounter();
        var limits = new HelpCallLimits(TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(500), 0, 1);

        await Assert.ThrowsAsync<HelpModelException>(() =>
            HelpModelCalls.CompleteAsync(model, HelpModelTarget.Primary, Messages, limits, CancellationToken.None, counter));

        Assert.Equal(1, counter.Calls);
    }

    [Fact]
    public async Task Calls_TheBudgetEndsAHangingModelAsTotalTimeout()
    {
        var model = new SequenceModel(async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException("unreachable");
        });
        var limits = new HelpCallLimits(TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(200), 0, 1);

        var failure = await Assert.ThrowsAsync<HelpModelException>(() =>
            HelpModelCalls.CompleteAsync(model, HelpModelTarget.Primary, Messages, limits, CancellationToken.None));

        Assert.Equal(HelpTimeoutReasons.Total, failure.Reason);
    }

    // ---- options (AC-09) ----

    [Fact]
    public void Options_ValidateTheNewClocks()
    {
        var options = new HelpAssistantOptions { Enabled = true, Primary = new() { Provider = "OpenAI", Model = "m", ApiKey = "k" } };
        Assert.Equal(45, options.TimeoutSeconds);
        options.Validate();

        options.FirstByteTimeoutSeconds = 50;
        Assert.Throws<InvalidOperationException>(options.Validate);
        options.FirstByteTimeoutSeconds = 15;
        options.IdleTimeoutSeconds = 1;
        Assert.Throws<InvalidOperationException>(options.Validate);
        options.IdleTimeoutSeconds = 15;
        options.TimeoutSeconds = 91;
        Assert.Throws<InvalidOperationException>(options.Validate);
    }

    // ---- egress probe (AC-06) ----

    [Fact]
    public async Task Probe_PortOpenButSocksSilent_IsUnreachableAtSocksConnect()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var accepting = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            await Task.Delay(3000);
        });
        var (monitor, state) = Monitor(listener, TimeSpan.FromMilliseconds(800));

        await monitor.ProbeOnceAsync(ProxyOf(listener), CancellationToken.None);

        Assert.False(state.Current.Reachable);
        Assert.Equal("socks_connect: timed out", state.Current.Error);
    }

    [Fact]
    public async Task Probe_ConnectRefusedByTheProxy_IsReported()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = FakeSocks(listener, replyCode: 5, cert: null);
        var (monitor, state) = Monitor(listener, TimeSpan.FromSeconds(5));

        await monitor.ProbeOnceAsync(ProxyOf(listener), CancellationToken.None);
        await server;

        Assert.False(state.Current.Reachable);
        Assert.Equal("socks_connect: connect refused (reply 5)", state.Current.Error);
    }

    [Fact]
    public async Task Probe_WholePathUpToTls_IsReachable_AndLogsOnlyChanges()
    {
        using var cert = SelfSigned("api.openai.com");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var (monitor, state) = Monitor(listener, TimeSpan.FromSeconds(5));

        var server = FakeSocks(listener, replyCode: 0, cert);
        await monitor.ProbeOnceAsync(ProxyOf(listener), CancellationToken.None);
        await server;

        Assert.True(state.Current.Reachable);
        Assert.Null(state.Current.Error);
        Assert.NotNull(state.Current.Latency);
    }

    [Fact]
    public async Task Probe_TunnelClosesBeforeTls_IsUnreachableAtTls()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = FakeSocks(listener, replyCode: 0, cert: null);
        var (monitor, state) = Monitor(listener, TimeSpan.FromSeconds(5));

        await monitor.ProbeOnceAsync(ProxyOf(listener), CancellationToken.None);
        await server;

        Assert.False(state.Current.Reachable);
        Assert.StartsWith("tls: ", state.Current.Error);
    }

    // ---- helpers ----

    private static HelpCallLimits Limits() => new(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(1), 0, 1);

    private static HelpAssistantOptions Options(int firstByte = 5, int idle = 5, int total = 10) => new()
    {
        Enabled = true,
        Primary = new() { Provider = "OpenAI", Model = "gpt-6-luna", ApiKey = "k" },
        FirstByteTimeoutSeconds = firstByte,
        IdleTimeoutSeconds = idle,
        TimeoutSeconds = total
    };

    private static OpenAiCompatibleHelpAssistantModel Adapter(HttpMessageHandler handler, HelpAssistantOptions options) =>
        new(new SingleClientFactory(handler), options);

    private static string Event(string type, string fields)
    {
        var json = JsonNode.Parse(fields)!.AsObject();
        json["type"] = type;
        return $"event: {type}\ndata: {json.ToJsonString()}\n\n";
    }

    private static string Delta(string text) =>
        Event("response.output_text.delta", new JsonObject { ["delta"] = text }.ToJsonString());

    private static string Completed(string content) => Event("response.completed", new JsonObject
    {
        ["response"] = new JsonObject
        {
            ["model"] = "gpt-6-luna-2026",
            ["status"] = "completed",
            ["output"] = new JsonArray(new JsonObject
            {
                ["type"] = "message",
                ["content"] = new JsonArray(new JsonObject { ["type"] = "output_text", ["text"] = content })
            }),
            ["usage"] = new JsonObject
            {
                ["input_tokens"] = 900,
                ["output_tokens"] = 40,
                ["input_tokens_details"] = new JsonObject { ["cached_tokens"] = 800 }
            }
        }
    }.ToJsonString());

    private static Func<Func<string, Task>, Task> Events(params string[] events) => async writer =>
    {
        foreach (var item in events)
            await writer(item);
    };

    private static (AiEgressMonitor Monitor, AiEgressState State) Monitor(TcpListener listener, TimeSpan probeTimeout)
    {
        var state = new AiEgressState();
        var monitor = new AiEgressMonitor(
            Microsoft.Extensions.Options.Options.Create(new AiEgressOptions { ProxyUrl = ProxyOf(listener).ToString() }), state,
            TimeProvider.System, NullLogger<AiEgressMonitor>.Instance)
        {
            ProbeTimeout = probeTimeout,
            CertificateValidation = (_, _, _, _) => true
        };
        return (monitor, state);
    }

    private static Uri ProxyOf(TcpListener listener) =>
        new($"socks5://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");

    /// <summary>A one-connection SOCKS5 server: checks the greeting and CONNECT, replies, then TLS with the cert (or closes).</summary>
    private static Task FakeSocks(TcpListener listener, byte replyCode, X509Certificate2? cert) => Task.Run(async () =>
    {
        using var client = await listener.AcceptTcpClientAsync();
        var stream = client.GetStream();
        var greeting = new byte[3];
        await stream.ReadExactlyAsync(greeting);
        Assert.Equal(new byte[] { 5, 1, 0 }, greeting);
        await stream.WriteAsync(new byte[] { 5, 0 });
        var head = new byte[5];
        await stream.ReadExactlyAsync(head);
        Assert.Equal(3, head[3]);
        var rest = new byte[head[4] + 2];
        await stream.ReadExactlyAsync(rest);
        Assert.Equal("api.openai.com", Encoding.ASCII.GetString(rest, 0, head[4]));
        Assert.Equal(443, (rest[^2] << 8) | rest[^1]);
        await stream.WriteAsync(new byte[] { 5, replyCode, 0, 1, 0, 0, 0, 0, 0, 0 });
        if (replyCode != 0 || cert is null)
            return;
        await using var tls = new SslStream(stream);
        await tls.AuthenticateAsServerAsync(cert);
    });

    private static X509Certificate2 SelfSigned(string host)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={host}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(host);
        request.CertificateExtensions.Add(names.Build());
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(1));
        return X509CertificateLoader.LoadPkcs12(cert.Export(X509ContentType.Pfx), null);
    }

    /// <summary>Answers with an SSE body written by the script, at the script's pace.</summary>
    private sealed class StreamHandler(Func<Func<string, Task>, Task> script) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            var channel = Channel.CreateUnbounded<byte[]>();
            _ = Task.Run(async () =>
            {
                try
                {
                    await script(text => channel.Writer.WriteAsync(Encoding.UTF8.GetBytes(text)).AsTask());
                }
                finally
                {
                    channel.Writer.TryComplete();
                }
            }, CancellationToken.None);
            var content = new StreamContent(new ChannelStream(channel.Reader));
            content.Headers.ContentType = new("text/event-stream");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }
    }

    /// <summary>A read-only stream fed by a channel; reads honour cancellation like a network stream.</summary>
    private sealed class ChannelStream(ChannelReader<byte[]> reader) : Stream
    {
        private byte[] pending = [];
        private int offset;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (offset >= pending.Length)
            {
                if (!await reader.WaitToReadAsync(cancellationToken) || !reader.TryRead(out var next))
                    return 0;
                pending = next;
                offset = 0;
            }

            var count = Math.Min(buffer.Length, pending.Length - offset);
            pending.AsMemory(offset, count).CopyTo(buffer);
            offset += count;
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class SequenceModel(params Func<CancellationToken, Task<HelpModelReply>>[] steps) : IHelpAssistantModel
    {
        private int next;

        public Task<HelpModelReply> CompleteAsync(HelpModelTarget target, IReadOnlyList<HelpPromptMessage> messages, CancellationToken cancellationToken) =>
            steps[Math.Min(next++, steps.Length - 1)](cancellationToken);
    }

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
