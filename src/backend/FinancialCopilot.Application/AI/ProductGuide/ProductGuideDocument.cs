using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.Authentication.TelegramMiniApp;
using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Application.Scanner;

namespace FinancialCopilot.Application.AI.ProductGuide;

/// <summary>
/// Feature 186: the Sapio guide for a moment in time, built in memory from the hand-written sections and the Feature
/// 183 catalog. Reads no data and calls nothing. A section is listed only while its switch is on and, when it belongs
/// to a catalog topic, while that topic lists at least one question.
/// </summary>
public sealed class ProductGuideDocument : IProductGuideDocument
{
    private readonly IReadOnlyList<ProductGuideSection> sections;
    private readonly IAskableQuestionCatalog catalog;
    private readonly OptionPracticeOptions? optionPractice;
    private readonly TelegramMiniAppPolicy? telegramMiniApp;
    private readonly MessengerAvailability? messengers;
    private readonly TelegramMiniAppPolicy? baleMiniApp;
    private readonly ChatScreenerOptions? chatScreener;

    public ProductGuideDocument(
        IAskableQuestionCatalog catalog,
        OptionPracticeOptions? optionPractice = null,
        TelegramMiniAppPolicy? telegramMiniApp = null,
        MessengerAvailability? messengers = null,
        TelegramMiniAppPolicy? baleMiniApp = null,
        ChatScreenerOptions? chatScreener = null)
        : this(ProductGuideContent.Sections, catalog, optionPractice, telegramMiniApp, messengers, baleMiniApp, chatScreener)
    {
    }

    /// <summary>For tests: a guide over other sections.</summary>
    public ProductGuideDocument(
        IReadOnlyList<ProductGuideSection> sections,
        IAskableQuestionCatalog catalog,
        OptionPracticeOptions? optionPractice = null,
        TelegramMiniAppPolicy? telegramMiniApp = null,
        MessengerAvailability? messengers = null,
        TelegramMiniAppPolicy? baleMiniApp = null,
        ChatScreenerOptions? chatScreener = null)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var section in sections)
        {
            if (!ids.Add(section.Id))
                throw new InvalidOperationException($"Duplicate guide section '{section.Id}'.");
        }

        this.sections = sections;
        this.catalog = catalog;
        this.optionPractice = optionPractice;
        this.telegramMiniApp = telegramMiniApp;
        this.messengers = messengers;
        this.baleMiniApp = baleMiniApp;
        this.chatScreener = chatScreener;
    }

    public ProductGuideView Read()
    {
        var questions = catalog.Read();
        var listed = sections
            .Where(section => IsSwitchedOn(section.Gate))
            .Where(section => section.CatalogTopicId is null || questions.FindTopic(section.CatalogTopicId) is not null)
            .ToArray();
        return new ProductGuideView(ProductGuideContent.Version, ProductGuideContent.Intro, listed, questions,
            ProductGuideContent.NotSupported);
    }

    private bool IsSwitchedOn(ProductGuideSectionGate gate) => gate switch
    {
        ProductGuideSectionGate.OptionPractice => optionPractice?.Enabled == true,
        ProductGuideSectionGate.TelegramMiniApp => telegramMiniApp?.Enabled == true,
        ProductGuideSectionGate.Bale => messengers?.BaleEnabled == true,
        ProductGuideSectionGate.BaleMiniApp => baleMiniApp?.Enabled == true,
        ProductGuideSectionGate.MarketScreen => chatScreener?.ExpressionsEnabled == true,
        _ => true
    };

    /// <summary>
    /// The compact text the guide answer model reads (requirement 6). Paths are written as they are so the model can
    /// name them back; nothing user-specific is included.
    /// </summary>
    public static string RenderForModel(ProductGuideView guide)
    {
        var text = new StringBuilder();
        text.AppendLine($"# {ProductGuideContent.Title} (نسخهٔ {guide.Version})");
        text.AppendLine(guide.Intro);
        foreach (var section in guide.Sections)
        {
            text.AppendLine();
            text.AppendLine($"## {section.Title}");
            text.AppendLine(section.Summary);
            text.AppendLine("کجا: " + string.Join("، ", section.Places.Select(place => $"{place.Label} ({place.Path})")));
            if (section.Audience == ProductGuideAudience.Public)
                text.AppendLine("بدون ورود هم باز می‌شود.");
            foreach (var step in section.Steps)
                text.AppendLine($"- {step}");
            if (section.CatalogTopicId is { } topicId && guide.Catalog.FindTopic(topicId) is { } topic)
            {
                text.AppendLine("نمونه پرسش‌ها در چت:");
                foreach (var question in topic.Questions)
                    text.AppendLine($"- {question.Question.AskExample()}");
            }
            else
            {
                foreach (var example in section.Examples)
                    text.AppendLine($"- نمونه: {example}");
            }
            foreach (var item in section.NotSupported)
                text.AppendLine($"- پشتیبانی نمی‌شود: {item}");
        }

        text.AppendLine();
        text.AppendLine("## هنوز پشتیبانی نمی‌شود");
        foreach (var item in guide.NotSupported)
            text.AppendLine($"- {item}");
        return text.ToString();
    }
}
