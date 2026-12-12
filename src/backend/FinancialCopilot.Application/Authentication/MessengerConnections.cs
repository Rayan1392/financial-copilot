using FinancialCopilot.Domain.Identity.Telegram;

namespace FinancialCopilot.Application.Authentication;

/// <summary>Feature 202: one messenger on the «اتصال به پیام‌رسان‌ها» page.</summary>
/// <param name="Platform">Route key: <c>telegram</c> or <c>bale</c>.</param>
/// <param name="BotUrl">Opens the bot (https://t.me/… or https://ble.ir/…).</param>
public sealed record MessengerConnectionView(
    string Platform,
    bool Linked,
    string? Username,
    DateTimeOffset? LinkedAtUtc,
    bool NotificationsEnabled,
    string BotUrl);

/// <param name="BaleEnabled">While false the page hides the Bale card.</param>
public sealed record MessengerConnectionsView(bool BaleEnabled, IReadOnlyList<MessengerConnectionView> Messengers);

public enum MessengerNotificationsUpdateOutcome
{
    Updated,
    NotLinked
}

public interface IMessengerConnections
{
    Task<MessengerConnectionsView> GetMineAsync(CurrentActor actor, CancellationToken cancellationToken);

    Task<MessengerNotificationsUpdateOutcome> SetNotificationsAsync(
        CurrentActor actor,
        MessengerPlatform platform,
        bool enabled,
        CancellationToken cancellationToken);
}
