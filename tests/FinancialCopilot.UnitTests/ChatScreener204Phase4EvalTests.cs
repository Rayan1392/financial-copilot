using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.ProductGuide;
using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Application.Scanner.Evaluation;
using FinancialCopilot.Domain.Financial.MarketFilters;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Infrastructure.Financial.Scanner;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 204 phase 4 task 11: the eval set and the live-eval use case (AC-3, AC-8).</summary>
public sealed class ChatScreener204Phase4EvalTests
{
    /// <summary>
    /// Wrong readings that do not depend on the model (report.md). q37 left the list with change
    /// sales-growth-with-expression (the sales-growth fast path now asks the model for the market part).
    /// </summary>
    private static readonly HashSet<string> KnownMisses = [];

    private static readonly Guid TenantId = Guid.Parse("9a1b2c3d-4e5f-6789-abcd-ef0123456789");

    [Fact]
    public void EvalSet_HasAtLeast40UniqueQuestions_AndEveryGoldExpressionValidates()
    {
        var set = EvalSet.Load();

        Assert.True(set.Questions.Count >= 40);
        Assert.Equal(set.Questions.Count, set.Questions.Select(item => item.Id).Distinct().Count());
        Assert.Null(ChatScreenerEvaluation.Validate(new ChatScreenerEvalRequest(set.Questions.Select(item => item.ToQuestion()).ToArray()),
            new ChatScreenerOptions { LiveEvalLimit = 200 }));
        foreach (var item in set.Questions.Where(item => item.Gold is not null))
        {
            var validation = ScannerExpressionConditions.Validate(new ScannerExpressionDraft(item.Gold!, Origin: FilterOrigin.Explicit));
            Assert.True(validation.Condition is not null, $"{item.Id}: {item.Gold} → {validation.Clarification?.Reason}");
        }
    }

    [Fact]
    public async Task OfflineReplay_OfGoldOutputs_GivesEveryExpressionBack()
    {
        var set = EvalSet.Load();
        var questions = set.Questions.Select(item => item.ToQuestion()).ToArray();
        var model = new GoldModel(questions.ToDictionary(item => item.Question, item => item.Gold));
        var evaluation = Evaluation(model, new ChatScreenerOptions { LiveEvalLimit = 200 });

        var report = await evaluation.RunAsync(new ChatScreenerEvalRequest(questions, new DateOnly(2026, 12, 15)), TenantId, _ => { },
            CancellationToken.None);

        Assert.Equal(questions.Length, report.Done);
        var expected = report.Items.Where(item => item.Gold is not null && !KnownMisses.Contains(item.Id)).ToArray();
        Assert.All(expected, item =>
        {
            Assert.True(item.Outcome == ChatScreenerEvalOutcome.Expression, $"{item.Id}: {item.Outcome} {item.Note}");
            Assert.True(item.SameAsGold, item.Id);
        });
        // A known miss must still miss; when it is fixed, take it off the list.
        Assert.All(report.Items.Where(item => KnownMisses.Contains(item.Id)),
            item => Assert.NotEqual(ChatScreenerEvalOutcome.Expression, item.Outcome));
        Assert.True(report.ValidPercent >= 90);
    }

    [Fact]
    public async Task RecordedOutputs_WhenPresent_MeetTheNinetyPercentBar()
    {
        var set = EvalSet.Load();
        var recorded = set.Questions.Where(item => item.Recorded is not null).ToArray();
        if (recorded.Length == 0)
            return; // filled after the first live run (report.md); nothing to replay yet.

        var questions = recorded.Select(item => item.ToQuestion()).ToArray();
        var model = new GoldModel(recorded.ToDictionary(item => item.Question, item => item.Recorded));
        var report = await Evaluation(model, new ChatScreenerOptions { LiveEvalLimit = 200, RepairAttempts = 0 })
            .RunAsync(new ChatScreenerEvalRequest(questions, new DateOnly(2026, 12, 15)), TenantId, _ => { }, CancellationToken.None);

        Assert.True(report.ValidPercent >= 90, $"valid {report.ValidPercent}%");
    }

    [Fact]
    public async Task Run_StopsBeforeTheLiveCallLimit_CountingRepairs()
    {
        var questions = Enumerable.Range(1, 10).Select(index => new ChatScreenerEvalQuestion($"q{index}", "سقف ۲۰ روزه شکسته", "close > max(high, 20)"))
            .ToArray();
        var model = new GoldModel(new Dictionary<string, string?> { ["سقف ۲۰ روزه شکسته"] = "close > max(high, 20)" });

        // Limit 5 with one repair allowed: each question may need 2 calls, so the run stops after the 4th question.
        var report = await Evaluation(model, new ChatScreenerOptions { LiveEvalLimit = 5, RepairAttempts = 1 })
            .RunAsync(new ChatScreenerEvalRequest(questions), TenantId, _ => { }, CancellationToken.None);

        Assert.True(report.StoppedAtCallLimit);
        Assert.Equal(4, report.Done);
        Assert.True(report.ModelCalls <= 5);
    }

    [Fact]
    public async Task InvalidModelExpression_IsReportedAsClarification_WithItsReason()
    {
        var model = new GoldModel(new Dictionary<string, string?> { ["قیمت بالای ۱۰۰۰"] = "price > 1000" });
        var report = await Evaluation(model, new ChatScreenerOptions { LiveEvalLimit = 10, RepairAttempts = 1 })
            .RunAsync(new ChatScreenerEvalRequest([new("q", "قیمت بالای ۱۰۰۰", "close > 1000")]), TenantId, _ => { }, CancellationToken.None);

        var item = Assert.Single(report.Items);
        Assert.Equal(ChatScreenerEvalOutcome.Clarification, item.Outcome);
        Assert.Equal(2, item.ModelCalls);
        Assert.False(item.SameAsGold);
        Assert.Equal(0, report.ValidPercent);
        Assert.False(string.IsNullOrWhiteSpace(item.Note));
    }

    [Fact]
    public void EvalSet_ListPhrasings_ReachTheScreenerOrTheTechnicalRules()
    {
        // q37/q39 belong to other answers (monthly sales, order queues); q40 «قیمت» alone is ambiguous; q41 is a
        // P/E-only list. These are left to the model router. q07 (no list word) now matches as a bare condition list.
        string[] modelRouted = ["q37", "q39", "q40", "q41"];
        var routes = EvalSet.Load().Questions.ToDictionary(item => item.Id, item => ChatScreenerEvaluation.RouteOf(item.Question));

        Assert.All(routes.Where(pair => !modelRouted.Contains(pair.Key)),
            pair => Assert.True(pair.Value != "model-router", $"{pair.Key} is left to the model router"));
    }

    [Theory]
    [InlineData("سهم‌هایی که RSI از زیر ۳۰ برگشته", "technical-rules")]
    [InlineData("نمادهایی که سقف ۲۰ روزه را شکسته‌اند", "market-screen")]
    [InlineData("فولاد امروز چند بسته شد؟", "model-router")]
    [InlineData("حجم بیش از دو برابر میانگین ۲۰ روزه، دیروز بیش از ۱٪ رشد، امروز مثبت، ارزش بالای ۵ میلیارد ریال", "market-screen")]
    public void Route_FollowsTheChatOrder(string question, string route) =>
        Assert.Equal(route, ChatScreenerEvaluation.RouteOf(question));

    [Fact]
    public void Validate_RejectsEmptyOversizedAndDuplicateRequests()
    {
        var options = new ChatScreenerOptions { LiveEvalLimit = 2 };
        Assert.NotNull(ChatScreenerEvaluation.Validate(new ChatScreenerEvalRequest(), options));
        Assert.NotNull(ChatScreenerEvaluation.Validate(new ChatScreenerEvalRequest([new("a", "x"), new("b", "y"), new("c", "z")]), options));
        Assert.NotNull(ChatScreenerEvaluation.Validate(new ChatScreenerEvalRequest([new("a", "x"), new("a", "y")]), options));
        Assert.NotNull(ChatScreenerEvaluation.Validate(new ChatScreenerEvalRequest([new("a", new string('x', 501))]), options));
        Assert.Null(ChatScreenerEvaluation.Validate(new ChatScreenerEvalRequest([new("a", "x")]), options));
    }

    [Fact]
    public void Summary_PercentilesUseNearestRank()
    {
        var items = Enumerable.Range(1, 20).Select(index => new ChatScreenerEvalItem($"q{index}", "x", "market-screen",
            ChatScreenerEvalOutcome.Expression, "close > 1", "shares", null, "Adjusted", [], "close > 1", true, 1, index * 100, null)).ToArray();

        var report = ChatScreenerEvaluation.Summarize(DateTimeOffset.UnixEpoch, null, 20, items, 20, false, false);

        Assert.Equal(1000, report.P50Ms);
        Assert.Equal(1900, report.P95Ms);
        Assert.Equal(100.0, report.ValidPercent);
    }

    [Fact]
    public void Runner_RefusesAnInvalidRequest_WithoutStarting()
    {
        var runner = new ChatScreenerEvalRunner(null!, new ChatScreenerOptions(), null!,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ChatScreenerEvalRunner>.Instance);

        var (outcome, reason) = runner.Start(new ChatScreenerEvalRequest(), TenantId, "admin");

        Assert.Equal(ChatScreenerEvalStartOutcome.Invalid, outcome);
        Assert.NotNull(reason);
        Assert.False(runner.Status.Running);
    }

    [Fact]
    public void GuideSection_IsListedOnlyWhileTheSwitchIsOn()
    {
        var catalog = AskableQuestionCatalog183Tests.CatalogWithEverythingOn();
        var off = new ProductGuideDocument(catalog, chatScreener: new ChatScreenerOptions()).Read();
        var on = new ProductGuideDocument(catalog, chatScreener: new ChatScreenerOptions { ExpressionsEnabled = true }).Read();

        Assert.DoesNotContain(off.Sections, section => section.Id == "market-screen");
        var section = Assert.Single(on.Sections, item => item.Id == "market-screen");
        Assert.Equal("فیلتر دلخواه بازار", section.Title);
        Assert.Contains(section.Steps, step => step.Contains("۲ اعتبار", StringComparison.Ordinal));
    }

    private static ChatScreenerEvaluation Evaluation(IAiModelExecutionService model, ChatScreenerOptions options) =>
        new(model,
            new MetricAliasResolver(new FinancialMetricRegistry(PhaseOneFinancialSemanticCatalog.Definitions, [])),
            new ScannerQueryPlanValidator(),
            TimeProvider.System,
            options,
            new DataToolsOptions());

    /// <summary>Answers each question with its scripted expression (null = no expression), as the live model would.</summary>
    private sealed class GoldModel(IReadOnlyDictionary<string, string?> expressions) : IAiModelExecutionService
    {
        public Task<AiModelResult> ExecuteAsync(AiModelSelectionRequest selection, AiModelRequest request, CancellationToken cancellationToken)
        {
            var question = request.Messages.First(message => message.Role == AiMessageRole.User).Content;
            var expression = expressions.TryGetValue(question, out var value) ? value : null;
            var json = JsonSerializer.Serialize(new
            {
                detectedLanguage = "fa",
                conditions = Array.Empty<object>(),
                requestedColumns = Array.Empty<string>(),
                clarificationRequired = expression is null,
                clarificationMessage = expression is null ? "کدام قیمت؟" : null,
                marketExpression = expression is null ? null : new { expression, universe = (string?)null, asOf = (string?)null, priceBasis = (string?)null }
            });
            return Task.FromResult(new AiModelResult(null, json, [],
                new AiExecutionUsageFacts(request.CorrelationId, "Stub", "stub", AiExecutionStatus.Completed, TimeSpan.Zero, AttemptNumber: 0)));
        }
    }

    private sealed record EvalSet([property: JsonPropertyName("questions")] IReadOnlyList<EvalSetQuestion> Questions)
    {
        public static EvalSet Load() =>
            JsonSerializer.Deserialize<EvalSet>(File.ReadAllText(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ChatScreenerEval", "questions.json")))!;
    }

    private sealed record EvalSetQuestion(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("question")] string Question,
        [property: JsonPropertyName("gold")] string? Gold,
        [property: JsonPropertyName("recorded")] string? Recorded = null)
    {
        public ChatScreenerEvalQuestion ToQuestion() => new(Id, Question, Gold);
    }
}
