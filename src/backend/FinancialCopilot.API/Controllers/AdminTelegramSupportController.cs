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
                item.LastHumanReplyAt, item.UpdatedAt, item.AnswersToday)).ToArray(),
            found.Page, found.PageSize, found.TotalCount, found.TotalPages, found.NeedsHumanCount, options.TelegramSupport.Enabled));
    }

    [HttpPost("{id:guid}/pause")]
    [Authorize(Policy = AuthorizationPolicies.DataAdmin)]
    public Task<IActionResult> Pause(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, "paused", manage.PauseAsync, cancellationToken);

    [HttpPost("{id:guid}/resume")]
    [Authorize(Policy = AuthorizationPolicies.DataAdmin)]
    public Task<IActionResult> Resume(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, "resumed", manage.ResumeAsync, cancellationToken);

    private async Task<IActionResult> ChangeAsync(
        Guid id, string action, Func<Guid, CancellationToken, Task<bool>> change, CancellationToken cancellationToken)
    {
        if (!await change(id, cancellationToken))
            return NotFound();
        logger.LogInformation("Telegram support conversation {ConversationId} AI {Action} by admin {ActorId}.",
            id, action, actorContext.Actor.UserId);
        return NoContent();
    }

    private static string StateCode(SupportAiState state) => state switch
    {
        SupportAiState.PausedByHumanReply => "pausedByHumanReply",
        SupportAiState.PausedByAdmin => "pausedByAdmin",
        _ => "active"
    };
}
