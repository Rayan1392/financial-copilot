using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Domain.HelpAssistant;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 197 FR-18: the «پشتیبانی تلگرام» admin tab — list of support chats and stopping or restarting AI in one chat.
/// Reading follows the help-assistant review page; changing a chat needs a data admin and is logged.
/// </summary>
[ApiController]
[Route("api/v1/admin/help-assistant/telegram-conversations")]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class AdminTelegramSupportController(
    IAdminTelegramSupportQueries queries,
    ManageSupportConversation manage,
    HelpAssistantOptions options,
    ICurrentActorContext actorContext,
    TimeProvider time,
    ILogger<AdminTelegramSupportController> logger) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    public async Task<ActionResult<AdminTelegramSupportPageHttpResponse>> GetPage(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? state = null,
        [FromQuery] bool? needsHuman = null,
        CancellationToken cancellationToken = default)
    {
        SupportConversationStateFilter? parsedState = state switch
        {
            null or "" => null,
            "active" => SupportConversationStateFilter.Active,
            "paused" => SupportConversationStateFilter.Paused,
            _ => null
        };
        if (state is { Length: > 0 } && parsedState is null)
            ModelState.AddModelError("state", "State must be active or paused.");
        var query = new SupportConversationQuery(page, pageSize, parsedState, needsHuman);
        foreach (var error in SupportConversationRules.Validate(query))
            ModelState.AddModelError(error.Key, error.Value);
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var found = await queries.GetPageAsync(query, time.GetUtcNow(), cancellationToken);
        return Ok(new AdminTelegramSupportPageHttpResponse(
            found.Items.Select(item => new AdminTelegramSupportConversationHttpResponse(
                item.Id, item.DisplayName, StateCode(item.State), item.PausedUntil, item.NeedsHuman, item.LastCustomerMessageAt,
                item.LastHumanReplyAt, item.UpdatedAt, item.AnswersToday, item.HasWaitingQuestion)).ToArray(),
            found.Page, found.PageSize, found.TotalCount, found.TotalPages, found.NeedsHumanCount, options.TelegramSupport.Enabled));
    }

    [HttpPost("{id:guid}/pause")]
    [Authorize(Policy = AuthorizationPolicies.DataAdmin)]
    public async Task<IActionResult> Pause(Guid id, CancellationToken cancellationToken)
    {
        if (!await manage.PauseAsync(id, cancellationToken))
            return NotFound();
        logger.LogInformation("Telegram support conversation {ConversationId} AI paused by admin {ActorId}.",
            id, actorContext.Actor.UserId);
        return NoContent();
    }

    /// <summary>Change answer-on-resume: resumes AI and answers the question that waited during the pause, if fresh.</summary>
    [HttpPost("{id:guid}/resume")]
    [Authorize(Policy = AuthorizationPolicies.DataAdmin)]
    public async Task<ActionResult<AdminTelegramSupportResumeHttpResponse>> Resume(Guid id, CancellationToken cancellationToken)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var outcome = await manage.ResumeAsync(id, cancellationToken);
        if (outcome == SupportResumeOutcome.NotFound)
            return NotFound();
        var code = OutcomeCode(outcome);
        // FR-8: one line per resume with the outcome and timing; never the waiting text.
        logger.LogInformation("Telegram support conversation {ConversationId} AI resumed by admin {ActorId}: waiting question {Outcome} in {LatencyMs} ms.",
            id, actorContext.Actor.UserId, code, (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        return Ok(new AdminTelegramSupportResumeHttpResponse(code));
    }

    private static string OutcomeCode(SupportResumeOutcome outcome) => outcome switch
    {
        SupportResumeOutcome.Answered => "answered",
        SupportResumeOutcome.TooOld => "too_old",
        SupportResumeOutcome.Limited => "limited",
        SupportResumeOutcome.Disabled => "disabled",
        SupportResumeOutcome.Superseded => "superseded",
        SupportResumeOutcome.SendFailed => "send_failed",
        _ => "nothing_waiting"
    };

    private static string StateCode(SupportAiState state) => state switch
    {
        SupportAiState.PausedByHumanReply => "pausedByHumanReply",
        SupportAiState.PausedByAdmin => "pausedByAdmin",
        _ => "active"
    };
}
