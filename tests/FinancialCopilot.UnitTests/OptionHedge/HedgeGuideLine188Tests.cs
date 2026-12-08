using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.ProductGuide;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// Feature 188 change hedge-guide: the «راهنمای پوشش ریسک» line of the hedge texts (on the options guide's site, at
/// `#answer`, OQ-441) and the page in the Sapio guide (AC-3).
/// </summary>
public sealed class HedgeGuideLine188Tests
{
    [Fact]
    public void HedgeLine_PointsToTheAnswerSection_OnTheOptionsGuideSite()
    {
        Assert.Equal(
            "راهنمای پوشش ریسک: https://sapioai.ir/hedge-guide#answer",
            OptionGuideLine.HedgeLine("https://sapioai.ir/options-guide"));
        Assert.Equal(
            "متن\n\nراهنمای پوشش ریسک: https://sapioai.ir/hedge-guide#answer",
            OptionGuideLine.AppendHedge("متن\n", "https://sapioai.ir/options-guide"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("http://sapioai.ir/options-guide")]
    [InlineData("options-guide")]
    public void HedgeLine_WithoutAValidAddress_LeavesTheTextUnchanged(string? url)
    {
        const string text = "متن پاسخ";
        Assert.Null(OptionGuideLine.HedgeLine(url));
        Assert.Same(text, OptionGuideLine.AppendHedge(text, url));
    }

    [Fact]
    public void ProductGuide_KnowsTheHedgeGuide_AndListsItInTheHedgeSection()
    {
        Assert.True(ProductGuideRoutes.IsKnown("/hedge-guide"));
        var hedge = ProductGuideContent.Sections.Single(section => section.Id == "hedge");
        Assert.Contains(hedge.Places, place => place.Path == "/hedge-guide" && place.Label == "راهنمای پوشش ریسک");
    }
}
