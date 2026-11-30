using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 170 task 4 — intent rules, follow-ups, wording, text answer, billing and availability.</summary>
public sealed class OptionAnalytics170ChatTests
{
    private static readonly string[] BannedWords = ["بهترین", "مناسب", "پیشنهاد", "فرصت"];

    [Theory]
    [InlineData("تحلیل ضمخا۹۰۲۱", "ضمخا9021", 1)]
    [InlineData("ارزش نظری ضمخا۹۰۲۱", "ضمخا9021", 1)]
    [InlineData("دلتای ضمخا9021", "ضمخا9021", 1)]
    [InlineData("یونانی‌های ضمخا۹۰۲۱", "ضمخا9021", 1)]
    [InlineData("نوسان ضمنی ضمخا۹۰۲۱", "ضمخا9021", 1)]
    [InlineData("تحلیل ضمخا9021 برای ۵ قرارداد", "ضمخا9021", 5)]
    [InlineData("گامای اختیار خرید ضمخا9021 چقدره؟", "ضمخا9021", 1)]
    public void ContractWordings_AskForContractAnalysis(string message, string contract, int quantity)
    {
        var request = OptionAnalyticsIntentRules.TryMatch(message);

        Assert.NotNull(request);
        Assert.Equal(OptionAnalyticsKind.ContractAnalysis, request.Kind);
        Assert.Equal(contract, request.SubjectText);
        Assert.Equal(quantity, request.Quantity);
        Assert.Equal(OptionAnalyticsCapability.ContractAnalysisCode, request.CapabilityCode);
    }

    [Theory]
    [InlineData("نوسان ضمنی و تاریخی اخابر", "اخابر")]
    [InlineData("نوسان اخابر", "اخابر")]
    [InlineData("نوسان تاریخی اخابر", "اخابر")]
    [InlineData("نوسانات اخابر چقدر است؟", "اخابر")]
    public void VolatilityWordings_AskForTheUnderlyingsVolatility(string message, string underlying)
    {
        var request = OptionAnalyticsIntentRules.TryMatch(message);

        Assert.NotNull(request);
        Assert.Equal(OptionAnalyticsKind.Volatility, request.Kind);
        Assert.Equal(underlying, request.SubjectText);
    }

    [Theory]
    [InlineData("اختیار خرید ضمخا9021")] // Feature 168 keeps a bare contract with option words.
    [InlineData("اختیار خرید اخابر")]
    [InlineData("تحلیل اخابر")] // a company analysis, not an option contract
    [InlineData("دلتای اخابر")]
    [InlineData("ضمخا9021 بخرم؟")]
    [InlineData("تحلیل ضمخا9021 توصیه")]
    [InlineData("نوسان اخابر یا فولاد")]
    [InlineData("قیمت اخابر")]
    [InlineData("تحلیل ضمخا9021 و ضمخا9022")]
    [InlineData("")]
    public void OtherWordings_DoNotMatch(string message) =>
        Assert.Null(OptionAnalyticsIntentRules.TryMatch(message));

    [Fact]
    public void Feature168Rules_StillRejectAnalysisWordings()
    {
        Assert.Null(OptionComparisonIntentRules.TryMatch("تحلیل ضمخا9021"));
        Assert.NotNull(OptionComparisonIntentRules.TryMatch("اختیار خرید ضمخا9021"));
    }

    [Theory]
    [InlineData("دلتاش چقدره؟", OptionAnalyticsFollowUp.ContractFigure)]
    [InlineData("یونانی‌هاش؟", OptionAnalyticsFollowUp.ContractFigure)]
    [InlineData("ارزش نظریش چنده", OptionAnalyticsFollowUp.ContractFigure)]
    [InlineData("نوسانش؟", OptionAnalyticsFollowUp.Volatility)]
    [InlineData("نوسان ضمنیش چقدره", OptionAnalyticsFollowUp.ImpliedVolatility)]
    public void FollowUps_AreRecognized(string message, OptionAnalyticsFollowUp expected) =>
        Assert.Equal(expected, OptionAnalyticsIntentRules.TryMatchFollowUp(message));

    [Theory]
    [InlineData("دلتای ضمخا9021")]
    [InlineData("قیمتش چنده")]
    [InlineData("نوسانش در سه ماه گذشته چقدر بوده است")]
    public void OtherMessages_AreNotFollowUps(string message) =>
        Assert.Null(OptionAnalyticsIntentRules.TryMatchFollowUp(message));

    [Fact]
    public void SlotValue_RoundTripsAndReadsTheFeature168Contract()
    {
        var request = new OptionAnalyticsRequest(OptionAnalyticsKind.ContractAnalysis, "اخابر", 7, "ضمخا9021");

        Assert.Equal((7, "ضمخا9021"), OptionAnalyticsRequest.ParseSlot(request.SlotValue));
        Assert.Equal((1, "ضمخا9021"), OptionAnalyticsRequest.ParseSlot("view=call;qty=1;contract=ضمخا9021"));
        Assert.Equal((1, (string?)null), OptionAnalyticsRequest.ParseSlot("kind=volatility;qty=999999"));
    }

    [Fact]
    public void Wording_HasNoRecommendationWords()
    {
        var all = OptionAnalyticsWording.All.ToArray();

        Assert.NotEmpty(all);
        Assert.All(all, text => Assert.DoesNotContain(BannedWords, word => text.Contains(word, StringComparison.Ordinal)));
        Assert.All(OptionComparisonWording.All, text => Assert.DoesNotContain(BannedWords, word => text.Contains(word, StringComparison.Ordinal)));
        // OQ-237: exercise needs a request and is never presented as automatic.
        Assert.All(OptionAnalyticsWording.All.Concat(OptionComparisonWording.All), text => Assert.DoesNotContain("قرارداد اعمال نمی‌شود", text));
        Assert.Contains("درخواست دارنده", OptionComparisonWording.CallNote);
        Assert.Contains("درخواست دارنده", OptionComparisonWording.PutNote);
    }

    [Fact]
    public void ContractText_ShowsTheMainFiguresFlagsAndInputs()
    {
        var text = OptionAnalyticsTextComposer.Compose(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.ContractAnalysis, Contract: Contract()));

        Assert.StartsWith("تحلیل قرارداد ضمخا9021 (اختیار خرید اخابر، قیمت اعمال 10,500", text);
        Assert.Contains("قیمت بازار: 310 (میانگین سرخط خرید و فروش)", text);
        Assert.Contains("ارزش نظری: 812", text);
        Assert.Contains("نوسان ضمنی: 10.8٪ (بازهٔ خرید تا فروش 10.2٪ تا 11.4٪)", text);
        Assert.Contains("دلتا 0.6741", text);
        Assert.Contains("اهرم ساده 32.3", text);
        Assert.Contains("اهرم مؤثر 21.8", text);
        Assert.Contains("⚠ " + OptionAnalyticsWording.Flags["not_traded_today"], text);
        Assert.Contains("نرخ بدون ریسک 41.5٪", text);
        Assert.EndsWith(OptionAnalyticsWording.Disclaimer, text);
        Assert.DoesNotContain(BannedWords, word => text.Contains(word, StringComparison.Ordinal));
    }

    [Fact]
    public void ContractText_StatesWhyAFigureIsMissing()
    {
        var contract = Contract() with
        {
            ImpliedVolatility = new OptionFigure(null, "implied_volatility_not_solved", "below_intrinsic"),
            ImpliedVolatilityAtBid = new OptionFigure(null, "no_two_sided_book"),
            Greeks = null,
            GreeksMissing = "no_risk_free_rate"
        };

        var text = OptionAnalyticsTextComposer.Compose(new OptionAnalytics(1, OptionAnalyticsKind.ContractAnalysis, Contract: contract));

        Assert.Contains("نوسان ضمنی: — (قیمت زیر ارزش ذاتی تنزیل‌شده است)", text);
        Assert.Contains("یونانی‌ها: — (نرخ بدون ریسک برای این روز ثبت نشده است)", text);
    }

    [Fact]
    public void UnavailableText_IsOneSentence()
    {
        Assert.Equal(
            "ضمخا9999 قرارداد اختیار معاملهٔ فعالی نیست.",
            OptionAnalyticsTextComposer.Unavailable(new OptionAnalyticsUnavailable("ضمخا9999", OptionAnalyticsKind.ContractAnalysis, OptionAnalyticsFailure.UnknownContract)));
        Assert.Equal(
            "برای فولاد قرارداد اختیار معاملهٔ فعالی ثبت نشده است.",
            OptionAnalyticsTextComposer.Unavailable(new OptionAnalyticsUnavailable("فولاد", OptionAnalyticsKind.Volatility, OptionAnalyticsFailure.NoOptionContracts)));
    }

    [Fact]
    public void Billing_ChargesOneCreditPerAnsweredCapability()
    {
        Assert.Equal(1m, OptionAnalyticsBillingPolicy.FixedCredits(OptionAnalyticsBillingPolicy.ContractAnalysisAnsweredStatus));
        Assert.Equal(1m, OptionAnalyticsBillingPolicy.FixedCredits(OptionAnalyticsBillingPolicy.VolatilityAnsweredStatus));
        Assert.Null(OptionAnalyticsBillingPolicy.FixedCredits("NoData"));
        Assert.Null(OptionAnalyticsBillingPolicy.FixedCredits(OptionComparisonBillingPolicy.AnsweredStatus));
    }

    [Fact]
    public void Availability_FollowsEachSwitch()
    {
        var off = new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin);
        var contractOnly = new ChatCapabilityAvailability(
            FinancialDataChatProvider.NoavaranAmin, ChatCapabilitySourceMap.Empty,
            optionContractAnalysisEnabled: true);

        Assert.False(off.Evaluate(CapabilityExecutionRoutes.OptionContractAnalysis).IsAvailable);
        Assert.False(off.Evaluate(CapabilityExecutionRoutes.OptionVolatility).IsAvailable);
        Assert.True(contractOnly.Evaluate(CapabilityExecutionRoutes.OptionContractAnalysis).IsAvailable);
        Assert.False(contractOnly.Evaluate(CapabilityExecutionRoutes.OptionVolatility).IsAvailable);
        Assert.Equal(ChatCapabilityAvailability.OptionAnalyticsUnavailableReasonCode, off.Evaluate(CapabilityExecutionRoutes.OptionVolatility).ReasonCode);
    }

    private static OptionContractAnalysis Contract()
    {
        var greeks = new OptionGreeksValues(0.6741m, 0.00074584m, -7.3085m, 16.1137m, 12.8623m);
        var perContract = new OptionGreeksValues(674.12m, 0.745842m, -7309m, 16114m, 12862m);
        return new OptionContractAnalysis(
            "ضمخا9021", "اخابر", OptionSide.Call, 10_500m, new DateOnly(2027, 2, 10), 73, 1_000,
            10_000m, new DateOnly(2026, 11, 29), new DateTimeOffset(2026, 11, 29, 9, 0, 0, TimeSpan.Zero),
            new OptionPriceBasisView("mid", 310m, "two_sided", 300m, 320m, 0.0645m, false),
            new OptionFigure(812.22m), new OptionFigure(1.6201m),
            new OptionFigure(0.1080m), new OptionFigure(0.1018m), new OptionFigure(0.1142m),
            new OptionGreeksView(greeks, perContract, perContract, 0.1080m, "implied_at_basis"), null,
            0m, new OptionFigure(310m), new OptionFigure(812.22m), "market_basis",
            new OptionFigure(10_815.56m), new OptionFigure(0.0816m), new OptionFigure(32.26m), new OptionFigure(21.75m),
            0.9524m, "out_of_the_money", 1, new OptionFigure(310_000m),
            [
                new OptionHistoricalVolatilityView(30, 0.35m, 30, null, null, 0, false, 0, false),
                new OptionHistoricalVolatilityView(60, 0.38m, 60, null, null, 0, false, 0, false),
                new OptionHistoricalVolatilityView(90, 0.40m, 90, null, null, 0, false, 0, false)
            ],
            ["not_traded_today"],
            new OptionAnalyticsInputs(0.415m, new DateOnly(2026, 11, 1), 90, 0.40m, "black_scholes_merton_q0", 1,
                new OptionFeeRates(0.001m, 0.0005m, 0.005m), OptionUnderlyingClass.Share, null));
    }
}
