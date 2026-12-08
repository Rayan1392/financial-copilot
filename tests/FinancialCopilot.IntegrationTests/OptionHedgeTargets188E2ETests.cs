using System.Text.Json;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Change 188 «hedge-targets» (BUG-131) end to end on Feature 168's seed (شاراک at 1,489, one put طشارا1 strike 1,400,
/// ask 20, 30 contracts of 1,000 shares): a holding with a maximum-loss target routes without a hedge word; a question
/// without its symbol asks for it and the bare symbol completes the earlier question.
/// </summary>
public sealed class OptionHedgeTargets188E2ETests : IClassFixture<OptionHedgeApiFactory>
{
    private readonly OptionHedgeApiFactory _factory;

    public OptionHedgeTargets188E2ETests(OptionHedgeApiFactory factory)
    {
        _factory = factory;
        factory.EnsureAnalyticsSeeded();
        factory.ResetRecorders();
    }

    [Fact] // owner, 2026-12-08: holding, entry price, budget and maximum loss, no hedge word.
    public async Task AHoldingWithAMaximumLoss_IsAHedgeQuestion_AndTheTargetIsAnswered()
    {
        var root = await Feature148Chat.AskAsync(_factory,
            "۱۰ هزار سهم شاراک قیمت خرید ۱۵۰۰ ریال بودجه ۵۰۰ هزار تومان حداکثر زیان ۱۰ درصد");

        Assert.Equal("option_hedge", root.GetProperty("semanticCapabilityCode").GetString());
        var hedge = root.GetProperty("optionAnalytics").GetProperty("hedge");
        Assert.Equal(10_000, hedge.GetProperty("holding").GetProperty("shares").GetInt64());
        var targets = hedge.GetProperty("insight").GetProperty("targets");
        Assert.Equal(10m, targets.GetProperty("lossPercent").GetDecimal());
        Assert.Equal("entry", targets.GetProperty("lossBaseline").GetString());
        Assert.Equal(5_000_000m, targets.GetProperty("budgetRial").GetDecimal());
        var shown = hedge.GetProperty("insight").GetProperty("expiries").EnumerateArray().First();
        Assert.Equal("met", shown.GetProperty("target").GetProperty("status").GetString());
        var text = ValuationGaugeChat.Text(root);
        Assert.Contains("هدف شما: حداکثر زیان ۱۰٪ نسبت به قیمت خرید ۱٬۵۰۰ ریال", text.Replace(",", "٬"));
        Assert.Contains("در این سررسید برآورده می‌شود", text);
    }

    [Fact] // owner, 2026-12-08: understand the question first, ask the symbol, remember the rest.
    public async Task AQuestionWithoutItsSymbol_AsksForIt_AndTheSymbolCompletesIt()
    {
        var first = await Feature148Chat.AskAsync(_factory, "۱۰ هزار سهم قیمت خرید ۱۵۰۰ ریال حداکثر زیان ۱۰ درصد");

        Assert.Equal("option_hedge", first.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal(0m, first.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        Assert.Contains("نماد سهمی را که می‌خواهید پوشش دهید", first.GetProperty("clarificationMessage").GetString());

        var conversationId = first.GetProperty("conversationId").GetGuid();
        var second = await Feature148Chat.AskAsync(_factory, "شاراک", conversationId);

        Assert.True(second.GetProperty("optionAnalytics").ValueKind == JsonValueKind.Object, second.GetRawText());
        var hedge = second.GetProperty("optionAnalytics").GetProperty("hedge");
        Assert.Equal("شاراک", hedge.GetProperty("underlyingSymbol").GetString());
        Assert.Equal(10_000, hedge.GetProperty("holding").GetProperty("shares").GetInt64());
        Assert.Equal(1_500, hedge.GetProperty("holding").GetProperty("entryPriceRial").GetInt64());
        Assert.Equal("entry", hedge.GetProperty("insight").GetProperty("targets").GetProperty("lossBaseline").GetString());
    }
}
