using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Options.Analytics;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// Change 188 hedge-input-form: the server side of the hedge form. The sentence the form builds
/// (src/frontend/src/lib/chat/hedge-form.ts, <c>hedgeQuestion</c>) must be read by the chat with the same symbol and
/// share count (AC-2), and the underlyings rows carry the price the amount estimate uses (AC-5).
/// </summary>
public sealed class HedgeInputForm188Tests
{
    private static readonly string[] PersianDigits = ["۰", "۱", "۲", "۳", "۴", "۵", "۶", "۷", "۸", "۹"];

    /// <summary>The frontend's <c>formatShareCount</c>: Persian digits, «٬» every three digits.</summary>
    private static string FormDigits(long value)
    {
        var latin = value.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture);
        return string.Concat(latin.Select(c => c == ',' ? "٬" : char.IsAsciiDigit(c) ? PersianDigits[c - '0'] : c.ToString()));
    }

    private static string FormQuestion(long shares, string symbol) => $"پوشش ریسک {FormDigits(shares)} سهم {symbol} با اختیار فروش";

    public static TheoryData<long, string> Sentences() => new()
    {
        { 1, "وبملت" },
        { 452, "اخابر" },
        { 8_760, "فملی" },
        { 100_000, "شستا" },
        { 199_000, "وبملت" },
        { 1_250_000, "خودرو" },
        { 47_300_000, "اهرم" },
        { 999_000_000, "خساپا" }
    };

    [Theory]
    [MemberData(nameof(Sentences))]
    public void TheFormSentence_IsReadWithTheSameSymbolAndShareCount(long shares, string symbol)
    {
        var match = OptionHedgeIntentRules.TryMatch(FormQuestion(shares, symbol));

        Assert.NotNull(match);
        Assert.Equal(symbol, match.SymbolText);
        Assert.Equal(shares, match.Spec.Shares);
        Assert.Null(match.Spec.Amount);
        Assert.Null(match.Spec.Problem);
        Assert.Null(match.Spec.PendingQuestion());
    }

    [Fact]
    public void TheFormSentence_WithLatinDigits_IsReadTheSame()
    {
        var match = OptionHedgeIntentRules.TryMatch("پوشش ریسک 199,000 سهم وبملت با اختیار فروش");

        Assert.Equal(199_000, match!.Spec.Shares);
        Assert.Equal("وبملت", match.SymbolText);
    }

    [Fact]
    public void TheHedgeCatalogQuestion_HasTheHedgeSlot()
    {
        var question = Assert.Single(AskableQuestionCatalogContent.Questions, question => question.Id == "protective-put-hedge");

        Assert.Equal(AskableQuestionSlot.Hedge, question.Slot);
        Assert.Equal("وبملت", question.Example);
    }

    [Fact]
    public void UnderlyingRows_CarryThePositivePriceAndItsSession_Only()
    {
        var session = new DateOnly(2026, 12, 7);
        var facts = new OptionUnderlyingFactsList(
        [
            new OptionUnderlyingFacts("وبملت", "IRO1BMLT0001", session, 4, 6, session.AddDays(10), session.AddDays(90), 500, 2, 2_480m),
            new OptionUnderlyingFacts("اخابر", "IRO1MKBT0001", session, 4, 6, session.AddDays(10), session.AddDays(90), 400, 2, 0m),
            new OptionUnderlyingFacts("فملی", "IRO1MSMI0001", null, 4, 6, session.AddDays(10), session.AddDays(90), 300, 2)
        ], new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero));

        var rows = OptionUnderlyingsUseCase.Build(facts, new OptionUnderlyingsQuery(OptionUnderlyingsSide.Puts)).Rows
            .ToDictionary(row => row.Symbol);

        Assert.Equal(2_480m, rows["وبملت"].LastPrice);
        Assert.Equal(session, rows["وبملت"].PriceDate);
        Assert.Null(rows["اخابر"].LastPrice);
        Assert.Null(rows["اخابر"].PriceDate);
        Assert.Null(rows["فملی"].LastPrice);
        Assert.Null(rows["فملی"].PriceDate);
    }

    // ── Owner's wordings, 2026-12-08 ───────────────────────────────────────

    [Theory]
    [InlineData("برای وبملت چه اختیار فروشی بخرم", "وبملت")]
    [InlineData("برای وبملت چه اختیار فروشی بخرم؟", "وبملت")]
    [InlineData("چه اختیار فروشی برای فملی بگیرم", "فملی")]
    [InlineData("پوشش ریسک نماد دبالک رو بررسی کن", "دبالک")]
    [InlineData("پوشش ریسک سهام اخابر با اختیار فروش", "اخابر")]
    public void OwnerWordings_AreHedgeQuestionsForTheirSymbol(string message, string symbol)
    {
        var match = OptionHedgeIntentRules.TryMatch(message);

        Assert.NotNull(match);
        Assert.Equal(symbol, match.SymbolText);
        Assert.Equal(OptionHedgeQuestion.Holding, match.Spec.PendingQuestion());
    }

    [Theory]
    [InlineData("پوشش ریسک")]
    [InlineData("پوشش ریسک؟")]
    [InlineData("هج")]
    public void AHedgeWordAlone_IsAHedgeQuestionWithoutASymbol(string message)
    {
        var match = OptionHedgeIntentRules.TryMatch(message);

        Assert.NotNull(match);
        Assert.Equal(string.Empty, match.SymbolText);
        Assert.True(match.Strong);
    }

    [Theory]
    [InlineData("اختیار فروش وبملت بفروشم")]
    [InlineData("وبملت بخرم یا فملی")]
    [InlineData("اختیار خرید وبملت بخرم")]
    public void OtherAdvice_IsNotAHedgeQuestion(string message) =>
        Assert.Null(OptionHedgeIntentRules.TryMatch(message));

    [Fact]
    public void TheSymbolQuestion_SaysHowToAsk_WithoutBannedWords()
    {
        var text = OptionHedgeTextComposer.Question(new OptionHedgeClarification(string.Empty, OptionHedgeQuestion.Symbol));

        Assert.Contains("پوشش ریسک ۲۰۰ هزار سهم وبملت", text);
        Assert.Contains("۳ اعتبار", text);
        foreach (var word in new[] { "بهترین", "مناسب", "پیشنهاد", "فرصت", "تضمین" })
            Assert.DoesNotContain(word, text);
    }
}
