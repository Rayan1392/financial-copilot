using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Infrastructure.AI.ModelProviders;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Bridge;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 195: OpenAI models routed to ArvanCloud (or back) by configuration.</summary>
public sealed class Feature195ProviderRouteTests
{
    private static readonly Guid TenantId = Guid.Parse("4b0f8f5e-6d5f-4d5c-9b0e-195195195195");
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-08T21:00:00Z");

    // ---- routes ----

    [Fact]
    public void Route_default_keeps_openai_first_and_arvan_as_fallback()
    {
        var routes = new AiModelRoutesOptions();

        Assert.Equal(["OpenAI", "Arvan"], routes.ProvidersFor("OpenAI"));
        Assert.Equal(["DeepSeek"], routes.ProvidersFor("DeepSeek"));
    }

    [Fact]
    public void Route_arvan_puts_arvan_first_and_openai_second_unless_fallback_is_off()
    {
        Assert.Equal(["Arvan", "OpenAI"], new AiModelRoutesOptions { Provider = "Arvan" }.ProvidersFor("OpenAI"));
        Assert.Equal(["Arvan"], new AiModelRoutesOptions { Provider = "Arvan", FallbackEnabled = false }.ProvidersFor("openai"));
    }

    [Fact]
    public void Resolver_on_route_arvan_returns_arvan_then_openai_for_default_and_required_openai()
    {
        var openAi = Client("OpenAI", Caps.All | AiModelCapability.WebSearch);
        var arvan = Client("Arvan", Caps.All, priority: 15);
        var resolver = Resolver("Arvan", openAi, arvan);

        var chat = resolver.ResolveCandidates(Selection(Caps.Chat));
        var analysis = resolver.ResolveCandidates(Selection(Caps.Chat, requiredProvider: "OpenAI"));

        Assert.Equal(["Arvan", "OpenAI"], chat.Select(c => c.Descriptor.ProviderKey));
        Assert.Equal(["Arvan", "OpenAI"], analysis.Select(c => c.Descriptor.ProviderKey));
    }

    [Fact]
    public void Resolver_keeps_web_search_on_openai_when_arvan_lacks_it()
    {
        var resolver = Resolver("Arvan", Client("OpenAI", Caps.All | AiModelCapability.WebSearch), Client("Arvan", Caps.All));

        var web = resolver.ResolveCandidates(Selection(Caps.Chat | AiModelCapability.WebSearch, requiredProvider: "OpenAI"));

        Assert.Equal(["OpenAI"], web.Select(c => c.Descriptor.ProviderKey));
    }

    [Fact]
    public void Resolver_skips_arvan_without_key_so_calls_stay_on_openai()
    {
        var resolver = Resolver("Arvan", Client("OpenAI", Caps.All), Client("Arvan", Caps.All, enabled: false));

        Assert.Equal(["OpenAI"], resolver.ResolveCandidates(Selection(Caps.Chat)).Select(c => c.Descriptor.ProviderKey));
    }

    [Fact]
    public void Resolver_on_default_route_is_unchanged_when_arvan_is_not_usable()
    {
        var resolver = Resolver("OpenAI", Client("OpenAI", Caps.All), Client("Arvan", Caps.All, enabled: false),
            Client("DeepSeek", Caps.All));

        Assert.Equal(["OpenAI"], resolver.ResolveCandidates(Selection(Caps.Chat)).Select(c => c.Descriptor.ProviderKey));
    }

    // ---- execution-service fallback ----

    [Fact]
    public async Task Execution_falls_back_once_on_region_refusal()
    {
        var arvan = Client("Arvan", Caps.All, failure: Refusal(403, "hosted_provider_region_refused"));
        var openAi = Client("OpenAI", Caps.All);
        var service = Execution(Resolver("Arvan", openAi, arvan));

        var result = await service.ExecuteAsync(Selection(Caps.Chat), Request(), CancellationToken.None);

        Assert.Equal("OpenAI", result.Usage.ProviderKey);
        Assert.Equal(2, result.Usage.AttemptNumber);
        Assert.Equal(1, arvan.Calls);
    }

    [Theory]
    [InlineData(429)]
    [InlineData(502)]
    [InlineData(401)]
    public async Task Execution_falls_back_on_route_failures(int status)
    {
        var arvan = Client("Arvan", Caps.All, failure: Refusal(status, "hosted_provider_unavailable"));
        var openAi = Client("OpenAI", Caps.All);

        var result = await Execution(Resolver("Arvan", openAi, arvan))
            .ExecuteAsync(Selection(Caps.Chat), Request(), CancellationToken.None);

        Assert.Equal("OpenAI", result.Usage.ProviderKey);
    }

    [Fact]
    public async Task Execution_does_not_fall_back_on_a_bad_request()
    {
        var arvan = Client("Arvan", Caps.All, failure: Refusal(400, "hosted_provider_unavailable"));
        var openAi = Client("OpenAI", Caps.All);

        var exception = await Assert.ThrowsAsync<AiModelProviderException>(() =>
            Execution(Resolver("Arvan", openAi, arvan)).ExecuteAsync(Selection(Caps.Chat), Request(), CancellationToken.None));

        Assert.Equal(400, exception.HttpStatusCode);
        Assert.Equal(0, openAi.Calls);
    }

    [Fact]
    public async Task Execution_does_not_fall_back_when_fallback_is_off()
    {
        var arvan = Client("Arvan", Caps.All, failure: Refusal(403, "hosted_provider_region_refused"));
        var openAi = Client("OpenAI", Caps.All);

        await Assert.ThrowsAsync<AiModelProviderException>(() =>
            Execution(Resolver("Arvan", openAi, arvan, fallbackEnabled: false))
                .ExecuteAsync(Selection(Caps.Chat), Request(), CancellationToken.None));
        Assert.Equal(0, openAi.Calls);
    }

    [Fact]
    public async Task Execution_makes_at_most_one_fallback_call()
    {
        var first = Client("A", Caps.All, failure: Refusal(503, "hosted_provider_unavailable"));
        var second = Client("B", Caps.All, failure: Refusal(503, "hosted_provider_unavailable"), priority: 20);
        var third = Client("C", Caps.All, priority: 30);

        await Assert.ThrowsAsync<AiModelProviderException>(() =>
            Execution(new CapabilityBasedAiModelProviderResolver([first, second, third]))
                .ExecuteAsync(Selection(Caps.Chat), Request(), CancellationToken.None));
        Assert.Equal(0, third.Calls);
    }

    // ---- V2 tool loop: pinned provider ----

    [Fact]
    public async Task Run_client_falls_back_on_first_call_and_stays_on_that_provider()
    {
        var arvan = Client("Arvan", Caps.All, failure: Refusal(403, "hosted_provider_region_refused"));
        var openAi = Client("OpenAI", Caps.All);
        var run = PinnedFallbackAiModelClient.Create([arvan, openAi])!;

        await run.CompleteAsync(Request(), CancellationToken.None);
        await run.CompleteAsync(Request() with { PreviousResponseId = "resp_openai_1" }, CancellationToken.None);

        Assert.Equal(1, arvan.Calls);
        Assert.Equal(2, openAi.Calls);
        Assert.Equal("OpenAI", run.Descriptor.ProviderKey);
    }

    [Fact]
    public async Task Run_client_never_moves_a_continuation_to_another_provider()
    {
        var arvan = Client("Arvan", Caps.All);
        var openAi = Client("OpenAI", Caps.All);
        var run = PinnedFallbackAiModelClient.Create([arvan, openAi])!;
        await run.CompleteAsync(Request(), CancellationToken.None);
        arvan.Failure = Refusal(503, "hosted_provider_unavailable");

        await Assert.ThrowsAsync<AiModelProviderException>(() =>
            run.CompleteAsync(Request() with { PreviousResponseId = "resp_arvan_1" }, CancellationToken.None));
        Assert.Equal(0, openAi.Calls);
    }

    [Fact]
    public async Task Adapter_replays_whole_history_for_a_provider_without_stored_responses()
    {
        var client = Client("Arvan", Caps.All, stateful: false);
        client.NextResult = Result("Arvan", toolCalls: [new AiToolCall("call_1", "get_price", """{"symbol":"فملی"}""")]);
        var adapter = new FinancialCopilotChatClientAdapter(client, new InMemoryAiExecutionUsageAccumulator(), "corr-1", TenantId, AiWorkloadKind.ResearchTool);
        var history = new List<ChatMessage>
        {
            new(ChatRole.System, "system"),
            new(ChatRole.User, "قیمت فملی؟")
        };

        var first = await adapter.GetResponseAsync(history);
        history.AddRange(first.Messages);
        history.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent("call_1", "{\"last\":12345}")]));
        client.NextResult = Result("Arvan", text: "۱۲۳۴۵");
        await adapter.GetResponseAsync(history);

        var continuation = client.Requests[^1];
        Assert.Null(continuation.PreviousResponseId);
        Assert.Equal(
            [AiMessageRole.System, AiMessageRole.User, AiMessageRole.Assistant, AiMessageRole.Tool],
            continuation.Messages.Select(m => m.Role));
    }

    [Fact]
    public async Task Adapter_sends_only_tool_outputs_with_previous_response_id_for_a_stateful_provider()
    {
        var client = Client("OpenAI", Caps.All);
        client.NextResult = Result("OpenAI", toolCalls: [new AiToolCall("call_1", "get_price", "{}")], responseId: "resp_1");
        var adapter = new FinancialCopilotChatClientAdapter(client, new InMemoryAiExecutionUsageAccumulator(), "corr-2", TenantId, AiWorkloadKind.ResearchTool);
        var history = new List<ChatMessage> { new(ChatRole.User, "قیمت فملی؟") };

        var first = await adapter.GetResponseAsync(history);
        history.AddRange(first.Messages);
        history.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent("call_1", "{}")]));
        client.NextResult = Result("OpenAI", text: "ok");
        await adapter.GetResponseAsync(history);

        Assert.Equal("resp_1", client.Requests[^1].PreviousResponseId);
        Assert.Equal([AiMessageRole.Tool], client.Requests[^1].Messages.Select(m => m.Role));
    }

    // ---- transport ----

    [Fact]
    public async Task Arvan_call_uses_apikey_header_gateway_url_and_arvan_model_name_but_reports_logical_model()
    {
        var handler = new CapturingHandler(HttpStatusCode.OK, OkBody);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.arvancloudai.ir/v1/") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("apikey", "secret-key");
        var client = new ConfiguredHostedAiModelClient(
            Descriptor("Arvan", Caps.All),
            new OpenAiHostedAiModelTransport(http, "Arvan"),
            TimeProvider.System,
            new Dictionary<string, string> { ["gpt-6-luna"] = "GPT-6-Luna", ["gpt-6.2-sol"] = "GPT-6.2-Sol" });

        var luna = await client.CompleteAsync(Request(), CancellationToken.None);
        var sol = await client.CompleteAsync(Request() with { ModelKeyOverride = "gpt-6.2-sol" }, CancellationToken.None);

        Assert.Equal("https://api.arvancloudai.ir/v1/responses", handler.Uris[0].ToString());
        Assert.Equal("apikey secret-key", handler.Authorizations[0]);
        Assert.Equal("GPT-6-Luna", handler.Bodies[0]!["model"]!.GetValue<string>());
        Assert.Equal("GPT-6.2-Sol", handler.Bodies[1]!["model"]!.GetValue<string>());
        Assert.Equal(("Arvan", "gpt-6-luna"), (luna.Usage.ProviderKey, luna.Usage.ModelKey));
        Assert.Equal("gpt-6.2-sol", sol.Usage.ModelKey);
    }

    [Fact]
    public async Task OpenAi_call_without_model_names_is_sent_as_before()
    {
        var handler = new CapturingHandler(HttpStatusCode.OK, OkBody);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.openai.com/v1/") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "k");
        var client = new ConfiguredHostedAiModelClient(
            Descriptor("OpenAI", Caps.All), new OpenAiHostedAiModelTransport(http), TimeProvider.System);

        await client.CompleteAsync(Request(), CancellationToken.None);

        Assert.Equal("https://api.openai.com/v1/responses", handler.Uris[0].ToString());
        Assert.Equal("Bearer k", handler.Authorizations[0]);
        Assert.Equal("gpt-6-luna", handler.Bodies[0]!["model"]!.GetValue<string>());
    }

    [Fact]
    public async Task Region_refusal_gets_its_own_failure_code_and_is_fallback_eligible()
    {
        var handler = new CapturingHandler(HttpStatusCode.Forbidden,
            """{"error":{"message":"Country, region, or territory not supported","type":"request_forbidden","code":"unsupported_country_region_territory"}}""");
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.openai.com/v1/") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "k");

        var exception = await Assert.ThrowsAsync<AiModelProviderException>(() =>
            new OpenAiHostedAiModelTransport(http).CompleteAsync("gpt-6-luna", Request(), CancellationToken.None));

        Assert.Equal("hosted_provider_region_refused", exception.Code);
        Assert.True(AiProviderFallback.IsEligible(exception));
    }

    // ---- help assistant preset ----

    [Fact]
    public void Help_assistant_arvan_preset_uses_responses_api_apikey_header_and_arvan_model_names()
    {
        Assert.True(HelpAssistantProviders.IsKnown("Arvan"));
        Assert.True(HelpAssistantProviders.UsesResponsesApi("Arvan"));
        Assert.Equal("apikey", HelpAssistantProviders.AuthScheme("Arvan"));
        Assert.Equal("Bearer", HelpAssistantProviders.AuthScheme("OpenAI"));
        Assert.Equal("https://api.arvancloudai.ir/v1/", HelpAssistantProviders.DefaultBaseUrl("Arvan"));
        Assert.Equal("GPT-6-Luna", HelpAssistantProviders.ProviderModelName("Arvan", "gpt-6-luna"));
        Assert.Equal("gpt-6-luna", HelpAssistantProviders.ProviderModelName("OpenAI", "gpt-6-luna"));
    }

    // ---- credits ----

    [Fact]
    public void Arvan_prices_equal_openai_prices_for_both_models()
    {
        var path = Path.Combine(RepositoryRoot(), "src", "backend", "FinancialCopilot.API", "appsettings.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var prices = document.RootElement.GetProperty("Billing").GetProperty("UsageBasedCredits").GetProperty("ModelPrices")
            .EnumerateArray()
            .Select(p => (Provider: p.GetProperty("ProviderKey").GetString(), Model: p.GetProperty("ModelKey").GetString(),
                Row: p.GetRawText().Replace(p.GetProperty("ProviderKey").GetString()!, "X")))
            .ToArray();

        foreach (var model in new[] { "gpt-6-luna", "gpt-6.2-sol" })
        {
            var openAi = prices.Single(p => p.Provider == "OpenAI" && p.Model == model).Row;
            var arvan = prices.Single(p => p.Provider == "Arvan" && p.Model == model).Row;
            Assert.Equal(openAi, arvan);
        }
    }

    // ---- helpers ----

    private const string OkBody =
        """{"id":"resp_1","output":[{"id":"msg_1","type":"message","content":[{"type":"output_text","text":"ok"}]}],"usage":{"input_tokens":10,"output_tokens":2}}""";

    private static class Caps
    {
        public const AiModelCapability Chat = AiModelCapability.ChatCompletion;
        public const AiModelCapability All = AiModelCapability.ChatCompletion | AiModelCapability.StructuredOutput |
            AiModelCapability.ToolCalling | AiModelCapability.Streaming | AiModelCapability.UsageReporting;
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CLAUDE.md")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private static CapabilityBasedAiModelProviderResolver Resolver(
        string route, FakeClient a, FakeClient b, FakeClient? c = null, bool fallbackEnabled = true) =>
        new(
            c is null ? [a, b] : [a, b, c],
            new ConfiguredAiProviderRoutingPolicy(
                Options.Create(new AiProviderOptions { DefaultProvider = "OpenAI" }),
                Options.Create(new AiModelRoutesOptions { Provider = route, FallbackEnabled = fallbackEnabled })));

    private static AiModelExecutionService Execution(IAiModelProviderResolver resolver) =>
        new(resolver, new JsonStructuredOutputValidator(), new NullTelemetry(), new FixedTime(Now));

    private static AiModelSelectionRequest Selection(AiModelCapability capabilities, string? requiredProvider = null) =>
        new(TenantId, AiWorkloadKind.ResearchTool, capabilities, "corr", RequiredProviderKey: requiredProvider);

    private static AiModelRequest Request() =>
        new("corr", TenantId, AiWorkloadKind.ResearchTool, [new AiConversationMessage(AiMessageRole.User, "سلام")], null);

    private static AiModelProviderException Refusal(int status, string code) =>
        new(AiExecutionStatus.RuntimeUnavailable, code, $"HTTP {status}", httpStatusCode: status);

    private static AiModelProviderDescriptor Descriptor(string key, AiModelCapability caps, bool enabled = true, int priority = 10,
        bool stateful = true) =>
        new(key, "gpt-6-luna", AiProviderHostingMode.Hosted, caps, enabled, priority, StatefulContinuation: stateful);

    private static FakeClient Client(string key, AiModelCapability caps, bool enabled = true, int priority = 10,
        AiModelProviderException? failure = null, bool stateful = true) =>
        new(Descriptor(key, caps, enabled, priority, stateful)) { Failure = failure };

    private static AiModelResult Result(string provider, string? text = null, IReadOnlyCollection<AiToolCall>? toolCalls = null,
        string? responseId = null) =>
        new(text, null, toolCalls ?? [],
            new AiExecutionUsageFacts("corr", provider, "gpt-6-luna", AiExecutionStatus.Completed, TimeSpan.Zero, 0, 10, 2),
            ResponseId: responseId);

    private sealed class FakeClient(AiModelProviderDescriptor descriptor) : IAiModelClient
    {
        public AiModelProviderDescriptor Descriptor { get; } = descriptor;
        public AiModelProviderException? Failure { get; set; }
        public AiModelResult? NextResult { get; set; }
        public int Calls { get; private set; }
        public List<AiModelRequest> Requests { get; } = [];

        public Task<AiModelResult> CompleteAsync(AiModelRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            Requests.Add(request);
            if (Failure is not null) throw Failure;
            return Task.FromResult(NextResult ?? Result(Descriptor.ProviderKey, "ok", responseId: $"resp_{Calls}"));
        }

        public IAsyncEnumerable<AiStreamingChunk> StreamAsync(AiModelRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AiEmbeddingResult> CreateEmbeddingsAsync(AiEmbeddingRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AiProviderHealthResult> CheckHealthAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class CapturingHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<Uri> Uris { get; } = [];
        public List<string?> Authorizations { get; } = [];
        public List<JsonNode?> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uris.Add(request.RequestUri!);
            Authorizations.Add(request.Headers.Authorization?.ToString());
            Bodies.Add(JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class NullTelemetry : IAiExecutionTelemetrySink
    {
        public Task RecordAttemptAsync(AiExecutionUsageFacts facts, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
