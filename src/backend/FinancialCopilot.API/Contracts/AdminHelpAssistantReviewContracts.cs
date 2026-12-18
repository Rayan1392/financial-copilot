namespace FinancialCopilot.API.Contracts;

// Feature 194 change admin-review. Result values: answered, notInGuide, askMainChat, offTopic, limit, failure.
// Gap reasons: notInGuide, disliked, both. Times are UTC; days are Tehran calendar days (yyyy-MM-dd).

public sealed record AdminHelpReviewItemHttpResponse(
    Guid Id,
    DateTimeOffset CreatedAtUtc,
    AdminConversationLogUserHttpResponse? User,
    string Question,
    string Result,
    bool? Helpful,
    string Channel,
    long LatencyMilliseconds);

public sealed record AdminHelpReviewChipsHttpResponse(int Down, int NotInGuide, int Failures, int Slow);

public sealed record AdminHelpReviewPageHttpResponse(
    IReadOnlyList<AdminHelpReviewItemHttpResponse> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    AdminHelpReviewChipsHttpResponse Chips);

public sealed record AdminHelpReviewPageLinkHttpResponse(string Path, string? Label);

public sealed record AdminHelpReviewOtherQuestionHttpResponse(Guid Id, DateTimeOffset CreatedAtUtc, string Question, string Result);

public sealed record AdminHelpReviewDetailHttpResponse(
    Guid Id,
    DateTimeOffset CreatedAtUtc,
    AdminConversationLogUserHttpResponse? User,
    string Channel,
    string Question,
    string Answer,
    string Result,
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
    IReadOnlyList<AdminHelpReviewPageLinkHttpResponse> Pages,
    IReadOnlyList<AdminHelpReviewOtherQuestionHttpResponse> OtherQuestions);

public sealed record AdminHelpReviewDayHttpResponse(string Day, string Result, int Count);

public sealed record AdminHelpReviewCountHttpResponse(string Key, string? Label, int Count);

public sealed record AdminHelpReviewSummaryHttpResponse(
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
    IReadOnlyList<AdminHelpReviewDayHttpResponse> Daily,
    IReadOnlyList<AdminHelpReviewCountHttpResponse> Results,
    IReadOnlyList<AdminHelpReviewCountHttpResponse> Pages,
    IReadOnlyList<AdminHelpReviewCountHttpResponse> Models,
    IReadOnlyList<AdminHelpReviewChannelHttpResponse> Channels);

/// <summary>Feature 197: questions and tokens per channel.</summary>
public sealed record AdminHelpReviewChannelHttpResponse(string Channel, int Questions, long InputTokens, long OutputTokens);

/// <summary>Feature 197 FR-18: one Telegram support chat on the admin tab. State: active, pausedByHumanReply, pausedByAdmin.</summary>
public sealed record AdminTelegramSupportConversationHttpResponse(
    Guid Id,
    string? DisplayName,
    string State,
    DateTimeOffset? PausedUntilUtc,
    bool NeedsHuman,
    DateTimeOffset? LastCustomerMessageAtUtc,
    DateTimeOffset? LastHumanReplyAtUtc,
    DateTimeOffset UpdatedAtUtc,
    int AnswersToday,
    bool HasWaitingQuestion = false);

/// <summary>
/// Change answer-on-resume: what resume did with the waiting question. Outcome: answered, nothing_waiting, too_old,
/// limited, disabled, superseded or send_failed. The chat is resumed in every case.
/// </summary>
public sealed record AdminTelegramSupportResumeHttpResponse(string Outcome);

public sealed record AdminTelegramSupportPageHttpResponse(
    IReadOnlyList<AdminTelegramSupportConversationHttpResponse> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    int NeedsHumanCount,
    bool Enabled);

public sealed record AdminHelpReviewGapHttpResponse(
    string Question,
    int Count,
    int Users,
    string Reason,
    DateTimeOffset LastAtUtc,
    Guid SampleId);

public sealed record AdminHelpReviewGapsHttpResponse(
    IReadOnlyList<AdminHelpReviewGapHttpResponse> Groups,
    int RecentGroups,
    bool Truncated);

public sealed record AdminHelpReviewStatusHttpResponse(
    bool Enabled,
    string Provider,
    string BaseHost,
    string Model,
    string? FallbackProvider,
    string? FallbackModel,
    bool ProductGuideUsesHelpEngine,
    string Breaker,
    int DailyLimitPerUser,
    int GlobalDailyLimit,
    int RetentionDays,
    string CorpusHash,
    int CorpusCharacters,
    int QuestionsToday,
    int ModelCallsToday,
    int UsersAtDailyLimitToday,
    AdminHelpReviewEgressHttpResponse Egress);

/// <summary>
/// BUG-171: the AI egress path. <c>State</c> is <c>direct</c> (no tunnel), <c>reachable</c>, <c>unreachable</c> or
/// <c>unknown</c> (not probed yet); <c>Reason</c> starts with the failing step (proxy_connect, socks_connect, tls).
/// </summary>
public sealed record AdminHelpReviewEgressHttpResponse(string State, string? Reason, DateTimeOffset? CheckedAtUtc, int? LatencyMilliseconds);
