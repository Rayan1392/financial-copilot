using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Infrastructure.Authentication;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 173: the options guide line at the end of option text answers, its setting, and the anchors shared with the
/// frontend's card links.
/// </summary>
public sealed class OptionGuideLine173Tests
{
    private const string GuideUrl = "https://sapioai.ir/options-guide";
    private static readonly DateOnly Today = new(2026, 11, 30);
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-30T06:00:00Z");

    [Fact]
    public void Anchors_ArePinned_InTheFrontendOrder()
    {
        // The same list is pinned in src/frontend/src/lib/options-guide (card links); change both together.
        Assert.Equal(
            ["buying-through-options", "black-scholes", "implied-volatility", "scenarios", "screening", "protective-put", "contract-selection"],
            OptionGuideLine.Anchors);
        Assert.Equal("black-scholes", OptionGuideLine.AnchorFor(OptionAnalyticsKind.ContractAnalysis));
        Assert.Equal("implied-volatility", OptionGuideLine.AnchorFor(OptionAnalyticsKind.Volatility));
        Assert.Equal("scenarios", OptionGuideLine.AnchorFor(OptionAnalyticsKind.Scenario));
        Assert.Equal("screening", OptionGuideLine.AnchorFor(OptionAnalyticsKind.Screen));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Append_WithoutAnAddress_LeavesTheTextUnchanged(string? url)
    {
        const string text = "متن پاسخ\n";
        Assert.Same(text, OptionGuideLine.Append(text, url, OptionGuideLine.ScenarioAnchor));
        Assert.Null(OptionGuideLine.Line(url));
    }

    [Fact]
    public void Append_AddsTheLineAfterABlankLine_WithOrWithoutAnchor()
    {
        Assert.Equal(
            "متن پاسخ\n\nراهنما و آموزش اختیار معامله: https://sapioai.ir/options-guide#greeks",
            OptionGuideLine.Append("متن پاسخ\n", GuideUrl, "greeks"));
        Assert.Equal(
            "متن\n\nراهنما و آموزش اختیار معامله: https://sapioai.ir/options-guide",
            OptionGuideLine.Append("متن", GuideUrl));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("https://sapioai.ir/options-guide", true)]
    [InlineData("http://sapioai.ir/options-guide", false)]
    [InlineData("/options-guide", false)]
    [InlineData("https://sapioai.ir/options-guide?x=1", false)]
    [InlineData("https://sapioai.ir/options-guide#greeks", false)]
    [InlineData(" https://sapioai.ir/options-guide", false)]
    [InlineData("not a url", false)]
    public void GuideUrl_IsValidatedAtStartup(string value, bool valid)
    {
        Assert.Equal(valid, new OptionAnswersOptions { GuideUrl = value }.IsValid(out var error));
        if (!valid)
            Assert.Contains("GuideUrl", error, StringComparison.Ordinal);
    }

    [Fact]
    public void GuideUrl_LongerThan200Characters_IsRejected()
    {
        var url = "https://sapioai.ir/" + new string('a', 190);
        Assert.False(OptionAnswersOptions.IsValidGuideUrl(url));
        Assert.True(OptionAnswersOptions.IsValidGuideUrl(url[..OptionAnswersOptions.GuideUrlMaxLength]));
    }

    [Fact]
    public void Telegram_OptionAnalytics_EndsTheComposedTextWithTheSectionLink_BeforeUsage()
    {
        var response = Response(analytics: ScreenAnalytics());

        var withLink = Text(Renderer(GuideUrl), response);
        var without = Text(Renderer(null), response);
        var empty = Text(Renderer(""), response);

        // MarkdownV2 escapes '.', '-' and '#'.
        Assert.Contains(@"راهنما و آموزش اختیار معامله: https://sapioai\.ir/options\-guide\#screening", withLink);
        Assert.DoesNotContain("راهنما و آموزش اختیار معامله", without);
        Assert.Equal(without, empty);
        Assert.StartsWith(without[..40], withLink, StringComparison.Ordinal);
    }

    [Fact]
    public void Telegram_OptionComparison_LinksTheBuyingThroughOptionsSection()
    {
        var response = Response(comparison: OptionComparison168Tests.SampleComparison());

        var withLink = Text(Renderer(GuideUrl), response);

        Assert.Contains(@"options\-guide\#buying\-through\-options", withLink);
        Assert.DoesNotContain("options", Text(Renderer(null), response).Replace("اختیار", string.Empty), StringComparison.Ordinal);
    }

    [Fact]
    public void UnavailableTexts_GetTheGeneralLink_OnlyWithAnAddress()
    {
        string[] texts =
        [
            OptionAnalyticsTextComposer.Unavailable(new OptionAnalyticsUnavailable("ضمخا9999", OptionAnalyticsKind.ContractAnalysis, OptionAnalyticsFailure.UnknownContract)),
            OptionAnalyticsTextComposer.Unavailable(new OptionScreenUnavailable(null, OptionScreenUnavailableReason.NoSnapshot)),
        ];

        foreach (var text in texts)
        {
            Assert.EndsWith("راهنما و آموزش اختیار معامله: " + GuideUrl, OptionGuideLine.Append(text, GuideUrl), StringComparison.Ordinal);
            Assert.Equal(text, OptionGuideLine.Append(text, string.Empty));
        }
    }

    [Fact]
    public void ModelName_IsSpelledWithAnEnDash_InTheComparisonNote()
    {
        Assert.Contains("بلک–شولز", OptionComparisonWording.TheoreticalNote, StringComparison.Ordinal);
        Assert.DoesNotContain("بلک‌شولز", OptionComparisonWording.TheoreticalNote, StringComparison.Ordinal);
    }

    private static TelegramAssistantResponseRenderer Renderer(string? guideUrl) =>
        new(new UnusedChartRenderer(), NullLogger<TelegramAssistantResponseRenderer>.Instance,
            optionAnswers: guideUrl is null ? null : MsOptions.Create(new OptionAnswersOptions { GuideUrl = guideUrl }));

    private static string Text(TelegramAssistantResponseRenderer renderer, AiQueryResponse response) =>
        string.Join("\n", renderer.Render(response, "fa-IR").Select(message => message.Text));

    private static AiQueryResponse Response(OptionComparison? comparison = null, OptionAnalytics? analytics = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.Unknown,
            null, null, null, null, null, "متن", false, null, null,
            Outcome: DialogueOutcome.Answered, ReplyLanguage: "fa", OptionComparison: comparison, OptionAnalytics: analytics);

    private static OptionAnalytics ScreenAnalytics() =>
        new(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Screen, Screen: new OptionScreenAnalysis(
            null, [], "open_interest", "descending", true, 20, 0, 0, [], Today, Now, Today, true, Now, Now, "bsm", 1));

    private sealed class UnusedChartRenderer : ITelegramMonthlyTrendChartRenderer
    {
        public TelegramAssistantMediaAttachment Render(MonthlyActivityTrendResponse trend) =>
            throw new InvalidOperationException("must not be called");
    }
}
