using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.MarketFilters;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-167 (owner, 2026-12-16): «Rsi اشباع فروش» was read as the symbol «rsi», and «نمادهایی که بعد رشد شارپ، اصلاح قیمتی
/// کرده و rsi الان در اشباع فروش هست» was answered with RSI below 30 only, the rise-then-pullback part dropped silently.
/// </summary>
public sealed class Bug167RsiOversoldTests
{
    private const string OwnerFirst = "Rsi اشباع فروش";
    private const string OwnerSecond = "نمادهایی که بعد رشد شارپ ، اصلاح قیمتی کرده و rsi الان در اشباع فروش هست";

    // --- F1 / AC-1 ---

    [Theory]
    [InlineData(OwnerFirst, "RSI14_BELOW_30_DAILY")]
    [InlineData("RSI اشباع فروش؟", "RSI14_BELOW_30_DAILY")]
    [InlineData("rsi در اشباع خرید", "RSI14_ABOVE_70_DAILY")]
    [InlineData("RSI هفتگی اشباع خرید", "RSI14_ABOVE_70_WEEKLY")]
    [InlineData("اشباع فروش", "RSI14_BELOW_30_DAILY")]
    [InlineData("اشباع فروش هفتگی", "RSI14_BELOW_30_WEEKLY")]
    public void Bare_oversold_and_overbought_are_a_market_screen(string message, string code)
    {
        var ask = TechnicalScreenIntentRules.TryMatch(message);
        Assert.NotNull(ask);
        Assert.Equal(code, Assert.Single(ask.Conditions).Code);
        Assert.True(TechnicalScreenGate.Matches(Request(message), expressionsEnabled: true));
    }

    [Theory]
    [InlineData("اشباع فروش فولاد")]
    [InlineData("RSI فولاد چنده؟")]
    [InlineData("فروش فولاد")]
    public void A_symbol_beside_the_words_keeps_its_route(string message) =>
        Assert.Null(TechnicalScreenIntentRules.TryMatch(message));

    // --- F2 / AC-2, AC-3 ---

    [Fact]
    public void A_condition_the_rules_do_not_read_is_never_dropped()
    {
        Assert.Null(TechnicalScreenIntentRules.TryMatch(OwnerSecond));
        Assert.Equal("رشد", TechnicalScreenIntentRules.UnreadMarketWord(OwnerSecond));
        // What the rules alone would read: only RSI below 30 (the narrower question the owner got).
        Assert.Equal("RSI14_BELOW_30_DAILY", Assert.Single(TechnicalScreenIntentRules.TryMatchIgnoringUnread(OwnerSecond)!.Conditions).Code);
        Assert.Null(TechnicalScreenIntentRules.TryMatch("سهم‌های با RSI زیر ۳۰ و حجم بیش از دو برابر میانگین ۲۰ روزه"));
        Assert.Null(TechnicalScreenIntentRules.TryMatch("سهم‌های با P/E زیر ۸ که سقف ۲۰ روزه را شکسته‌اند"));
    }

    [Theory]
    [InlineData("سهم‌های با RSI زیر ۳۰ و P/E زیر ۸")]
    [InlineData("سهم‌های با RSI زیر ۳۰ و رشد فروش ماهانه بالای ۵۰ درصد")]
    [InlineData("سهم‌های نزدیک میانگین ۲۰۰ روزه با فاصله ۳ درصد")]
    [InlineData("سهم‌هایی که قیمتشان بالای میانگین ۲۰۰ روزه رفته")]
    [InlineData("سهم‌های با تکنیکال مثبت قوی")]
    public void Phrasings_the_rules_read_in_full_are_unchanged(string message)
    {
        Assert.Null(TechnicalScreenIntentRules.UnreadMarketWord(message));
        Assert.NotNull(TechnicalScreenIntentRules.TryMatch(message));
    }

    [Fact]
    public void Gate_leaves_an_unread_condition_to_the_expression_parser_and_takes_it_when_that_is_off()
    {
        Assert.False(TechnicalScreenGate.Matches(Request(OwnerSecond), expressionsEnabled: true));
        Assert.True(TechnicalScreenGate.Matches(Request(OwnerSecond), expressionsEnabled: false));
        Assert.True(MarketScreenPhrasing.Matches(OwnerSecond));

        var interpreter = new DeterministicCapabilityInterpreter(
            new ConversationalCapabilityRegistry(InitialConversationalCapabilityCatalog.Create()),
            chatScreener: new ChatScreenerOptions { ExpressionsEnabled = true });
        var top = interpreter.Interpret(OwnerSecond).CapabilityCandidates.OrderByDescending(item => item.Confidence).First();
        Assert.Equal("stock_screening", top.CapabilityCode);
    }

    [Fact]
    public void Sales_and_buying_questions_still_stay_out_of_the_market_screen()
    {
        Assert.False(MarketScreenPhrasing.Matches("سهم‌هایی با رشد فروش بالای ۵۰ درصد"));
        Assert.False(MarketScreenPhrasing.Matches("صندوق‌هایی که فولاد را با حجم بالا خریده‌اند"));
    }

    // --- F5 / AC-7 ---

    [Theory]
    [InlineData("rsi")]
    [InlineData("MACD")]
    [InlineData("RSI اشباع")]
    [InlineData("ار اس ای")]
    public void Indicator_words_alone_are_the_screens_not_a_symbol(string message)
    {
        Assert.True(TechnicalScreenIntentRules.IsIndicatorOnly(message));
        Assert.True(TechnicalScreenGate.Matches(Request(message), expressionsEnabled: true));
    }

    [Theory]
    [InlineData("RSI فولاد")]
    [InlineData("فروش")]
    [InlineData("در")]
    public void A_word_that_may_be_a_symbol_is_not_indicator_only(string message) =>
        Assert.False(TechnicalScreenIntentRules.IsIndicatorOnly(message));

    // --- F3 / AC-4, AC-5 ---

    [Fact]
    public void Prompt_teaches_the_fixed_readings()
    {
        var guide = MarketExpressionPromptGuide.Build(new DescribeFilterLanguageTool(new DataToolsOptions()).Execute());

        Assert.Contains("max(close,20) > 1.3*min(close,40)[20]", guide, StringComparison.Ordinal);
        Assert.Contains("close < 0.85*max(close,20)", guide, StringComparison.Ordinal);
        Assert.Contains("ta.rsi14 < 30", guide, StringComparison.Ordinal);
        Assert.Contains("رشد شارپ", guide, StringComparison.Ordinal);
    }

    [Fact]
    public void Answer_states_each_fixed_reading_in_plain_persian()
    {
        const string expression = "max(close, 20) > 1.3 * min(close, 40)[20] and close < 0.85 * max(close, 20) and ta.rsi14 < 30";
        var plan = new ScannerQueryPlan(Guid.NewGuid(), "q", "fa", [], [], false, null, [], [], DateTimeOffset.UtcNow, "v1",
            ExpressionConditions: [new ScannerExpressionCondition(expression, "1", "shares", null, PriceAdjustmentBasis.Adjusted, FilterOrigin.Explicit)]);
        var table = new ScannerTableResult(Guid.NewGuid(), [], [],
            new ScannerExecutionFacts(DateTimeOffset.UtcNow, TimeSpan.Zero, 0, 0, false), []);

        var text = MarketScreenTextComposer.Interpretation(plan, table);

        Assert.Contains("دست‌کم ۳۰٪", text, StringComparison.Ordinal);
        Assert.Contains("دست‌کم ۱۵٪ زیر", text, StringComparison.Ordinal);
        Assert.Contains("RSI روزانه زیر ۳۰", text, StringComparison.Ordinal);
        Assert.Equal(3, MarketExpressionReadings.FoundIn(expression).Count);
        Assert.Empty(MarketExpressionReadings.FoundIn("volume > 2*avg(volume,20)"));
    }

    // --- F4 / AC-6 ---

    [Fact]
    public void Empty_list_text_names_the_lowest_rsi()
    {
        var card = new TechnicalScreenCard("فیلتر تکنیکال بازار", new DateOnly(2026, 12, 16), "Market", ["RSI روزانه زیر ۳۰"], [], 0, 0,
            TechnicalScreenQuery.Disclaimer, EmptyHint: "پایین‌ترین RSI روزانه در این روز: ولکار با ۴۲٫۳");

        var text = TechnicalScreenTextComposer.Compose(card);

        Assert.Contains("هیچ نمادی همهٔ شرط‌ها را ندارد.", text, StringComparison.Ordinal);
        Assert.Contains("ولکار با ۴۲٫۳", text, StringComparison.Ordinal);
    }

    private static AiQueryRequest Request(string message) => new(message, Guid.NewGuid(), Guid.NewGuid(), "test");
}
