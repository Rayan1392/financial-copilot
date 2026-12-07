using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Infrastructure;
using FinancialCopilot.UnitTests;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 189 AC-10: the opt-in live evaluation. Each paraphrase goes to the real rewrite model with every rewrite
/// target offered; a hit is a rewrite the validator keeps (confidence, no symbol added) that the expected answer's own
/// fixed rule accepts. Prints the hit rate per answer; there is no pass threshold.
/// Run with <c>SAPIO_LIVE_REWRITE_EVAL=1</c> and the model provider configured through environment variables
/// (<c>AiModelProviders__Providers__0__...</c>, as in appsettings).
/// </summary>
public sealed class FreeFormRewriteLiveEvaluation189Tests(ITestOutputHelper output)
{
    [SkippableFact]
    public async Task ParaphraseSet_HitRatePerAnswer()
    {
        Skip.IfNot(Environment.GetEnvironmentVariable("SAPIO_LIVE_REWRITE_EVAL") == "1",
            "Set SAPIO_LIVE_REWRITE_EVAL=1 and configure a model provider to run the live rewrite evaluation.");
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddFinancialCopilotInfrastructure(configuration);
        await using var provider = services.BuildServiceProvider();
        var registry = new ConversationalCapabilityRegistry(InitialConversationalCapabilityCatalog.Create());
        var rewriter = new LlmQuestionRewriteProvider(provider.GetRequiredService<IAiModelExecutionService>(), registry);
        var offered = registry.GetRewriteTargets().Select(item => item.Code).ToArray();
        var options = new QuestionUnderstandingOptions();

        var results = new List<(FreeFormParaphrase Item, bool Hit, string? Rewritten)>();
        foreach (var item in FreeFormParaphrases.Load())
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var proposal = await rewriter.RewriteAsync(
                new QuestionRewriteRequest(item.Text, Guid.NewGuid(), "f189-eval", null, offered), timeout.Token);
            var rewritten = proposal?.RewrittenQuestion.Trim();
            var hit = proposal is not null && proposal.Confidence >= options.RewriteMinimumConfidence &&
                      rewritten is { Length: > 0 } && FreeFormParaphrases.RulesAccept(item.Expected, rewritten);
            results.Add((item, hit, rewritten));
            output.WriteLine($"{(hit ? "HIT " : "MISS")} {item.Expected} | {item.Text} → {rewritten} ({proposal?.Confidence})");
        }

        foreach (var group in results.GroupBy(item => item.Item.Expected))
            output.WriteLine($"{group.Key}: {group.Count(item => item.Hit)}/{group.Count()}");
        output.WriteLine($"total: {results.Count(item => item.Hit)}/{results.Count}");
        Assert.NotEmpty(results);
    }
}
