using FinancialCopilot.Application.AI.ProductGuide;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.Authentication.TelegramMiniApp;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 202: the Bale guide sections follow the Bale switches; Telegram points at «اتصال به پیام‌رسان‌ها».</summary>
public sealed class ProductGuideBale202Tests
{
    private static string[] SectionIds(MessengerAvailability? messengers, TelegramMiniAppPolicy? baleMiniApp) =>
        new ProductGuideDocument(
                AskableQuestionCatalog183Tests.CatalogWithEverythingOn(),
                messengers: messengers,
                baleMiniApp: baleMiniApp)
            .Read().Sections.Select(section => section.Id).ToArray();

    [Fact]
    public void Bale_sections_are_listed_only_while_their_switches_are_on()
    {
        Assert.DoesNotContain("bale", SectionIds(null, null));
        Assert.DoesNotContain("bale-mini-app", SectionIds(new MessengerAvailability(false), new TelegramMiniAppPolicy(false)));

        var baleOn = SectionIds(new MessengerAvailability(true), new TelegramMiniAppPolicy(false));
        Assert.Contains("bale", baleOn);
        Assert.DoesNotContain("bale-mini-app", baleOn);

        Assert.Contains("bale-mini-app", SectionIds(new MessengerAvailability(true), new TelegramMiniAppPolicy(true)));
    }

    [Fact]
    public void Telegram_and_bale_sections_point_at_the_messengers_page()
    {
        var sections = ProductGuideContent.Sections.Where(section => section.Id is "telegram" or "bale").ToArray();

        Assert.Equal(2, sections.Length);
        Assert.All(sections, section => Assert.Contains(section.Places, place => place.Path == "/messengers"));
        Assert.Contains(sections[1].Steps, step => step.Contains("@SapioBot", StringComparison.Ordinal));
    }
}
