using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FinancialCopilot.Application.DataTools;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.McpServer;

/// <summary>Claims the MCP host reads: client identity and its limits (from <c>McpClients</c>).</summary>
public static class McpClaims
{
    public const string Scheme = "McpToken";
    public const string ClientId = "mcp_client_id";
    public const string ClientName = "mcp_client_name";
    public const string Profile = "mcp_profile";
    public const string RequestsPerMinute = "mcp_requests_per_minute";
    public const string CallsPerDay = "mcp_calls_per_day";
    public const string MaxConcurrent = "mcp_max_concurrent";

    public static Guid? ClientIdOf(ClaimsPrincipal? user) =>
        Guid.TryParse(user?.FindFirst(ClientId)?.Value, out var id) ? id : null;

    public static int IntOf(ClaimsPrincipal? user, string claim, int fallback) =>
        int.TryParse(user?.FindFirst(claim)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : fallback;
}

/// <summary>
/// Bearer-token authentication for MCP Clients (design §9): the token's SHA-256 is looked up; revoked, expired or
/// unknown tokens fail. The token is never logged.
/// </summary>
public sealed class McpTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IMcpClientStore store,
    TimeProvider timeProvider) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(header) || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.NoResult();
        var token = header["Bearer ".Length..].Trim();
        if (!token.StartsWith(McpTokens.Prefix, StringComparison.Ordinal) || token.Length > 200)
            return AuthenticateResult.Fail("Malformed token.");

        var client = await store.FindByTokenHashAsync(McpTokens.Hash(token), Context.RequestAborted);
        var now = timeProvider.GetUtcNow();
        if (client is null)
            return AuthenticateResult.Fail("Unknown token.");
        if (client.RevokedAt is not null)
            return AuthenticateResult.Fail("Revoked token.");
        if (client.ExpiresAt <= now)
            return AuthenticateResult.Fail("Expired token.");
        if (!McpProfiles.All.Contains(client.Profile, StringComparer.Ordinal))
            return AuthenticateResult.Fail("Profile not allowed.");

        if (client.LastUsedAt is null || now - client.LastUsedAt > TimeSpan.FromMinutes(5))
        {
            try
            {
                await store.TouchAsync(client.Id, now, Context.RequestAborted);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Logger.LogWarning(exception, "Could not record the last use of MCP client {ClientId}.", client.Id);
            }
        }

        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, client.Name),
            new Claim(McpClaims.ClientId, client.Id.ToString()),
            new Claim(McpClaims.ClientName, client.Name),
            new Claim(McpClaims.Profile, client.Profile),
            new Claim(McpClaims.RequestsPerMinute, client.RequestsPerMinute.ToString(CultureInfo.InvariantCulture)),
            new Claim(McpClaims.CallsPerDay, client.CallsPerDay.ToString(CultureInfo.InvariantCulture)),
            new Claim(McpClaims.MaxConcurrent, client.MaxConcurrent.ToString(CultureInfo.InvariantCulture))
        ], McpClaims.Scheme);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), McpClaims.Scheme));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "Bearer realm=\"sapio-mcp\"";
        return Task.CompletedTask;
    }
}
