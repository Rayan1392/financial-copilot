namespace FinancialCopilot.Application.InAppMessages;

public enum SystemMessageResult
{
    Written,

    /// <summary>The recipient is not an enabled, unlocked member of the tenant.</summary>
    RecipientIneligible,

    /// <summary>The body is longer than <see cref="InAppMessageUseCases.BodyLimit"/>; nothing was written.</summary>
    TooLong
}

/// <summary>A message Sapio itself writes into a user's inbox, in a thread keyed by <paramref name="ThreadKey"/>.</summary>
public sealed record SystemThreadMessage(
    Guid TenantId, Guid RecipientUserId, string ThreadKey, string Subject, string Body, Guid IdempotencyKey);

/// <summary>
/// Writes a message from Sapio itself into a user's inbox: one thread per tenant, recipient and thread key, no
/// reply accepted, never shown to staff. Used by other features (for example Feature 175's alerts); this port
/// is not reachable from any endpoint.
/// </summary>
public interface ISystemMessagePublisher
{
    /// <summary>Writes once per <see cref="SystemThreadMessage.IdempotencyKey"/>; repeating the call writes nothing more.</summary>
    Task<SystemMessageResult> PublishAsync(SystemThreadMessage message, CancellationToken cancellationToken);
}
