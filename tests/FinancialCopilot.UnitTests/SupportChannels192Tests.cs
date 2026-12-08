using FinancialCopilot.Application.AI.ProductGuide;
using FinancialCopilot.Application.Telegram;
using Xunit;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 192: Sapio's official support channels in the guide text and the Telegram catalog answer.</summary>
public sealed class SupportChannels192Tests
{
    [Fact]
    public void Channels_ArePinned_SameAsTheWebModule()
    {
        // src/frontend/src/lib/support/channels.ts holds the same handles; change both together.
        Assert.Equal("@SapioAI_Support", SupportChannels.TelegramHandle);
        Assert.Equal("https://t.me/SapioAI_Support", SupportChannels.TelegramUrl);
        Assert.Equal("@sapioai.ir", SupportChannels.InstagramHandle);
        Assert.Equal("https://ig.me/m/sapioai.ir", SupportChannels.InstagramDirectUrl);
        Assert.Equal("/support", SupportChannels.PagePath);
    }

    [Fact]
    public void GuideSupportSection_LinksTheSupportPage_AndNamesBothHandles()
    {
        var section = Assert.Single(ProductGuideContent.Sections, item => item.Id == "support");

        Assert.Contains(section.Places, place => place.Path == "/support");
        Assert.True(ProductGuideRoutes.IsKnown("/support"));
        var steps = string.Join("\n", section.Steps);
        Assert.Contains("@SapioAI_Support", steps);
        Assert.Contains("@sapioai.ir", steps);
    }

    [Fact]
    public void GuideDocumentForTheModel_NamesTheChannels()
    {
        var guide = new ProductGuideDocument(AskableQuestionCatalog183Tests.CatalogWithEverythingOn()).Read();
        var text = ProductGuideDocument.RenderForModel(guide);

        Assert.Contains("@SapioAI_Support", text);
        Assert.Contains("@sapioai.ir", text);
        Assert.Contains("(/support)", text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TelegramCatalog_HasTheSupportLine_BeforeTheGuideLine(bool linked)
    {
        var view = AskableQuestionCatalog183Tests.CatalogWithEverythingOn().Read();

        var withGuide = TelegramAskableQuestionMessages.Catalog(view, linked, "https://sapioai.ir/guide").Text;
        var withoutGuide = TelegramAskableQuestionMessages.Catalog(view, linked).Text;

        Assert.EndsWith($"\n\n{SupportChannels.TelegramLine}", withoutGuide);
        Assert.Contains($"\n\n{SupportChannels.TelegramLine}\n\nراهنمای کامل ساپیو:", withGuide);
    }
}
