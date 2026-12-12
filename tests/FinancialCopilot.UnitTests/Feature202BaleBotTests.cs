using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Domain.Identity;
using FinancialCopilot.Domain.Identity.Telegram;
using FinancialCopilot.Infrastructure.Authentication;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using FinancialCopilot.TelegramGateway;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 202 slice 2: the Bale bot's linking, routes and gateway commands.</summary>
public sealed class Feature202BaleBotTests
{
    [Theory]
    [InlineData("ABCD2345", "ABCD2345")]
    [InlineData(" abcd2345 ", "ABCD2345")]
    [InlineData("link_abcd2345", "ABCD2345")]
    public void Bale_link_code_is_read_in_either_case_bare_or_as_start_payload(string value, string expected)
    {
        Assert.True(BaleLinkCode.TryParseStartParameter(value, out var code));
        Assert.Equal(expected, code);
    }

    [Theory]
    [InlineData("ABCDEFGH")] // no digit: an ordinary word
    [InlineData("23456789")] // no letter: an ordinary number
    [InlineData("ABCD234O")] // O is not in the alphabet
    [InlineData("ABCD23456")]
    [InlineData("")]
    [InlineData(null)]
    public void Words_numbers_and_wrong_lengths_are_not_bale_codes(string? value) =>
        Assert.False(BaleLinkCode.TryNormalize(value, out _));

    [Fact]
    public void Bale_routes_open_only_while_bale_is_on()
    {
        var off = new MessengerAvailability(BaleEnabled: false);
        var on = new MessengerAvailability(BaleEnabled: true);

        Assert.True(off.TryResolve("telegram", out var telegram));
        Assert.Equal(MessengerPlatform.Telegram, telegram);
        Assert.False(off.TryResolve("bale", out _));
        Assert.True(on.TryResolve("bale", out var bale));
        Assert.Equal(MessengerPlatform.Bale, bale);
        Assert.False(on.TryResolve("", out _));
        Assert.False(on.TryResolve("whatsapp", out _));
    }

    [Theory]
    [InlineData("Bale", "/start link_abcd2345", "private", "link_abcd2345")]
    [InlineData("Bale", "/start ABCD2345", "private", "link_ABCD2345")]
    [InlineData("Bale", "abcd2345", "private", "link_ABCD2345")]
    [InlineData("Bale", "abcd2345", "group", null)]
    [InlineData("Bale", "قیمت فولاد", "private", null)]
    [InlineData("Telegram", "abcd2345", "private", null)]
    [InlineData("Telegram", "/start link_0123", "private", "link_0123")]
    public void Gateway_reads_link_codes_on_bale_and_only_deep_links_on_telegram(
        string platform, string text, string chatType, string? expected)
    {
        var worker = Worker(platform);

        var found = worker.TryGetLinkStartParameter(text, chatType, out var startParameter);

        Assert.Equal(expected is not null, found);
        if (expected is not null) Assert.Equal(expected, startParameter);
    }

    [Fact]
    public async Task Bale_web_link_shows_a_code_and_the_bot_and_links_only_on_bale()
    {
        await using var db = CreateDb();
        var user = WebUser();
        var bale = LinkService(db, MessengerPlatform.Bale);
        var telegram = LinkService(db, MessengerPlatform.Telegram);

        var challenge = await bale.CreateWebChallengeAsync(user, "corr-1", CancellationToken.None);

        Assert.Equal("https://ble.ir/SapioBot", challenge.DeepLink);
        Assert.NotNull(challenge.Code);
        Assert.True(BaleLinkCode.TryNormalize(challenge.Code, out _));
        Assert.Equal("Bale", Assert.Single(db.TelegramLinkTokens).Platform);

        var adapter = new CurrentActor(ActorType.ApiClient, Guid.NewGuid(), user.TenantId, AuthenticationMode.ApiClient, ApiClientId: Guid.NewGuid());
        var result = await bale.ConfirmFromTelegramAsync(
            adapter, challenge.Code!.ToLowerInvariant(), new TelegramIdentity(501, 501, "bale_user"), 9, "corr-2", CancellationToken.None);

        Assert.Equal(TelegramLinkOutcome.Linked, result.Outcome);
        Assert.Equal("Bale", Assert.Single(db.TelegramAccountLinks).Platform);
        Assert.NotNull(await bale.ResolveActorAsync(501, CancellationToken.None));
        Assert.Null(await telegram.ResolveActorAsync(501, CancellationToken.None));
        Assert.Null(await telegram.GetCurrentAsync(user, CancellationToken.None));
        Assert.Equal("https://ble.ir/SapioBot", (await bale.GetCurrentAsync(user, CancellationToken.None))!.BotUrl);
    }

    [Fact]
    public async Task One_account_can_link_telegram_and_bale_at_the_same_time()
    {
        await using var db = CreateDb();
        var user = WebUser();
        var adapter = new CurrentActor(ActorType.ApiClient, Guid.NewGuid(), user.TenantId, AuthenticationMode.ApiClient, ApiClientId: Guid.NewGuid());
        var bale = LinkService(db, MessengerPlatform.Bale);
        var telegram = LinkService(db, MessengerPlatform.Telegram);

        var baleChallenge = await bale.CreateWebChallengeAsync(user, "c1", CancellationToken.None);
        var telegramChallenge = await telegram.CreateWebChallengeAsync(user, "c2", CancellationToken.None);
        var telegramToken = telegramChallenge.DeepLink[(telegramChallenge.DeepLink.IndexOf("link_", StringComparison.Ordinal) + 5)..];

        // The same numeric user id on both messengers is two different people.
        var baleResult = await bale.ConfirmFromTelegramAsync(adapter, baleChallenge.Code!, new TelegramIdentity(700, 700, null), 1, "c3", CancellationToken.None);
        var telegramResult = await telegram.ConfirmFromTelegramAsync(adapter, telegramToken, new TelegramIdentity(700, 700, null), 1, "c4", CancellationToken.None);

        Assert.Equal(TelegramLinkOutcome.Linked, baleResult.Outcome);
        Assert.Equal(TelegramLinkOutcome.Linked, telegramResult.Outcome);
        Assert.Equal(["Bale", "Telegram"], db.TelegramAccountLinks.Select(link => link.Platform).OrderBy(value => value).ToArray());
        Assert.Null(telegramChallenge.Code);
        Assert.StartsWith("https://t.me/financialcopilot_bot?start=link_", telegramChallenge.DeepLink, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bale_deep_link_is_used_once_the_switch_is_on_and_bale_first_link_page_names_bale()
    {
        await using var db = CreateDb();
        var bale = LinkService(db, MessengerPlatform.Bale, deepLink: true);
        var adapter = new CurrentActor(ActorType.ApiClient, Guid.NewGuid(), Guid.NewGuid(), AuthenticationMode.ApiClient, ApiClientId: Guid.NewGuid());

        var challenge = await bale.CreateWebChallengeAsync(WebUser(), "c1", CancellationToken.None);
        var confirmation = await bale.CreateTelegramChallengeAsync(adapter, new TelegramIdentity(9, 9, null), 3, "c2", CancellationToken.None);

        Assert.Equal($"https://ble.ir/SapioBot?start=link_{challenge.Code}", challenge.DeepLink);
        Assert.EndsWith("&messenger=bale", confirmation.ConfirmationUrl, StringComparison.Ordinal);
    }

    [Fact]
    public void Bale_fixed_text_localisation_swaps_messenger_and_bot_words()
    {
        Assert.Equal(
            "برای اتصال حساب بله به بازو",
            FinancialCopilot.Infrastructure.Authentication.TelegramAiAssistantAdapter.LocalizeForBale("برای اتصال حساب تلگرام به ربات"));
    }

    [Fact]
    public async Task Second_messenger_starts_with_alerts_off_and_takes_over_when_the_first_is_unlinked()
    {
        await using var db = CreateDb();
        var user = WebUser();
        var adapter = new CurrentActor(ActorType.ApiClient, Guid.NewGuid(), user.TenantId, AuthenticationMode.ApiClient, ApiClientId: Guid.NewGuid());
        var telegram = LinkService(db, MessengerPlatform.Telegram);
        var bale = LinkService(db, MessengerPlatform.Bale);
        await LinkAsync(telegram, user, adapter, 10);
        await LinkAsync(bale, user, adapter, 20);

        Assert.True(db.TelegramAccountLinks.Single(row => row.Platform == "Telegram").NotificationsEnabled);
        Assert.False(db.TelegramAccountLinks.Single(row => row.Platform == "Bale").NotificationsEnabled);

        await telegram.UnlinkAsync(user, "unlink", CancellationToken.None);

        Assert.True(db.TelegramAccountLinks.Single(row => row.Platform == "Bale" && row.RevokedAtUtc == null).NotificationsEnabled);
    }

    [Fact]
    public async Task Alert_recipients_are_the_enabled_links_of_messengers_that_are_on()
    {
        await using var db = CreateDb();
        var actorId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        db.TelegramAccountLinks.AddRange(
            Link(actorId, tenantId, "Telegram", 11, notifications: true),
            Link(actorId, tenantId, "Bale", 22, notifications: true));
        await db.SaveChangesAsync();
        var actor = new FinancialCopilot.Application.Notifications.NotificationActor(tenantId, actorId, "User");

        var whileOff = await new FinancialCopilot.Infrastructure.Notifications.NotificationRecipientResolver(db, new MessengerAvailability(false))
            .ResolveAsync(actor, CancellationToken.None);
        var whileOn = await new FinancialCopilot.Infrastructure.Notifications.NotificationRecipientResolver(db, new MessengerAvailability(true))
            .ResolveAsync(actor, CancellationToken.None);

        Assert.Equal([MessengerPlatform.Telegram], whileOff.Select(item => item.Platform));
        Assert.Equal([(MessengerPlatform.Telegram, 11L), (MessengerPlatform.Bale, 22L)], whileOn.Select(item => (item.Platform, item.ChatId)));
        db.TelegramAccountLinks.Single(row => row.Platform == "Telegram").NotificationsEnabled = false;
        await db.SaveChangesAsync();
        var baleOnly = await new FinancialCopilot.Infrastructure.Notifications.NotificationRecipientResolver(db, new MessengerAvailability(true))
            .ResolveAsync(actor, CancellationToken.None);
        Assert.Equal([MessengerPlatform.Bale], baleOnly.Select(item => item.Platform));
    }

    [Fact]
    public async Task Messengers_page_lists_bale_only_while_on_and_switches_alerts_of_a_linked_messenger()
    {
        await using var db = CreateDb();
        var user = WebUser();
        db.TelegramAccountLinks.Add(Link(user.ActorId, user.TenantId, "Telegram", 11, notifications: true));
        await db.SaveChangesAsync();

        var off = await Connections(db, baleEnabled: false).GetMineAsync(user, CancellationToken.None);
        var on = Connections(db, baleEnabled: true);
        var view = await on.GetMineAsync(user, CancellationToken.None);

        Assert.False(off.BaleEnabled);
        Assert.Equal(["telegram"], off.Messengers.Select(item => item.Platform));
        Assert.Equal(["telegram", "bale"], view.Messengers.Select(item => item.Platform));
        Assert.True(view.Messengers[0].Linked);
        Assert.False(view.Messengers[1].Linked);
        Assert.Equal("https://ble.ir/SapioBot", view.Messengers[1].BotUrl);
        Assert.Equal(MessengerNotificationsUpdateOutcome.NotLinked,
            await on.SetNotificationsAsync(user, MessengerPlatform.Bale, true, CancellationToken.None));
        Assert.Equal(MessengerNotificationsUpdateOutcome.Updated,
            await on.SetNotificationsAsync(user, MessengerPlatform.Telegram, false, CancellationToken.None));
        Assert.False(db.TelegramAccountLinks.Single().NotificationsEnabled);
    }

    private static async Task LinkAsync(TelegramLinkService service, CurrentActor user, CurrentActor adapter, long messengerUserId)
    {
        var challenge = await service.CreateWebChallengeAsync(user, $"c{messengerUserId}", CancellationToken.None);
        var token = challenge.Code ?? challenge.DeepLink[(challenge.DeepLink.IndexOf("link_", StringComparison.Ordinal) + 5)..];
        var result = await service.ConfirmFromTelegramAsync(
            adapter, token, new TelegramIdentity(messengerUserId, messengerUserId, null), messengerUserId, $"l{messengerUserId}", CancellationToken.None);
        Assert.Equal(TelegramLinkOutcome.Linked, result.Outcome);
    }

    private static TelegramAccountLinkRow Link(Guid actorId, Guid tenantId, string platform, long chatId, bool notifications) => new()
    {
        Id = Guid.NewGuid(),
        Platform = platform,
        ActorId = actorId,
        TenantId = tenantId,
        TelegramUserId = chatId,
        TelegramChatId = chatId,
        LinkedAtUtc = DateTimeOffset.UtcNow,
        LastVerifiedAtUtc = DateTimeOffset.UtcNow,
        NotificationsEnabled = notifications
    };

    private static MessengerConnections Connections(AuthDbContext db, bool baleEnabled) => new(
        db,
        new MessengerAvailability(baleEnabled),
        Options.Create(new TelegramLinkOptions { BotUsername = "financialcopilot_bot" }),
        Options.Create(new BaleOptions()),
        NullLogger<MessengerConnections>.Instance);

    private static TelegramLinkService LinkService(AuthDbContext db, MessengerPlatform platform, bool deepLink = false) =>
        new(
            db,
            Options.Create(new TelegramLinkOptions
            {
                BotUsername = "financialcopilot_bot",
                WebConfirmationBaseUrl = "https://sapioai.ir/telegram/link/confirm",
                TokenLifetimeMinutes = 10
            }),
            TimeProvider.System,
            NullLogger<TelegramLinkService>.Instance,
            platform,
            Options.Create(new BaleOptions { Enabled = true, AccountLinking = new BaleAccountLinkingOptions { DeepLinkEnabled = deepLink } }));

    private static CurrentActor WebUser()
    {
        var id = Guid.NewGuid();
        return new CurrentActor(ActorType.User, id, Guid.NewGuid(), AuthenticationMode.WebAppUser, UserId: id);
    }

    private static AuthDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AuthDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static TelegramGatewayPollingWorker Worker(string platform)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"financial-copilot-202b-{Guid.NewGuid():N}");
        var options = Options.Create(new TelegramGatewaySettings
        {
            Enabled = true,
            Platform = platform,
            BotApiBaseUrl = platform == "Bale" ? "https://tapi.bale.ai/" : "https://api.telegram.org/",
            BotToken = "test-bot-token",
            PrimaryApiBaseUrl = "https://api.example.test",
            PrimaryApiKey = "test-primary-key",
            OffsetFilePath = Path.Combine(directory, "offset.txt"),
            IdempotencyFilePath = Path.Combine(directory, "idempotency.json")
        });
        var factory = new NoCallFactory();
        return new TelegramGatewayPollingWorker(
            new TelegramApiClient(factory, options),
            new PrimaryApiClient(factory, options),
            new GatewayIdempotencyStore(options, NullLogger<GatewayIdempotencyStore>.Instance),
            options,
            NullLogger<TelegramGatewayPollingWorker>.Instance);
    }

    private sealed class NoCallFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }
}
