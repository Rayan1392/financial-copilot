using System.Text.Json;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.MarketFilters;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Infrastructure.Financial.Scanner;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 204 phase 4 slice A: Market Filter Expressions in the chat screener's parser.</summary>
public sealed class ChatScreener204Phase4Tests
{
    private static readonly DateOnly AsOf = new(2026, 12, 15);
    private static readonly Guid TenantId = Guid.Parse("9a1b2c3d-4e5f-6789-abcd-ef0123456789");
    private const string Golden = "volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 and value > 5e9";

    // --- task 2: one owner of the language ---

    [Fact]
    public void Guide_HasALineForEveryFieldAndFunction()
    {
        var reference = new DescribeFilterLanguageTool(new DataToolsOptions()).Execute();
        var guide = MarketExpressionPromptGuide.Build(reference);

        foreach (var field in FilterLanguage.Fields.Keys.Concat(FilterLanguage.TechnicalFields.Keys))
        {
            Assert.True(reference.Fields.ContainsKey(field), $"Field '{field}' has no description in describe_filter_language.");
            Assert.Contains($"  {field}: ", guide, StringComparison.Ordinal);
        }

        foreach (var function in FilterLanguage.WindowFunctions.Keys.Append(FilterLanguage.CountFunction).Append(FilterLanguage.AbsFunction))
            Assert.Contains(reference.Functions.Keys, key => key.StartsWith(function + "(", StringComparison.Ordinal));

        foreach (var universe in MarketUniversePolicy.Codes.Keys)
            Assert.True(MarketExpressionPromptGuide.UniverseWords.ContainsKey(universe), $"Universe '{universe}' has no Persian words.");
    }

    [Fact]
    public void Guide_ExamplesAreValidExpressions()
    {
        var reference = new DescribeFilterLanguageTool(new DataToolsOptions()).Execute();
        foreach (var example in reference.Examples)
            Assert.True(FilterExpression.Parse(example.Expression, FilterLanguageLimits.Default).Succeeded, example.Expression);
    }

    // --- AC-1: switch off = unchanged ---

    [Fact]
    public async Task SwitchOff_PromptHasNoExpression_AndAProposedExpressionIsIgnored()
    {
        var model = new ScriptedModel(Json(conditions: [("P/E", "LessThan", 8m)], expression: Golden));
        var parser = BuildParser(model, new ChatScreenerOptions { ExpressionsEnabled = false });

        var result = await Parse(parser, "پی به ای زیر ۸");

        Assert.True(result.Succeeded);
        Assert.Null(result.Plan.ExpressionConditions);
        Assert.Single(model.Requests);
        Assert.DoesNotContain("marketExpression", SystemPrompt(model.Requests[0]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SwitchOn_PromptTeachesTheLanguage()
    {
        var model = new ScriptedModel(Json(expression: Golden));
        var parser = BuildParser(model, On());

        await Parse(parser, "حجم مشکوک");

        var prompt = SystemPrompt(model.Requests[0]);
        Assert.Contains("marketExpression", prompt, StringComparison.Ordinal);
        Assert.Contains("ta.rsi14", prompt, StringComparison.Ordinal);
        Assert.Contains("avg(x, n)", prompt, StringComparison.Ordinal);
    }

    // --- AC-2: golden question ---

    [Fact]
    public async Task Golden_ExpressionOnly_BecomesAnAdjustedSharesCondition()
    {
        var model = new ScriptedModel(Json(expression: Golden));
        var parser = BuildParser(model, On());

        var result = await Parse(parser, "حجم بیش از دو برابر میانگین ۲۰ روزه، دیروز بیش از ۱٪ رشد، امروز مثبت، ارزش بالای ۵ میلیارد ریال");

        Assert.True(result.Succeeded, result.FailureReason);
        Assert.False(result.Plan.ClarificationRequired);
        Assert.Empty(result.Plan.Conditions);
        var condition = Assert.Single(result.Plan.ExpressionConditions!);
        Assert.Equal(FilterExpression.Parse(Golden, FilterLanguageLimits.Default).Expression!.Normalized, condition.Expression);
        Assert.Equal(FilterLanguage.Version, condition.LanguageVersion);
        Assert.Equal("shares", condition.Universe);
        Assert.Equal(PriceAdjustmentBasis.Adjusted, condition.PriceBasis);
        Assert.Null(condition.AsOf);
        Assert.Single(model.Requests);
    }

    [Fact]
    public async Task BareStringExpression_IsAccepted()
    {
        var json = """{"detectedLanguage":"fa","conditions":[],"requestedColumns":[],"clarificationRequired":false,"clarificationMessage":null,"marketExpression":"close > max(high, 20)"}""";
        var result = await Parse(BuildParser(new ScriptedModel(json), On()), "سقف ۲۰ روزه شکسته");

        Assert.True(result.Succeeded);
        Assert.Single(result.Plan.ExpressionConditions!);
    }

    // --- AC-4: one repair, then a clarification ---

    [Fact]
    public async Task InvalidExpression_IsRepairedOnce()
    {
        var model = new ScriptedModel(Json(expression: "price > 1000"), Json(expression: "close > 1000"));
        var result = await Parse(BuildParser(model, On()), "قیمت بالای ۱۰۰۰");

        Assert.True(result.Succeeded);
        Assert.False(result.Plan.ClarificationRequired);
        Assert.Equal("close > 1000", Assert.Single(result.Plan.ExpressionConditions!).Expression);
        Assert.Equal(2, model.Requests.Count);
        var repair = model.Requests[1].Messages.ToList();
        Assert.Equal(AiMessageRole.Assistant, repair[^2].Role);
        Assert.Contains("price > 1000", repair[^2].Content, StringComparison.Ordinal);
        Assert.Contains("rejected", repair[^1].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StillInvalidAfterRepair_AsksInPersian()
    {
        var model = new ScriptedModel(Json(expression: "price > 1000"), Json(expression: "change > 2"));
        var result = await Parse(BuildParser(model, On()), "قیمت بالای ۱۰۰۰");

        Assert.True(result.Succeeded);
        Assert.True(result.Plan.ClarificationRequired);
        Assert.Null(result.Plan.ExpressionConditions);
        var item = Assert.Single(result.Plan.ClarificationItems);
        Assert.Equal("change > 2", item.UserTerminology);
        Assert.StartsWith("عبارت فیلتر خوانده نشد", item.Reason, StringComparison.Ordinal);
        Assert.Equal(2, model.Requests.Count);
    }

    [Fact]
    public async Task NoRepairAttempts_AsksAtOnce()
    {
        var model = new ScriptedModel(Json(expression: "price > 1000"));
        var result = await Parse(BuildParser(model, new ChatScreenerOptions { ExpressionsEnabled = true, RepairAttempts = 0 }), "قیمت بالای ۱۰۰۰");

        Assert.True(result.Plan.ClarificationRequired);
        Assert.Single(model.Requests);
    }

    // --- AC-5: combined with fundamentals ---

    [Fact]
    public async Task Combined_MetricConditionAndExpression()
    {
        var model = new ScriptedModel(Json(conditions: [("P/E", "LessThan", 8m)], expression: "close > max(high, 20)"));
        var result = await Parse(BuildParser(model, On()), "سهم‌هایی که سقف ۲۰ روزه را شکسته‌اند و پی به ای زیر ۸");

        Assert.True(result.Succeeded, result.FailureReason);
        Assert.Equal("PE_TTM", Assert.Single(result.Plan.Conditions).MetricReference.MetricCode.Value);
        Assert.Single(result.Plan.ExpressionConditions!);
    }

    [Fact]
    public async Task ModelClarification_IsDroppedWhenTheExpressionIsValid()
    {
        var model = new ScriptedModel(Json(expression: "close > max(high, 20)", clarification: "کدام بازار؟"));
        var result = await Parse(BuildParser(model, On()), "سقف ۲۰ روزه شکسته");

        Assert.False(result.Plan.ClarificationRequired);
        Assert.Single(result.Plan.ExpressionConditions!);
    }

    // --- task 4: as-of, universe and basis words ---

    [Theory]
    [InlineData(null, null)]
    [InlineData("امروز", null)]
    [InlineData("today", null)]
    [InlineData("دیروز", "2026-12-14")]
    [InlineData("yesterday", "2026-12-14")]
    [InlineData("1405/09/22", "2026-12-13")]
    [InlineData("۱۴۰۵/۰۹/۲۲", "2026-12-13")]
    [InlineData("2026-12-10", "2026-12-10")]
    public async Task AsOfWords(string? asOf, string? expected)
    {
        var model = new ScriptedModel(Json(expression: "close_pct > 3", asOf: asOf));
        var result = await Parse(BuildParser(model, On()), "رشد بالای ۳ درصد");

        var condition = Assert.Single(result.Plan.ExpressionConditions!);
        Assert.Equal(expected is null ? null : DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), condition.AsOf);
    }

    [Fact]
    public async Task UniverseAndRawBasis_ArePassedOn()
    {
        var model = new ScriptedModel(Json(expression: "value > 1e10", universe: "etfs", priceBasis: "raw"));
        var condition = Assert.Single((await Parse(BuildParser(model, On()), "صندوق‌های پرمعامله با قیمت خام")).Plan.ExpressionConditions!);

        Assert.Equal("etfs", condition.Universe);
        Assert.Equal(PriceAdjustmentBasis.Raw, condition.PriceBasis);
    }

    [Fact]
    public async Task UnknownUniverse_AsksWithTheChoices()
    {
        var model = new ScriptedModel(Json(expression: "value > 1e10", universe: "bonds"), Json(expression: "value > 1e10", universe: "bonds"));
        var item = Assert.Single((await Parse(BuildParser(model, On()), "اوراق پرمعامله")).Plan.ClarificationItems);

        Assert.Contains("all_traded", item.Candidates);
    }

    // --- validator ---

    [Fact]
    public void Validator_AcceptsAnExpressionOnlyPlan()
    {
        var plan = new ScannerQueryPlan(Guid.NewGuid(), "q", "fa", [], [], false, null, [], [], DateTimeOffset.UtcNow, "v1",
            ExpressionConditions: [new ScannerExpressionCondition("close > 1", "1", "shares", null, PriceAdjustmentBasis.Adjusted, FilterOrigin.Explicit)]);

        Assert.Null(new ScannerQueryPlanValidator().Validate(plan));
    }

    // --- task 5: plan cache key ---

    [Fact]
    public async Task PlanCache_DoesNotReuseAPlanAcrossTheSwitch()
    {
        var store = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var off = new DistributedScannerCache(store, Options.Create(new ScannerCacheOptions()), new ChatScreenerOptions());
        var on = new DistributedScannerCache(store, Options.Create(new ScannerCacheOptions()), On());
        var scope = new ScannerCacheScope(TenantId, Guid.NewGuid(), null);
        var request = new ScannerParseRequest("سقف ۲۰ روزه شکسته", "fa", "c", TenantId, AsOf);
        var plan = new ScannerParseResult(
            new ScannerQueryPlan(Guid.NewGuid(), request.UserQuery, "fa", [], [], true, "?", [], [], DateTimeOffset.UtcNow, "v1"),
            Succeeded: true);

        await off.SetPlanAsync(scope, "v", request, plan, CancellationToken.None);

        Assert.NotNull(await off.GetPlanAsync(scope, "v", request, CancellationToken.None));
        Assert.Null(await on.GetPlanAsync(scope, "v", request, CancellationToken.None));
        Assert.Equal($"expr-v{FilterLanguage.Version}-r{ChatScreenerOptions.ReadingsVersion}", On().PlanCacheTag);
    }

    [Fact]
    public void Options_AreBounded()
    {
        Assert.True(new ChatScreenerOptions().IsValid);
        Assert.False(new ChatScreenerOptions().ExpressionsEnabled);
        Assert.False(new ChatScreenerOptions { RepairAttempts = 3 }.IsValid);
        Assert.False(new ChatScreenerOptions { LiveEvalLimit = 0 }.IsValid);
    }

    // --- helpers ---

    private static ChatScreenerOptions On() => new() { ExpressionsEnabled = true };

    private static Task<ScannerParseResult> Parse(LlmScannerQueryParser parser, string query) =>
        parser.ParseAsync(new ScannerParseRequest(query, "fa", "corr", TenantId, AsOf), CancellationToken.None);

    private static LlmScannerQueryParser BuildParser(ScriptedModel model, ChatScreenerOptions options) =>
        new(model,
            new MetricAliasResolver(new FinancialMetricRegistry(PhaseOneFinancialSemanticCatalog.Definitions, [])),
            new ScannerQueryPlanValidator(),
            TimeProvider.System,
            screenerOptions: options,
            dataToolsOptions: new DataToolsOptions());

    private static string SystemPrompt(AiModelRequest request) =>
        request.Messages.Single(message => message.Role == AiMessageRole.System).Content;

    private static string Json(
        IReadOnlyList<(string Term, string Operator, decimal Threshold)>? conditions = null,
        string? expression = null,
        string? universe = null,
        string? asOf = null,
        string? priceBasis = null,
        string? clarification = null) =>
        JsonSerializer.Serialize(new
        {
            detectedLanguage = "fa",
            conditions = (conditions ?? []).Select(condition => new
            {
                userTerminology = condition.Term,
                language = "en",
                @operator = condition.Operator,
                threshold = condition.Threshold,
                periodHint = (string?)null,
                growthComparison = (string?)null,
                inferredDefault = false,
                inferredReason = (string?)null
            }),
            requestedColumns = Array.Empty<string>(),
            clarificationRequired = clarification is not null,
            clarificationMessage = clarification,
            marketExpression = expression is null ? null : new { expression, universe, asOf, priceBasis }
        });

    /// <summary>Returns the scripted outputs in order (the last one repeats) and keeps every request.</summary>
    private sealed class ScriptedModel(params string[] outputs) : IAiModelExecutionService
    {
        public List<AiModelRequest> Requests { get; } = [];

        public Task<AiModelResult> ExecuteAsync(AiModelSelectionRequest selection, AiModelRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var json = outputs[Math.Min(Requests.Count - 1, outputs.Length - 1)];
            return Task.FromResult(new AiModelResult(
                null, json, [],
                new AiExecutionUsageFacts(request.CorrelationId, "Stub", "stub", AiExecutionStatus.Completed, TimeSpan.Zero, AttemptNumber: 0)));
        }
    }
}
