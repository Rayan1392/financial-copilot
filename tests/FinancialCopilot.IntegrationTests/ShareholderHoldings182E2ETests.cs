using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Change 182 «holder-holdings» end to end on the V2 path (AC-1, AC-5, AC-7, AC-9): the fixed rules route the reverse
/// question; the card is computed from the stored lists of Feature 182's test data, charged one credit, stored and
/// replayed; a name with no holder is one free sentence. No model or provider call is made.
/// </summary>
public sealed class ShareholderHoldings182E2ETests : IClassFixture<MajorShareholdersApiFactory>
{
    private const string Capability = "shareholder_holdings";
    private readonly MajorShareholdersApiFactory _factory;

    public ShareholderHoldings182E2ETests(MajorShareholdersApiFactory factory)
    {
        _factory = factory;
        factory.EnsureListsSeeded();
        factory.ResetRecorders();
    }

    [Fact]
    public async Task APartialName_GivesTheCard_ForOneCredit_AndItIsReplayedFromHistory()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "سازمان توسعه سهامدار چه سهم‌هایی است؟");

        Assert.Equal(Capability, root.GetProperty("semanticCapabilityCode").GetString());
        var card = root.GetProperty("shareholderHoldingsCard");
        Assert.Equal((1, "سازمان توسعه"), (card.GetProperty("schemaVersion").GetInt32(), card.GetProperty("query").GetString()));
        var holder = Assert.Single(card.GetProperty("holders").EnumerateArray());
        Assert.Equal("سازمان توسعه معادن", holder.GetProperty("name").GetString());
        Assert.Equal(["فولاد"], holder.GetProperty("rows").EnumerateArray().Select(row => row.GetProperty("symbol").GetString()));
        Assert.Equal(10m, holder.GetProperty("rows")[0].GetProperty("percent").GetDecimal());
        Assert.Contains("سهامدار عمدهٔ ۱ سهم", ValuationGaugeChat.Text(root));
        Assert.Contains(ShareholderHoldingsTextComposer.SourceLine, ValuationGaugeChat.Text(root));
        Assert.Equal(1m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        Assert.Empty(_factory.Fake.ToolCalls);
        Feature148Chat.NoOutboundCalls(_factory.Http);

        var messages = (await Feature148Chat.MessagesAsync(_factory, root.GetProperty("conversationId").GetGuid()))
            .GetProperty("messages").EnumerateArray().ToArray();
        Assert.Equal(card.GetRawText(), messages[^1].GetProperty("assistantContent").GetProperty("shareholderHoldingsCard").GetRawText());
    }

    [Fact]
    public async Task ANameWithNoHolder_IsOneSentence_AndFree()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "بانک ملت در کدام شرکت‌ها سهامدار عمده است؟");

        Assert.Equal(Capability, root.GetProperty("semanticCapabilityCode").GetString());
        Assert.True(!root.TryGetProperty("shareholderHoldingsCard", out var card) || card.ValueKind == JsonValueKind.Null);
        Assert.Contains("سهامداری با نام «بانک ملت» در فهرست سهامداران عمدهٔ بورس و فرابورس پیدا نشد.", ValuationGaugeChat.Text(root));
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
    }
}

/// <summary>With the switch off the reverse question is not answered (AC-8).</summary>
public sealed class ShareholderHoldings182SwitchOffE2ETests : IClassFixture<MajorShareholdersOffApiFactory>
{
    private readonly MajorShareholdersOffApiFactory _factory;

    public ShareholderHoldings182SwitchOffE2ETests(MajorShareholdersOffApiFactory factory)
    {
        _factory = factory;
        factory.EnsureListsSeeded();
        factory.ResetRecorders();
    }

    [Fact]
    public async Task TheFixedRules_DoNotMatch()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "سازمان توسعه سهامدار چه سهم‌هایی است؟");

        Assert.NotEqual("shareholder_holdings", root.TryGetProperty("semanticCapabilityCode", out var code) ? code.GetString() : null);
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
    }
}
