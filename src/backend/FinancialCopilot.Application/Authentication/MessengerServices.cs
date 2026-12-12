using FinancialCopilot.Domain.Identity.Telegram;

namespace FinancialCopilot.Application.Authentication;

/// <summary>
/// Feature 202: the instance of a messenger service (linking, membership, assistant) that serves one messenger.
/// Telegram's instance is the ordinary registration, so code written before Feature 202 is unchanged.
/// </summary>
public interface IMessengerServices<out TService> where TService : class
{
    TService For(MessengerPlatform platform);
}

/// <summary>Feature 202: whether the Bale bot is switched on; while off its routes answer 404.</summary>
public sealed record MessengerAvailability(bool BaleEnabled)
{
    public bool IsEnabled(MessengerPlatform platform) =>
        platform == MessengerPlatform.Telegram || platform == MessengerPlatform.Bale && BaleEnabled;

    /// <summary>Reads a route segment (<c>telegram</c> or <c>bale</c>) of a messenger that is switched on.</summary>
    public bool TryResolve(string? routeSegment, out MessengerPlatform platform) =>
        MessengerPlatforms.TryParse(routeSegment, out platform) &&
        !string.IsNullOrWhiteSpace(routeSegment) &&
        IsEnabled(platform);
}
