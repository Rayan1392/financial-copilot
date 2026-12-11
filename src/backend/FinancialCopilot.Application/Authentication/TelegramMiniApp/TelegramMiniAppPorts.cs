using FinancialCopilot.Application.Authentication.TahlilApp;

namespace FinancialCopilot.Application.Authentication.TelegramMiniApp;

// Feature 200: ports owned by the policy layer. Adapters live in Infrastructure.

/// <summary>Why a Telegram Mini App <c>initData</c> string was refused. Never shown to users in detail.</summary>
public enum TelegramInitDataFailure
{
    Malformed,
    BadSignature,
    Expired,
    FromTheFuture,
    MissingUser
}

/// <summary>The Telegram user as the signed <c>initData</c> states it (validated, not the unsafe client copy).</summary>
public sealed record TelegramMiniAppUser(
    long TelegramUserId,
    string? Username,
    bool? AllowsWriteToPrivateMessages);

public sealed record TelegramInitDataValidation(
    TelegramInitDataFailure? Failure,
    TelegramMiniAppUser? User = null,
    DateTimeOffset? AuthDate = null,
    string? StartParameter = null)
{
    public bool IsValid => Failure is null && User is not null;

    public static TelegramInitDataValidation Refused(TelegramInitDataFailure failure) => new(failure);
}

/// <summary>Checks Telegram's signature and freshness of a Mini App <c>initData</c> string.</summary>
public interface ITelegramInitDataValidator
{
    TelegramInitDataValidation Validate(string? initData);
}

/// <summary>Issues the normal owned-identity session for a Telegram-linked account. Null = account not available.</summary>
public interface ITelegramMiniAppSessionIssuer
{
    Task<AuthenticatedSessionTokens?> IssueAsync(
        Guid userId,
        Guid tenantId,
        string? presentedRefreshToken,
        CancellationToken cancellationToken);
}

/// <summary>Creates a Telegram link for a signed-in account from a validated Mini App identity.</summary>
public interface ITelegramMiniAppLinker
{
    Task<TelegramLinkResult> LinkFromMiniAppAsync(
        CurrentActor actor,
        TelegramIdentity telegramIdentity,
        string correlationId,
        CancellationToken cancellationToken);
}

/// <summary>Runtime switch for Feature 200.</summary>
public sealed record TelegramMiniAppPolicy(bool Enabled);
