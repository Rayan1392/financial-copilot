using System.Text;
using FinancialCopilot.Application.AI.HelpAssistant;

namespace FinancialCopilot.Application.Administration;

/// <summary>Feature 194 change admin-review: what happened to one help-assistant question, as the admin page names it.</summary>
public enum HelpReviewResult
{
    Answered,
    NotInGuide,
    AskMainChat,
    OffTopic,
    Limit,
    Failure
}

public enum HelpReviewFeedback
{
    Up,
    Down,
    None
}

public sealed record HelpReviewQuery(
    int Page,
    int PageSize,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    string? Text = null,
    string? User = null,
    HelpReviewResult? Result = null,
    HelpReviewFeedback? Feedback = null,
    string? Channel = null,
    bool SlowOnly = false);

public sealed record HelpReviewItem(
    Guid Id,
    DateTimeOffset CreatedAt,
    AdminConversationLogUser? User,
    string Question,
    HelpReviewResult Result,
    bool? Helpful,
    string Channel,
    long LatencyMilliseconds,
    bool FixedAnswer = false);

/// <summary>Counts for the quick chips, over the same range and filters except the chip's own condition.</summary>
public sealed record HelpReviewChipCounts(int Down, int NotInGuide, int Failures, int Slow);

public sealed record HelpReviewPage(
    IReadOnlyList<HelpReviewItem> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    HelpReviewChipCounts Chips);

public sealed record HelpReviewPageLink(string Path, string? Label);

public sealed record HelpReviewOtherQuestion(Guid Id, DateTimeOffset CreatedAt, string Question, HelpReviewResult Result);

public sealed record HelpReviewDetail(
    Guid Id,
    DateTimeOffset CreatedAt,
    AdminConversationLogUser? User,
    string Channel,
    string Question,
    string Answer,
    HelpReviewResult Result,
    string Outcome,
    string? Disposition,
    string? FailureReason,
    bool? Helpful,
    string? Provider,
    string? Model,
    bool UsedFallback,
    int Attempts,
    int InputTokens,
    int CachedInputTokens,
    int OutputTokens,
    long LatencyMilliseconds,
    int HistoryCount,
    string CorpusHash,
    IReadOnlyList<HelpReviewPageLink> Pages,
    IReadOnlyList<HelpReviewOtherQuestion> OtherQuestions);

public sealed record HelpReviewDay(DateOnly Day, HelpReviewResult Result, int Count);

public sealed record HelpReviewCount(string Key, int Count);

public sealed record HelpReviewSummary(
    int Questions,
    int PreviousPeriodQuestions,
    int Users,
    int Answered,
    int Up,
    int Down,
    double MedianLatencyMilliseconds,
    double P95LatencyMilliseconds,
    long InputTokens,
    long CachedInputTokens,
    long OutputTokens,
    int Fallbacks,
    int Retried,
    IReadOnlyList<HelpReviewDay> Daily,
    IReadOnlyList<HelpReviewCount> Results,
    IReadOnlyList<HelpReviewCount> Pages,
    IReadOnlyList<HelpReviewCount> Models,
    IReadOnlyList<HelpReviewChannelUsage>? Channels = null);

/// <summary>Feature 197 AC-12: questions and tokens per channel (website, mobile, Telegram support).</summary>
public sealed record HelpReviewChannelUsage(string Channel, int Questions, long InputTokens, long OutputTokens);

public enum HelpReviewGapReason
{
    NotInGuide,
    Disliked,
    Both
}

public sealed record HelpReviewGap(
    string Question,
    int Count,
    int Users,
    HelpReviewGapReason Reason,
    DateTimeOffset LastAt,
    Guid SampleId);

public sealed record HelpReviewGaps(IReadOnlyList<HelpReviewGap> Groups, int RecentGroups, bool Truncated);

public sealed record HelpReviewUsage(int QuestionsToday, int ModelCallsToday, int UsersAtDailyLimitToday);

public interface IAdminHelpAssistantReviewQueries
{
    Task<HelpReviewPage> GetPageAsync(Guid tenantId, HelpReviewQuery query, CancellationToken cancellationToken);
    Task<HelpReviewDetail?> GetDetailAsync(Guid tenantId, Guid id, CancellationToken cancellationToken);
    Task<HelpReviewSummary> GetSummaryAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);
    Task<HelpReviewGaps> GetGapsAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);
    Task<HelpReviewUsage> GetUsageTodayAsync(CancellationToken cancellationToken);
}

/// <summary>The single owner of the review page's filter limits, result mapping and question grouping.</summary>
public static class HelpReviewRules
{
    public const int DefaultPageSize = 20;
    public const int MaximumRangeDays = 90;
    public const int MaximumTextLength = 200;
    public const int QuestionPreviewLength = 200;
    public const long SlowMilliseconds = 10_000;
    public const int OtherQuestionsDays = 7;
    public const int OtherQuestionsLimit = 10;
    public const int GapGroupsLimit = 100;
    public const int GapRowsLimit = 5_000;
    public const int RecentGapDays = 7;
    public const int TopPagesLimit = 10;

    public static IReadOnlyList<int> AllowedPageSizes { get; } = [20, 50, 100];

    public static readonly string[] LimitOutcomes = [HelpOutcomes.DailyLimit, HelpOutcomes.GlobalLimit];

    /// <summary>Rows that made no model call: limits and the curated starter answers (change fixed-starter-answers).</summary>
    public static readonly string[] NoModelCallOutcomes = [.. LimitOutcomes, HelpOutcomes.FixedAnswer];

    /// <summary>Outcome + disposition → result. The EF Core filters mirror this; a unit test checks every pair.</summary>
    public static HelpReviewResult ResultOf(string outcome, string? disposition) => disposition switch
    {
        nameof(HelpDisposition.Answered) => HelpReviewResult.Answered,
        nameof(HelpDisposition.NotInGuide) => HelpReviewResult.NotInGuide,
        nameof(HelpDisposition.AskMainChat) => HelpReviewResult.AskMainChat,
        nameof(HelpDisposition.OffTopic) => HelpReviewResult.OffTopic,
        _ => LimitOutcomes.Contains(outcome) ? HelpReviewResult.Limit : HelpReviewResult.Failure
    };

    public static HelpReviewResult? ParseResult(string? value) => Parse<HelpReviewResult>(value);

    public static HelpReviewFeedback? ParseFeedback(string? value) => Parse<HelpReviewFeedback>(value);

    public static IReadOnlyList<KeyValuePair<string, string>> Validate(HelpReviewQuery query)
    {
        var errors = new List<KeyValuePair<string, string>>();
        if (query.Page < 1 || query.Page > int.MaxValue / AllowedPageSizes[^1])
            errors.Add(new("page", "Page must be a positive value within the supported range."));
        if (!AllowedPageSizes.Contains(query.PageSize))
            errors.Add(new("pageSize", "Page size must be 20, 50 or 100."));
        if (query.Text is not null && query.Text.Trim() is { Length: 0 or > MaximumTextLength })
            errors.Add(new("q", $"Search text must be 1 to {MaximumTextLength} characters."));
        if (query.User is not null && query.User.Trim() is { Length: 0 or > AdminConversationLogQueryRules.MaximumUserSearchLength })
            errors.Add(new("user", $"User search must be 1 to {AdminConversationLogQueryRules.MaximumUserSearchLength} characters."));
        if (query.Channel is not null && !HelpChannels.All.Contains(query.Channel))
            errors.Add(new("channel", "Channel must be web, mobile or telegram-support."));
        errors.AddRange(ValidateRange(query.FromUtc, query.ToUtc));
        return errors;
    }

    public static IReadOnlyList<KeyValuePair<string, string>> ValidateRange(DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        if (fromUtc >= toUtc)
            return [new("fromUtc", "The start of the date range must be before its end.")];
        // A Tehran-day range can be a few hours longer than whole UTC days; allow one extra day.
        return toUtc - fromUtc > TimeSpan.FromDays(MaximumRangeDays + 1)
            ? [new("fromUtc", $"The date range can be at most {MaximumRangeDays} days.")]
            : [];
    }

    /// <summary>
    /// The text two questions are grouped by on the gaps tab: Arabic «ي/ى/ك» as Persian, ZWNJ and tatweel removed, spaces
    /// collapsed, trailing «؟ ? ! . …» dropped, lower case.
    /// </summary>
    public static string NormalizeQuestion(string question)
    {
        var builder = new StringBuilder(question.Length);
        var space = false;
        foreach (var raw in question.Trim())
        {
            var c = raw switch
            {
                'ي' or 'ى' => 'ی',
                'ك' => 'ک',
                _ => raw
            };
            if (c is '‌' or 'ـ') continue;
            if (char.IsWhiteSpace(c))
            {
                space = builder.Length > 0;
                continue;
            }

            if (space) builder.Append(' ');
            space = false;
            builder.Append(char.ToLowerInvariant(c));
        }

        var end = builder.Length;
        while (end > 0 && builder[end - 1] is '؟' or '?' or '!' or '.' or '…' or ' ') end--;
        return builder.ToString(0, end);
    }

    public static string Preview(string text) =>
        text.Length <= QuestionPreviewLength ? text : text[..QuestionPreviewLength] + "…";

    private static T? Parse<T>(string? value) where T : struct, Enum =>
        !string.IsNullOrWhiteSpace(value) &&
        !int.TryParse(value, out _) &&
        Enum.TryParse<T>(value.Trim().Replace("_", string.Empty), ignoreCase: true, out var parsed) &&
        Enum.IsDefined(parsed)
            ? parsed
            : null;
}
