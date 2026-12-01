using System.Text.Json;
using FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;
using FinancialCopilot.Application.InAppMessages;
using FinancialCopilot.Application.Notifications;
using FinancialCopilot.Billing;
using FinancialCopilot.Billing.Contracts;
using FinancialCopilot.Billing.Pricing;
using FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;

namespace FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts;

/// <summary>
/// Credits for monthly activity alerts (Feature 175, OQ-261). A reservation lives five minutes, so it is never
/// held while a message waits: affordability is asked with a reservation that is released at once, and the
/// charge is a reservation committed in the same step, after delivery.
/// </summary>
public sealed class BillingAlertCreditGateway(
    IBillableAccountResolver accountResolver,
    IWalletService wallets,
    ICreditReservationService reservations,
    IUsageFinalizationService finalization,
    IUsageChargeCalculator chargeCalculator) : IAlertCreditGateway
{
    public const string SmallListOperationCode = "Alert.MonthlyActivity.SmallList";
    public const string MediumListOperationCode = "Alert.MonthlyActivity.MediumList";
    public const string WideOperationCode = "Alert.MonthlyActivity.Wide";

    /// <summary>The operation codes and their prices; the pricing policy takes its entries from here.</summary>
    public static IReadOnlyDictionary<string, decimal> OperationCredits { get; } = new Dictionary<string, decimal>
    {
        [SmallListOperationCode] = AlertPriceTierPolicy.SmallListCredits,
        [MediumListOperationCode] = AlertPriceTierPolicy.MediumListCredits,
        [WideOperationCode] = AlertPriceTierPolicy.WideCredits
    };

    public async Task<bool> CanAffordAsync(AlertActor actor, int credits, CancellationToken cancellationToken)
    {
        var key = $"monthly-activity-alert-check:{Guid.NewGuid():N}";
        try
        {
            var account = await accountResolver.ResolveAsync(ToBillable(actor), cancellationToken);
            var wallet = await wallets.GetSnapshotAsync(account.Id, cancellationToken);
            var reservation = await reservations.ReserveAsync(
                account, wallet, OperationCodeOf(credits), credits, key, cancellationToken);
            await finalization.ReleaseAsync(
                new UsageReleaseCommand(account.Id, actor.TenantId, reservation.IdempotencyKey,
                    "Monthly activity alert: affordability check only; the charge follows delivery."),
                cancellationToken);
            return true;
        }
        catch (InsufficientCreditException)
        {
            return false;
        }
        catch (KeyNotFoundException)
        {
            // No billing account or wallet: the user cannot be charged, so no message is prepared.
            return false;
        }
    }

    public async Task<AlertChargeResult> ChargeAsync(
        AlertActor actor, int credits, string idempotencyKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        var operationCode = OperationCodeOf(credits);
        try
        {
            var account = await accountResolver.ResolveAsync(ToBillable(actor), cancellationToken);
            var wallet = await wallets.GetSnapshotAsync(account.Id, cancellationToken);
            var reservation = await reservations.ReserveAsync(
                account, wallet, operationCode, credits, idempotencyKey, cancellationToken);
            var charge = chargeCalculator.Calculate(
                new UsageChargeRequest(operationCode, "v1", Cached: false, CompletionStatus: "Completed", UsageUnits: [], ProviderCosts: []));
            await finalization.CommitAsync(
                new UsageCommitCommand(
                    account.Id, actor.ActorId, actor.TenantId, null, null,
                    reservation.IdempotencyKey, reservation.IdempotencyKey + ":commit", charge),
                cancellationToken);
            return AlertChargeResult.Charged;
        }
        catch (InsufficientCreditException)
        {
            return AlertChargeResult.InsufficientCredits;
        }
        catch (KeyNotFoundException)
        {
            return AlertChargeResult.InsufficientCredits;
        }
    }

    private static string OperationCodeOf(int credits) =>
        credits switch
        {
            AlertPriceTierPolicy.SmallListCredits => SmallListOperationCode,
            AlertPriceTierPolicy.MediumListCredits => MediumListOperationCode,
            AlertPriceTierPolicy.WideCredits => WideOperationCode,
            _ => throw new ArgumentOutOfRangeException(nameof(credits), "No operation is priced at this number of credits.")
        };

    private static BillableActorContext ToBillable(AlertActor actor)
    {
        var isUser = actor.ActorType.Equals("User", StringComparison.OrdinalIgnoreCase);
        return new BillableActorContext(
            actor.ActorId, actor.TenantId, isUser ? actor.ActorId : null, isUser ? null : actor.ActorId, null);
    }
}

/// <summary>
/// The Telegram text of this feature's notifications: the Persian text the use case composed and stored in the
/// payload. Without it the dispatcher's generic English rendering would be sent.
/// </summary>
public sealed class MonthlyActivityAlertTextRenderer : INotificationTextRenderer
{
    public bool CanRender(string eventType) => MonthlyActivityAlertEventTypes.IsOwned(eventType);

    public string? Render(string eventType, string entityKey, string payloadJson)
    {
        try
        {
            using var document = JsonDocument.Parse(payloadJson);
            return document.RootElement.ValueKind == JsonValueKind.Object
                   && document.RootElement.TryGetProperty("text", out var text)
                   && text.ValueKind == JsonValueKind.String
                   && !string.IsNullOrWhiteSpace(text.GetString())
                ? text.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// Feature 175, slice 2: an alert or free notice as a message in the user's inbox (Feature 165), in one thread
/// per user. Only a <c>User</c> actor has an inbox; any other actor type is not deliverable.
/// </summary>
public sealed class InboxAlertPublisher(ISystemMessagePublisher inbox) : IAlertInboxPublisher
{
    public const string ThreadKey = "monthly-activity-alerts";
    public const string Subject = "هشدار گزارش تولید و فروش ماهانه";

    public async Task<AlertInboxResult> PublishAsync(
        AlertActor recipient, string text, Guid idempotencyKey, CancellationToken cancellationToken)
    {
        if (!recipient.ActorType.Equals("User", StringComparison.OrdinalIgnoreCase))
        {
            return AlertInboxResult.NotDeliverable;
        }

        var result = await inbox.PublishAsync(
            new SystemThreadMessage(recipient.TenantId, recipient.ActorId, ThreadKey, Subject, text, idempotencyKey),
            cancellationToken);
        return result == SystemMessageResult.Written ? AlertInboxResult.Written : AlertInboxResult.NotDeliverable;
    }
}
