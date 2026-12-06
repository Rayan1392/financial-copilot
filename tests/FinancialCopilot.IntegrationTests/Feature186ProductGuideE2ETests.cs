using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.AI.Orchestration;
using Microsoft.AspNetCore.Hosting;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature 186 host: the Feature 148 chat host with the guide answer switched on.</summary>
public sealed class Feature186ProductGuideApiFactory : Feature148CyclicalWavesChatApiFactory
{
    public const string GuideUrl = "https://sapioai.ir/guide";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("ProductGuide:Enabled", "true");
        builder.UseSetting("ProductGuide:GuideUrl", GuideUrl);
        // The scripted fake is the only provider here; production names its cheap model and provider.
        builder.UseSetting("ProductGuide:Model", string.Empty);
        builder.UseSetting("ProductGuide:ProviderKey", string.Empty);
    }
}

/// <summary>
/// Feature 186 through the real chat pipeline. The switch-off side is Feature 148's own Q09/Q10 tests, which this
/// feature leaves unchanged (AC-1).
/// </summary>
public sealed class Feature186ProductGuideE2ETests(
    Feature186ProductGuideApiFactory factory,
    Feature148CyclicalWavesChatApiFactory switchedOff)
    : IClassFixture<Feature186ProductGuideApiFactory>, IClassFixture<Feature148CyclicalWavesChatApiFactory>
{
    // No rule and no model proposal matches the owner's example question, so the turn ends with the generic text.
    private const string Unsupported = "برای آپشن کدوم قسمت از ساپیو بایستی برم؟";

    [Fact]
    public async Task GenericNonAnswer_BecomesTheGuideAnswer_AndTheTurnStaysUnsupported()
    {
        factory.EnsureSeeded();
        factory.ResetRecorders();

        var root = await Feature148Chat.AskAsync(factory, Unsupported);

        Assert.Equal(
            $"{Feature148ScriptedAiModelClient.ProductGuideAnswer}\n\nراهنمای کامل ساپیو: {Feature186ProductGuideApiFactory.GuideUrl}",
            Feature148Chat.Text(root));
        Assert.Equal("Unknown", root.GetProperty("intent").GetString());
        Assert.Equal(nameof(DialogueOutcome.Unsupported), root.GetProperty("outcome").GetString());
        Assert.Contains("ProductGuideAnswer_v1", factory.Fake.StructuredOutputSchemas);
    }

    [Fact]
    public async Task GuideAnswer_ChargesExactlyWhatTheSwitchedOffTurnCharges()
    {
        factory.EnsureSeeded();
        switchedOff.EnsureSeeded();

        var on = await Feature148Chat.AskAsync(factory, Unsupported);
        var off = await Feature148Chat.AskAsync(switchedOff, Unsupported);

        Assert.StartsWith("این پرسش را نمی‌توانم به‌صورت قابل اتکا پاسخ بدهم.", Feature148Chat.Text(off));
        Assert.Equal(Usage(off, "creditsCharged"), Usage(on, "creditsCharged"));
        Assert.Equal(Usage(off, "completionStatus"), Usage(on, "completionStatus"));
        Assert.Equal(Usage(off, "operationCode"), Usage(on, "operationCode"));
        Assert.Equal(off.GetProperty("outcomeReasonCode").GetString(), on.GetProperty("outcomeReasonCode").GetString());
        // BUG-114: a generic non-answer costs nothing, with the guide switch on and off.
        Assert.Equal("0", Usage(off, "creditsCharged"));
    }

    [Fact]
    public async Task WhereQuestion_OverASymbolClarification_GetsTheGuideAnswer_AndNoLongerAsksForASymbol()
    {
        factory.EnsureSeeded();
        factory.ResetRecorders();

        // Change «free-non-answers-and-where-questions» AC-3: today this turn asks for a symbol.
        var root = await Feature148Chat.AskAsync(factory, "تحلیل تکنیکال را از کجا پیدا کنم؟");

        Assert.Equal(
            $"{Feature148ScriptedAiModelClient.ProductGuideAnswer}\n\nراهنمای کامل ساپیو: {Feature186ProductGuideApiFactory.GuideUrl}",
            Feature148Chat.Text(root));
        Assert.Equal(nameof(DialogueOutcome.ClarificationNeeded), root.GetProperty("outcome").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal("0", Usage(root, "creditsCharged"));
        Assert.Contains("ProductGuideAnswer_v1", factory.Fake.StructuredOutputSchemas);
    }

    [Fact]
    public async Task WhereQuestion_SwitchedOff_KeepsTodaysClarification()
    {
        switchedOff.EnsureSeeded();
        switchedOff.ResetRecorders();

        var root = await Feature148Chat.AskAsync(switchedOff, "تحلیل تکنیکال را از کجا پیدا کنم؟");

        Assert.True(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.DoesNotContain("راهنمای کامل ساپیو", Feature148Chat.Text(root));
        Assert.DoesNotContain("ProductGuideAnswer_v1", switchedOff.Fake.StructuredOutputSchemas);
    }

    [Fact]
    public async Task AgentRouteNonAnswer_IsNotCharged()
    {
        switchedOff.EnsureSeeded();

        // BUG-114 AC-1: the agent route found no tool result, so the reply is the generic text and the charge is zero.
        var root = await Feature148Chat.AskAsync(switchedOff, "اختیار معامله کجاست؟");

        Assert.StartsWith("این پرسش را نمی‌توانم به‌صورت قابل اتکا پاسخ بدهم.", Feature148Chat.Text(root));
        Assert.Equal("ValidationFailed", Usage(root, "completionStatus"));
        Assert.Equal("0", Usage(root, "creditsCharged"));
    }

    [Fact]
    public async Task SymbolGroundedOffer_KeepsPriority_AndGetsNoGuideAnswer()
    {
        factory.EnsureSeeded();
        factory.ResetRecorders();

        // Feature 148 Q09: a non-answer about one company carries the Feature 163 analysis offer.
        var root = await Feature148Chat.AskAsync(factory, "شرکت‌های صنعت فولاد کدام‌اند؟");

        Assert.StartsWith("این پرسش را نمی‌توانم به‌صورت قابل اتکا پاسخ بدهم.", Feature148Chat.Text(root));
        Assert.Contains("تحلیل صورت سود و زیان فصلی فولاد", Feature148Chat.Text(root));
        Assert.DoesNotContain("راهنمای کامل ساپیو", Feature148Chat.Text(root));
        Assert.DoesNotContain("ProductGuideAnswer_v1", factory.Fake.StructuredOutputSchemas);
    }

    [Fact]
    public async Task FixedAvailabilityReply_IsNotTouched()
    {
        factory.EnsureSeeded();
        factory.ResetRecorders();

        var root = await Feature148Chat.AskAsync(factory, "تولید گندله کگل چقدر بوده؟");

        Assert.Equal(ChatCapabilityAvailability.UnavailableForProviderMessageFa, Feature148Chat.Text(root));
        Assert.DoesNotContain("ProductGuideAnswer_v1", factory.Fake.StructuredOutputSchemas);
    }

    [Fact]
    public async Task AnsweredQuestion_MakesNoGuideCall()
    {
        factory.EnsureSeeded();
        factory.ResetRecorders();

        var root = await Feature148Chat.AskAsync(factory, "فروش آخرین ماه فولاد چقدر است؟");

        Assert.Equal("SymbolLookup", root.GetProperty("intent").GetString());
        Assert.DoesNotContain("ProductGuideAnswer_v1", factory.Fake.StructuredOutputSchemas);
    }

    [Fact]
    public async Task GuideEndpoint_IsPublic_AndListsTheSectionsAndCatalog()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/ai/v1/guide");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("راهنمای ساپیو", root.GetProperty("title").GetString());
        var ids = root.GetProperty("sections").EnumerateArray().Select(section => section.GetProperty("id").GetString()).ToArray();
        Assert.Contains("chat", ids);
        Assert.Contains("guides", ids);
        Assert.True(root.GetProperty("catalog").GetProperty("topics").ValueKind == JsonValueKind.Array);
        Assert.NotEmpty(root.GetProperty("notSupported").EnumerateArray());
    }

    private static string Usage(JsonElement root, string name) => root.GetProperty("usage").GetProperty(name).ToString();
}
