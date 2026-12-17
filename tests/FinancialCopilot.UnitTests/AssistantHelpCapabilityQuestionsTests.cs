using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Infrastructure.Authentication;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 121 change «capability-questions»: "what can I ask" wordings get the whole question list. Strings are
/// literals on purpose: the wordings are checked against the grammar, not derived from it.
/// </summary>
public sealed class AssistantHelpCapabilityQuestionsTests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());

    public static TheoryData<string> CapabilityQuestions() => new()
    {
        // The owner's wordings (2026-12-16).
        "چی بپرسم", "چه بپرسم؟", "چی بلدی", "چی بلدی؟", "به چه پرسشهایی پاسخ میدی", "به چه پرسش‌هایی پاسخ می‌دی؟",
        // Asking.
        "چی بپرسم؟", "چه چیزی بپرسم؟", "من چی بپرسم", "خب من چی بپرسم؟", "سلام، چه بپرسم؟", "سلام وقت بخیر چی بپرسم",
        "ازت چی بپرسم؟", "چی ازت بپرسم؟", "از تو چه چیزی می‌تونم بپرسم؟", "از ساپیو چی میشه پرسید؟", "چی میشه ازت پرسید؟",
        "چه سوالاتی میتونم بپرسم", "چه سؤال‌هایی می‌تونم ازت بپرسم؟", "چه سئوالی بپرسم؟", "چه سوالاتی را میتوانم بپرسم؟",
        "چه پرسشی بپرسم", "چه پرسش‌هایی می‌توانم بپرسم؟", "درباره‌ی چی می‌تونم بپرسم؟", "در مورد چی می‌شه سوال کرد؟",
        "در مورد چه موضوعاتی میتونم بپرسم", "راجب چی میتونم بپرسم", "کدوم سوالا رو میتونم بپرسم؟", "کدام پرسش‌ها را می‌توانم بپرسم؟",
        "دقیقا چی باید بپرسم؟", "پس چی بپرسم", "باشه، چی بپرسم؟", "لطفاً بگو چی بپرسم",
        // Answering.
        "به چه سوالاتی جواب میدی؟", "به چه سوالایی جواب میدی", "به چه سوال‌هایی پاسخ می‌دهی؟", "به چه پرسش‌هایی پاسخ می‌دهید؟",
        "به چه سوالاتی می‌تونی جواب بدی؟", "به چه پرسش‌هایی می‌توانی پاسخ بدهی؟", "چه سوالاتی رو جواب میدی؟",
        "ساپیو به چه سوالاتی جواب میده؟", "ساپیو به چه پرسش‌هایی پاسخ می‌دهد؟", "الان به چه پرسش‌هایی پاسخ می‌دهم؟",
        "به چه سوالایی پاسخ داده میشه",
        // Knowing and doing.
        "چه کارهایی بلدی؟", "چیا بلدی؟", "دیگه چی بلدی؟", "چی میدونی؟", "چیکار میتونی بکنی؟", "تو چکاری میتونی انجام بدی؟",
        "چه کاری از دستت برمیاد؟", "چه کمکی میتونی بکنی؟", "چه کمکی ازت برمیاد", "چه کارهایی انجام میدی؟",
        "چه تحلیل‌هایی انجام میدی؟", "چه گزارش‌هایی داری؟", "چه اطلاعاتی داری؟", "چه امکاناتی داری؟", "چه قابلیت‌هایی داری؟",
        "چه خدماتی ارائه می‌دی؟", "چه زمینه‌هایی پشتیبانی می‌کنی؟", "ساپیو چه کارهایی بلده؟", "دستیار چی بلده؟",
        // Lists and the app's own texts.
        "پرسش‌هایی که الان پاسخ می‌دهم", "فهرست پرسش‌ها", "لیست سوالات", "همهٔ پرسش‌ها", "همه‌ی پرسش‌ها", "نمونه سوال", "سوالات نمونه",
        "مثال بزن", "راهنما", "help", "what can i ask?", "What can you do?"
    };

    public static TheoryData<string> RealQuestions() => new()
    {
        // Market words are never in the grammar.
        "چه سهمی بخرم؟", "چه سهمی بخرم", "کدوم صندوق جواب میده؟", "کدام صندوق‌ها فولاد دارند؟", "چه سهمی سه‌سبز است؟",
        "کدوم سهم داره رشد میکنه", "چه سهامی مثبت بودند", "امروز چه سهامی مثبت بودند", "چه نمادی بخرم",
        "کدام سهم‌ها سه‌سبزند؟", "بهترین سهم گروه دارو", "چه صندوقی بخرم؟", "کدوم شرکت سود میده؟",
        // A symbol or other words beside a help phrase.
        "چی بپرسم درباره فولاد", "درباره فولاد چی میدونی؟", "فولاد چی داره؟", "فملی چی بلده", "چی بپرسم که فولاد رو بفهمم",
        "از وبملت چی میدونی", "فولاد چطوره", "سلام فولاد چطوره", "سلام، کگل چطور است؟",
        // F186 where-questions keep the guide answer.
        "اختیار معامله کجاست؟", "تحلیل تکنیکال را از کجا پیدا کنم؟", "برای آپشن کدوم قسمت ساپیو برم؟",
        // Real questions from the 2026-12-10 answer-gaps list.
        "دزهراوی را تحلیل کن", "تحلیل جامع فولاد", "نظرت درباره غمایه چیست", "وضعیت سهام دارویی", "طلا گرون میشه؟",
        "سهام با P/E زیر ۵", "۱۰ سهم زیر قیمت تعادلی", "گیج تعادلی منجیل", "مقایسه نوری و شگویا", "سطوح نوسان",
        "گزارش عملکرد ماهانه فباهنر", "پوشش ریسک دبالک", "روند فروش ماهانه کگهر را تفسیر کن",
        // Other short sentences that share words with the grammar.
        "چه خبر؟", "چی شده؟", "چه کار کنم؟", "چی کار کنم", "چرا جواب نمیدی", "جواب بده", "پاسخ بده", "چی گفتی؟",
        "چه سوالی پرسیدم؟", "بازار چی میشه؟", "قیمت دلار چند است", "کگل", "خب"
    };

    [Theory]
    [MemberData(nameof(CapabilityQuestions))]
    public void Classify_CapabilityWording_IsCapabilityQuestion(string message) =>
        Assert.Equal(AssistantHelpIntent.CapabilityQuestion, AssistantHelpIntentRules.Classify(message));

    [Theory]
    [MemberData(nameof(RealQuestions))]
    public void Classify_RealQuestion_IsNone(string message) =>
        Assert.Equal(AssistantHelpIntent.None, AssistantHelpIntentRules.Classify(message));

    [Fact]
    public void Corpus_HasTheApprovedSize()
    {
        Assert.True(((IEnumerable<object[]>)CapabilityQuestions()).Count() >= 60);
        Assert.True(((IEnumerable<object[]>)RealQuestions()).Count() >= 40);
    }

    [Theory]
    [InlineData("سلام", AssistantHelpIntent.Greeting)]
    [InlineData("سلام وقت بخیر", AssistantHelpIntent.Greeting)]
    [InlineData("hello", AssistantHelpIntent.Greeting)]
    [InlineData("کی هستی؟", AssistantHelpIntent.Introduction)]
    [InlineData("تو چی هستی", AssistantHelpIntent.Introduction)]
    [InlineData("خودت را معرفی کن", AssistantHelpIntent.Introduction)]
    [InlineData("سلام، خودت را معرفی کن و بگو چه کارهایی بلدی؟", AssistantHelpIntent.Introduction)]
    [InlineData("who are you", AssistantHelpIntent.Introduction)]
    [InlineData("چیکار میکنی", AssistantHelpIntent.CapabilityQuestion)]
    [InlineData("what can you do", AssistantHelpIntent.CapabilityQuestion)]
    public void Classify_KeepsGreetingAndIntroduction(string message, AssistantHelpIntent expected) =>
        Assert.Equal(expected, AssistantHelpIntentRules.Classify(message));

    [Fact]
    public void Classify_LongMessage_IsNone() =>
        Assert.Equal(AssistantHelpIntent.None, AssistantHelpIntentRules.Classify("چی بپرسم " + new string('!', 80)));

    // ---- Reply ----

    private static AssistantHelpReplyComposer EverythingOn() => new(AskableQuestionCatalog183Tests.CatalogWithEverythingOn(), Registry);

    [Fact]
    public void Composer_CapabilityQuestion_ListsEveryVisibleQuestionByTopic()
    {
        var catalog = AskableQuestionCatalog183Tests.CatalogWithEverythingOn().Read();
        var reply = EverythingOn().Compose("fa", AssistantHelpIntent.CapabilityQuestion);
        var lines = reply.Text.Split('\n');

        Assert.Equal(
            $"الان به {AskableQuestionRules.PersianDigits(catalog.QuestionCount)} پرسش در {AskableQuestionRules.PersianDigits(catalog.TopicCount)} موضوع پاسخ می‌دهم:",
            lines[0]);
        foreach (var topic in catalog.Topics)
            Assert.Contains(lines, line => line.StartsWith(topic.Topic.Title, StringComparison.Ordinal));
        Assert.Equal(catalog.QuestionCount, lines.Count(line => line.StartsWith("• ", StringComparison.Ordinal)));
        Assert.Contains("• کدام صندوق‌ها «نماد» دارند؟", lines);
        Assert.Contains("• پرتفوی «صندوق»", lines);
        Assert.Contains("صندوق‌ها", lines);
        Assert.DoesNotContain("صندوق‌ها (آزمایشی)", lines);
        Assert.DoesNotContain("{slot}", reply.Text);
        Assert.Equal("برای پرسیدن، روی یکی از نمونه‌ها بزنید یا نام نماد را جای «نماد» بنویسید.", lines[^1]);
    }

    [Fact]
    public void Composer_CapabilityQuestion_OpensTheCatalogFirstThenOneSamplePerTopic()
    {
        var reply = EverythingOn().Compose("fa", AssistantHelpIntent.CapabilityQuestion);
        var greeting = EverythingOn().Compose("fa");

        var first = reply.Actions.First();
        Assert.Equal(AssistantHelpReplyComposer.OpenCatalogActionId, first.Id);
        Assert.Equal(SuggestedActionKind.OpenQuestionCatalog, first.Kind);
        Assert.Equal("همهٔ پرسش‌ها", first.LocalizedLabel);
        Assert.Equal(greeting.Actions.Select(action => action.Id), reply.Actions.Skip(1).Select(action => action.Id));
    }

    [Fact]
    public void Composer_SwitchedOffTopic_IsNotListed()
    {
        var reply = new AssistantHelpReplyComposer(
                AskableQuestionCatalog183Tests.Catalog(new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin)), Registry)
            .Compose("fa", AssistantHelpIntent.CapabilityQuestion);

        Assert.DoesNotContain("تحلیل تکنیکال", reply.Text);
        Assert.DoesNotContain("صندوق‌ها", reply.Text);
        Assert.Contains("صورت‌های مالی", reply.Text);
    }

    [Theory]
    [InlineData(AssistantHelpIntent.Greeting)]
    [InlineData(AssistantHelpIntent.Introduction)]
    public void Composer_GreetingAndIntroduction_KeepTodaysReply(AssistantHelpIntent intent)
    {
        var expected = EverythingOn().Compose("fa");
        var actual = EverythingOn().Compose("fa", intent);

        Assert.Equal(expected.Text, actual.Text);
        Assert.Equal(expected.Actions.Select(action => action.Id), actual.Actions.Select(action => action.Id));
    }

    [Fact]
    public void Composer_English_KeepsTodaysReply() =>
        Assert.Equal(EverythingOn().Compose("en").Text, EverythingOn().Compose("en", AssistantHelpIntent.CapabilityQuestion).Text);

    [Fact]
    public async Task Executor_AnswersTheCapabilityQuestionWithTheList()
    {
        var frame = new ValidatedQueryFrame(
            AssistantHelpCapability.Code, Registry.Version, [], AssistantHelpIntentRules.BuildInterpretation("چه بپرسم؟", Registry.Version));

        var result = await new AssistantHelpCapabilityExecutor(EverythingOn()).ExecuteAsync(
            frame, new QueryExecutionContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "test", "fa"), CancellationToken.None);

        Assert.Equal(DialogueOutcomeReasonCodes.AssistantHelp, result.ReasonCode);
        Assert.Equal(EverythingOn().Compose("fa", AssistantHelpIntent.CapabilityQuestion).Text, result.Payload);
    }

    // ---- Telegram and Bale ----

    [Fact]
    public void TelegramRenderer_SkipsTheCatalogActionAndFitsOneMessage()
    {
        var reply = EverythingOn().Compose("fa", AssistantHelpIntent.CapabilityQuestion);
        var response = new AiQueryResponse(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.Unknown,
            null, null, null, null, null, reply.Text, false, null, null,
            Outcome: DialogueOutcome.Answered, OutcomeReasonCode: AssistantHelpCapability.Code, ReplyLanguage: "fa",
            SuggestedActions: reply.Actions);

        var messages = new TelegramAssistantResponseRenderer(new UnusedChartRenderer(), NullLogger<TelegramAssistantResponseRenderer>.Instance)
            .Render(response, "fa-IR");

        var message = Assert.Single(messages);
        Assert.DoesNotContain("همهٔ پرسش‌ها", message.Text);
        // Change «messenger-suggestion-buttons»: suggestions are buttons; the catalog action is not one of them.
        Assert.DoesNotContain("پیشنهادها", message.Text);
        Assert.NotEmpty(message.Actions!);
        Assert.DoesNotContain(message.Actions!, action => action.Text.Contains("همهٔ پرسش‌ها"));
        Assert.True(message.Text.Length <= 4096);
    }

    private sealed class UnusedChartRenderer : ITelegramMonthlyTrendChartRenderer
    {
        public TelegramAssistantMediaAttachment Render(MonthlyActivityTrendResponse trend) =>
            throw new InvalidOperationException("must not be called");
    }
}
