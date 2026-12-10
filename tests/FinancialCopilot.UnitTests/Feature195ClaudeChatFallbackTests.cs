using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Infrastructure;
using FinancialCopilot.Infrastructure.AI.HelpAssistant;
using FinancialCopilot.Infrastructure.AI.ModelProviders;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Bridge;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 195 change «claude-chat-fallback»: OpenAI's fallback answered by Claude Haiku 5.5 on ArvanCloud through
/// <c>/chat/completions</c>; fallback off unless switched on.
/// </summary>
public sealed class Feature195ClaudeChatFallbackTests
{
    private static readonly Guid TenantId = Guid.Parse("4b0f8f5e-6d5f-4d5c-9b0e-195195195196");
    private static readonly Dictionary<string, string> HaikuNames = new()
    {
        ["gpt-6-luna"] = "Claude-Haiku-5.5",
        ["gpt-6.2-sol"] = "Claude-Haiku-5.5"
    };

    // ---- AC-1: fallback off by default ----

    [Fact]
    public void Fallback_is_off_by_default_so_a_key_alone_sends_no_call_to_arvan()
    {
        Assert.False(new AiModelRoutesOptions().FallbackEnabled);
        Assert.Equal(["OpenAI"], new AiModelRoutesOptions().ProvidersFor("OpenAI"));
        Assert.Equal(["OpenAI", "Arvan"], new AiModelRoutesOptions { FallbackEnabled = true }.ProvidersFor("OpenAI"));
    }

    [Fact]
    public void Shipped_configuration_keeps_the_fallback_off_and_maps_both_models_to_haiku()
    {
        var root = RepositoryRoot();
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "src", "backend", "FinancialCopilot.API", "appsettings.json")));
        Assert.False(settings.RootElement.GetProperty("AiModelRoutes").GetProperty("FallbackEnabled").GetBoolean());
        var arvan = settings.RootElement.GetProperty("AiModelProviders").GetProperty("Providers").EnumerateArray()
            .Single(p => p.GetProperty("ProviderKey").GetString() == "Arvan");
        Assert.Equal("OpenAIChatCompletions", arvan.GetProperty("Adapter").GetString());
        Assert.False(arvan.GetProperty("StatefulContinuation").GetBoolean());
        Assert.Equal("Claude-Haiku-5.5", arvan.GetProperty("ModelNames").GetProperty("gpt-6-luna").GetString());
        Assert.Equal("Claude-Haiku-5.5", arvan.GetProperty("ModelNames").GetProperty("gpt-6.2-sol").GetString());

        var compose = File.ReadAllText(Path.Combine(root, "docker-compose.yml"));
        Assert.Contains("\"${AI_MODEL_ROUTE_FALLBACK_ENABLED:-false}\"", compose);
        Assert.Contains("\"${ARVAN_AI_ADAPTER:-OpenAIChatCompletions}\"", compose);
        Assert.Contains("\"${ARVAN_AI_LUNA_MODEL:-Claude-Haiku-5.5}\"", compose);
        Assert.Contains("\"${ARVAN_AI_SOL_MODEL:-Claude-Haiku-5.5}\"", compose);
    }

    [Fact]
    public void Arvan_prices_are_claude_haiku_list_prices_for_both_models()
    {
        var path = Path.Combine(RepositoryRoot(), "src", "backend", "FinancialCopilot.API", "appsettings.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var rows = document.RootElement.GetProperty("Billing").GetProperty("UsageBasedCredits").GetProperty("ModelPrices")
            .EnumerateArray()
            .Where(p => p.GetProperty("ProviderKey").GetString() == "Arvan")
            .ToArray();

        Assert.Equal(["gpt-6-luna", "gpt-6.2-sol"], rows.Select(r => r.GetProperty("ModelKey").GetString()).Order());
        Assert.All(rows, row =>
        {
            Assert.Equal(0.10m, row.GetProperty("InputPerMillionTokens").GetDecimal());
            Assert.Equal(0.01m, row.GetProperty("CachedInputPerMillionTokens").GetDecimal());
            Assert.Equal(0.50m, row.GetProperty("OutputPerMillionTokens").GetDecimal());
        });
    }

    // ---- AC-2: chat/completions with the Haiku name, usage under the logical model ----

    [Fact]
    public async Task Arvan_chat_call_uses_chat_completions_apikey_and_haiku_name_but_reports_logical_model()
    {
        var handler = new CapturingHandler(ChatOk("پاسخ", promptTokens: 120, completionTokens: 30, cachedTokens: 20));
        var client = ArvanClient(handler);

        var luna = await client.CompleteAsync(Request(), CancellationToken.None);
        var sol = await client.CompleteAsync(Request() with { ModelKeyOverride = "gpt-6.2-sol" }, CancellationToken.None);

        Assert.Equal("https://api.arvancloudai.ir/v1/chat/completions", handler.Uris[0].ToString());
        Assert.Equal("apikey secret-key", handler.Authorizations[0]);
        Assert.Equal("Claude-Haiku-5.5", handler.Bodies[0]!["model"]!.GetValue<string>());
        Assert.Equal("Claude-Haiku-5.5", handler.Bodies[1]!["model"]!.GetValue<string>());
        Assert.Null(handler.Bodies[0]!["temperature"]);
        Assert.Equal(ChatCompletionsTransportSettings.GatewayDefaultMaxTokens, handler.Bodies[0]!["max_tokens"]!.GetValue<int>());
        Assert.Equal("پاسخ", luna.Text);
        Assert.Equal(("Arvan", "gpt-6-luna", 120, 30), (luna.Usage.ProviderKey, luna.Usage.ModelKey, luna.Usage.InputTokens, luna.Usage.OutputTokens));
        Assert.Equal("gpt-6.2-sol", sol.Usage.ModelKey);
    }

    [Fact]
    public async Task Web_search_is_never_sent_to_the_chat_gateway()
    {
        var handler = new CapturingHandler(ChatOk("x"));
        var transport = Transport(handler);

        var exception = await Assert.ThrowsAsync<AiModelProviderException>(() => transport.CompleteAsync(
            "Claude-Haiku-5.5", Request() with { WebSearch = new AiWebSearchOptions(2) }, CancellationToken.None));

        Assert.Equal(AiExecutionStatus.CapabilityUnavailable, exception.Status);
        Assert.Empty(handler.Uris);
    }

    // ---- AC-3: tool loop replays the whole history ----

    [Fact]
    public async Task Tool_loop_on_arvan_replays_history_with_tool_calls_and_tool_results()
    {
        var handler = new CapturingHandler(
            """{"id":"c1","choices":[{"index":0,"finish_reason":"tool_calls","message":{"content":null,"tool_calls":[{"id":"toolu_1","type":"function","function":{"name":"get_price","arguments":"{\"symbol\":\"فملی\"}"}}]}}],"usage":{"prompt_tokens":506,"completion_tokens":51}}""",
            ChatOk("قیمت فملی ۷٬۳۵۰ ریال است."));
        var client = ArvanClient(handler);
        Assert.False(client.Descriptor.StatefulContinuation);
        var adapter = new FinancialCopilotChatClientAdapter(client, new InMemoryAiExecutionUsageAccumulator(), "corr-tool", TenantId, AiWorkloadKind.ResearchTool);
        var history = new List<ChatMessage> { new(ChatRole.System, "system"), new(ChatRole.User, "قیمت فملی؟") };
        var options = new ChatOptions { Tools = [AIFunctionFactory.Create((string symbol) => "7350", "get_price", "Last price")] };

        var first = await adapter.GetResponseAsync(history, options);
        var call = Assert.Single(first.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>());
        Assert.Equal(("toolu_1", "get_price"), (call.CallId, call.Name));
        history.AddRange(first.Messages);
        history.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent("toolu_1", "{\"last\":7350}")]));
        var second = await adapter.GetResponseAsync(history, options);

        Assert.Equal("قیمت فملی ۷٬۳۵۰ ریال است.", second.Text);
        var body = handler.Bodies[1]!;
        Assert.Null(body["previous_response_id"]);
        var messages = body["messages"]!.AsArray();
        Assert.Equal(["system", "user", "assistant", "tool"], messages.Select(m => m!["role"]!.GetValue<string>()));
        var replayedCall = messages[2]!["tool_calls"]!.AsArray().Single()!;
        Assert.Equal("toolu_1", replayedCall["id"]!.GetValue<string>());
        Assert.Equal("function", replayedCall["type"]!.GetValue<string>());
        Assert.Equal("get_price", replayedCall["function"]!["name"]!.GetValue<string>());
        Assert.Equal("toolu_1", messages[3]!["tool_call_id"]!.GetValue<string>());
        Assert.Equal("auto", body["tool_choice"]!.GetValue<string>());
    }

    [Fact]
    public void Chat_gateway_registration_never_claims_stored_responses()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:FinancialCopilot"] = "Host=localhost;Database=fake",
                ["AiModelProviders:Providers:0:ProviderKey"] = "Arvan",
                ["AiModelProviders:Providers:0:ModelKey"] = "gpt-6-luna",
                ["AiModelProviders:Providers:0:HostingMode"] = "Hosted",
                ["AiModelProviders:Providers:0:Adapter"] = "OpenAIChatCompletions",
                ["AiModelProviders:Providers:0:Endpoint"] = "https://api.arvancloudai.ir/v1",
                ["AiModelProviders:Providers:0:AuthScheme"] = "apikey",
                ["AiModelProviders:Providers:0:ApiKey"] = "development-only-key",
                ["AiModelProviders:Providers:0:Enabled"] = "true",
                ["AiModelProviders:Providers:0:StatefulContinuation"] = "true",
                ["AiModelProviders:Providers:0:ModelNames:gpt-6-luna"] = "Claude-Haiku-5.5",
                ["AiModelProviders:Providers:0:Capabilities"] = "ChatCompletion,StructuredOutput,ToolCalling,Streaming,UsageReporting"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddFinancialCopilotInfrastructure(configuration);
        using var provider = services.BuildServiceProvider();

        var arvan = provider.GetServices<IAiModelClient>().Single(c => c.Descriptor.ProviderKey == "Arvan");

        Assert.True(arvan.Descriptor.Enabled);
        Assert.False(arvan.Descriptor.StatefulContinuation);
    }

    // ---- AC-4: structured output ----

    [Fact]
    public async Task Structured_request_sends_strict_json_schema_and_accepts_plain_json()
    {
        var handler = new CapturingHandler(ChatOk("""{"intent":"pe_ratio"}"""));

        var response = await Transport(handler).CompleteAsync("Claude-Haiku-5.5", Structured(), CancellationToken.None);

        var format = handler.Bodies[0]!["response_format"]!;
        Assert.Equal("json_schema", format["type"]!.GetValue<string>());
        Assert.True(format["json_schema"]!["strict"]!.GetValue<bool>());
        Assert.Equal("Interp", format["json_schema"]!["name"]!.GetValue<string>());
        Assert.Equal("""{"intent":"pe_ratio"}""", response.StructuredJson);
    }

    [Theory]
    [InlineData("```json\n{\"intent\":\"pe_ratio\"}\n```")]
    [InlineData("```\n{\"intent\":\"pe_ratio\"}\n```")]
    [InlineData("Here is the JSON:\n{\"intent\":\"pe_ratio\"}")]
    public async Task Structured_answer_in_a_markdown_fence_is_unwrapped(string text)
    {
        var handler = new CapturingHandler(ChatOk(text));

        var response = await Transport(handler).CompleteAsync("Claude-Haiku-5.5", Structured(), CancellationToken.None);

        Assert.Equal("""{"intent":"pe_ratio"}""", response.StructuredJson);
    }

    [Fact]
    public async Task Structured_answer_without_json_is_invalid_structured_output_and_not_fallback_eligible()
    {
        var handler = new CapturingHandler(ChatOk("نمی‌دانم"));

        var exception = await Assert.ThrowsAsync<AiModelProviderException>(() =>
            Transport(handler).CompleteAsync("Claude-Haiku-5.5", Structured(), CancellationToken.None));

        Assert.Equal(AiExecutionStatus.InvalidStructuredOutput, exception.Status);
        Assert.False(AiProviderFallback.IsEligible(exception));
    }

    [Fact]
    public async Task Truncated_structured_answer_is_reported_as_truncated()
    {
        var handler = new CapturingHandler(
            """{"id":"c1","choices":[{"index":0,"finish_reason":"length","message":{"content":"{\"intent\":"}}],"usage":{"prompt_tokens":10,"completion_tokens":300}}""");

        var exception = await Assert.ThrowsAsync<AiModelProviderException>(() =>
            Transport(handler).CompleteAsync("Claude-Haiku-5.5", Structured(), CancellationToken.None));

        Assert.Equal("ModelOutputTruncated", exception.Code);
    }

    // ---- AC-5: zero output tokens ----

    [Fact]
    public async Task Answer_reported_with_zero_output_tokens_records_an_estimate_and_warns()
    {
        var logger = new ListLogger();
        var handler = new CapturingHandler(ChatOk(new string('ا', 300), promptTokens: 50, completionTokens: 0));
        var transport = new ChatCompletionsHostedAiModelTransport(Http(handler), new ChatCompletionsTransportSettings("Arvan"), logger);

        var response = await transport.CompleteAsync("Claude-Sonnet-4", Request(), CancellationToken.None);

        Assert.Equal(100, response.OutputTokens);
        Assert.Contains(logger.Messages, m => m.Contains("reported 0 output tokens", StringComparison.Ordinal));
    }

    // ---- failures ----

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, """{"error":{"message":"Account is debtor"}}""", "hosted_provider_quota_exceeded")]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":{"message":"bad key"}}""", "hosted_provider_authentication_failed")]
    [InlineData((HttpStatusCode)424, """{"error":{"message":"failed dependency"}}""", "hosted_provider_unavailable")]
    [InlineData(HttpStatusCode.BadGateway, "<html>bad gateway</html>", "hosted_provider_unavailable")]
    public async Task Gateway_failures_carry_the_http_status(HttpStatusCode status, string body, string code)
    {
        var handler = new CapturingHandler(status, body);

        var exception = await Assert.ThrowsAsync<AiModelProviderException>(() =>
            Transport(handler).CompleteAsync("Claude-Haiku-5.5", Request(), CancellationToken.None));

        Assert.Equal(code, exception.Code);
        Assert.Equal((int)status, exception.HttpStatusCode);
        Assert.Equal("api.arvancloudai.ir", exception.RequestHost);
        Assert.Single(handler.Uris);
    }

    [Fact]
    public async Task Missing_key_fails_before_any_request()
    {
        var handler = new CapturingHandler(ChatOk("x"));
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.arvancloudai.ir/v1/") };

        var exception = await Assert.ThrowsAsync<AiModelProviderException>(() =>
            new ChatCompletionsHostedAiModelTransport(http, new ChatCompletionsTransportSettings("Arvan"))
                .CompleteAsync("Claude-Haiku-5.5", Request(), CancellationToken.None));

        Assert.Equal("hosted_provider_credentials_missing", exception.Code);
        Assert.Empty(handler.Uris);
    }

    // ---- AC-7: help assistant ----

    [Fact]
    public void Help_assistant_sends_arvan_claude_models_to_chat_completions_and_gpt_models_to_responses()
    {
        Assert.False(HelpAssistantProviders.UsesResponsesApi("Arvan", "Claude-Haiku-5.5"));
        Assert.True(HelpAssistantProviders.UsesResponsesApi("Arvan", "gpt-6-luna"));
        Assert.True(HelpAssistantProviders.UsesResponsesApi("Arvan"));
        Assert.True(HelpAssistantProviders.UsesResponsesApi("OpenAI", "claude-haiku-5.5"));
        Assert.False(HelpAssistantProviders.UsesResponsesApi("Gemini"));

        var settings = new HelpAssistantModelOptions { Provider = "Arvan", Model = "Claude-Haiku-5.5", ApiKey = "k" };
        Assert.False(OpenAiCompatibleHelpAssistantModel.UsesResponsesApi(settings));
        var body = OpenAiCompatibleHelpAssistantModel.BuildBody(settings, [new HelpPromptMessage(null, "sys")], 1500);
        Assert.Equal("Claude-Haiku-5.5", body["model"]!.GetValue<string>());
        Assert.Equal(1500, body["max_tokens"]!.GetValue<int>());
        Assert.Null(body["temperature"]);
    }

    // ---- helpers ----

    private static ConfiguredHostedAiModelClient ArvanClient(CapturingHandler handler) =>
        new(
            new AiModelProviderDescriptor("Arvan", "gpt-6-luna", AiProviderHostingMode.Hosted,
                AiModelCapability.ChatCompletion | AiModelCapability.StructuredOutput | AiModelCapability.ToolCalling |
                AiModelCapability.Streaming | AiModelCapability.UsageReporting,
                Enabled: true, Priority: 15, StatefulContinuation: false),
            Transport(handler),
            TimeProvider.System,
            HaikuNames);

    private static ChatCompletionsHostedAiModelTransport Transport(CapturingHandler handler) =>
        new(Http(handler), new ChatCompletionsTransportSettings("Arvan"));

    private static HttpClient Http(CapturingHandler handler)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.arvancloudai.ir/v1/") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("apikey", "secret-key");
        return http;
    }

    private static AiModelRequest Request() =>
        new("corr", TenantId, AiWorkloadKind.ResearchTool, [new AiConversationMessage(AiMessageRole.User, "سلام")]);

    private static AiModelRequest Structured() =>
        Request() with
        {
            StructuredOutput = new AiStructuredOutputContract(
                "Interp",
                ["intent"],
                """{"type":"object","additionalProperties":false,"required":["intent"],"properties":{"intent":{"type":"string"}}}""")
        };

    private static string ChatOk(string text, int promptTokens = 10, int completionTokens = 2, int? cachedTokens = null) =>
        new JsonObject
        {
            ["id"] = "chatcmpl-1",
            ["choices"] = new JsonArray(new JsonObject
            {
                ["index"] = 0,
                ["finish_reason"] = "stop",
                ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = text }
            }),
            ["usage"] = new JsonObject
            {
                ["prompt_tokens"] = promptTokens,
                ["completion_tokens"] = completionTokens,
                ["prompt_tokens_details"] = cachedTokens is null ? null : new JsonObject { ["cached_tokens"] = cachedTokens }
            }
        }.ToJsonString();

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CLAUDE.md")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body)> responses = new();

        public CapturingHandler(params string[] okBodies)
        {
            foreach (var body in okBodies) responses.Enqueue((HttpStatusCode.OK, body));
        }

        public CapturingHandler(HttpStatusCode status, string body) => responses.Enqueue((status, body));

        public List<Uri> Uris { get; } = [];
        public List<string?> Authorizations { get; } = [];
        public List<JsonNode?> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uris.Add(request.RequestUri!);
            Authorizations.Add(request.Headers.Authorization?.ToString());
            Bodies.Add(request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken)));
            var (status, body) = responses.Count > 1 ? responses.Dequeue() : responses.Peek();
            var mediaType = body.TrimStart().StartsWith('<') ? "text/html" : "application/json";
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
        }
    }

    private sealed class ListLogger : ILogger
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
