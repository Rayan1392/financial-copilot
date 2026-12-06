using FinancialCopilot.Domain.Identity.Telegram;

namespace FinancialCopilot.Application.Authentication;

public sealed record TelegramMembershipVerificationResult(
    TelegramChannelMembershipStatus Status,
    bool IsEligible,
    DateTimeOffset VerifiedAtUtc,
    DateTimeOffset ValidUntilUtc,
    string ChannelId,
    string CorrelationId,
    TelegramMembershipFailureCategory FailureCategory = TelegramMembershipFailureCategory.None,
    IReadOnlyList<TelegramInlineAction>? Actions = null);

public sealed record TelegramInlineAction(
    string Kind,
    string Label,
    string? Url = null,
    string? CallbackData = null,
    bool IsPrimary = false);

public sealed record TelegramDailyFreeAllowanceView(
    string AllowanceDateKey,
    string PolicyVersion,
    decimal TotalCredits,
    decimal UsedCredits,
    decimal RemainingCredits,
    DateTimeOffset ExpiresAtUtc);

public sealed record TelegramEntitlementView(
    TelegramLinkView? Link,
    TelegramMembershipVerificationResult? Membership,
    TelegramDailyFreeAllowanceView FreeDailyAllowance,
    decimal PaidAvailableSpendingCapacity,
    string ConsumptionOrder,
    string NextAction,
    IReadOnlyList<TelegramInlineAction> Actions,
    DateTimeOffset GeneratedAtUtc);

/// <summary>The member's standing in the required channel, as the Telegram credit status shows it.</summary>
public enum TelegramChannelMembershipOutcome
{
    NotLinked,
    NoChannel,
    Member,
    NotMember,
    Unknown
}

/// <summary>A channel gift granted while the credit status was read.</summary>
public enum TelegramChannelGiftGranted
{
    None,
    Welcome,
    Monthly
}

/// <summary>
/// What the Telegram <c>/credits</c> reply shows: the plan and spendable credit (same sources as
/// <c>GET /api/v1/usage/me</c>) and the channel gift standing.
/// </summary>
public sealed record TelegramCreditStatusView(
    string? PlanName,
    DateTimeOffset? PlanExpiresAtUtc,
    bool IsUnlimited,
    decimal? PlanIncludedCredits,
    decimal AvailableCredits,
    TelegramChannelMembershipOutcome Membership,
    string? ChannelJoinUrl,
    TelegramChannelGiftGranted GiftGranted,
    decimal GiftAmount,
    bool GiftReceivedThisMonth,
    decimal WelcomeGiftCredits,
    decimal MonthlyGiftCredits);

public sealed record TelegramProviderMembershipObservation(
    TelegramChannelMembershipStatus Status,
    DateTimeOffset ObservedAtUtc,
    TelegramMembershipFailureCategory FailureCategory = TelegramMembershipFailureCategory.None);

public interface ITelegramChannelMembershipProvider
{
    Task<TelegramProviderMembershipObservation> GetMembershipAsync(
        long telegramUserId,
        string channelId,
        string correlationId,
        CancellationToken cancellationToken);
}

public interface ITelegramMembershipService
{
    Task<TelegramMembershipVerificationResult> VerifyRequiredChannelMembershipAsync(
        CurrentActor actor,
        string correlationId,
        CancellationToken cancellationToken);

    Task<TelegramEntitlementView> GetMyTelegramEntitlementAsync(
        CurrentActor actor,
        string correlationId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Refreshes a missing or stale membership check, grants a channel gift when one is due, and returns the credit
    /// status for the Telegram <c>/credits</c> reply. A failed membership check never throws.
    /// </summary>
    Task<TelegramCreditStatusView> GetMyTelegramCreditStatusAsync(
        CurrentActor actor,
        string correlationId,
        CancellationToken cancellationToken);
}
