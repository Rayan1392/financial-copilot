using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Billing.Services;
using FinancialCopilot.Infrastructure.Authentication;
using FinancialCopilot.Infrastructure.Billing;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests;

// Feature 185: the fund fair-use policy (OQ-379–386, Gate B 2026-12-06).
public sealed class FundFairUse185Tests
{
    [Theory]
    [InlineData(0, 1, false, FundFairUseNoteKind.None)]
    [InlineData(2, 1, false, FundFairUseNoteKind.None)]
    [InlineData(3, 1, false, FundFairUseNoteKind.NearLimit)]
    [InlineData(4, 1, false, FundFairUseNoteKind.LastNormalPrice)]
    [InlineData(5, 3, true, FundFairUseNoteKind.OverLimit)]
    [InlineData(40, 3, true, FundFairUseNoteKind.OverLimit)]
    public void Plus_limit_five(int answeredToday, decimal credits, bool multiplied, FundFairUseNoteKind note)
    {
        var decision = FundFairUsePolicy.Decide(new FundFairUseStanding(answeredToday, 5, "Plus"), 3m, 1m);

        Assert.Equal(answeredToday + 1, decision.Ordinal);
        Assert.Equal(credits, decision.Credits);
        Assert.Equal(multiplied, decision.Multiplied);
        Assert.Equal(note, decision.Note);
    }

    [Fact]
    public void A_plan_without_a_limit_is_never_multiplied()
    {
        var decision = FundFairUsePolicy.Decide(new FundFairUseStanding(500, null, "Max"), 3m, 1m);

        Assert.False(decision.Multiplied);
        Assert.Equal(1m, decision.Credits);
        Assert.Null(FundFairUsePolicy.Note(decision));
        Assert.Null(FundFairUsePolicy.RequiredHold(new FundFairUseStanding(500, null, "Max"), 3m));
    }

    [Fact]
    public void A_zero_limit_multiplies_the_first_answer()
    {
        var decision = FundFairUsePolicy.Decide(new FundFairUseStanding(0, 0, "Free"), 3m, 1m);

        Assert.True(decision.Multiplied);
        Assert.Equal(3m, FundFairUsePolicy.RequiredHold(new FundFairUseStanding(0, 0, "Free"), 3m));
    }

    [Theory]
    [InlineData(1, null)]
    [InlineData(2, 3)]
    [InlineData(7, 3)]
    public void The_hold_is_raised_once_the_limit_is_used_up(int answeredToday, int? expected)
    {
        Assert.Equal((decimal?)expected, FundFairUsePolicy.RequiredHold(new FundFairUseStanding(answeredToday, 2, "Free"), 3m));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(11)]
    public void The_multiplier_must_lie_between_one_and_ten(decimal multiplier)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FundFairUsePolicy.Decide(new FundFairUseStanding(0, 5, "Plus"), multiplier, 1m));
        Assert.False(new FundFairUseOptions { Mode = FundFairUseMode.Enforced, Multiplier = multiplier }.IsValid());
        Assert.True(new FundFairUseOptions { Mode = FundFairUseMode.Off, Multiplier = multiplier }.IsValid());
    }

    [Fact]
    public void Stored_limits_are_read_as_whole_counts()
    {
        Assert.Null(FundFairUsePolicy.ToDailyLimit(null));
        Assert.Equal(5, FundFairUsePolicy.ToDailyLimit(5.9m));
        Assert.Equal(0, FundFairUsePolicy.ToDailyLimit(-2m));
    }

    [Fact]
    public void Notes_carry_the_numbers_of_the_decision_in_Persian_digits()
    {
        var near = FundFairUsePolicy.Note(FundFairUsePolicy.Decide(new FundFairUseStanding(8, 10, "Pro"), 3m, 1m));
        var last = FundFairUsePolicy.Note(FundFairUsePolicy.Decide(new FundFairUseStanding(9, 10, "Pro"), 3m, 1m));
        var over = FundFairUsePolicy.Note(FundFairUsePolicy.Decide(new FundFairUseStanding(10, 10, "Pro"), 3m, 1m));

        Assert.Equal("امروز ۱ پرسش دیگر در بخش صندوق‌ها با نرخ عادی دارید؛ پس از آن هر پرسش ۳ اعتبار کسر می‌کند.", near);
        Assert.Equal("این آخرین پرسش امروز با نرخ عادی بود؛ از این پس هر پرسش در بخش صندوق‌ها ۳ اعتبار کسر می‌کند.", last);
        Assert.Equal("از سقف استفادهٔ منصفانهٔ امروز در بخش صندوق‌ها گذشته‌اید؛ این پاسخ ۳ اعتبار کسر کرد. سقف ساعت ۰۰:۰۰ به وقت تهران نو می‌شود.", over);
    }

    [Fact]
    public void The_audit_line_names_the_ordinal_limit_plan_and_multiplier()
    {
        var decision = FundFairUsePolicy.Decide(new FundFairUseStanding(5, 5, "Plus"), 3m, 1m);

        Assert.Equal("fund-fair-use: answer 6 of 5 today (Plus), x3", FundFairUsePolicy.AuditDescription(decision, "Plus"));
    }

    [Fact]
    public void Only_charged_fund_answers_are_counted()
    {
        Assert.True(FundFairUsePolicy.IsCounted(FundPortfolioBillingPolicy.AnsweredStatus));
        Assert.True(FundFairUsePolicy.IsCounted(FundHoldersBillingPolicy.AnsweredStatus));
        Assert.True(FundFairUsePolicy.IsCounted(GreenValueBuyersBillingPolicy.FundsAnsweredStatus));
        Assert.False(FundFairUsePolicy.IsCounted(GreenValueBuyersBillingPolicy.AnsweredStatus));
        Assert.False(FundFairUsePolicy.IsCounted(MajorShareholdersBillingPolicy.AnsweredStatus));
        Assert.False(FundFairUsePolicy.IsCounted(ShareholderHoldingsBillingPolicy.AnsweredStatus));
        Assert.False(FundFairUsePolicy.IsCounted(SemanticBillingCompletionStatus.NoData));
        Assert.False(FundFairUsePolicy.IsCounted(null));
    }

    // AC-12: a new question in the «صندوق‌ها» topic cannot escape the limit silently.
    [Fact]
    public void Every_question_of_the_funds_topic_is_answered_by_a_counted_capability()
    {
        var fundCapabilities = AskableQuestionCatalogContent.Questions
            .Where(question => question.TopicId == "funds")
            .Select(question => question.CapabilityCode)
            // Feature 187 (OQ-394, owner 2026-12-06): the category list reads no fund portfolio and is not counted.
            .Where(code => code != FundCategoryListCapability.Code)
            .Distinct()
            .ToArray();

        Assert.NotEmpty(fundCapabilities);
        Assert.All(fundCapabilities, code => Assert.Contains(code, FundFairUsePolicy.CapabilityCodes));
    }

    // AC-5: the day turns at 00:00 Tehran (UTC+03:30), not at UTC midnight.
    [Fact]
    public void The_day_turns_at_Tehran_midnight()
    {
        var before = TehranCalendarDay.Containing(new DateTimeOffset(2026, 12, 6, 20, 29, 0, TimeSpan.Zero)); // 23:59 Tehran
        var after = TehranCalendarDay.Containing(new DateTimeOffset(2026, 12, 6, 20, 31, 0, TimeSpan.Zero)); // 00:01 Tehran

        Assert.Equal(new DateOnly(2026, 12, 6), before.Date);
        Assert.Equal(new DateOnly(2026, 12, 7), after.Date);
        Assert.Equal(new DateTimeOffset(2026, 12, 6, 20, 30, 0, TimeSpan.Zero), before.EndUtc);
        Assert.Equal(before.EndUtc, after.StartUtc);
        Assert.Equal("2026-12-07", after.DateKey);
    }

    // AC-11: Telegram shows the note on its own line under the usage line.
    [Fact]
    public void Telegram_shows_the_note_under_the_usage_line()
    {
        var note = FundFairUsePolicy.Note(FundFairUsePolicy.Decide(new FundFairUseStanding(5, 5, "Plus"), 3m, 1m))!;
        var response = new AiQueryResponse(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.Unknown,
            ScannerPlan: null,
            ScannerTable: null,
            SymbolLookupTable: null,
            ExplainableAnswer: null,
            ConfidenceScore: null,
            TextAnswer: "پرتفوی اهرم",
            ClarificationRequired: false,
            ClarificationMessage: null,
            Usage: new UsageAccountingResult("AiQuery.Scanner", FundPortfolioBillingPolicy.AnsweredStatus, 3m, 7m, "v1", false,
                FundFairUseNote: note));

        var text = string.Join("\n", new TelegramAssistantResponseRenderer(
                new TelegramMonthlyTrendChartRenderer(), NullLogger<TelegramAssistantResponseRenderer>.Instance)
            .Render(response, "fa-IR").Select(message => message.Text)).Replace("\\", string.Empty);

        var usageAt = text.IndexOf("اعتبار: ۳ مصرف شد", StringComparison.Ordinal);
        var noteAt = text.IndexOf("از سقف استفادهٔ منصفانهٔ امروز", StringComparison.Ordinal);
        Assert.True(usageAt >= 0, text);
        Assert.True(noteAt > usageAt, text);
    }
}
