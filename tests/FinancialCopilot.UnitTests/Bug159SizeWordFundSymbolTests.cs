using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.Scanner;
using Xunit;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-159 (specs/209-fund-total-assets/changes/size-word-fund-symbol): «ارزش» is a fund's symbol, so «ارزش صندوق اهرم
/// چقدر است؟» named two funds; the pending "which company?" it left made the next P/E list fall to the guide answer; and
/// the old lookup's English clarification passed the language guard.
/// </summary>
public sealed class Bug159SizeWordFundSymbolTests
{
    private static readonly Guid Leverage = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Arzesh = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static readonly IReadOnlyList<FundAliasEntry> Funds =
    [
        // The aliases prod stores for اهرم (admin fund mapping, 2026-12-16), «صندوق اهرم» among them.
        new(Leverage, "اهرم", "اهرم", ["اهرم", "صندوق سرمایه گذاری اهرمی کاریزما", "صندوق اهرمی کاریزما", "صندوق اهرم"]),
        new(Arzesh, "ارزش آفرین بیدار", "ارزش", ["ارزش", "ارزش آفرین بیدار"])
    ];

    [Theory]
    [InlineData("ارزش صندوق اهرم چقدر است؟")]
    [InlineData("ارزش صندوق اهرم")]
    [InlineData("جمع دارایی صندوق اهرم")]
    [InlineData("کل دارایی صندوق اهرم")]
    public void SizeWord_BesideAnotherFund_IsTheSizeWord(string message)
    {
        var request = FundPortfolioIntentRules.TryMatch(message, Funds);

        Assert.NotNull(request);
        Assert.Equal(Leverage, request.FundId);
        Assert.True(FundPortfolioIntentRules.IsTotalAssetsQuestion(message));
    }

    [Theory]
    [InlineData("صندوق ارزش")]
    [InlineData("پرتفوی ارزش")]
    [InlineData("ارزش")]
    public void SizeWordSymbol_Alone_IsStillTheFund(string message) =>
        Assert.Equal(Arzesh, FundPortfolioIntentRules.TryMatch(message, Funds)?.FundId);

    [Theory]
    [InlineData("پرتفوی صندوق اهرم")]
    [InlineData("صندوق اهرم")]
    [InlineData("پرتفوی صندوق اهرم آبان")]
    public void AliasStartingWithTheFundWord_KeepsThePortfolioCard(string message)
    {
        Assert.Equal(Leverage, FundPortfolioIntentRules.TryMatch(message, Funds)?.FundId);
        Assert.False(FundPortfolioIntentRules.IsTotalAssetsQuestion(message));
    }

    [Fact]
    public void TwoFundNames_WithoutSizeQuestion_KeepTheirRoute() =>
        Assert.Null(FundPortfolioIntentRules.TryMatch("اهرم و ارزش آفرین بیدار", Funds));

    [Fact]
    public void CategorySizeQuestion_IsNotReadAsTheFundArzesh() =>
        Assert.NotNull(FundCategoryIntentRules.TryMatch("ارزش صندوق‌های اهرمی", Funds));

    [Fact]
    public async Task Gate_SizeQuestion_RoutesToTheFundCard_WithoutPending()
    {
        var (result, state) = await FundCategories187Tests.RunGateWithStateAsync(
            "ارزش صندوق اهرم چقدر است؟", enabled: true, Funds, technicalScreen: false, pending: null);

        Assert.Equal(FundPortfolioCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
        Assert.Null(state?.PendingAction);
    }

    [Theory]
    [InlineData("سهم‌های با P/E زیر ۸")]
    [InlineData("RSI زیر ۴۰")]
    public async Task Gate_ScreenQuestion_StartsANewTask_WhileAWhichCompanyQuestionIsPending(string message)
    {
        var (result, state) = await FundCategories187Tests.RunGateWithStateAsync(
            message, enabled: true, Funds, technicalScreen: true, pending: WhichCompany(), recordAnswered: true);

        Assert.Equal(TechnicalScreenCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
        Assert.Null(state?.PendingAction);
    }

    [Fact]
    public async Task Gate_ReplyToThePendingQuestion_IsNotAScreen()
    {
        var (result, _) = await FundCategories187Tests.RunGateWithStateAsync(
            "اولی", enabled: true, Funds, technicalScreen: true, pending: WhichCompany());

        Assert.NotEqual(TechnicalScreenCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public void LanguageGuard_EnglishSentenceQuotingAPersianWord_IsNotPersian()
    {
        Assert.False(AiDialogueOutcomePolicy.IsCompatibleWithLanguage(
            "Metric term 'ارزش' is not recognized in the supported catalog.", "fa"));
        Assert.True(AiDialogueOutcomePolicy.IsCompatibleWithLanguage("سهم‌های با P/E زیر ۸ را ببینید.", "fa"));
        Assert.True(AiDialogueOutcomePolicy.IsCompatibleWithLanguage("Metric term is unknown.", "en"));
    }

    [Fact]
    public void ClarificationOfAnUnknownMetric_IsPersianForAPersianQuestion()
    {
        var outcome = new DialogueOutcomeResult(DialogueOutcome.ClarificationNeeded, "required_input_missing", "fa",
            "Metric term 'ارزش' is not recognized in the supported catalog.", false);

        var text = AiDialogueOutcomePolicy.ComposeSystemMessage(outcome, outcome.SafeDetail);

        Assert.DoesNotContain("Metric term", text);
        Assert.Contains("ارزش", MetricClarificationText.NotRecognized("ارزش", "ارزش صندوق اهرم چقدر است؟"));
        Assert.DoesNotContain("Metric", MetricClarificationText.NotRecognized("ارزش", "ارزش صندوق اهرم چقدر است؟"));
        Assert.StartsWith("Metric term", MetricClarificationText.NotRecognized("value", "what is the value"));
    }

    private static PendingDialogueAction WhichCompany() =>
        new(PendingDialogueActionKind.Disambiguation, QuerySlotType.CompanyOrSymbol,
            [
                new ConversationTaskSlot(QuerySlotType.CompanyOrSymbol, "ارزش", Arzesh, QueryValueProvenance.UserExplicit, 1m, Guid.Empty, 0),
                new ConversationTaskSlot(QuerySlotType.CompanyOrSymbol, "اهرم", Leverage, QueryValueProvenance.UserExplicit, 1m, Guid.Empty, 0)
            ],
            "entity_ambiguous", Guid.NewGuid(), 0);
}
