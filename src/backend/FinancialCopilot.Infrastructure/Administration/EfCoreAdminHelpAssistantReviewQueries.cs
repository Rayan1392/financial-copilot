using System.Linq.Expressions;
using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Administration;

/// <summary>
/// Feature 194 change admin-review: read-only queries over <c>HelpAssistantInteractions</c> (at most 90 days of rows,
/// kept by the retention job). Lists and counts run in PostgreSQL; only the gap grouping reads rows into memory, capped at
/// <see cref="HelpReviewRules.GapRowsLimit"/>.
/// </summary>
public sealed class EfCoreAdminHelpAssistantReviewQueries(
    ConversationDbContext conversations,
    AdminUserLookup users,
    IHelpCorpus corpus,
    TimeProvider timeProvider) : IAdminHelpAssistantReviewQueries
{
    private const string Answered = nameof(HelpDisposition.Answered);
    private const string NotInGuide = nameof(HelpDisposition.NotInGuide);
    private const string AskMainChat = nameof(HelpDisposition.AskMainChat);
    private const string OffTopic = nameof(HelpDisposition.OffTopic);
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    public async Task<HelpReviewPage> GetPageAsync(Guid tenantId, HelpReviewQuery query, CancellationToken cancellationToken)
    {
        var rows = InRange(query.FromUtc, query.ToUtc);
        var userIds = await users.ResolveAsync(tenantId, query.User?.Trim(), cancellationToken);
        if (userIds is not null)
            rows = rows.Where(row => row.UserId != null && userIds.Contains(row.UserId.Value));
        if (query.Text?.Trim() is { Length: > 0 } text)
        {
            var pattern = AdminConversationLogQueryRules.ContainsPattern(text);
            rows = rows.Where(row =>
                EF.Functions.ILike(row.Question, pattern, AdminConversationLogQueryRules.LikeEscape.ToString()) ||
                EF.Functions.ILike(row.Answer, pattern, AdminConversationLogQueryRules.LikeEscape.ToString()));
        }

        if (query.Channel is { } channel)
            rows = rows.Where(row => row.Channel == channel);

        // Chip counts use every filter except result, feedback and slow (the chips choose those).
        var chips = new HelpReviewChipCounts(
            await rows.CountAsync(row => row.Helpful == false, cancellationToken),
            await rows.CountAsync(row => row.Disposition == NotInGuide, cancellationToken),
            await rows.Where(Is(HelpReviewResult.Failure).Or(Is(HelpReviewResult.Limit))).CountAsync(cancellationToken),
            await rows.CountAsync(row => row.LatencyMilliseconds > HelpReviewRules.SlowMilliseconds, cancellationToken));

        if (query.Result is { } result)
            rows = rows.Where(Is(result));
        rows = query.Feedback switch
        {
            HelpReviewFeedback.Up => rows.Where(row => row.Helpful == true),
            HelpReviewFeedback.Down => rows.Where(row => row.Helpful == false),
            HelpReviewFeedback.None => rows.Where(row => row.Helpful == null),
            _ => rows
        };
        if (query.SlowOnly)
            rows = rows.Where(row => row.LatencyMilliseconds > HelpReviewRules.SlowMilliseconds);

        var total = await rows.CountAsync(cancellationToken);
        var page = await rows
            .OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(row => new
            {
                row.Id, row.CreatedAt, row.UserId, row.Question, row.Outcome, row.Disposition, row.Helpful, row.Channel,
                row.LatencyMilliseconds
            })
            .ToArrayAsync(cancellationToken);
        var cards = await users.LoadAsync(tenantId, page.Where(row => row.UserId is not null).Select(row => row.UserId!.Value),
            cancellationToken);
        var items = page.Select(row => new HelpReviewItem(
                row.Id, row.CreatedAt, CardOf(cards, row.UserId), HelpReviewRules.Preview(row.Question),
                HelpReviewRules.ResultOf(row.Outcome, row.Disposition), row.Helpful, row.Channel, row.LatencyMilliseconds,
                row.Outcome == HelpOutcomes.FixedAnswer))
            .ToArray();
        return new HelpReviewPage(items, query.Page, query.PageSize, total,
            total == 0 ? 0 : (int)Math.Ceiling(total / (double)query.PageSize), chips);
    }

    public async Task<HelpReviewDetail?> GetDetailAsync(Guid tenantId, Guid id, CancellationToken cancellationToken)
    {
        var row = await conversations.HelpAssistantInteractions.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (row is null) return null;

        var since = row.CreatedAt - TimeSpan.FromDays(HelpReviewRules.OtherQuestionsDays);
        var others = await conversations.HelpAssistantInteractions.AsNoTracking()
            .Where(item => item.UserKeyHash == row.UserKeyHash && item.Id != row.Id && item.CreatedAt >= since &&
                           item.CreatedAt <= row.CreatedAt.AddDays(HelpReviewRules.OtherQuestionsDays))
            .OrderByDescending(item => item.CreatedAt)
            .Take(HelpReviewRules.OtherQuestionsLimit)
            .Select(item => new { item.Id, item.CreatedAt, item.Question, item.Outcome, item.Disposition })
            .ToArrayAsync(cancellationToken);
        var cards = row.UserId is { } userId
            ? await users.LoadAsync(tenantId, [userId], cancellationToken)
            : [];
        var labels = corpus.Read().RouteLabels;
        return new HelpReviewDetail(
            row.Id, row.CreatedAt, CardOf(cards, row.UserId), row.Channel, row.Question, row.Answer,
            HelpReviewRules.ResultOf(row.Outcome, row.Disposition), row.Outcome, row.Disposition, row.FailureReason,
            row.Helpful, row.Provider, row.Model, row.UsedFallback, row.Attempts, row.InputTokens, row.CachedInputTokens,
            row.OutputTokens, row.LatencyMilliseconds, row.HistoryCount, row.CorpusHash,
            HelpAssistantInteractionRow.SplitPagePaths(row.PagePaths)
                .Select(path => new HelpReviewPageLink(path, labels.GetValueOrDefault(path)))
                .ToArray(),
            others.Select(item => new HelpReviewOtherQuestion(item.Id, item.CreatedAt, HelpReviewRules.Preview(item.Question),
                    HelpReviewRules.ResultOf(item.Outcome, item.Disposition)))
                .ToArray());
    }

    public async Task<HelpReviewSummary> GetSummaryAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        var totals = await conversations.Database.SqlQuery<TotalsRow>($"""
            SELECT count(*)::int AS "Questions",
                   count(DISTINCT "UserKeyHash")::int AS "Users",
                   count(*) FILTER (WHERE "Disposition" = 'Answered')::int AS "Answered",
                   count(*) FILTER (WHERE "Helpful" = true)::int AS "Up",
                   count(*) FILTER (WHERE "Helpful" = false)::int AS "Down",
                   coalesce(percentile_cont(0.5) WITHIN GROUP (ORDER BY "LatencyMilliseconds")
                       FILTER (WHERE "Provider" IS NOT NULL AND "Outcome" <> 'breaker_open'), 0)::float8 AS "Median",
                   coalesce(percentile_cont(0.95) WITHIN GROUP (ORDER BY "LatencyMilliseconds")
                       FILTER (WHERE "Provider" IS NOT NULL AND "Outcome" <> 'breaker_open'), 0)::float8 AS "P95",
                   coalesce(sum("InputTokens"), 0)::bigint AS "InputTokens",
                   coalesce(sum("CachedInputTokens"), 0)::bigint AS "CachedInputTokens",
                   coalesce(sum("OutputTokens"), 0)::bigint AS "OutputTokens",
                   count(*) FILTER (WHERE "UsedFallback")::int AS "Fallbacks",
                   count(*) FILTER (WHERE "Attempts" > 1)::int AS "Retried"
            FROM "HelpAssistantInteractions"
            WHERE "CreatedAt" >= {fromUtc} AND "CreatedAt" < {toUtc}
            """).SingleAsync(cancellationToken);

        var previousFrom = fromUtc - (toUtc - fromUtc);
        var previous = await conversations.HelpAssistantInteractions.AsNoTracking()
            .CountAsync(row => row.CreatedAt >= previousFrom && row.CreatedAt < fromUtc, cancellationToken);

        var groups = await conversations.Database.SqlQuery<DayRow>($"""
            SELECT ("CreatedAt" AT TIME ZONE 'Asia/Tehran')::date AS "Day", "Outcome", "Disposition", count(*)::int AS "Count"
            FROM "HelpAssistantInteractions"
            WHERE "CreatedAt" >= {fromUtc} AND "CreatedAt" < {toUtc}
            GROUP BY 1, 2, 3
            """).ToArrayAsync(cancellationToken);
        var daily = groups
            .GroupBy(row => (row.Day, Result: HelpReviewRules.ResultOf(row.Outcome, row.Disposition)))
            .Select(group => new HelpReviewDay(group.Key.Day, group.Key.Result, group.Sum(row => row.Count)))
            .OrderBy(day => day.Day).ThenBy(day => day.Result)
            .ToArray();
        var results = daily
            .GroupBy(day => day.Result)
            .Select(group => new HelpReviewCount(group.Key.ToString(), group.Sum(day => day.Count)))
            .OrderByDescending(count => count.Count)
            .ToArray();

        var pages = await conversations.Database.SqlQuery<KeyRow>($"""
            SELECT page AS "Key", count(*)::int AS "Count"
            FROM "HelpAssistantInteractions", unnest(string_to_array("PagePaths", '|')) AS page
            WHERE "CreatedAt" >= {fromUtc} AND "CreatedAt" < {toUtc} AND "PagePaths" IS NOT NULL
            GROUP BY page
            ORDER BY 2 DESC, 1
            LIMIT {HelpReviewRules.TopPagesLimit}
            """).ToArrayAsync(cancellationToken);

        var models = await InRange(fromUtc, toUtc)
            .Where(row => row.Model != null)
            .GroupBy(row => new { row.Provider, row.Model })
            .Select(group => new { group.Key.Provider, group.Key.Model, Count = group.Count() })
            .OrderByDescending(group => group.Count)
            .Take(10)
            .ToArrayAsync(cancellationToken);

        var channels = await InRange(fromUtc, toUtc)
            .GroupBy(row => row.Channel)
            .Select(group => new HelpReviewChannelUsage(group.Key, group.Count(),
                group.Sum(row => (long)row.InputTokens), group.Sum(row => (long)row.OutputTokens)))
            .ToArrayAsync(cancellationToken);

        return new HelpReviewSummary(
            totals.Questions, previous, totals.Users, totals.Answered, totals.Up, totals.Down, totals.Median, totals.P95,
            totals.InputTokens, totals.CachedInputTokens, totals.OutputTokens, totals.Fallbacks, totals.Retried,
            daily, results,
            pages.Select(page => new HelpReviewCount(page.Key, page.Count)).ToArray(),
            models.Select(model => new HelpReviewCount($"{model.Provider} · {model.Model}", model.Count)).ToArray(),
            channels.OrderByDescending(channel => channel.Questions).ToArray());
    }

    public async Task<HelpReviewGaps> GetGapsAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        var rows = await InRange(fromUtc, toUtc)
            .Where(row => row.Disposition == NotInGuide || row.Helpful == false)
            .OrderByDescending(row => row.CreatedAt)
            .Take(HelpReviewRules.GapRowsLimit + 1)
            .Select(row => new { row.Id, row.CreatedAt, row.Question, row.UserKeyHash, row.Disposition, row.Helpful })
            .ToArrayAsync(cancellationToken);
        var truncated = rows.Length > HelpReviewRules.GapRowsLimit;
        var recentSince = timeProvider.GetUtcNow() - TimeSpan.FromDays(HelpReviewRules.RecentGapDays);

        var groups = rows.Take(HelpReviewRules.GapRowsLimit)
            .GroupBy(row => HelpReviewRules.NormalizeQuestion(row.Question))
            .Where(group => group.Key.Length > 0)
            .Select(group =>
            {
                var latest = group.First(); // rows are newest first
                var notInGuide = group.Any(row => row.Disposition == NotInGuide);
                var disliked = group.Any(row => row.Helpful == false);
                return new HelpReviewGap(
                    HelpReviewRules.Preview(latest.Question),
                    group.Count(),
                    group.Select(row => row.UserKeyHash).Distinct(StringComparer.Ordinal).Count(),
                    notInGuide && disliked ? HelpReviewGapReason.Both
                        : notInGuide ? HelpReviewGapReason.NotInGuide
                        : HelpReviewGapReason.Disliked,
                    latest.CreatedAt,
                    latest.Id);
            })
            .ToArray();
        var recent = groups.Count(group => group.LastAt >= recentSince);
        return new HelpReviewGaps(
            groups.OrderByDescending(group => group.Count).ThenByDescending(group => group.LastAt)
                .Take(HelpReviewRules.GapGroupsLimit).ToArray(),
            recent,
            truncated);
    }

    public async Task<HelpReviewUsage> GetUsageTodayAsync(CancellationToken cancellationToken)
    {
        var tehranNow = timeProvider.GetUtcNow().ToOffset(TehranOffset);
        var start = new DateTimeOffset(tehranNow.Date, TehranOffset).ToUniversalTime();
        var today = InRange(start, start.AddDays(1));
        var questions = await today.CountAsync(cancellationToken);
        var calls = await today.CountAsync(row => !HelpReviewRules.NoModelCallOutcomes.Contains(row.Outcome), cancellationToken);
        var atLimit = await today.Where(row => row.Outcome == HelpOutcomes.DailyLimit)
            .Select(row => row.UserKeyHash).Distinct().CountAsync(cancellationToken);
        return new HelpReviewUsage(questions, calls, atLimit);
    }

    /// <summary>EF Core form of <see cref="HelpReviewRules.ResultOf"/>; <c>HelpReviewRulesTests</c> keep them equal.</summary>
    internal static Expression<Func<HelpAssistantInteractionRow, bool>> Is(HelpReviewResult result) => result switch
    {
        HelpReviewResult.Answered => row => row.Disposition == Answered,
        HelpReviewResult.NotInGuide => row => row.Disposition == NotInGuide,
        HelpReviewResult.AskMainChat => row => row.Disposition == AskMainChat,
        HelpReviewResult.OffTopic => row => row.Disposition == OffTopic,
        HelpReviewResult.Limit => row => (row.Disposition == null ||
                                          (row.Disposition != Answered && row.Disposition != NotInGuide &&
                                           row.Disposition != AskMainChat && row.Disposition != OffTopic)) &&
                                         (row.Outcome == HelpOutcomes.DailyLimit || row.Outcome == HelpOutcomes.GlobalLimit),
        _ => row => (row.Disposition == null ||
                     (row.Disposition != Answered && row.Disposition != NotInGuide &&
                      row.Disposition != AskMainChat && row.Disposition != OffTopic)) &&
                    row.Outcome != HelpOutcomes.DailyLimit && row.Outcome != HelpOutcomes.GlobalLimit
    };

    private IQueryable<HelpAssistantInteractionRow> InRange(DateTimeOffset fromUtc, DateTimeOffset toUtc) =>
        conversations.HelpAssistantInteractions.AsNoTracking()
            .Where(row => row.CreatedAt >= fromUtc && row.CreatedAt < toUtc);

    private static AdminConversationLogUser? CardOf(Dictionary<Guid, AdminConversationLogUser> cards, Guid? userId) =>
        userId is not { } id ? null
            : cards.GetValueOrDefault(id) ?? new AdminConversationLogUser(id, null, null, null, AdminConversationLogActorKind.Unknown);

    private sealed class TotalsRow
    {
        public int Questions { get; init; }
        public int Users { get; init; }
        public int Answered { get; init; }
        public int Up { get; init; }
        public int Down { get; init; }
        public double Median { get; init; }
        public double P95 { get; init; }
        public long InputTokens { get; init; }
        public long CachedInputTokens { get; init; }
        public long OutputTokens { get; init; }
        public int Fallbacks { get; init; }
        public int Retried { get; init; }
    }

    private sealed class DayRow
    {
        public DateOnly Day { get; init; }
        public string Outcome { get; init; } = string.Empty;
        public string? Disposition { get; init; }
        public int Count { get; init; }
    }

    private sealed class KeyRow
    {
        public string Key { get; init; } = string.Empty;
        public int Count { get; init; }
    }
}

internal static class HelpReviewPredicateExtensions
{
    /// <summary>OR of two predicates over the same parameter (rebinds the second one's parameter).</summary>
    public static Expression<Func<T, bool>> Or<T>(this Expression<Func<T, bool>> left, Expression<Func<T, bool>> right)
    {
        var parameter = left.Parameters[0];
        var body = new Rebinder(right.Parameters[0], parameter).Visit(right.Body)!;
        return Expression.Lambda<Func<T, bool>>(Expression.OrElse(left.Body, body), parameter);
    }

    private sealed class Rebinder(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }
}
