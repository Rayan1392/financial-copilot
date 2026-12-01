using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;
using FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>Feature 175: the signed-in actor's own setting for monthly production and sales alerts.</summary>
[ApiController]
[Route("api/v1/monthly-activity-alerts")]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MonthlyActivityAlertsController(
    ICurrentActorContext actorContext,
    IMonthlyActivityAlertSettingsUseCases settings,
    MonthlyActivityAlertOptions options) : ControllerBase
{
    [HttpGet("me")]
    [Authorize(Policy = AuthorizationPolicies.WatchlistReadSelf)]
    public async Task<ActionResult<MonthlyActivityAlertSettingsResponse>> GetMine(CancellationToken cancellationToken)
    {
        if (!options.Enabled) return NotFound();
        return Ok(Map(await settings.GetAsync(Actor(), cancellationToken)));
    }

    [HttpPut("me")]
    [Authorize(Policy = AuthorizationPolicies.WatchlistWriteSelf)]
    public async Task<ActionResult<MonthlyActivityAlertSettingsResponse>> UpdateMine(
        UpdateMonthlyActivityAlertSettingsRequest request,
        CancellationToken cancellationToken)
    {
        if (!options.Enabled) return NotFound();
        if (!Enum.TryParse<MonthlyActivityAlertScope>(request.Scope, true, out var scope) || !Enum.IsDefined(scope))
        {
            ModelState.AddModelError(nameof(request.Scope), "Scope must be FollowedSymbols or AllCompanies.");
        }

        if (!Enum.TryParse<MonthlyActivityAlertMode>(request.Mode, true, out var mode) || !Enum.IsDefined(mode))
        {
            ModelState.AddModelError(nameof(request.Mode), "Mode must be BigMoves or AllImportantChanges.");
        }

        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var result = await settings.UpdateAsync(
            Actor(),
            new UpdateMonthlyActivityAlertSettings(request.Enabled, scope, mode, request.MonthlyCreditCap, request.Version),
            cancellationToken);
        switch (result.Outcome)
        {
            case UpdateMonthlyActivityAlertOutcome.Saved:
                return Ok(Map(result.Settings!));
            case UpdateMonthlyActivityAlertOutcome.VersionConflict:
                return Conflict(new ProblemDetails
                {
                    Title = "The setting was changed elsewhere.",
                    Detail = "Load the setting again and repeat the change.",
                    Status = StatusCodes.Status409Conflict
                });
            default:
                ModelState.AddModelError(
                    nameof(request.MonthlyCreditCap),
                    $"Monthly credit cap must be {MonthlyActivityAlertSubscription.MinimumMonthlyCap} to {MonthlyActivityAlertSubscription.MaximumMonthlyCap}.");
                return ValidationProblem(ModelState);
        }
    }

    private AlertActor Actor() =>
        new(actorContext.Actor.TenantId, actorContext.Actor.ActorId, actorContext.Actor.ActorType.ToString());

    private static MonthlyActivityAlertSettingsResponse Map(MonthlyActivityAlertSettings value) =>
        new(value.Enabled, value.Scope.ToString(), value.Mode.ToString(), value.MonthlyCreditCap, value.Version,
            value.FollowedCompanies, value.CreditsPerMessage, value.CreditsUsedThisMonth, value.TelegramLinked,
            value.EstimateMonths,
            value.Estimates
                .Select(item => new MonthlyActivityAlertModeEstimateResponse(item.Mode.ToString(), item.MessagesPerMonth, item.CreditsPerMonth))
                .ToArray(),
            value.InAppDelivery);
}
