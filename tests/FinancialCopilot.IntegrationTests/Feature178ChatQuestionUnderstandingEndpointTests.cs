using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.AI.ModelProviders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 178 slice 1 through <c>POST /api/ai/v1/query</c> on the V2 path, with a model that answers the
/// interpretation call the way a real one does (a capability and verbatim spans). No real model is called.
/// </summary>
public sealed class Feature178ChatQuestionUnderstandingEndpointTests : IClassFixture<Feature178ApiFactory>
{
    private readonly Feature178ApiFactory _factory;

    public Feature178ChatQuestionUnderstandingEndpointTests(Feature178ApiFactory factory)
    {
        _factory = factory;
        factory.EnsureSeeded();
    }

    [Theory]
    [InlineData(false)] // the model proposes the right capability
    [InlineData(true)]  // the model takes the company for a product (AC-01)
    public async Task ColloquialSalesTrendQuestion_IsAnsweredForTheCompany(bool modelTakesCompanyForProduct)
    {
        _factory.Model.TakeCompanyForProduct = modelTakesCompanyForProduct;
        try
        {
            using var document = await AskAsync("روند فروش فولاد رو میخوام");
            var root = document.RootElement;

            Assert.Equal("monthly_activity_trend", root.GetProperty("semanticCapabilityCode").GetString());
            Assert.Equal("Answered", root.GetProperty("outcome").GetString());
            Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
            Assert.Equal("فولاد", root.GetProperty("monthlyActivityTrendResult").GetProperty("companySymbol").GetString());
            Assert.False(HasValue(root, "entityCorrection"));
        }
        finally
        {
            _factory.Model.TakeCompanyForProduct = false;
        }
    }

    [Fact]
    public async Task MistypedSymbolOneSlipAway_IsAnsweredWithTheCorrectionShown()
    {
        using var document = await AskAsync("روند فروش فولاذ");
        var root = document.RootElement;

        Assert.Equal("Answered", root.GetProperty("outcome").GetString());
        Assert.Equal("فولاد", root.GetProperty("monthlyActivityTrendResult").GetProperty("companySymbol").GetString());
        var correction = root.GetProperty("entityCorrection");
        Assert.Equal("فولاذ", correction.GetProperty("typed").GetString());
        Assert.Equal("فولاد", correction.GetProperty("symbol").GetString());
        Assert.Equal("فولاد مبارکه ایران", correction.GetProperty("companyName").GetString());
    }

    [Fact]
    public async Task UnclearTypo_IsAnsweredWithDidYouMeanButtons_AndTheButtonQuestionIsAnswered()
    {
        using var document = await AskAsync("روند فروش فولادد رو میخوام");
        var root = document.RootElement;

        Assert.Equal("DisambiguationNeeded", root.GetProperty("outcome").GetString());
        Assert.Equal("entity_ambiguous", root.GetProperty("outcomeReasonCode").GetString());
        Assert.True(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal("نماد «فولادد» را پیدا نکردم. منظورتان یکی از این نمادهاست؟", root.GetProperty("clarificationMessage").GetString());
        Assert.False(HasValue(root, "entityCorrection"));
        var actions = root.GetProperty("suggestedActions").EnumerateArray().ToArray();
        Assert.InRange(actions.Length, 1, 3);
        Assert.All(actions, action => Assert.Equal("ChooseEntity", action.GetProperty("kind").GetString()));
        Assert.Equal("فولاد — فولاد مبارکه ایران", actions[0].GetProperty("label").GetString());
        var corrected = actions[0].GetProperty("message").GetString();
        Assert.Equal("روند فروش فولاد رو میخوام", corrected);
        // AC-12: a turn that only asks "did you mean" charges nothing.
        if (HasValue(root, "usage"))
            Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());

        using var followUp = await AskAsync(corrected!);
        Assert.Equal("Answered", followUp.RootElement.GetProperty("outcome").GetString());
        Assert.Equal("فولاد", followUp.RootElement.GetProperty("monthlyActivityTrendResult").GetProperty("companySymbol").GetString());
    }

    [Fact]
    public async Task UnknownSymbol_OnAFrameRoute_IsNamedInTheReply_WithPersianSuggestionsOnly()
    {
        // A real model returns the unknown word as a company span; the fake is told to do the same.
        _factory.Model.ProductMixCompanySpan = "زرقالو";
        using var document = await AskAsync("ترکیب فروش محصولات زرقالو");
        _factory.Model.ProductMixCompanySpan = null;
        var root = document.RootElement;

        Assert.Equal("ClarificationNeeded", root.GetProperty("outcome").GetString());
        Assert.Equal("entity_not_found", root.GetProperty("outcomeReasonCode").GetString());
        Assert.Equal("نماد «زرقالو» را در فهرست نمادها پیدا نکردم.", root.GetProperty("clarificationMessage").GetString());
        foreach (var action in root.GetProperty("suggestedActions").EnumerateArray())
            Assert.DoesNotMatch("[A-Za-z]{3,}", action.GetProperty("message").GetString()!);
    }

    [Fact]
    public async Task UnknownSymbol_OnTheSalesTrendRoute_KeepsThatRoutesNoDataReply()
    {
        // The sales-trend route explains why a company has no monthly data (BUG-019); an unknown word keeps its reply.
        using var document = await AskAsync("روند فروش زرقالو");
        var root = document.RootElement;

        Assert.Equal("NoData", root.GetProperty("outcome").GetString());
        Assert.Contains("زرقالو", root.GetProperty("textAnswer").GetString());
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
}

public sealed class Feature178ApiFactory : V2MonthlySalesRoutingApiFactory
{
    public Feature178InterpretingModel Model { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAiModelClient>();
            services.AddSingleton<IAiModelClient>(Model);
        });
    }
}

/// <summary>
/// Answers the interpretation call with <c>monthly_activity_trend</c> and no spans (the symbol catalog supplies the
/// company); when <see cref="TakeCompanyForProduct"/> is set, with <c>product_sales_trend</c> and the company
/// «فولاد» typed as the product; when <see cref="ProductMixCompanySpan"/> is set, with <c>product_revenue_mix</c> and
/// that word as the company span. Every other call gets an empty answer.
/// </summary>
public sealed class Feature178InterpretingModel : IAiModelClient
{
    public bool TakeCompanyForProduct { get; set; }

    public string? ProductMixCompanySpan { get; set; }

    public AiModelProviderDescriptor Descriptor { get; } = new(
        "Feature178Fake",
        "fake-178",
        AiProviderHostingMode.Fake,
        AiModelCapability.ChatCompletion | AiModelCapability.ToolCalling |
        AiModelCapability.StructuredOutput | AiModelCapability.UsageReporting |
        AiModelCapability.HealthCheck,
        Enabled: true,
        Priority: 1);

    public Task<AiModelResult> CompleteAsync(AiModelRequest request, CancellationToken cancellationToken)
    {
        var json = request.StructuredOutput?.SchemaName is "QueryInterpretationProposal_v2" or "QueryInterpretationProposal_v3"
            ? JsonSerializer.Serialize(new
            {
                capabilityCodes = new[]
                {
                    ProductMixCompanySpan is not null ? "product_revenue_mix"
                    : TakeCompanyForProduct ? "product_sales_trend"
                    : "monthly_activity_trend"
                },
                missingSlots = Array.Empty<string>(),
                presentation = (string?)null,
                confidence = 0.93,
                evidence = new[] { "trend" },
                intent = (string?)null,
                entities = ProductMixCompanySpan is not null
                    ? [new { text = ProductMixCompanySpan, entityType = (string?)"company", scope = (string?)null, confidence = 0.9 }]
                    : TakeCompanyForProduct
                        ? [new { text = "فولاد", entityType = (string?)"product", scope = (string?)"product", confidence = 0.9 }]
                        : Array.Empty<object>(),
                metricHints = Array.Empty<string>(),
                period = (string?)null,
                comparison = (string?)null,
                periodCount = (int?)null,
                operations = Array.Empty<string>(),
                unsupportedParts = Array.Empty<string>()
            })
            : "{}";
        return Task.FromResult(new AiModelResult(
            Text: request.StructuredOutput is null ? "ok" : null,
            StructuredJson: request.StructuredOutput is null ? null : json,
            ToolCalls: [],
            Usage: new AiExecutionUsageFacts(
                request.CorrelationId, Descriptor.ProviderKey, Descriptor.ModelKey,
                AiExecutionStatus.Completed, TimeSpan.Zero, AttemptNumber: 0, InputTokens: 10, OutputTokens: 4)));
    }

    public IAsyncEnumerable<AiStreamingChunk> StreamAsync(AiModelRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiEmbeddingResult> CreateEmbeddingsAsync(AiEmbeddingRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiProviderHealthResult> CheckHealthAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new AiProviderHealthResult(
            Descriptor.ProviderKey, Descriptor.ModelKey, Available: true, DateTimeOffset.UtcNow, "OK"));
}
