using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Application.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

[ApiController]
[Route("api/v1/admin")]
[Authorize]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class AdminManagementController(
    ICurrentActorContext actorContext,
    IAdminManagementService administration,
    IAdminUserQueries userQueries,
    IAdminChatHistoryQueries chatHistoryQueries,
    IAuthorizationService authorizationService) : ControllerBase
{
    [HttpGet("users")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    public Task<IReadOnlyCollection<AdminUserView>> GetUsers([FromQuery] string? search, [FromQuery] int limit = 50, CancellationToken cancellationToken = default) =>
        administration.SearchUsersAsync(Actor.TenantId, search, limit, cancellationToken);

    [HttpGet("users/analytics")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    public async Task<AdminUserAnalyticsCube> GetUserAnalytics(CancellationToken cancellationToken)
    {
        var canReadSubscription = (await authorizationService
            .AuthorizeAsync(User, resource: null, AuthorizationPolicies.AdminSubscriptionsRead)).Succeeded;
        return await userQueries.GetAnalyticsAsync(Actor.TenantId, canReadSubscription, cancellationToken);
    }

    [HttpGet("users/analytics/credits")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    [Authorize(Policy = AuthorizationPolicies.AdminSubscriptionsRead)]
    [Authorize(Policy = AuthorizationPolicies.AdminUsageLedgerRead)]
    public Task<AdminCreditReport> GetCreditReport(CancellationToken cancellationToken) =>
        userQueries.GetCreditReportAsync(Actor.TenantId, cancellationToken);

    [HttpGet("users/analytics/credits/users")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    [Authorize(Policy = AuthorizationPolicies.AdminSubscriptionsRead)]
    [Authorize(Policy = AuthorizationPolicies.AdminUsageLedgerRead)]
    public Task<AdminCreditUsersPage> GetCreditUsers(
        [FromQuery] AdminCreditUsersQuery query,
        CancellationToken cancellationToken) =>
        userQueries.GetCreditUsersAsync(Actor.TenantId, query, cancellationToken);

    [HttpGet("users/analytics/credits/users.csv")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    [Authorize(Policy = AuthorizationPolicies.AdminSubscriptionsRead)]
    [Authorize(Policy = AuthorizationPolicies.AdminUsageLedgerRead)]
    public async Task<IActionResult> ExportCreditUsers(
        [FromQuery] AdminCreditUsersQuery query,
        CancellationToken cancellationToken)
    {
        var export = await userQueries.ExportCreditUsersAsync(
            Actor.TenantId, query with { Cursor = null }, AdminCreditUsersCsv.MaximumRows, cancellationToken);
        var fileName = $"sapio-user-credits-{export.AsOfUtc:yyyyMMdd-HHmm}.csv";
        return File(AdminCreditUsersCsv.Write(export), "text/csv; charset=utf-8", fileName);
    }

    [HttpGet("users/{userId:guid}")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    public Task<AdminUserView> GetUser(Guid userId, CancellationToken cancellationToken) =>
        administration.GetUserAsync(Actor.TenantId, userId, cancellationToken);

    [HttpGet("users/directory")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    public async Task<ActionResult<AdminUserDirectoryPage>> GetUserDirectory([FromQuery] AdminUserDirectoryQuery query, CancellationToken cancellationToken)
    {
        var canReadSubscription = (await authorizationService.AuthorizeAsync(User, resource: null, AuthorizationPolicies.AdminSubscriptionsRead)).Succeeded;
        if (!canReadSubscription && !string.IsNullOrWhiteSpace(query.CurrentPlanCode))
        {
            return Forbid();
        }
        var canReadCredits = (await authorizationService.AuthorizeAsync(User, resource: null, AuthorizationPolicies.AdminUsageLedgerRead)).Succeeded;
        var canManageSubscription = (await authorizationService.AuthorizeAsync(User, resource: null, AuthorizationPolicies.AdminSubscriptionsManage)).Succeeded;
        var canAdjustCredits = (await authorizationService.AuthorizeAsync(User, resource: null, AuthorizationPolicies.AdminCreditsAdjust)).Succeeded;
        var canResolveBillingAccount = canReadSubscription || canReadCredits || canManageSubscription || canAdjustCredits;
        return await userQueries.GetDirectoryAsync(Actor.TenantId, query, canReadSubscription, canReadCredits, canResolveBillingAccount, cancellationToken);
    }

    [HttpGet("users/subscriptions/{planCode}")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    [Authorize(Policy = AuthorizationPolicies.AdminSubscriptionsRead)]
    public Task<AdminSubscriptionUsersPage> GetSubscriptionUsers(
        string planCode,
        [FromQuery] AdminSubscriptionUsersQuery query,
        CancellationToken cancellationToken) =>
        userQueries.GetSubscriptionUsersAsync(Actor.TenantId, planCode, query, cancellationToken);

    [HttpGet("users/{userId:guid}/customer-360")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    public async Task<AdminCustomer360View> GetCustomer360(Guid userId, CancellationToken cancellationToken)
    {
        var permissions = new AdminCustomer360Permissions(
            (await authorizationService.AuthorizeAsync(User, resource: null, AuthorizationPolicies.AdminSubscriptionsRead)).Succeeded,
            (await authorizationService.AuthorizeAsync(User, resource: null, AuthorizationPolicies.AdminUsageLedgerRead)).Succeeded,
            (await authorizationService.AuthorizeAsync(User, resource: null, AuthorizationPolicies.AdminBillingAuditRead)).Succeeded,
            (await authorizationService.AuthorizeAsync(User, resource: null, AuthorizationPolicies.AdminCreditsAdjust)).Succeeded);
        return await userQueries.GetCustomer360Async(Actor.TenantId, userId, permissions, cancellationToken);
    }

    [HttpGet("users/{userId:guid}/chat-history")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    public async Task<ActionResult<AdminChatHistoryPage>> GetCustomerChatHistory(
        Guid userId,
        [FromQuery] int page = 1,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || page > int.MaxValue / 20)
        {
            return BadRequest("Page must be a positive value within the supported range.");
        }

        return Ok(await chatHistoryQueries.GetPageAsync(Actor.TenantId, userId, page, cancellationToken));
    }

    [HttpGet("users/{userId:guid}/chat-history/{turnId:guid}")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    public async Task<ActionResult<AdminChatHistoryTurn>> GetCustomerChatHistoryTurn(
        Guid userId,
        Guid turnId,
        CancellationToken cancellationToken) =>
        (await chatHistoryQueries.GetTurnAsync(
            Actor.TenantId,
            userId,
            Actor.ActorId,
            Actor.ActorType.ToString(),
            HttpContext.TraceIdentifier,
            turnId,
            cancellationToken)) is { } turn ? Ok(turn) : NotFound();

    [HttpGet("users/{userId:guid}/customer-360/credits")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    [Authorize(Policy = AuthorizationPolicies.AdminUsageLedgerRead)]
    public Task<AdminCreditHistoryPage> GetCustomerCreditHistory(
        Guid userId,
        [FromQuery] int pageSize = 50,
        [FromQuery] string? cursor = null,
        CancellationToken cancellationToken = default) =>
        userQueries.GetCreditHistoryAsync(Actor.TenantId, userId, pageSize, cursor, cancellationToken);

    [HttpGet("users/{userId:guid}/customer-360/purchases")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersRead)]
    [Authorize(Policy = AuthorizationPolicies.AdminBillingAuditRead)]
    public Task<AdminPurchaseHistoryPage> GetCustomerPurchaseHistory(
        Guid userId,
        [FromQuery] int pageSize = 50,
        [FromQuery] string? cursor = null,
        CancellationToken cancellationToken = default) =>
        userQueries.GetPurchaseHistoryAsync(Actor.TenantId, userId, pageSize, cursor, cancellationToken);

    [HttpPatch("users/{userId:guid}/status")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersManage)]
    public Task<AdminUserView> ChangeUserStatus(Guid userId, AdminUserStatusRequest request, CancellationToken cancellationToken) =>
        administration.ChangeUserStatusAsync(userId, new AdminUserStatusChange(request.IsEnabled, request.Unlock, request.Reason), Context(FinancialCopilotPermissions.AdminUsersManage, request.Reason), cancellationToken);

    [HttpPost("users/{userId:guid}/sessions/revoke")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsersManage)]
    public Task<int> RevokeUserSessions(Guid userId, AdminReasonRequest request, CancellationToken cancellationToken) =>
        administration.RevokeUserSessionsAsync(userId, Context(FinancialCopilotPermissions.AdminUsersManage, request.Reason), cancellationToken);

    [HttpPut("users/{userId:guid}/roles")]
    [Authorize(Policy = AuthorizationPolicies.AdminRolesManage)]
    public Task<AdminUserView> SetUserRoles(Guid userId, AdminUserRolesRequest request, CancellationToken cancellationToken) =>
        administration.SetUserRolesAsync(userId, request.RoleIds, Context(FinancialCopilotPermissions.AdminRolesManage, request.Reason), cancellationToken);

    [HttpGet("roles")]
    [Authorize(Policy = AuthorizationPolicies.AdminRolesRead)]
    public Task<IReadOnlyCollection<AdminRoleView>> GetRoles(CancellationToken cancellationToken) =>
        administration.GetRolesAsync(cancellationToken);

    [HttpPost("roles")]
    [Authorize(Policy = AuthorizationPolicies.AdminRolesManage)]
    public Task<AdminRoleView> CreateRole(AdminRoleCreateRequest request, CancellationToken cancellationToken) =>
        administration.CreateRoleAsync(new AdminRoleUpsert(request.Name, request.Reason), Context(FinancialCopilotPermissions.AdminRolesManage, request.Reason), cancellationToken);

    [HttpPatch("roles/{roleId:guid}")]
    [Authorize(Policy = AuthorizationPolicies.AdminRolesManage)]
    public Task<AdminRoleView> UpdateRole(Guid roleId, AdminRoleUpdateRequest request, CancellationToken cancellationToken) =>
        administration.UpdateRoleAsync(roleId, new AdminRoleChange(request.Name, request.IsEnabled, request.Reason), Context(FinancialCopilotPermissions.AdminRolesManage, request.Reason), cancellationToken);

    [HttpPut("roles/{roleId:guid}/permissions")]
    [Authorize(Policy = AuthorizationPolicies.AdminPermissionsManage)]
    public Task<AdminRoleView> SetRolePermissions(Guid roleId, AdminRolePermissionsRequest request, CancellationToken cancellationToken) =>
        administration.SetRolePermissionsAsync(roleId, request.PermissionCodes, Context(FinancialCopilotPermissions.AdminPermissionsManage, request.Reason), cancellationToken);

    [HttpGet("permissions")]
    [Authorize(Policy = AuthorizationPolicies.AdminPermissionsRead)]
    public Task<IReadOnlyCollection<string>> GetPermissions(CancellationToken cancellationToken) =>
        administration.GetPermissionsAsync(cancellationToken);

    [HttpGet("tenants")]
    [Authorize(Policy = AuthorizationPolicies.AdminTenantsRead)]
    public Task<IReadOnlyCollection<AdminTenantView>> GetTenants(CancellationToken cancellationToken) =>
        administration.GetTenantsAsync(Actor.TenantId, cancellationToken);

    [HttpGet("tenants/{tenantId:guid}/members")]
    [Authorize(Policy = AuthorizationPolicies.AdminTenantsRead)]
    public Task<IReadOnlyCollection<AdminTenantMemberView>> GetTenantMembers(Guid tenantId, [FromQuery] int limit = 50, CancellationToken cancellationToken = default)
    {
        RequireEffectiveTenant(tenantId);
        return administration.GetTenantMembersAsync(tenantId, limit, cancellationToken);
    }

    [HttpPut("tenants/{tenantId:guid}/members/{userId:guid}")]
    [Authorize(Policy = AuthorizationPolicies.AdminTenantsManage)]
    public async Task<IActionResult> SetTenantMembership(Guid tenantId, Guid userId, AdminTenantMembershipRequest request, CancellationToken cancellationToken)
    {
        await administration.SetTenantMembershipAsync(tenantId, userId, new AdminTenantMembershipChange(request.IsDefault, request.Reason), Context(FinancialCopilotPermissions.AdminTenantsManage, request.Reason), cancellationToken);
        return NoContent();
    }

    [HttpDelete("tenants/{tenantId:guid}/members/{userId:guid}")]
    [Authorize(Policy = AuthorizationPolicies.AdminTenantsManage)]
    public async Task<IActionResult> RemoveTenantMembership(Guid tenantId, Guid userId, [FromBody] AdminReasonRequest request, CancellationToken cancellationToken)
    {
        await administration.RemoveTenantMembershipAsync(tenantId, userId, Context(FinancialCopilotPermissions.AdminTenantsManage, request.Reason), cancellationToken);
        return NoContent();
    }

    [HttpGet("plans")]
    [Authorize(Policy = AuthorizationPolicies.AdminPlansRead)]
    public Task<IReadOnlyCollection<AdminPlanView>> GetPlans(CancellationToken cancellationToken) =>
        administration.GetPlansAsync(cancellationToken);

    [HttpPost("plans")]
    [Authorize(Policy = AuthorizationPolicies.AdminPlansManage)]
    public Task<AdminPlanView> PublishPlan(AdminPlanPublishRequest request, CancellationToken cancellationToken) =>
        administration.UpsertPlanAsync(new AdminPlanUpsert(request.Code, request.Name, request.IncludedCredits, request.PricingPolicyVersion, request.Reason), Context(FinancialCopilotPermissions.AdminPlansManage, request.Reason), cancellationToken);

    [HttpPatch("plans/{planCode}/included-credits")]
    [Authorize(Policy = AuthorizationPolicies.AdminPlansManage)]
    public Task<AdminPlanView> UpdatePlanIncludedCredits(string planCode, AdminPlanIncludedCreditsRequest request, CancellationToken cancellationToken) =>
        administration.UpdatePlanIncludedCreditsAsync(
            planCode,
            new AdminPlanIncludedCreditsChange(request.IncludedCredits, request.PricingPolicyVersion, request.Reason),
            Context(FinancialCopilotPermissions.AdminPlansManage, request.Reason),
            cancellationToken);

    [HttpGet("plans/{planCode}/capabilities")]
    [Authorize(Policy = AuthorizationPolicies.AdminPlansRead)]
    public Task<IReadOnlyCollection<AdminPlanCapabilityView>> GetPlanCapabilities(string planCode, CancellationToken cancellationToken) =>
        administration.GetPlanCapabilitiesAsync(planCode, cancellationToken);

    [HttpPut("plans/{planCode}/capabilities")]
    [Authorize(Policy = AuthorizationPolicies.AdminPlansManage)]
    public async Task<IActionResult> SetPlanCapabilities(string planCode, AdminPlanCapabilitiesRequest request, CancellationToken cancellationToken)
    {
        await administration.SetPlanCapabilitiesAsync(planCode, request.Capabilities, Context(FinancialCopilotPermissions.AdminPlansManage, request.Reason), cancellationToken);
        return NoContent();
    }

    [HttpGet("customers/{customerAccountId:guid}/subscription")]
    [Authorize(Policy = AuthorizationPolicies.AdminSubscriptionsRead)]
    public Task<AdminSubscriptionView> GetSubscription(Guid customerAccountId, CancellationToken cancellationToken) =>
        administration.GetSubscriptionAsync(Actor.TenantId, customerAccountId, cancellationToken);

    [HttpPut("customers/{customerAccountId:guid}/subscription")]
    [Authorize(Policy = AuthorizationPolicies.AdminSubscriptionsManage)]
    public Task<AdminSubscriptionView> SetSubscription(Guid customerAccountId, AdminSubscriptionRequest request, CancellationToken cancellationToken) =>
        administration.SetSubscriptionAsync(customerAccountId, new AdminSubscriptionChange(request.PlanCode, request.EffectiveFrom, request.EffectiveTo, request.ExpectedRevision, request.Reason), Context(FinancialCopilotPermissions.AdminSubscriptionsManage, request.Reason), cancellationToken);

    [HttpGet("customers/{customerAccountId:guid}/usage-ledger")]
    [Authorize(Policy = AuthorizationPolicies.AdminUsageLedgerRead)]
    public Task<IReadOnlyCollection<AdminUsageLedgerView>> GetUsageLedger(Guid customerAccountId, [FromQuery] int limit = 50, CancellationToken cancellationToken = default) =>
        administration.GetUsageLedgerAsync(Actor.TenantId, customerAccountId, limit, cancellationToken);

    [HttpPost("customers/{customerAccountId:guid}/credit-adjustments")]
    [Authorize(Policy = AuthorizationPolicies.AdminCreditsAdjust)]
    public Task<AdminCreditAdjustmentView> AdjustCredits(Guid customerAccountId, AdminCreditAdjustmentV1Request request, CancellationToken cancellationToken) =>
        administration.AdjustCreditsAsync(customerAccountId, request.Credits, Context(FinancialCopilotPermissions.AdminCreditsAdjust, request.Reason, request.IdempotencyKey), cancellationToken);

    [HttpGet("audits/security")]
    [Authorize(Policy = AuthorizationPolicies.AdminSecurityAuditRead)]
    public Task<IReadOnlyCollection<AdminSecurityAuditView>> GetSecurityAudits([FromQuery] int limit = 50, CancellationToken cancellationToken = default) =>
        administration.GetSecurityAuditsAsync(Actor.TenantId, limit, cancellationToken);

    [HttpGet("audits/billing")]
    [Authorize(Policy = AuthorizationPolicies.AdminBillingAuditRead)]
    public Task<IReadOnlyCollection<AdminBillingAuditView>> GetBillingAudits([FromQuery] int limit = 50, CancellationToken cancellationToken = default) =>
        administration.GetBillingAuditsAsync(Actor.TenantId, limit, cancellationToken);

    private CurrentActor Actor => actorContext.Actor;

    private AdminMutationContext Context(string permission, string? reason = null, string? idempotencyKey = null) =>
        new(Actor.ActorId, Actor.TenantId, Actor.ActorType.ToString(), permission, HttpContext.TraceIdentifier, reason, idempotencyKey);

    private void RequireEffectiveTenant(Guid tenantId)
    {
        if (tenantId != Actor.TenantId)
        {
            throw new AdminManagementException("tenant-scope-violation", "The requested resource is outside the effective tenant scope.", StatusCodes.Status403Forbidden);
        }
    }
}
