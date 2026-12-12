using FinancialCopilot.Application.Authentication.TahlilApp;
using FinancialCopilot.Application.Authentication.TelegramMiniApp;

namespace FinancialCopilot.Infrastructure.Authentication.TelegramMiniApp;

/// <summary>
/// Adapter: issues the normal owned-identity session with <c>amr = telegram-mini-app</c> (or <c>bale-mini-app</c> for the
/// Bale instance, Feature 202). Those methods carry no admin roles, also after refresh (Feature 200 FR-4, OQ-497).
/// </summary>
public sealed class TelegramMiniAppSessionIssuer(
    IOwnedIdentityService identityService,
    string authenticationMethod = OwnedIdentityService.TelegramMiniAppAuthenticationMethod) : ITelegramMiniAppSessionIssuer
{
    public async Task<AuthenticatedSessionTokens?> IssueAsync(
        Guid userId,
        Guid tenantId,
        string? presentedRefreshToken,
        CancellationToken cancellationToken)
    {
        OwnedIdentitySession session;
        try
        {
            session = await identityService.CreateSessionForLinkedUserAsync(
                userId,
                tenantId,
                authenticationMethod,
                presentedRefreshToken,
                cancellationToken);
        }
        catch (OwnedIdentityException exception) when (exception.ErrorCode == "account-disabled")
        {
            return null;
        }

        return new AuthenticatedSessionTokens(
            session.AccessToken,
            session.AccessTokenExpiresAt,
            session.RefreshToken,
            session.RefreshTokenExpiresAt,
            session.Profile.UserId,
            session.Profile.TenantId,
            session.Profile.Email,
            session.Profile.Roles,
            session.Profile.Permissions);
    }
}
