using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.Notifications;
using FinancialCopilot.Billing.Contracts;
using FinancialCopilot.Domain.Identity.Telegram;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Notifications;

public sealed class NotificationEntitlementPolicy(
    IBillableAccountResolver accountResolver,
    IPlanCapabilityService planCapabilities) : INotificationEntitlementPolicy
{
    public const string CapabilityCode = "Notifications.Telegram";

    public async Task ValidateManageAsync(CurrentActor actor, CancellationToken cancellationToken)
    {
        var account = await accountResolver.ResolveAsync(
            new BillableActorContext(actor.ActorId, actor.TenantId, actor.UserId, actor.ApiClientId, null),
            cancellationToken);
        await planCapabilities.ValidateCanExecuteAsync(account, CapabilityCode, cancellationToken);
    }

    public async Task<bool> CanDeliverAsync(NotificationActor actor, CancellationToken cancellationToken)
    {
        try
        {
            var isUser = actor.ActorType.Equals(ActorType.User.ToString(), StringComparison.OrdinalIgnoreCase);
            var account = await accountResolver.ResolveAsync(new BillableActorContext(
                actor.ActorId, actor.TenantId, isUser ? actor.ActorId : null,
                isUser ? null : actor.ActorId, null), cancellationToken);
            await planCapabilities.ValidateCanExecuteAsync(account, CapabilityCode, cancellationToken);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}

/// <summary>
/// Feature 202: the actor's linked messengers whose alerts are on. Bale chats count only while the Bale bot is on.
/// </summary>
public sealed class NotificationRecipientResolver(
    AuthDbContext authDbContext,
    MessengerAvailability messengers) : INotificationRecipientResolver
{
    public async Task<IReadOnlyList<MessengerNotificationRecipient>> ResolveAsync(
        NotificationActor actor,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ActorType>(actor.ActorType, true, out var actorType) || actorType != ActorType.User)
            return [];
        var links = await authDbContext.TelegramAccountLinks.AsNoTracking()
            .Where(row => row.ActorId == actor.ActorId && row.TenantId == actor.TenantId &&
                          row.RevokedAtUtc == null && row.NotificationsEnabled)
            .Select(row => new { row.Platform, row.TelegramChatId })
            .ToListAsync(cancellationToken);
        return links
            .Select(row => MessengerPlatforms.TryParse(row.Platform, out var platform)
                ? new MessengerNotificationRecipient(platform, row.TelegramChatId)
                : null)
            .OfType<MessengerNotificationRecipient>()
            .Where(recipient => messengers.IsEnabled(recipient.Platform))
            .OrderBy(recipient => recipient.Platform)
            .ToArray();
    }
}

public sealed class NotificationDispatcherOptions
{
    public const string SectionName = "Notifications:Dispatcher";
    public bool Enabled { get; set; }
    public int IntervalSeconds { get; set; } = 10;
    public int BatchSize { get; set; } = 100;
    public int LeaseSeconds { get; set; } = 90;
    public int MaximumAttempts { get; set; } = 5;
    public int InitialBackoffSeconds { get; set; } = 10;
    public int MaximumBackoffSeconds { get; set; } = 900;
    public int DigestMaximumItems { get; set; } = 25;
    public int MessagePartLength { get; set; } = 3800;
    public int TransportErrorRetentionDays { get; set; } = 30;
    public int DeliveryAuditRetentionDays { get; set; } = 730;
}

public sealed class AlertHistoryOptions
{
    public const string SectionName = "Alerts:History";
    public bool Enabled { get; set; } = true;
    public int IntervalSeconds { get; set; } = 15;
    public int HandoffBatchSize { get; set; } = 100;
    public int EvidenceRetentionDays { get; set; } = 730;
    public int FeedbackRetentionDays { get; set; } = 365;
    public int MaximumPageSize { get; set; } = 100;
    public int MaximumQueryRangeDays { get; set; } = 730;
}
