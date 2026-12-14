using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.AI.HelpAssistant.TelegramSupport;
using FinancialCopilot.Application.AI.ProductGuide;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Help assistant change purchase-guidance: buying is sent to TahlilApp's Sapio plans page (not «پروفایل حساب»), the
/// plans are named, and that page is the one outside address the helper may link.
/// </summary>
public sealed class HelpPurchaseGuidanceTests
{
    private static HelpCorpusView RealCorpus() =>
        new ProductGuideHelpCorpus(
            new ProductGuideDocument(AskableQuestionCatalog183Tests.CatalogWithEverythingOn()),
            [FrontendGuidesHelpCorpusPart.Load()]).Read();

    [Fact]
    public void CreditSection_SendsBuyersToTahlilAppPlans_AndNamesEveryPlan()
    {
        var credit = ProductGuideContent.Sections.Single(section => section.Id == "credit");

        Assert.Equal(TahlilAppPurchase.PlansUrl, credit.Places[0].Path);
        Assert.Contains(credit.Steps, step => step.Contains("tahlilapp.com/sapio", StringComparison.Ordinal));
        Assert.Contains(credit.Steps, step => step.Contains("«پلن‌ها و قیمت»", StringComparison.Ordinal));
        Assert.Contains(credit.Steps, step => step.Contains("با همان حساب تحلیل‌اپ وارد ساپیو شوید", StringComparison.Ordinal));
        Assert.DoesNotContain(credit.Steps, step => step.Contains("اشتراک و خریدها در «پروفایل حساب» هستند", StringComparison.Ordinal));
        foreach (var plan in TahlilAppPurchase.Plans)
            Assert.Contains(credit.Steps, step => step.Contains($"{plan.Name}: {plan.Price}", StringComparison.Ordinal));
    }

    [Fact]
    public void Corpus_KnowsThePlansPage_ButStillNoOtherOutsideAddress()
    {
        var corpus = RealCorpus();

        Assert.True(corpus.IsKnownRoute(TahlilAppPurchase.PlansUrl));
        Assert.Equal(TahlilAppPurchase.PlansLabel, corpus.RouteLabels[TahlilAppPurchase.PlansUrl]);
        Assert.Contains($"{TahlilAppPurchase.PlansLabel} ({TahlilAppPurchase.PlansUrl})", corpus.Text, StringComparison.Ordinal);
        Assert.False(ProductGuideRoutes.IsKnown("https://tahlilapp.com/"));
        Assert.Contains(TahlilAppPurchase.PlansUrl, HelpAssistantPrompt.SystemPrompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_KeepsThePlansLink_AndRejectsOtherAddresses()
    {
        var corpus = RealCorpus();

        var answer = HelpAssistantPrompt.Parse(
            $$"""{"disposition":"Answered","answer":"از صفحهٔ ساپیو در تحلیل‌اپ ({{TahlilAppPurchase.PlansUrl}}) پلن را انتخاب کنید.","pagePaths":["{{TahlilAppPurchase.PlansUrl}}","/profile","https://evil.example"]}""",
            corpus);
        Assert.Equal([TahlilAppPurchase.PlansUrl, "/profile"], answer.PagePaths);

        var other = Assert.Throws<HelpOutputException>(() => HelpAssistantPrompt.Parse(
            $$"""{"disposition":"Answered","answer":"{{TahlilAppPurchase.PlansUrl}} یا https://evil.example","pagePaths":[]}""",
            corpus));
        Assert.Equal("address_in_answer", other.Reason);
    }

    [Fact]
    public void FixedAnswer_ForBuyingCredit_GivesTheSteps_AndLinksThePlansFirst()
    {
        var buy = HelpFixedAnswers.All.Single(answer => answer.Question.Contains("از کجا اعتبار بخرم", StringComparison.Ordinal));

        Assert.Equal(TahlilAppPurchase.PlansUrl, buy.PagePaths[0]);
        Assert.Contains("tahlilapp.com/sapio", buy.Answer, StringComparison.Ordinal);
        Assert.Contains("«پلن‌ها و قیمت»", buy.Answer, StringComparison.Ordinal);
        Assert.Contains("Max", buy.Answer, StringComparison.Ordinal);
        Assert.DoesNotContain("http", buy.Answer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TelegramRenderer_LinksThePlansPageAsItIs()
    {
        var corpus = RealCorpus();

        var part = Assert.Single(TelegramHelpAnswerRenderer.Render(
            "پلن را در تحلیل‌اپ بخرید.",
            [new HelpLink(TahlilAppPurchase.PlansLabel, TahlilAppPurchase.PlansUrl), new HelpLink("پروفایل حساب", "/profile")],
            corpus.IsKnownRoute,
            "https://sapioai.ir"));

        Assert.Contains($"<a href=\"{TahlilAppPurchase.PlansUrl}\">{TahlilAppPurchase.PlansLabel}</a>", part.Text, StringComparison.Ordinal);
        Assert.Contains("<a href=\"https://sapioai.ir/profile\">", part.Text, StringComparison.Ordinal);
    }
}
