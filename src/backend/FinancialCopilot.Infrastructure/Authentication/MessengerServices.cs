using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Domain.Identity.Telegram;
using Microsoft.Extensions.DependencyInjection;

namespace FinancialCopilot.Infrastructure.Authentication;

/// <summary>Feature 202: Telegram's instance is the ordinary registration; other messengers' are keyed by platform.</summary>
internal sealed class MessengerServices<TService>(IServiceProvider provider) : IMessengerServices<TService>
    where TService : class
{
    public TService For(MessengerPlatform platform) => platform == MessengerPlatform.Telegram
        ? provider.GetRequiredService<TService>()
        : provider.GetRequiredKeyedService<TService>(platform);
}
