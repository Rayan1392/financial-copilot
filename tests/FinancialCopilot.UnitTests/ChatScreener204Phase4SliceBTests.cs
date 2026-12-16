using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.MarketFilters;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 204 phase 4 slice B: routing (task 7), the answer's interpretation (task 8), credits (task 9).</summary>
public sealed class ChatScreener204Phase4SliceBTests
{
    private static readonly string[] MarketScreens =
    [
        "سهم‌هایی که حجم امروزشان بیش از دو برابر میانگین ۲۰ روزه است",
        "نمادهایی که سقف ۲۰ روزه را شکسته‌اند",
        "کدام سهم‌ها سه روز پیاپی مثبت بوده‌اند؟",
        "لیست سهم‌هایی که امروز بیش از ۴ درصد رشد کرده‌اند",
        "صندوق‌هایی که ارزش معاملاتشان سه برابر میانگین ۵ روز قبل است",
        "سهام با پی به ای زیر ۸ که سقف ۲۰ روزه را شکسته‌اند"
    ];

    // --- task 7 / AC-6 ---

    [Fact]
    public void SwitchOn_MarketListPhrasings_GoToTheScreener()
    {
        var interpreter = Interpreter(enabled: true);
        foreach (var question in MarketScreens)
        {
            var top = interpreter.Interpret(question).CapabilityCandidates.OrderByDescending(item => item.Confidence).First();
            Assert.True(top.CapabilityCode == "stock_screening", $"{question} → {top.CapabilityCode}");
        }
    }

    [Fact]
    public void SwitchOff_RoutingIsUnchanged()
    {
        var on = Interpreter(enabled: false);
        var baseline = new DeterministicCapabilityInterpreter(Registry());
        foreach (var question in MarketScreens)
        {
            Assert.Equal(
                baseline.Interpret(question).CapabilityCandidates.Select(item => (item.CapabilityCode, item.Confidence)),
                on.Interpret(question).CapabilityCandidates.Select(item => (item.CapabilityCode, item.Confidence)));
            Assert.DoesNotContain(on.Interpret(question).Evidence, item => item.Value == MarketScreenPhrasing.Evidence);
        }
    }

    [Theory]
    [InlineData("صندوق‌هایی که فولاد را با حجم بالا خریده‌اند")]
    [InlineData("سهم‌هایی با رشد فروش بالای ۵۰ درصد")]
    [InlineData("اختیار خرید سهم‌هایی با حجم بالا")]
    [InlineData("حجم معاملات فولاد")]
    [InlineData("سهام با P/E زیر ۵")]
    [InlineData("سهامداران عمده سهم‌هایی با حجم بالا")]
    [InlineData("حجم فولاد امروز بیش از میانگین است؟")]
    [InlineData("فروش فولاد بیش از ۲ برابر میانگین ۱۲ ماهه است؟")]
    public void OtherAnswersKeepTheirQuestions(string question) =>
        Assert.False(MarketScreenPhrasing.Matches(question));

    [Theory]
    [InlineData("حجم بیش از دو برابر میانگین ۲۰ روزه، دیروز بیش از ۱٪ رشد، امروز مثبت، ارزش بالای ۵ میلیارد ریال")]
    [InlineData("حجم بالای ۳ برابر میانگین ۱۰ روزه")]
    public void BareConditionLists_GoToTheScreener(string question) =>
        Assert.True(MarketScreenPhrasing.Matches(question));

    // --- task 8 / AC-9 ---

    [Fact]
    public void Interpretation_StatesTheReadingAndTheExclusions()
    {
        var plan = Plan(PriceAdjustmentBasis.Adjusted, "etfs");
        var table = Table(rows: 1, excluded: new Dictionary<string, int> { [FilterUnknownReasons.MissingData] = 40, [FilterUnknownReasons.NoAdjustedBars] = 12 });

        var text = MarketScreenTextComposer.Interpretation(plan, table);

        Assert.Contains("`volume > 2 * avg(volume, 20)`", text, StringComparison.Ordinal);
        Assert.Contains("روز مبنا: ۱۴۰۵/۰۹/۲۴", text, StringComparison.Ordinal);
        Assert.Contains("تعدیل‌شده", text, StringComparison.Ordinal);
        Assert.Contains("صندوق‌های قابل معامله", text, StringComparison.Ordinal);
        Assert.Contains("۵۲ نماد بررسی نشد: دادهٔ ناقص ۴۰، بدون قیمت تعدیل‌شده ۱۲", text, StringComparison.Ordinal);
        Assert.DoesNotContain("فولاد", text, StringComparison.Ordinal); // never lists symbols; the table does
    }

    [Fact]
    public void Interpretation_WithoutRows_UsesTheConditionsDayOrTheLatestDay()
    {
        var text = MarketScreenTextComposer.Interpretation(Plan(PriceAdjustmentBasis.Raw, "shares"), Table(rows: 0));

        Assert.Contains("آخرین روز معاملاتی ثبت‌شده", text, StringComparison.Ordinal);
        Assert.Contains("خام", text, StringComparison.Ordinal);
        Assert.DoesNotContain("بررسی نشد", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ExpressionClarification_IsAskedInPersian_MetricOnesKeepTheGenericReply()
    {
        var expression = Plan(PriceAdjustmentBasis.Adjusted, "shares") with
        {
            ExpressionConditions = null,
            ClarificationRequired = true,
            ClarificationItems = [new ScannerClarificationItem("price > 1", "دامنهٔ نمادها معتبر نیست. یکی از این‌ها را انتخاب کنید:", ["shares", "etfs"])]
        };
        var metric = expression with { ClarificationItems = [new ScannerClarificationItem("foo", "Metric term is not recognized in the supported catalog.", [])] };

        var text = StockScreeningCapabilityExecutor.ExpressionClarificationText(expression);

        Assert.NotNull(text);
        Assert.Contains("دامنهٔ نمادها معتبر نیست", text, StringComparison.Ordinal);
        Assert.Contains("shares، etfs", text, StringComparison.Ordinal);
        Assert.Null(StockScreeningCapabilityExecutor.ExpressionClarificationText(metric));
    }

    // --- task 9 / AC-7 ---

    [Fact]
    public void Credits_TwoForAnExpressionList_ThreeWithFundamentals_FreeWhenEmpty()
    {
        var expressionOnly = new SemanticScannerPayload(Plan(PriceAdjustmentBasis.Adjusted, "shares"), Table(rows: 1));
        var combined = new SemanticScannerPayload(
            Plan(PriceAdjustmentBasis.Adjusted, "shares") with { Conditions = [PeCondition()] }, Table(rows: 1));
        var empty = new SemanticScannerPayload(Plan(PriceAdjustmentBasis.Adjusted, "shares"), Table(rows: 0));
        var metricOnly = new SemanticScannerPayload(Plan(PriceAdjustmentBasis.Adjusted, "shares") with { ExpressionConditions = null, Conditions = [PeCondition()] }, Table(rows: 1));

        Assert.Equal(2m, MarketScreenBillingPolicy.FixedCredits(Status(expressionOnly)));
        Assert.Equal(3m, MarketScreenBillingPolicy.FixedCredits(Status(combined)));
        Assert.Equal(SemanticBillingCompletionStatus.NoData, SemanticBillingCompletionStatus.For(
            new CapabilityExecutionResult("stock_screening", 1, CapabilityExecutionStatus.NoData, "no_rows", empty)));
        Assert.Equal(FinancialCopilot.Application.AI.Orchestration.ScreenPaging.ScreenPagingPolicy.ListAnsweredStatus, Status(metricOnly)); // Feature 210 (OQ-558): two credits
        Assert.Null(MarketScreenBillingPolicy.FixedCredits("Completed"));
        Assert.Null(MarketScreenBillingPolicy.FixedCredits("ClarificationRequired"));
    }

    [Fact]
    public void Hold_OnlyForAQuestionRoutedByItsMarketWording()
    {
        var interpreter = Interpreter(enabled: true);
        var market = Frame(interpreter.Interpret("نمادهایی که سقف ۲۰ روزه را شکسته‌اند"));
        var combined = Frame(interpreter.Interpret("سهام با P/E زیر ۸ که سقف ۲۰ روزه را شکسته‌اند"));
        var metric = Frame(interpreter.Interpret("سهام با P/E زیر ۵"));

        Assert.Equal(2m, MarketScreenBillingPolicy.RequiredCredits(market));
        Assert.Equal(3m, MarketScreenBillingPolicy.RequiredCredits(combined));
        Assert.Null(MarketScreenBillingPolicy.RequiredCredits(metric));
    }

    // --- helpers ---

    private static ConversationalCapabilityRegistry Registry() => new(InitialConversationalCapabilityCatalog.Create());

    private static DeterministicCapabilityInterpreter Interpreter(bool enabled) =>
        new(Registry(), chatScreener: new ChatScreenerOptions { ExpressionsEnabled = enabled });

    private static ValidatedQueryFrame Frame(QueryInterpretation interpretation) =>
        new("stock_screening", interpretation.RegistryVersion, [], interpretation);

    private static string Status(SemanticScannerPayload payload) =>
        SemanticBillingCompletionStatus.For(new CapabilityExecutionResult("stock_screening", 1, CapabilityExecutionStatus.Executed, "ok", payload));

    private static ScannerQueryPlan Plan(PriceAdjustmentBasis basis, string universe) =>
        new(Guid.NewGuid(), "q", "fa", [], [], false, null, [], [], DateTimeOffset.UtcNow, "v1",
            ExpressionConditions: [new ScannerExpressionCondition("volume > 2 * avg(volume, 20)", "1", universe, null, basis, FilterOrigin.Explicit)]);

    private static ScannerCondition PeCondition() =>
        new(new ScannerMetricReference("P/E",
                new FinancialCopilot.Domain.Financial.Metrics.MetricCode("PE_TTM"),
                new FinancialCopilot.Domain.Financial.Metrics.MetricVersion("v1"),
                new FinancialCopilot.Domain.Financial.Metrics.CalculationPolicyVersion("PE_TTM_v1"),
                FinancialCopilot.Domain.Financial.Periods.FiscalPeriodType.TrailingTwelveMonths, null),
            ConditionOperator.LessThan, 8m, FilterOrigin.Explicit);

    private static ScannerTableResult Table(int rows, IReadOnlyDictionary<string, int>? excluded = null) =>
        new(Guid.NewGuid(), [],
            Enumerable.Range(0, rows).Select(_ => new ScannerTableRow("فولاد", "فولاد مبارکه", new Dictionary<string, ScannerTableCell>(), 0, [],
                ExpressionExplanations: [new ScannerExpressionExplanation("volume > 2 * avg(volume, 20)", new DateOnly(2026, 12, 15), "adjusted",
                    new Dictionary<string, double?> { ["volume"] = 2.5e8 })])).ToList(),
            new ScannerExecutionFacts(DateTimeOffset.UtcNow, TimeSpan.Zero, rows, rows, false, ExcludedByReason: excluded),
            []);
}
