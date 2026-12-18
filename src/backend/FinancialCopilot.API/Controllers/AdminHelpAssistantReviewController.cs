using System.Globalization;
using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.AI.ProductGuide;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Infrastructure.AI.Egress;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.API.Controllers;

/// <summary>Feature 194 change admin-review: read-only review of stored help-assistant questions for administrators.</summary>
[ApiController]
[Route("api/v1/admin/help-assistant")]
[Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class AdminHelpAssistantReviewController(
    ICurrentActorContext actorContext,
    IAdminHelpAssistantReviewQueries queries,
    HelpAssistantOptions options,
    HelpAssistantBreaker breaker,
    IHelpCorpus corpus,
    IOptions<AiEgressOptions> egressOptions,
    AiEgressState egressState) : ControllerBase
{
    [HttpGet("interactions")]
    public async Task<ActionResult<AdminHelpReviewPageHttpResponse>> GetPage(
        [FromQuery] DateTimeOffset fromUtc,
        [FromQuery] DateTimeOffset toUtc,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = HelpReviewRules.DefaultPageSize,
        [FromQuery] string? q = null,
        [FromQuery] string? user = null,
        [FromQuery] string? result = null,
        [FromQuery] string? feedback = null,
        [FromQuery] string? channel = null,
        [FromQuery] bool slow = false,
        CancellationToken cancellationToken = default)
    {
        HelpReviewResult? parsedResult = null;
        if (result is not null && (parsedResult = HelpReviewRules.ParseResult(result)) is null)
            ModelState.AddModelError("result", "Result is not a known value.");
        HelpReviewFeedback? parsedFeedback = null;
        if (feedback is not null && (parsedFeedback = HelpReviewRules.ParseFeedback(feedback)) is null)
            ModelState.AddModelError("feedback", "Feedback must be up, down or none.");

        var query = new HelpReviewQuery(page, pageSize, fromUtc, toUtc, q, user, parsedResult, parsedFeedback,
            string.IsNullOrWhiteSpace(channel) ? null : channel.Trim(), slow);
        foreach (var error in HelpReviewRules.Validate(query))
            ModelState.AddModelError(error.Key, error.Value);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        try
        {
            var found = await queries.GetPageAsync(actorContext.Actor.TenantId, query, cancellationToken);
            return Ok(new AdminHelpReviewPageHttpResponse(
                found.Items.Select(item => new AdminHelpReviewItemHttpResponse(
                    item.Id, item.CreatedAt, MapUser(item.User), item.Question, Code(item.Result), item.Helpful, item.Channel,
                    item.LatencyMilliseconds)).ToArray(),
                found.Page, found.PageSize, found.TotalCount, found.TotalPages,
                new AdminHelpReviewChipsHttpResponse(found.Chips.Down, found.Chips.NotInGuide, found.Chips.Failures, found.Chips.Slow)));
        }
        catch (AdminConversationLogUserSearchTooBroadException)
        {
            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = AdminConversationLogUserSearchTooBroadException.Code,
                Detail = $"The user filter matches more than {AdminConversationLogQueryRules.MaximumMatchedUsers} users. Narrow the search.",
                Type = $"urn:financial-copilot:problem:{AdminConversationLogUserSearchTooBroadException.Code}"
            };
            problem.Extensions["code"] = AdminConversationLogUserSearchTooBroadException.Code;
            problem.Extensions["correlationId"] = HttpContext.TraceIdentifier;
            return BadRequest(problem);
        }
    }

    [HttpGet("interactions/{id:guid}")]
    public async Task<ActionResult<AdminHelpReviewDetailHttpResponse>> GetDetail(Guid id, CancellationToken cancellationToken)
    {
        var detail = await queries.GetDetailAsync(actorContext.Actor.TenantId, id, cancellationToken);
        if (detail is null) return NotFound();
        return Ok(new AdminHelpReviewDetailHttpResponse(
            detail.Id, detail.CreatedAt, MapUser(detail.User), detail.Channel, detail.Question, detail.Answer, Code(detail.Result),
            detail.Outcome, detail.Disposition, detail.FailureReason, detail.Helpful, detail.Provider, detail.Model,
            detail.UsedFallback, detail.Attempts, detail.InputTokens, detail.CachedInputTokens, detail.OutputTokens,
            detail.LatencyMilliseconds, detail.HistoryCount, detail.CorpusHash,
            detail.Pages.Select(link => new AdminHelpReviewPageLinkHttpResponse(link.Path, link.Label)).ToArray(),
            detail.OtherQuestions.Select(other => new AdminHelpReviewOtherQuestionHttpResponse(
                other.Id, other.CreatedAt, other.Question, Code(other.Result))).ToArray()));
    }

    [HttpGet("summary")]
    public async Task<ActionResult<AdminHelpReviewSummaryHttpResponse>> GetSummary(
        [FromQuery] DateTimeOffset fromUtc,
        [FromQuery] DateTimeOffset toUtc,
        CancellationToken cancellationToken)
    {
        if (RangeErrors(fromUtc, toUtc) is { } invalid) return invalid;
        var summary = await queries.GetSummaryAsync(fromUtc, toUtc, cancellationToken);
        var labels = corpus.Read().RouteLabels;
        return Ok(new AdminHelpReviewSummaryHttpResponse(
            summary.Questions, summary.PreviousPeriodQuestions, summary.Users, summary.Answered, summary.Up, summary.Down,
            summary.MedianLatencyMilliseconds, summary.P95LatencyMilliseconds, summary.InputTokens, summary.CachedInputTokens,
            summary.OutputTokens, summary.Fallbacks, summary.Retried,
            summary.Daily.Select(day => new AdminHelpReviewDayHttpResponse(
                day.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Code(day.Result), day.Count)).ToArray(),
            summary.Results.Select(count => new AdminHelpReviewCountHttpResponse(
                Code(Enum.Parse<HelpReviewResult>(count.Key)), null, count.Count)).ToArray(),
            summary.Pages.Select(count => new AdminHelpReviewCountHttpResponse(
                count.Key, labels.GetValueOrDefault(count.Key), count.Count)).ToArray(),
            summary.Models.Select(count => new AdminHelpReviewCountHttpResponse(count.Key, null, count.Count)).ToArray(),
            (summary.Channels ?? []).Select(channel => new AdminHelpReviewChannelHttpResponse(
                channel.Channel, channel.Questions, channel.InputTokens, channel.OutputTokens)).ToArray()));
    }

    [HttpGet("gaps")]
    public async Task<ActionResult<AdminHelpReviewGapsHttpResponse>> GetGaps(
        [FromQuery] DateTimeOffset fromUtc,
        [FromQuery] DateTimeOffset toUtc,
        CancellationToken cancellationToken)
    {
        if (RangeErrors(fromUtc, toUtc) is { } invalid) return invalid;
        var gaps = await queries.GetGapsAsync(fromUtc, toUtc, cancellationToken);
        return Ok(new AdminHelpReviewGapsHttpResponse(
            gaps.Groups.Select(gap => new AdminHelpReviewGapHttpResponse(
                gap.Question, gap.Count, gap.Users, Code(gap.Reason), gap.LastAt, gap.SampleId)).ToArray(),
            gaps.RecentGroups,
            gaps.Truncated));
    }

    [HttpGet("status")]
    public async Task<ActionResult<AdminHelpReviewStatusHttpResponse>> GetStatus(CancellationToken cancellationToken)
    {
        var usage = await queries.GetUsageTodayAsync(cancellationToken);
        var view = corpus.Read();
        var host = Uri.TryCreate(options.Primary.ResolvedBaseUrl, UriKind.Absolute, out var uri) ? uri.Host : string.Empty;
        return Ok(new AdminHelpReviewStatusHttpResponse(
            options.Enabled,
            options.Primary.Provider,
            host,
            options.Primary.Model,
            options.HasFallback ? options.Fallback.Provider : null,
            options.HasFallback ? options.Fallback.Model : null,
            ProductGuideAnswerModelSelector.UsesHelpEngine(options),
            breaker.State,
            options.DailyLimitPerUser,
            options.GlobalDailyLimit,
            options.RetentionDays,
            view.Hash,
            view.Text.Length,
            usage.QuestionsToday,
            usage.ModelCallsToday,
            usage.UsersAtDailyLimitToday,
            Egress()));
    }

    /// <summary>BUG-171: the AI egress path probe, so a stuck tunnel is visible next to the helper's failures.</summary>
    private AdminHelpReviewEgressHttpResponse Egress()
    {
        if (!egressOptions.Value.ProxyEnabled)
            return new AdminHelpReviewEgressHttpResponse("direct", null, null, null);
        var snapshot = egressState.Current;
        var stateCode = snapshot.Reachable switch { true => "reachable", false => "unreachable", null => "unknown" };
        return new AdminHelpReviewEgressHttpResponse(
            stateCode, snapshot.Error, snapshot.CheckedAt, snapshot.Latency is { } latency ? (int)latency.TotalMilliseconds : null);
    }

    private ActionResult? RangeErrors(DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        foreach (var error in HelpReviewRules.ValidateRange(fromUtc, toUtc))
            ModelState.AddModelError(error.Key, error.Value);
        return ModelState.IsValid ? null : ValidationProblem(ModelState);
    }

    /// <summary>camelCase name of an enum value, e.g. <c>NotInGuide</c> → <c>notInGuide</c>.</summary>
    internal static string Code<T>(T value) where T : struct, Enum
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static AdminConversationLogUserHttpResponse? MapUser(AdminConversationLogUser? user) =>
        user is null
            ? null
            : new(user.UserId, user.DisplayName, user.Email, user.MaskedMobile, user.HasUserAccount, user.ActorKind.ToString(),
                user.ApiClientName);
}
