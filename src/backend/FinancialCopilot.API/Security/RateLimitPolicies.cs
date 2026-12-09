using System.Security.Claims;
using System.Threading.RateLimiting;
using FinancialCopilot.Application.Authentication;

namespace FinancialCopilot.API.Security;

public static class RateLimitPolicies
{
    public const string AuthenticatedActor = "AuthenticatedActor";
    public const string InAppMessageWrite = "InAppMessageWrite";

    /// <summary>Feature 174: its own budget, with the same limit as message writes.</summary>
    public const string OptionPracticeWrite = "OptionPracticeWrite";

    /// <summary>Feature 194: the help assistant's burst limit per signed-in user (HelpAssistant:BurstPerMinute).</summary>
    public const string HelpAssistant = "HelpAssistant";

    /// <summary>Feature 196 C4: the card's recalculations per signed-in user (OptionSelection:RecalculationsPerMinute).</summary>
    public const string OptionSelectionRecalculate = "OptionSelectionRecalculate";

    public static RateLimitPartition<string> OptionSelectionRecalculations(HttpContext context, int permitPerMinute)
    {
        var tenant = context.User.FindFirstValue(FinancialCopilotClaimTypes.TenantId);
        var user = context.User.FindFirstValue("sub") ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return RateLimitPartition.GetFixedWindowLimiter($"option-selection:{tenant}:{user}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitPerMinute,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(1),
                AutoReplenishment = true
            });
    }

    public static RateLimitPartition<string> HelpAssistantBurst(HttpContext context, int permitPerMinute)
    {
        var tenant = context.User.FindFirstValue(FinancialCopilotClaimTypes.TenantId);
        var user = context.User.FindFirstValue("sub") ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return RateLimitPartition.GetFixedWindowLimiter($"help:{tenant}:{user}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitPerMinute,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(1),
                AutoReplenishment = true
            });
    }

    public static RateLimitPartition<string> MessageWrite(HttpContext context)
    {
        var tenant = context.User.FindFirstValue(FinancialCopilotClaimTypes.TenantId);
        var user = context.User.FindFirstValue("sub") ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return RateLimitPartition.GetFixedWindowLimiter($"{tenant}:{user}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(1),
                AutoReplenishment = true
            });
    }
    public const string PublicAuthentication = "PublicAuthentication";
    public const string TahlilAppTopUpPartner = "TahlilAppTopUpPartner";
    public const string TahlilAppCreditBalance = "TahlilAppCreditBalance";

    public static RateLimitPartition<string> PublicIp(HttpContext context, PublicAuthenticationRateLimitOptions options) =>
        PublicIp(context, options.PermitLimit, options.WindowSeconds);

    public static RateLimitPartition<string> PublicIp(HttpContext context, int permitLimit, int windowSeconds) =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown-ip",
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = permitLimit,
                QueueLimit = 0,
                Window = TimeSpan.FromSeconds(windowSeconds)
            });

    public static RateLimitPartition<string> Partition(
        HttpContext context,
        AuthenticatedActorRateLimitOptions options)
    {
        var principal = context.User;
        var clientId = principal.FindFirstValue(FinancialCopilotClaimTypes.ApiClientId);
        var userId = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var partitionKey = !string.IsNullOrWhiteSpace(clientId)
            ? $"client:{clientId}"
            : $"user:{userId ?? "anonymous"}";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = options.PermitLimit,
                QueueLimit = 0,
                Window = TimeSpan.FromSeconds(options.WindowSeconds)
            });
    }
}

public sealed class PublicAuthenticationRateLimitOptions
{
    public const string SectionName = "RateLimiting:PublicAuthentication";
    public int PermitLimit { get; init; } = 10;
    public int WindowSeconds { get; init; } = 60;
}

/// <summary>
/// Per-IP limit for the anonymous Feature 151 balance read. It is separate from the
/// login/registration budget so partner reads and credential brute-force protection
/// cannot starve each other.
/// </summary>
public sealed class TahlilAppCreditBalanceRateLimitOptions
{
    public const string SectionName = "RateLimiting:TahlilAppCreditBalance";
    public int PermitLimit { get; init; } = 60;
    public int WindowSeconds { get; init; } = 60;
}
