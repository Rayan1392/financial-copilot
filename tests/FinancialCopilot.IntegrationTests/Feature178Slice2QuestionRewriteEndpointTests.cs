using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.AI.ModelProviders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 178 slice 2 through <c>POST /api/ai/v1/query</c> on the V2 path: a question no rule or model proposal
/// recognizes gets one rewrite call (a fake model), and the rewritten question is answered. No real model is called.
/// </summary>
public sealed class Feature178Slice2QuestionRewriteEndpointTests : IClassFixture<Feature178Slice2ApiFactory>
{
    private const string NotUnderstood = "فولاد چه خبر؟";
    private const string Canonical = "روند فروش فولاد";

    private readonly Feature178Slice2ApiFactory _factory;

    public Feature178Slice2QuestionRewriteEndpointTests(Feature178Slice2ApiFactory factory)
    {
        _factory = factory;
        factory.EnsureSeeded();
        factory.Model.Reset();
    }

    [Fact]
    public async Task NotUnderstoodQuestion_IsAnsweredOnItsRewrite_WithTheNotice()
    {
        _factory.Model.Rewrite = new(Canonical, 0.9m);

        using var document = await AskAsync(NotUnderstood);
        var root = document.RootElement;

        Assert.Equal(1, _factory.Model.RewriteCalls);
        Assert.Equal(1, _factory.Model.ProposalCalls); // the rewritten question is not proposed again (OQ-302)
        Assert.Equal("monthly_activity_trend", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal("Answered", root.GetProperty("outcome").GetString());
        Assert.Equal("فولاد", root.GetProperty("monthlyActivityTrendResult").GetProperty("companySymbol").GetString());
        var rewrite = root.GetProperty("questionRewrite");
        Assert.Equal(NotUnderstood, rewrite.GetProperty("original").GetString());
        Assert.Equal(Canonical, rewrite.GetProperty("rewritten").GetString());
        // Billing: the hold is taken before the question is interpreted, with the tariff of the user's own wording
        // (AiQueryBillingOperationSelector), as for any question the model understands. Charging the rewritten
        // capability's tariff instead is OQ-316 (open). The rewrite call's tokens are in the turn's usage.
        var usage = root.GetProperty("usage");
        Assert.Equal("AiQuery.Scanner", usage.GetProperty("operationCode").GetString());
        Assert.Equal(20, usage.GetProperty("promptTokens").GetInt32()); // proposal 10 + rewrite 10
    }

    [Theory]
    [InlineData("روند فروش", 0.9)]          // drops the question's symbol
    [InlineData(Canonical, 0.3)]            // low confidence
    [InlineData(NotUnderstood, 0.9)]        // unchanged
    public async Task DiscardedRewrite_GivesTheFirstReply_AtNoExtraCharge(string rewritten, double confidence)
    {
        _factory.Model.RewriteFails = true;
        using var first = await AskAsync(NotUnderstood);
        _factory.Model.Reset();
        _factory.Model.Rewrite = new(rewritten, (decimal)confidence);

        using var document = await AskAsync(NotUnderstood);
        var root = document.RootElement;

        Assert.Equal(1, _factory.Model.RewriteCalls);
        Assert.False(HasValue(root, "questionRewrite"));
        Assert.Equal(first.RootElement.GetProperty("outcome").GetString(), root.GetProperty("outcome").GetString());
        Assert.Equal(Text(first.RootElement), Text(root));
        Assert.Equal(Credits(first.RootElement), Credits(root));
    }

    [Fact]
    public async Task RewriteThatTakesTooLong_EndsWithTheFirstReply_WithinTheTimeLimit()
    {
        _factory.Model.RewriteFails = true;
        using var first = await AskAsync(NotUnderstood);
        _factory.Model.Reset();
        _factory.Model.Rewrite = new(Canonical, 0.9m);
        _factory.Model.RewriteDelay = TimeSpan.FromSeconds(10);

        var clock = Stopwatch.StartNew();
        using var document = await AskAsync(NotUnderstood);
        clock.Stop();

        Assert.False(HasValue(document.RootElement, "questionRewrite"));
        Assert.Equal(Text(first.RootElement), Text(document.RootElement));
        // The factory's limit is 500 ms; the fake would take 10 s.
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"The turn took {clock.Elapsed}.");
    }

    [Fact]
    public async Task FirstModelCallThatTimedOut_IsNotFollowedByARewrite()
    {
        _factory.Model.ProposalTimesOut = true;
        _factory.Model.Rewrite = new(Canonical, 0.9m);

        using var document = await AskAsync(NotUnderstood);

        Assert.Equal(0, _factory.Model.RewriteCalls);
        Assert.False(HasValue(document.RootElement, "questionRewrite"));
    }

    [Fact]
    public async Task UnderstoodQuestion_MakesNoRewriteCall()
    {
        _factory.Model.Rewrite = new(NotUnderstood, 0.9m);

        using var document = await AskAsync(Canonical);

        Assert.Equal(0, _factory.Model.RewriteCalls);
        Assert.Equal("Answered", document.RootElement.GetProperty("outcome").GetString());
        Assert.False(HasValue(document.RootElement, "questionRewrite"));
    }

    [Fact]
    public async Task RewriteThatIsStillNotUnderstood_MakesNoSecondRewriteCall_AndShowsNoNotice()
    {
        _factory.Model.Rewrite = new("خبر تازه فولاد چیست", 0.9m);

        using var document = await AskAsync(NotUnderstood);

        Assert.Equal(1, _factory.Model.RewriteCalls);
        // The notice belongs only to an answer of the rewritten question (requirement 11).
        if (document.RootElement.GetProperty("outcome").GetString() is not ("Answered" or "NoData"))
            Assert.False(HasValue(document.RootElement, "questionRewrite"));
    }

    private async Task<JsonDocument> AskAsync(string message)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        using var response = await client.PostAsJsonAsync("/api/ai/v1/query", new { message }, CancellationToken.None);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode}: {body}");
        return JsonDocument.Parse(body);
    }

    private static bool HasValue(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind != JsonValueKind.Null;

    private static decimal Credits(JsonElement root) =>
        HasValue(root, "usage") ? root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal() : 0m;

    private static string? Text(JsonElement root) =>
        HasValue(root, "clarificationMessage") ? root.GetProperty("clarificationMessage").GetString()
        : HasValue(root, "textAnswer") ? root.GetProperty("textAnswer").GetString()
        : null;
}

public sealed class Feature178Slice2ApiFactory : V2MonthlySalesRoutingApiFactory
{
    public Feature178RewritingModel Model { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["QuestionUnderstanding:SecondAttemptEnabled"] = "true",
                ["QuestionUnderstanding:RewriteTimeoutMilliseconds"] = "500"
            }));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAiModelClient>();
            services.AddSingleton<IAiModelClient>(Model);
        });
    }
}

/// <summary>
/// A model that recognizes nothing in the interpretation call (no capability, no spans) and answers the rewrite call
/// with <see cref="Rewrite"/>. Agent calls get a fixed Persian text.
/// </summary>
public sealed class Feature178RewritingModel : IAiModelClient
{
    private int _proposalCalls;
    private int _rewriteCalls;

    public sealed record RewriteAnswer(string Question, decimal Confidence);

    public RewriteAnswer? Rewrite { get; set; }
    public bool RewriteFails { get; set; }
    public TimeSpan RewriteDelay { get; set; }
    public bool ProposalTimesOut { get; set; }
    public int ProposalCalls => _proposalCalls;
    public int RewriteCalls => _rewriteCalls;

    public void Reset()
    {
        Rewrite = null;
        RewriteFails = false;
        RewriteDelay = TimeSpan.Zero;
        ProposalTimesOut = false;
        Interlocked.Exchange(ref _proposalCalls, 0);
        Interlocked.Exchange(ref _rewriteCalls, 0);
    }

    public AiModelProviderDescriptor Descriptor { get; } = new(
        "Feature178Slice2Fake",
        "fake-178-s2",
        AiProviderHostingMode.Fake,
        AiModelCapability.ChatCompletion | AiModelCapability.ToolCalling |
        AiModelCapability.StructuredOutput | AiModelCapability.UsageReporting |
        AiModelCapability.HealthCheck,
        Enabled: true,
        Priority: 1);

    public async Task<AiModelResult> CompleteAsync(AiModelRequest request, CancellationToken cancellationToken)
    {
        string? json = null;
        switch (request.StructuredOutput?.SchemaName)
        {
            case "QueryInterpretationProposal_v2" or "QueryInterpretationProposal_v3":
                Interlocked.Increment(ref _proposalCalls);
                if (ProposalTimesOut)
                    throw new AiModelProviderException(AiExecutionStatus.TimedOut, "fake_timeout", "The fake proposal timed out.");
                json = JsonSerializer.Serialize(new
                {
                    capabilityCodes = Array.Empty<string>(),
                    missingSlots = Array.Empty<string>(),
                    presentation = (string?)null,
                    confidence = 0.2,
                    evidence = Array.Empty<string>(),
                    intent = (string?)null,
                    entities = Array.Empty<object>(),
                    metricHints = Array.Empty<string>(),
                    period = (string?)null,
                    comparison = (string?)null,
                    periodCount = (int?)null,
                    operations = Array.Empty<string>(),
                    unsupportedParts = Array.Empty<string>()
                });
                break;
            case "QuestionRewrite_v1":
                Interlocked.Increment(ref _rewriteCalls);
                if (RewriteDelay > TimeSpan.Zero)
                    await Task.Delay(RewriteDelay, cancellationToken);
                if (RewriteFails || Rewrite is null)
                    throw new AiModelProviderException(AiExecutionStatus.Failed, "fake_failure", "The fake rewrite failed.");
                json = JsonSerializer.Serialize(new
                {
                    rewrittenQuestion = Rewrite.Question,
                    confidence = Rewrite.Confidence,
                    reason = "fake"
                });
                break;
            case not null:
                json = "{}";
                break;
        }

        return new AiModelResult(
            Text: request.StructuredOutput is null ? "پاسخ آزمایشی عامل" : null,
            StructuredJson: json,
            ToolCalls: [],
            Usage: new AiExecutionUsageFacts(
                request.CorrelationId, Descriptor.ProviderKey, Descriptor.ModelKey,
                AiExecutionStatus.Completed, TimeSpan.Zero, AttemptNumber: 0, InputTokens: 10, OutputTokens: 4));
    }

    public IAsyncEnumerable<AiStreamingChunk> StreamAsync(AiModelRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiEmbeddingResult> CreateEmbeddingsAsync(AiEmbeddingRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiProviderHealthResult> CheckHealthAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new AiProviderHealthResult(
            Descriptor.ProviderKey, Descriptor.ModelKey, Available: true, DateTimeOffset.UtcNow, "OK"));
}
