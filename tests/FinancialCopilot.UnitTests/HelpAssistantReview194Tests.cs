using Xunit;
using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Infrastructure.Administration;
using FinancialCopilot.Infrastructure.Conversations.Persistence;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 194 change admin-review: result mapping, filters and question grouping.</summary>
public sealed class HelpAssistantReview194Tests
{
    private static readonly DateTimeOffset From = DateTimeOffset.Parse("2026-12-01T20:30:00Z");

    public static TheoryData<string, string?, HelpReviewResult> Pairs => new()
    {
        { HelpOutcomes.Answered, "Answered", HelpReviewResult.Answered },
        { HelpOutcomes.FixedAnswer, "Answered", HelpReviewResult.Answered },
        { HelpOutcomes.Answered, "NotInGuide", HelpReviewResult.NotInGuide },
        { HelpOutcomes.Answered, "AskMainChat", HelpReviewResult.AskMainChat },
        { HelpOutcomes.Answered, "OffTopic", HelpReviewResult.OffTopic },
        { HelpOutcomes.DailyLimit, null, HelpReviewResult.Limit },
        { HelpOutcomes.GlobalLimit, null, HelpReviewResult.Limit },
        { HelpOutcomes.BreakerOpen, null, HelpReviewResult.Failure },
        { HelpOutcomes.Timeout, null, HelpReviewResult.Failure },
        { HelpOutcomes.ModelFailed, null, HelpReviewResult.Failure },
        { HelpOutcomes.InvalidOutput, null, HelpReviewResult.Failure },
        { "something_new", null, HelpReviewResult.Failure }
    };

    [Theory]
    [MemberData(nameof(Pairs))]
    public void ResultOf_AndTheDatabaseFilter_Agree(string outcome, string? disposition, HelpReviewResult expected)
    {
        Assert.Equal(expected, HelpReviewRules.ResultOf(outcome, disposition));

        var row = new HelpAssistantInteractionRow { Outcome = outcome, Disposition = disposition };
        foreach (var result in Enum.GetValues<HelpReviewResult>())
        {
            var matches = EfCoreAdminHelpAssistantReviewQueries.Is(result).Compile()(row);
            Assert.Equal(result == expected, matches);
        }
    }

    [Theory]
    [InlineData("answered", HelpReviewResult.Answered)]
    [InlineData("not_in_guide", HelpReviewResult.NotInGuide)]
    [InlineData("notInGuide", HelpReviewResult.NotInGuide)]
    [InlineData("FAILURE", HelpReviewResult.Failure)]
    public void ParseResult_AcceptsSnakeAndCamelCase(string value, HelpReviewResult expected) =>
        Assert.Equal(expected, HelpReviewRules.ParseResult(value));

    [Theory]
    [InlineData("1")]
    [InlineData("nope")]
    [InlineData("")]
    public void ParseResult_RejectsUnknownValues(string value) => Assert.Null(HelpReviewRules.ParseResult(value));

    [Fact]
    public void Validate_AcceptsANinetyDayTehranRange()
    {
        var query = new HelpReviewQuery(1, 20, From, From.AddDays(90));

        Assert.Empty(HelpReviewRules.Validate(query));
    }

    [Fact]
    public void Validate_RejectsLongRangesBigPagesAndUnknownChannels()
    {
        var query = new HelpReviewQuery(1, 500, From, From.AddDays(120), Channel: "telegram");

        var fields = HelpReviewRules.Validate(query).Select(error => error.Key).ToArray();

        Assert.Contains("pageSize", fields);
        Assert.Contains("fromUtc", fields);
        Assert.Contains("channel", fields);
    }

    [Fact]
    public void Validate_RejectsAnEmptyOrReversedRange() =>
        Assert.Contains(HelpReviewRules.Validate(new HelpReviewQuery(1, 20, From, From)), error => error.Key == "fromUtc");

    [Theory]
    [InlineData("چطور اشتراکم رو منتقل کنم؟", "چطور اشتراکم رو منتقل کنم")]
    [InlineData("  چطور   اشتراکم رو منتقل کنم ?! ", "چطور اشتراکم رو منتقل کنم")]
    [InlineData("كجا مي‌توانم ببينم", "کجا میتوانم ببینم")]
    [InlineData("Option GUIDE?", "option guide")]
    public void NormalizeQuestion_GroupsTheSameQuestion(string question, string expected) =>
        Assert.Equal(expected, HelpReviewRules.NormalizeQuestion(question));

    [Fact]
    public void PagePaths_JoinWithinTheColumnLimitAndSplitBack()
    {
        var many = Enumerable.Range(0, 60).Select(index => $"/guide-page-{index:00}").ToArray();

        var joined = HelpAssistantInteractionRow.JoinPagePaths(many)!;

        Assert.True(joined.Length <= HelpAssistantInteractionRow.PagePathsMaxLength);
        Assert.Equal(many.Take(HelpAssistantInteractionRow.SplitPagePaths(joined).Count), HelpAssistantInteractionRow.SplitPagePaths(joined));
        Assert.Null(HelpAssistantInteractionRow.JoinPagePaths([]));
        Assert.Empty(HelpAssistantInteractionRow.SplitPagePaths(null));
    }

    [Fact]
    public async Task ModelCalls_CountEveryAttempt()
    {
        var counter = new HelpCallCounter();
        var model = new RefusingModel(refusals: 2);

        await HelpModelCalls.CompleteAsync(model, HelpModelTarget.Primary, [], new HelpCallLimits(TimeSpan.FromSeconds(45), TimeSpan.FromSeconds(15), 4, 1), CancellationToken.None, counter);

        Assert.Equal(3, counter.Calls);
    }

    private sealed class RefusingModel(int refusals) : IHelpAssistantModel
    {
        private int left = refusals;

        public Task<HelpModelReply> CompleteAsync(HelpModelTarget target, IReadOnlyList<HelpPromptMessage> messages, CancellationToken cancellationToken)
        {
            if (left-- > 0) throw new HelpModelException("http_403:unsupported_country_region_territory", true, quickRefusal: true);
            return Task.FromResult(new HelpModelReply("OpenAI", "m", "{}", new HelpModelUsage(1, 0, 1)));
        }
    }
}
