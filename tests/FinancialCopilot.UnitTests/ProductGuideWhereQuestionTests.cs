using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.ProductGuide;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 186 change «free-non-answers-and-where-questions» (R2, R3): a «… کجاست؟» question without a symbol may get
/// the guide answer over a clarification or fixed text, and keeps its own reply on every path but an answer about Sapio.
/// </summary>
public sealed class ProductGuideWhereQuestionTests
{
    private const string GuideUrl = "https://sapioai.ir/guide";
    private const string TechnicalQuestion = "تحلیل تکنیکال را از کجا پیدا کنم؟";
    private const string Disambiguation = "نام نماد یا شرکت به‌طور قطعی مشخص نشد. لطفاً نام نماد دقیق را وارد کنید";

    private static readonly string Generic = ProductGuideReplyComposer.GenericUnsupported;

    [Theory]
    [InlineData("اختیار معامله کجاست؟")]
    [InlineData("تحلیل تکنیکال را از کجا پیدا کنم؟")]
    [InlineData("پرتفوی صندوق‌ها را کجا ببینم؟")]
    [InlineData("کجای ساپیو اعتبار میخرم")]
    [InlineData("برای آپشن کدوم قسمت از ساپیو بایستی برم؟")]
    [InlineData("هشدارها در کدام بخش است")]
    [InlineData("گزارش ماهانه رو در چه قسمتی ببینم")]
    public void Cue_WhereQuestions_Match(string question) => Assert.True(ProductGuideWhereCue.Matches(question));

    [Theory]
    [InlineData("سود فولاد چقدر است؟")]
    [InlineData("تحلیل تکنیکال فولاد")]
    [InlineData("پیکجا")]
    [InlineData("")]
    [InlineData(null)]
    public void Cue_OtherQuestions_DoNotMatch(string? question) => Assert.False(ProductGuideWhereCue.Matches(question));

    [Fact]
    public void CandidateKind_GenericTextFirst_ThenWhereCue_ElseNone()
    {
        Assert.Equal(ProductGuideTurnKind.GenericNonAnswer,
            ProductGuideFallbackEligibility.CandidateKind(DialogueOutcome.Unsupported, Generic, Request(TechnicalQuestion)));
        Assert.Equal(ProductGuideTurnKind.WhereQuestion,
            ProductGuideFallbackEligibility.CandidateKind(DialogueOutcome.DisambiguationNeeded, Disambiguation, Request(TechnicalQuestion)));
        Assert.Null(ProductGuideFallbackEligibility.CandidateKind(
            DialogueOutcome.DisambiguationNeeded, Disambiguation, Request("تحلیل تکنیکال")));
    }

    [Theory]
    [InlineData(DialogueOutcome.DisambiguationNeeded)]
    [InlineData(DialogueOutcome.ClarificationNeeded)]
    [InlineData(DialogueOutcome.NoData)]
    [InlineData(DialogueOutcome.Unsupported)]
    public void Eligibility_WhereQuestionWithoutSymbol_IsEligible(DialogueOutcome outcome) =>
        Assert.Null(ProductGuideFallbackEligibility.IneligibleReason(Turn(Request(TechnicalQuestion), outcome), On()));

    [Fact]
    public void Eligibility_WhereQuestion_FixedAvailabilityReplyIsEligible()
    {
        var turn = Turn(Request("اختیار معامله کجاست؟"), DialogueOutcome.Unsupported) with
        {
            ReasonCode = ChatCapabilityAvailability.OptionComparisonUnavailableReasonCode
        };

        Assert.Null(ProductGuideFallbackEligibility.IneligibleReason(turn, On()));
    }

    [Theory]
    [InlineData(DialogueOutcome.Answered, "answered_turn")]
    [InlineData(DialogueOutcome.PartialAnswer, "answered_turn")]
    public void Eligibility_WhereQuestion_AnsweredTurnsKeepTheirAnswer(DialogueOutcome outcome, string reason) =>
        Assert.Equal(reason, ProductGuideFallbackEligibility.IneligibleReason(Turn(Request(TechnicalQuestion), outcome), On()));

    [Fact]
    public void Eligibility_WhereQuestion_WithAResolvedSymbol_KeepsItsReply()
    {
        var request = Request("گزارش ماهانه فولاد کجاست؟") with { SemanticFrame = FrameWithSymbol("فولاد") };

        Assert.Equal("symbol_present",
            ProductGuideFallbackEligibility.IneligibleReason(Turn(request, DialogueOutcome.NoData), On()));
    }

    [Fact]
    public void Eligibility_WhereQuestion_KeepsEveryFeature186Exclusion()
    {
        var turn = Turn(Request(TechnicalQuestion), DialogueOutcome.DisambiguationNeeded);

        Assert.Equal("disabled", ProductGuideFallbackEligibility.IneligibleReason(turn, new ProductGuideOptions()));
        Assert.Equal("analysis_offer_attached",
            ProductGuideFallbackEligibility.IneligibleReason(turn with { AnalysisOfferAttached = true }, On()));
        Assert.Equal("reply_language_not_persian",
            ProductGuideFallbackEligibility.IneligibleReason(turn with { ReplyLanguage = "en" }, On()));
    }

    [Fact]
    public async Task Handler_WhereQuestion_AboutSapio_ReplacesTheReplyAndAddsTheLink()
    {
        const string answer = "تحلیل تکنیکال (سیگنال، اندیکاتور و الگوهای نموداری) هنوز در ساپیو ارائه نشده است.";
        var model = new ScriptedModel(new ProductGuideModelReply(ProductGuideDisposition.NotSupported, answer, []));

        var result = await Handler(model).TryAnswerAsync(
            Turn(Request(TechnicalQuestion), DialogueOutcome.DisambiguationNeeded), CancellationToken.None);

        Assert.True(result.Replaced);
        Assert.Equal($"{answer}\n\nراهنمای کامل ساپیو: {GuideUrl}", result.Text);
    }

    [Fact]
    public async Task Handler_WhereQuestion_NotAboutSapio_KeepsTheOriginalReply()
    {
        var model = new ScriptedModel(new ProductGuideModelReply(ProductGuideDisposition.NotAboutSapio, "x", []));

        var result = await Handler(model).TryAnswerAsync(
            Turn(Request(TechnicalQuestion), DialogueOutcome.DisambiguationNeeded), CancellationToken.None);

        Assert.False(result.Replaced);
        Assert.Equal("not_about_sapio", result.Reason);
    }

    [Fact]
    public async Task Handler_WhereQuestion_ModelFailure_KeepsTheOriginalReply()
    {
        var model = new ScriptedModel(new ProductGuideModelUnavailableException("timeout"));

        var result = await Handler(model).TryAnswerAsync(
            Turn(Request(TechnicalQuestion), DialogueOutcome.DisambiguationNeeded), CancellationToken.None);

        Assert.False(result.Replaced);
        Assert.Equal("model_unavailable:timeout", result.Reason);
    }

    [Fact]
    public async Task Handler_WhereQuestion_AboveTheAllowance_KeepsTheOriginalReplyWithoutAModelCall()
    {
        var model = new ScriptedModel(new ProductGuideModelReply(ProductGuideDisposition.Answered, "پاسخ", []));
        var handler = Handler(model, new ProductGuideOptions { Enabled = true, GuideUrl = GuideUrl, DailyLimitPerUser = 1 });
        var turn = Turn(Request(TechnicalQuestion), DialogueOutcome.DisambiguationNeeded);

        await handler.TryAnswerAsync(turn, CancellationToken.None);
        var second = await handler.TryAnswerAsync(turn, CancellationToken.None);

        Assert.Equal(1, model.Calls);
        Assert.False(second.Replaced);
        Assert.Equal("daily_limit", second.Reason);
    }

    private static ProductGuideOptions On() => new() { Enabled = true, GuideUrl = GuideUrl };

    private static AiQueryRequest Request(string message) =>
        new(message, Guid.NewGuid(), Guid.NewGuid(), "corr", UserId: Guid.Parse("22222222-2222-2222-2222-222222222222"));

    private static ProductGuideFallbackRequest Turn(AiQueryRequest request, DialogueOutcome outcome) =>
        new(request, outcome, DialogueOutcomeReasonCodes.EntityNotFound, "fa",
            ReportDiscussionApplied: false, AnalysisOfferAttached: false, Kind: ProductGuideTurnKind.WhereQuestion);

    private static ProductGuideFallbackHandler Handler(ScriptedModel model, ProductGuideOptions? options = null) =>
        new(options ?? On(),
            new ProductGuideDocument(AskableQuestionCatalog183Tests.CatalogWithEverythingOn()),
            model,
            new InMemoryProductGuideUsageCounter());

    private static ValidatedQueryFrame FrameWithSymbol(string symbol) => new(
        "monthly_activity_trend", 1,
        [new ResolvedQuerySlot(QuerySlotType.CompanyOrSymbol, symbol, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid)],
        new(symbol, symbol, "fa", [], [], [], null, null, null, [], [], 1m, [], 1));

    private sealed class ScriptedModel : IProductGuideAnswerModel
    {
        private readonly ProductGuideModelReply? reply;
        private readonly Exception? failure;

        public ScriptedModel(ProductGuideModelReply reply) => this.reply = reply;
        public ScriptedModel(Exception failure) => this.failure = failure;

        public int Calls { get; private set; }

        public Task<ProductGuideModelReply> AnswerAsync(
            string question, ProductGuideView guide, Guid tenantId, string correlationId, CancellationToken cancellationToken)
        {
            Calls++;
            return failure is not null ? Task.FromException<ProductGuideModelReply>(failure) : Task.FromResult(reply!);
        }
    }
}
