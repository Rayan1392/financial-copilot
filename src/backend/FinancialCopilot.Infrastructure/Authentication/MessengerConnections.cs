using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Domain.Identity;
using FinancialCopilot.Domain.Identity.Telegram;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Authentication;

/// <summary>Feature 202: the signed-in user's messenger links and their alert switches.</summary>
public sealed class MessengerConnections(
    AuthDbContext dbContext,
    MessengerAvailability availability,
    IOptions<TelegramLinkOptions> telegramOptions,
    IOptions<BaleOptions> baleOptions,
    ILogger<MessengerConnections> logger) : IMessengerConnections
{
    public async Task<MessengerConnectionsView> GetMineAsync(CurrentActor actor, CancellationToken cancellationToken)
    {
        RequireWebUser(actor);
        var links = await dbContext.TelegramAccountLinks.AsNoTracking()
            .Where(row => row.ActorId == actor.ActorId && row.TenantId == actor.TenantId && row.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
        var platforms = availability.BaleEnabled
            ? new[] { MessengerPlatform.Telegram, MessengerPlatform.Bale }
            : new[] { MessengerPlatform.Telegram };
        var views = platforms
            .Select(platform =>
            {
                var link = links.SingleOrDefault(row => row.Platform == platform.ToStorage());
                return new MessengerConnectionView(
                    platform.Key(),
                    link is not null,
                    link?.Username,
                    link?.LinkedAtUtc,
                    link?.NotificationsEnabled ?? false,
                    BotUrl(platform));
            })
            .ToArray();
        return new MessengerConnectionsView(availability.BaleEnabled, views);
    }

    public async Task<MessengerNotificationsUpdateOutcome> SetNotificationsAsync(
        CurrentActor actor,
        MessengerPlatform platform,
        bool enabled,
        CancellationToken cancellationToken)
    {
        RequireWebUser(actor);
        var storage = platform.ToStorage();
        var link = await dbContext.TelegramAccountLinks.SingleOrDefaultAsync(
            row => row.ActorId == actor.ActorId && row.TenantId == actor.TenantId &&
                   row.Platform == storage && row.RevokedAtUtc == null,
            cancellationToken);
        if (link is null || !availability.IsEnabled(platform))
        {
            return MessengerNotificationsUpdateOutcome.NotLinked;
        }

        if (link.NotificationsEnabled != enabled)
        {
            link.NotificationsEnabled = enabled;
            await dbContext.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Messenger alerts on {Platform} set to {Enabled} for actor {ActorId}.", storage, enabled, actor.ActorId);
        }

        return MessengerNotificationsUpdateOutcome.Updated;
    }

    /// <summary>The bot address on each messenger; the link service builds the same address for its own views.</summary>
    internal string BotUrl(MessengerPlatform platform) => MessengerBotUrls.For(platform, telegramOptions.Value, baleOptions.Value);

    private static void RequireWebUser(CurrentActor actor)
    {
        if (actor.ActorType != ActorType.User || actor.AuthenticationMode != AuthenticationMode.WebAppUser)
        {
            throw new UnauthorizedAccessException("A canonical web user is required.");
        }
    }
}

/// <summary>Feature 202: the single place a messenger bot's public address is built (deep links append to it).</summary>
internal static class MessengerBotUrls
{
    public static string For(MessengerPlatform platform, TelegramLinkOptions telegram, BaleOptions bale) => platform == MessengerPlatform.Bale
        ? $"https://ble.ir/{bale.AccountLinking.BotUsername.Trim().TrimStart('@')}"
        : $"https://t.me/{telegram.BotUsername.Trim().TrimStart('@')}";
}
