using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.ProductGuide;
using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Application.Telegram;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 186: the Sapio guide and the guide answer on the generic non-answer. The switch-off tests pin the owner's
/// requirement that no existing path changes.
/// </summary>
public sealed class ProductGuide186Tests
{
    private const string GuideUrl = "https://sapioai.ir/guide";
    private const string OptionsQuestion = "برای آپشن کدوم قسمت از ساپیو بایستی برم؟";

    private static readonly string Generic =
        "این پرسش را نمی‌توانم به‌صورت قابل اتکا پاسخ بدهم. می‌توانم نمادها را با معیارهای مالی فیلتر کنم، شاخص‌های یک نماد را نشان بدهم، روند فروش ماهانه را نمایش دهم یا تحلیل‌های ثبت‌شده را ارائه کنم.";

    // ---- The guide document ----

    [Fact]
    public void Content_SectionsHaveUniqueIdsAndOnlyKnownRoutes()
    {
        var sections = ProductGuideContent.Sections;

        Assert.Equal(sections.Count, sections.Select(section => section.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(sections.SelectMany(section => section.Places), place => Assert.True(ProductGuideRoutes.IsKnown(place.Path), place.Path));
        Assert.Throws<ArgumentException>(() => new ProductGuideSection("x", "عنوان", "خلاصه", [new("جای ناموجود", "/nowhere")], []));
    }

    [Fact]
    public void Content_EveryCatalogTopicHasAGuideSection()
    {
        var sectionTopics = ProductGuideContent.Sections.Select(section => section.CatalogTopicId).OfType<string>().ToHashSet();

        Assert.All(AskableQuestionCatalogContent.Topics, topic => Assert.Contains(topic.Id, sectionTopics));
    }

    [Fact]
    public void Images_PointToStepsAndToFilesTheWebAppServes()
    {
        var publicRoot = FindRepositoryFile("src/frontend/public");
        var telegram = ProductGuideContent.Sections.Single(section => section.Id == "telegram");

        Assert.Equal(new[] { 2, 3, 4, 5 }, telegram.Images.Select(image => image.Step));
        foreach (var image in ProductGuideContent.Sections.SelectMany(section => section.Images))
        {
            foreach (var path in new[] { image.Path, image.DarkPath }.OfType<string>())
                Assert.True(File.Exists(Path.Combine(publicRoot, path.TrimStart('/'))), $"No picture file for {path}.");
        }

        Assert.Throws<ArgumentException>(() => new ProductGuideImage(1, "/elsewhere/a.webp", "توضیح"));
        Assert.Throws<ArgumentException>(() => new ProductGuideImage(1, "/guide/../a.webp", "توضیح"));
        Assert.Throws<ArgumentException>(() => new ProductGuideImage(1, "/guide/a.webp", " "));
        Assert.Throws<ArgumentException>(() => new ProductGuideSection("x", "عنوان", "خلاصه", [], ["یک"],
            images: [new ProductGuideImage(2, "/guide/a.webp", "توضیح")]));
    }

    [Fact]
    public void Routes_AreRealFrontendRoutes()
    {
        var routes = FindRepositoryFile("src/frontend/src/routes");
        var files = Directory.GetFiles(routes, "*.tsx").Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.Ordinal);

        foreach (var path in ProductGuideRoutes.Known)
        {
            var segments = path.Trim('/').Split('/');
            // TanStack file routes: "/chat" is "_app.chat.tsx" or "chat.tsx"; "/m" is "m.index.tsx"; "/m/x" is "m.x.tsx".
            string[] candidates = segments.Length == 1
                ? [segments[0], $"_app.{segments[0]}", $"{segments[0]}.index"]
                : [string.Join('.', segments), $"_app.{string.Join('.', segments)}"];
            Assert.True(candidates.Any(files.Contains), $"No frontend route file for {path}.");
        }
    }

    [Fact]
    public void Read_HidesSectionsWhoseSwitchOrCatalogTopicIsOff()
    {
        var everythingOn = new ProductGuideDocument(
            AskableQuestionCatalog183Tests.CatalogWithEverythingOn(), new OptionPracticeOptions { Enabled = true }).Read();
        var practiceOff = new ProductGuideDocument(
            AskableQuestionCatalog183Tests.CatalogWithEverythingOn(), new OptionPracticeOptions { Enabled = false }).Read();
        var catalogOff = new ProductGuideDocument(
            AskableQuestionCatalog183Tests.Catalog(new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin))).Read();

        Assert.Contains(everythingOn.Sections, section => section.Id == "option-practice");
        Assert.Contains(everythingOn.Sections, section => section.Id == "options");
        Assert.DoesNotContain(practiceOff.Sections, section => section.Id == "option-practice");
        Assert.DoesNotContain(catalogOff.Sections, section => section.Id is "options" or "funds" or "shareholders" or "valuation");
        Assert.Contains(catalogOff.Sections, section => section.Id == "statements");
        Assert.Contains(catalogOff.Sections, section => section.Id == "guides");
        Assert.Contains("/options-guide", catalogOff.Paths);
    }

    [Fact]
    public void RenderForModel_HasTheSectionsPathsQuestionsAndNotSupportedList()
    {
        var guide = new ProductGuideDocument(
            AskableQuestionCatalog183Tests.CatalogWithEverythingOn(), new OptionPracticeOptions { Enabled = true }).Read();

        var text = ProductGuideDocument.RenderForModel(guide);

        Assert.Contains("تمرین اختیار معامله (/option-practice)", text);
        Assert.Contains("راهنما و آموزش اختیار معامله (/options-guide)", text);
        Assert.Contains("- اختیار خرید اخابر", text);
        Assert.Contains("## هنوز پشتیبانی نمی‌شود", text);
        Assert.Contains("تحلیل تکنیکال", text);
    }

    // ---- Eligibility (requirement 5, AC-3) ----

    [Fact]
    public void Composer_GenericText_IsTodaysFixedText()
    {
        Assert.Equal(Generic, ProductGuideReplyComposer.GenericUnsupported);
    }

    [Fact]
    public void Eligibility_EligibleTurn_HasNoReason()
    {
        Assert.Null(ProductGuideFallbackEligibility.IneligibleReason(Turn(), On()));
    }

    [Fact]
    public void Eligibility_EachExclusion_HasItsOwnReason()
    {
        Assert.Equal("disabled", Reason(Turn(), new ProductGuideOptions { Enabled = false }));
        Assert.Equal("outcome_not_unsupported", Reason(Turn() with { Outcome = DialogueOutcome.NoData }));
        Assert.Equal("fixed_availability_reply", Reason(Turn() with { ReasonCode = UnavailableTopicCatalog.TechnicalAnalysisReasonCode }));
        Assert.Equal("analysis_offer_attached", Reason(Turn() with { AnalysisOfferAttached = true }));
        Assert.Equal("report_discussion_turn", Reason(Turn() with { ReportDiscussionApplied = true }));
        Assert.Equal("reply_language_not_persian", Reason(Turn() with { ReplyLanguage = "en" }));
        Assert.Equal("structured_action", Reason(Turn(Request() with { SuggestedActionId = "a1" })));
        Assert.Equal("question_too_long", Reason(Turn(Request(new string('س', 301)))));
    }

    [Fact]
    public void Eligibility_UsesTheUsersOwnWords_WhenTheTurnRanOnARewrite()
    {
        var request = Request("rewritten text") with { OriginalUserMessage = OptionsQuestion };

        Assert.Equal(OptionsQuestion, ProductGuideFallbackEligibility.QuestionOf(request));
    }

    [Fact]
    public void GenericNonAnswer_OnlyTheExactGenericUnsupportedText()
    {
        Assert.True(ProductGuideFallbackEligibility.IsGenericNonAnswer(DialogueOutcome.Unsupported, Generic));
        Assert.False(ProductGuideFallbackEligibility.IsGenericNonAnswer(DialogueOutcome.NoData, Generic));
        Assert.False(ProductGuideFallbackEligibility.IsGenericNonAnswer(DialogueOutcome.Unsupported, Generic + "\n\nپیشنهاد تحلیل"));
        Assert.False(ProductGuideFallbackEligibility.IsGenericNonAnswer(DialogueOutcome.Unsupported, null));
    }

    // ---- The handler (AC-1, AC-2, AC-5, AC-7) ----

    [Fact]
    public async Task Handler_SwitchOff_MakesNoModelCallAndChangesNothing()
    {
        var model = new ScriptedModel(Reply(ProductGuideDisposition.Answered, "x"));
        var handler = Handler(model, new ProductGuideOptions { Enabled = false, GuideUrl = GuideUrl });

        var result = await handler.TryAnswerAsync(Turn(), CancellationToken.None);

        Assert.False(result.Replaced);
        Assert.Equal("disabled", result.Reason);
        Assert.Equal(0, model.Calls);
    }

    [Fact]
    public async Task Handler_OptionsQuestion_GetsTheModelAnswerAndTheGuideLink()
    {
        const string answer = "برای تمرین معامله «تمرین اختیار معامله» (/option-practice) را باز کنید. تحلیل قراردادها را در چت بپرسید؛ مثلاً «اختیار خرید اخابر».";
        var model = new ScriptedModel(Reply(ProductGuideDisposition.Answered, answer, "/option-practice"));

        var result = await Handler(model).TryAnswerAsync(Turn(Request(OptionsQuestion)), CancellationToken.None);

        Assert.True(result.Replaced);
        Assert.Equal($"{answer}\n\nراهنمای کامل ساپیو: {GuideUrl}", result.Text);
        Assert.Equal(OptionsQuestion, model.LastQuestion);
        Assert.Equal(ProductGuideDisposition.Answered, result.Disposition);
    }

    [Fact]
    public async Task Handler_NotAboutSapio_KeepsTheGenericTextAndAddsThePointer()
    {
        var model = new ScriptedModel(Reply(ProductGuideDisposition.NotAboutSapio, "می‌توانید بپرسید: «گیج‌های ارزش‌گذاری فولاد»."));

        var result = await Handler(model).TryAnswerAsync(Turn(), CancellationToken.None);

        Assert.Equal($"{Generic}\n\nمی‌توانید بپرسید: «گیج‌های ارزش‌گذاری فولاد».\n\nراهنمای کامل ساپیو: {GuideUrl}", result.Text);
    }

    [Fact]
    public async Task Handler_ModelFailure_GivesTodaysTextPlusTheLink()
    {
        var model = new ScriptedModel(new ProductGuideModelUnavailableException("timeout"));

        var result = await Handler(model).TryAnswerAsync(Turn(), CancellationToken.None);

        Assert.Equal($"{Generic}\n\nراهنمای کامل ساپیو: {GuideUrl}", result.Text);
        Assert.Equal("model_unavailable:timeout", result.Reason);
    }

    [Fact]
    public async Task Handler_WithoutAGuideAddress_AddsNoLinkLine()
    {
        var model = new ScriptedModel(new ProductGuideModelUnavailableException("timeout"));

        var result = await Handler(model, new ProductGuideOptions { Enabled = true }).TryAnswerAsync(Turn(), CancellationToken.None);

        Assert.Equal(Generic, result.Text);
    }

    [Fact]
    public async Task Handler_AboveTheDailyAllowance_MakesNoModelCall()
    {
        var model = new ScriptedModel(Reply(ProductGuideDisposition.Answered, "پاسخ"));
        var handler = Handler(model, new ProductGuideOptions { Enabled = true, GuideUrl = GuideUrl, DailyLimitPerUser = 20 });

        for (var i = 0; i < 20; i++)
            await handler.TryAnswerAsync(Turn(), CancellationToken.None);
        var twentyFirst = await handler.TryAnswerAsync(Turn(), CancellationToken.None);

        Assert.Equal(20, model.Calls);
        Assert.Equal("daily_limit", twentyFirst.Reason);
        Assert.Equal($"{Generic}\n\nراهنمای کامل ساپیو: {GuideUrl}", twentyFirst.Text);
    }

    [Fact]
    public void UsageCounter_StartsAgainOnANewTehranDay_AndKeepsUsersApart()
    {
        var time = new MovableTime(DateTimeOffset.Parse("2026-12-06T20:00:00Z")); // 23:30 Tehran
        var counter = new InMemoryProductGuideUsageCounter(time);

        Assert.True(counter.TryTake("a", 1));
        Assert.False(counter.TryTake("a", 1));
        Assert.True(counter.TryTake("b", 1));
        time.Now = DateTimeOffset.Parse("2026-12-06T20:31:00Z"); // 00:01 Tehran, next day
        Assert.True(counter.TryTake("a", 1));
        Assert.False(counter.TryTake("a", 0));
    }

    // ---- Model output validation (requirement 6, AC-5) ----

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"disposition":"Maybe","answer":"x","pagePaths":[]}""")]
    [InlineData("""{"disposition":"Answered","answer":"","pagePaths":[]}""")]
    [InlineData("""{"disposition":"Answered","answer":"صفحهٔ /nowhere را باز کنید","pagePaths":[]}""")]
    [InlineData("""{"disposition":"Answered","answer":"به https://example.com بروید","pagePaths":[]}""")]
    public void Parse_InvalidOutput_IsRejected(string json)
    {
        Assert.Throws<ProductGuideModelUnavailableException>(() => LlmProductGuideAnswerModel.Parse(json, KnownPaths()));
    }

    [Fact]
    public void Parse_DropsUnknownPagePaths_AndAllowsBotCommandsAndRatios()
    {
        var reply = LlmProductGuideAnswerModel.Parse(
            """{"disposition":"Answered","answer":"در تلگرام /help را بفرستید یا P/E را در /chat بپرسید.","pagePaths":["/chat","/nowhere","/chat"]}""",
            KnownPaths());

        Assert.Equal(["/chat"], reply.PagePaths);
        Assert.Equal(ProductGuideDisposition.Answered, reply.Disposition);
    }

    [Fact]
    public async Task Model_RunsOnItsOwnUsageKey_WithTheConfiguredCheapModel_AndNoWebSearch()
    {
        var execution = new RecordingExecution("""{"disposition":"Answered","answer":"در /chat بپرسید.","pagePaths":["/chat"]}""");
        var model = new LlmProductGuideAnswerModel(execution, new ProductGuideOptions { Model = "gpt-6-luna", ProviderKey = "OpenAI" });
        var guide = new ProductGuideDocument(AskableQuestionCatalog183Tests.CatalogWithEverythingOn()).Read();

        var reply = await model.AnswerAsync(OptionsQuestion, guide, Guid.NewGuid(), "corr-1", CancellationToken.None);

        Assert.Equal("در /chat بپرسید.", reply.Answer);
        Assert.Equal("corr-1:product-guide", execution.Request!.CorrelationId);
        Assert.Equal("corr-1:product-guide", execution.Selection!.CorrelationId);
        Assert.Equal("gpt-6-luna", execution.Request.ModelKeyOverride);
        Assert.Equal("OpenAI", execution.Selection.RequiredProviderKey);
        Assert.Null(execution.Request.WebSearch);
        Assert.False(execution.Selection.RequiredCapabilities.HasFlag(AiModelCapability.WebSearch));
        Assert.Contains(OptionsQuestion, execution.Request.Messages.Last().Content);
    }

    [Fact]
    public async Task Model_ProviderFailure_BecomesUnavailable()
    {
        var execution = new RecordingExecution(new AiModelProviderException(AiExecutionStatus.Failed, "boom", "boom"));
        var model = new LlmProductGuideAnswerModel(execution, new ProductGuideOptions());
        var guide = new ProductGuideDocument(AskableQuestionCatalog183Tests.CatalogWithEverythingOn()).Read();

        await Assert.ThrowsAsync<ProductGuideModelUnavailableException>(
            () => model.AnswerAsync("x", guide, Guid.NewGuid(), "c", CancellationToken.None));
    }

    // ---- Options and Telegram (requirement 4, AC-10) ----

    [Fact]
    public void Options_GuideUrlMustBeAbsoluteHttps()
    {
        new ProductGuideOptions { GuideUrl = GuideUrl }.Validate();
        Assert.Throws<InvalidOperationException>(() => new ProductGuideOptions { GuideUrl = "/guide" }.Validate());
        Assert.Throws<InvalidOperationException>(() => new ProductGuideOptions { GuideUrl = "http://sapioai.ir/guide" }.Validate());
        Assert.False(new ProductGuideOptions().Enabled);
    }

    [Fact]
    public void TelegramHelp_HasTheGuideLine_OnlyWhenAnAddressIsSet()
    {
        var view = AskableQuestionCatalog183Tests.CatalogWithEverythingOn().Read();

        var withAddress = TelegramAskableQuestionMessages.Catalog(view, linked: true, GuideUrl);
        var without = TelegramAskableQuestionMessages.Catalog(view, linked: true);

        Assert.EndsWith($"\n\nراهنمای کامل ساپیو: {GuideUrl}", withAddress.Text);
        Assert.DoesNotContain("راهنمای کامل", without.Text);
        Assert.Equal(TelegramAskableQuestionMessages.Catalog(view, linked: true, guideUrl: null).Text, without.Text);
    }

    // ---- helpers ----

    private static ProductGuideOptions On() => new() { Enabled = true, GuideUrl = GuideUrl };

    private static string? Reason(ProductGuideFallbackRequest turn, ProductGuideOptions? options = null) =>
        ProductGuideFallbackEligibility.IneligibleReason(turn, options ?? On());

    private static AiQueryRequest Request(string message = "چطور اشتراک بخرم؟") =>
        new(message, Guid.NewGuid(), Guid.NewGuid(), "corr", UserId: Guid.Parse("11111111-1111-1111-1111-111111111111"));

    private static ProductGuideFallbackRequest Turn(AiQueryRequest? request = null) =>
        new(request ?? Request(), DialogueOutcome.Unsupported, DialogueOutcomeReasonCodes.CapabilityNotRecognized, "fa",
            ReportDiscussionApplied: false, AnalysisOfferAttached: false);

    private static ProductGuideModelReply Reply(ProductGuideDisposition disposition, string answer, params string[] paths) =>
        new(disposition, answer, paths);

    private static ProductGuideFallbackHandler Handler(ScriptedModel model, ProductGuideOptions? options = null) =>
        new(options ?? On(),
            new ProductGuideDocument(AskableQuestionCatalog183Tests.CatalogWithEverythingOn()),
            model,
            new InMemoryProductGuideUsageCounter());

    private static IReadOnlySet<string> KnownPaths() => new HashSet<string>(["/chat", "/option-practice"], StringComparer.Ordinal);

    private static string FindRepositoryFile(string relative)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, relative);
            if (Directory.Exists(candidate)) return candidate;
        }
        throw new DirectoryNotFoundException(relative);
    }

    private sealed class ScriptedModel : IProductGuideAnswerModel
    {
        private readonly ProductGuideModelReply? reply;
        private readonly Exception? failure;

        public ScriptedModel(ProductGuideModelReply reply) => this.reply = reply;
        public ScriptedModel(Exception failure) => this.failure = failure;

        public int Calls { get; private set; }
        public string? LastQuestion { get; private set; }

        public Task<ProductGuideModelReply> AnswerAsync(
            string question, ProductGuideView guide, Guid tenantId, string correlationId, CancellationToken cancellationToken)
        {
            Calls++;
            LastQuestion = question;
            return failure is not null ? Task.FromException<ProductGuideModelReply>(failure) : Task.FromResult(reply!);
        }
    }

    private sealed class RecordingExecution : IAiModelExecutionService
    {
        private readonly string? json;
        private readonly Exception? failure;

        public RecordingExecution(string json) => this.json = json;
        public RecordingExecution(Exception failure) => this.failure = failure;

        public AiModelSelectionRequest? Selection { get; private set; }
        public AiModelRequest? Request { get; private set; }

        public Task<AiModelResult> ExecuteAsync(AiModelSelectionRequest selection, AiModelRequest request, CancellationToken cancellationToken)
        {
            Selection = selection;
            Request = request;
            if (failure is not null) return Task.FromException<AiModelResult>(failure);
            return Task.FromResult(new AiModelResult(
                null, json, [],
                new AiExecutionUsageFacts(request.CorrelationId, "OpenAI", "gpt-6-luna", AiExecutionStatus.Completed, TimeSpan.FromMilliseconds(5), 1)));
        }
    }

    private sealed class MovableTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
