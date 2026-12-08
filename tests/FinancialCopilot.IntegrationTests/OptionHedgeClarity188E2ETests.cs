using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Options.Hedging;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Change 188 «hedge-answer-clarity» (BUG-130) end to end: a hedge answer whose planner fails once is not charged, the
/// retry is charged three credits once (and once more with the same idempotency key is not charged again), and the
/// stored answer, reloaded from the conversation, carries the new fields unchanged. Seed: Feature 168's شاراک.
/// </summary>
public sealed class OptionHedgeClarity188E2ETests : IClassFixture<FlakyHedgeApiFactory>
{
    private readonly FlakyHedgeApiFactory _factory;

    public OptionHedgeClarity188E2ETests(FlakyHedgeApiFactory factory)
    {
        _factory = factory;
        factory.EnsureAnalyticsSeeded();
        factory.ResetRecorders();
    }

    [Fact]
    public async Task AFailedHedge_IsFree_TheRetryIsChargedOnce_AndTheAnswerReloadsUnchanged()
    {
        const string question = "۱۰ هزار سهم شاراک دارم؛ با اختیار فروش جلوی ضرر را بگیرم";
        _factory.Planner.FailNext = true;
        var failedKey = Guid.NewGuid();
        var failed = await ValuationGaugeChat.AskAsync(_factory, question, failedKey);
        Assert.Equal(0m, failed.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        // The failed run may leave a zero-credit settlement row; it never charges.
        Assert.Equal(0m, _factory.ReadUsageEntries()
            .Where(entry => entry.IdempotencyKey.StartsWith($"{failedKey:N}", StringComparison.Ordinal))
            .Sum(entry => entry.CreditsCharged));

        var key = Guid.NewGuid();
        var root = await ValuationGaugeChat.AskAsync(_factory, question, key);
        Assert.Equal(3m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        var again = await ValuationGaugeChat.AskAsync(_factory, question, key);
        var charge = Assert.Single(_factory.ReadUsageEntries(), entry => entry.IdempotencyKey == $"{key:N}:charge");
        Assert.Equal(3m, charge.CreditsCharged);
        Assert.Equal(JsonValueKind.Object, again.GetProperty("optionAnalytics").ValueKind);

        var insight = root.GetProperty("optionAnalytics").GetProperty("hedge").GetProperty("insight");
        Assert.Equal(JsonValueKind.Number, insight.GetProperty("minimumDisplayDays").ValueKind);
        var plans = insight.GetProperty("expiries").EnumerateArray()
            .Select(expiry => expiry.GetProperty("mainPlan"))
            .Where(plan => plan.ValueKind == JsonValueKind.Object)
            .ToList();
        Assert.NotEmpty(plans);
        Assert.All(plans, plan => Assert.Equal(JsonValueKind.Object, plan.GetProperty("cashBreakdown").ValueKind));

        var conversationId = root.GetProperty("conversationId").GetGuid();
        var messages = (await Feature148Chat.MessagesAsync(_factory, conversationId)).GetProperty("messages").EnumerateArray().ToArray();
        var replayed = messages[^1].GetProperty("assistantContent").GetProperty("optionAnalytics");
        Assert.Equal(root.GetProperty("optionAnalytics").GetRawText(), replayed.GetRawText());
    }
}

/// <summary>The hedge factory with a planner that can be told to time out once.</summary>
public sealed class FlakyHedgeApiFactory : OptionAnalyticsApiFactory
{
    public FlakyHedgePlanner Planner { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("OptionAnalytics:HedgeEnabled", "true");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHedgePlanner>();
            services.AddSingleton<IHedgePlanner>(provider =>
            {
                Planner.Inner = provider.GetRequiredService<LocalHedgePlanner>();
                return Planner;
            });
        });
    }
}

public sealed class FlakyHedgePlanner : IHedgePlanner
{
    public LocalHedgePlanner? Inner { get; set; }

    public bool FailNext { get; set; }

    public Task<HedgePlan> PlanAsync(HedgePlanningInput input, CancellationToken cancellationToken)
    {
        if (FailNext)
        {
            FailNext = false;
            throw new TimeoutException("Test: the planner timed out once.");
        }

        return Inner!.PlanAsync(input, cancellationToken);
    }
}
