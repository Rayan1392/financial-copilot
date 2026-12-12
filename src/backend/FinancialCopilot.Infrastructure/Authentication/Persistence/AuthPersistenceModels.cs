using Microsoft.AspNetCore.Identity;

namespace FinancialCopilot.Infrastructure.Authentication.Persistence;

public sealed class FinancialCopilotUser : IdentityUser<Guid>
{
    public bool IsEnabled { get; set; } = true;
    // False by default preserves the existing login policy for users created before email verification.
    public bool EmailVerificationRequired { get; set; }
}

public sealed class FinancialCopilotRole : IdentityRole<Guid>
{
    public bool IsEnabled { get; set; } = true;
}

public sealed class PermissionRow
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
}

public sealed class RolePermissionRow
{
    public Guid RoleId { get; set; }
    public Guid PermissionId { get; set; }
}

public sealed class TenantRow
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class UserTenantRow
{
    public Guid UserId { get; set; }
    public Guid TenantId { get; set; }
    public bool IsDefault { get; set; }
}

/// <summary>Operational attribution and successful-authentication metadata for one local Identity user.</summary>
public sealed class UserOperationalMetadataRow
{
    public Guid UserId { get; set; }
    public DateTimeOffset? RegisteredAtUtc { get; set; }
    public string AcquisitionSourceCode { get; set; } = "unknown";
    public DateTimeOffset? LastSuccessfulLoginAtUtc { get; set; }
    public string? LastLoginProviderCode { get; set; }
    public long ConcurrencyVersion { get; set; } = 1;
}

public static class UserOperationalMetadataCodes
{
    public const string Native = "native";
    public const string TahlilApp = "tahlilapp";
    public const string TelegramMiniApp = "telegram-mini-app";
    public const string BaleMiniApp = "bale-mini-app";
    public const string Unknown = "unknown";
}

public sealed class RefreshTokenRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid TenantId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? ReplacedByTokenId { get; set; }
    public string? RevocationReason { get; set; }

    // A null family identifies the existing web transport, including rows issued before the mobile API.
    public Guid? NativeFamilyId { get; set; }
    public string? NativeSecurityStamp { get; set; }

    /// <summary>Authentication method (<c>amr</c>) of the originating session; null for legacy rows (treated as password).</summary>
    public string? AuthenticationMethod { get; set; }
}

public sealed class AuthEmailActionTokenRow
{
    public Guid Id { get; set; }
    public Guid? UserId { get; set; }
    public string Purpose { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public string EmailKeyHash { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ConsumedAtUtc { get; set; }

    /// <summary>Normalised target address of an <c>email_enrollment</c> token; null for every other purpose.</summary>
    public string? PendingEmail { get; set; }
}

public sealed class AuthMobileOtpRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string MobileHash { get; set; } = string.Empty;
    public string MobileEncrypted { get; set; } = string.Empty;
    public string CodeHash { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ConsumedAtUtc { get; set; }
    public int AttemptCount { get; set; }
}

public sealed class SecurityAdminAuditRow
{
    public Guid Id { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public Guid TenantId { get; set; }
    public Guid ActorId { get; set; }
    public string ActorType { get; set; } = string.Empty;
    public string PermissionCode { get; set; } = string.Empty;
    public string ActionCode { get; set; } = string.Empty;
    public string TargetType { get; set; } = string.Empty;
    public string TargetId { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public string? Before { get; set; }
    public string? After { get; set; }
    public string? IdempotencyKey { get; set; }
}

public sealed class TelegramAccountLinkRow
{
    public Guid Id { get; set; }
    /// <summary>Feature 202: messenger of the user/chat ids in this row (<see cref="FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform"/>).</summary>
    public string Platform { get; set; } = "Telegram";
    public Guid ActorId { get; set; }
    public Guid TenantId { get; set; }
    public long TelegramUserId { get; set; }
    public long TelegramChatId { get; set; }
    public string? Username { get; set; }
    public DateTimeOffset LinkedAtUtc { get; set; }
    public DateTimeOffset LastVerifiedAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    /// <summary>
    /// Feature 202: whether alerts go to this messenger. The first linked messenger starts on; one linked while another
    /// is already linked starts off (OQ-504). Existing Telegram links are on.
    /// </summary>
    public bool NotificationsEnabled { get; set; } = true;
    public uint Version { get; set; }
}

public sealed class TelegramLinkTokenRow
{
    public Guid Id { get; set; }
    /// <summary>Feature 202: messenger of the user/chat ids in this row (<see cref="FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform"/>).</summary>
    public string Platform { get; set; } = "Telegram";
    public Guid? ActorId { get; set; }
    public Guid TenantId { get; set; }
    public long? TelegramUserId { get; set; }
    public long? TelegramChatId { get; set; }
    public string? Username { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public string Purpose { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? ConsumedAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public long? ConsumedByTelegramUserId { get; set; }
    public long? TelegramUpdateId { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public uint Version { get; set; }
}

public sealed class TelegramLinkAuditRow
{
    public Guid Id { get; set; }
    /// <summary>Feature 202: messenger of the user/chat ids in this row (<see cref="FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform"/>).</summary>
    public string Platform { get; set; } = "Telegram";
    public Guid? ActorId { get; set; }
    public Guid TenantId { get; set; }
    public long? TelegramUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public string? Reason { get; set; }
}

public sealed class TelegramChannelMembershipVerificationRow
{
    public Guid Id { get; set; }
    /// <summary>Feature 202: messenger of the user/chat ids in this row (<see cref="FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform"/>).</summary>
    public string Platform { get; set; } = "Telegram";
    public Guid ActorId { get; set; }
    public Guid TenantId { get; set; }
    public long TelegramUserId { get; set; }
    public string ChannelId { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public bool IsEligible { get; set; }
    public DateTimeOffset ProviderObservedAtUtc { get; set; }
    public DateTimeOffset VerifiedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public string FailureCategory { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public bool IsLatest { get; set; }
}

public sealed class TelegramMembershipRevalidationRow
{
    public Guid Id { get; set; }
    /// <summary>Feature 202: messenger of the user/chat ids in this row (<see cref="FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform"/>).</summary>
    public string Platform { get; set; } = "Telegram";
    public Guid ActorId { get; set; }
    public Guid TenantId { get; set; }
    public long TelegramUserId { get; set; }
    public string ChannelId { get; set; } = string.Empty;
    public DateTimeOffset NextDueAtUtc { get; set; }
    public DateTimeOffset? LeaseExpiresAtUtc { get; set; }
    public string? LeaseOwner { get; set; }
    public int AttemptCount { get; set; }
    public DateTimeOffset? LastAttemptedAtUtc { get; set; }
    public DateTimeOffset? DeadLetteredAtUtc { get; set; }
    public string? LastFailureCategory { get; set; }
    public string? LastError { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
}

public sealed class TelegramConversationBindingRow
{
    public Guid Id { get; set; }
    /// <summary>Feature 202: messenger of the user/chat ids in this row (<see cref="FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform"/>).</summary>
    public string Platform { get; set; } = "Telegram";
    public Guid ActorId { get; set; }
    public Guid TenantId { get; set; }
    public long TelegramChatId { get; set; }
    public int? MessageThreadId { get; set; }
    public int MessageThreadKey { get; set; }
    public Guid ConversationId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset LastMessageAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
}

public sealed class TelegramProcessedUpdateRow
{
    public Guid Id { get; set; }
    /// <summary>Feature 202: messenger of the user/chat ids in this row (<see cref="FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform"/>).</summary>
    public string Platform { get; set; } = "Telegram";
    public string IdempotencyKey { get; set; } = string.Empty;
    public long TelegramUpdateId { get; set; }
    public string? CallbackQueryId { get; set; }
    public Guid? ActorId { get; set; }
    public Guid? TenantId { get; set; }
    public long TelegramUserId { get; set; }
    public long TelegramChatId { get; set; }
    public int? MessageThreadId { get; set; }
    public string Status { get; set; } = string.Empty;
    public Guid? ConversationId { get; set; }
    public string ResponseJson { get; set; } = string.Empty;
    public DateTimeOffset ProcessedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
}
