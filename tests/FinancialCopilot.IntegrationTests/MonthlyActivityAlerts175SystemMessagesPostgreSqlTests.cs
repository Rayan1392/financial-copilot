using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.InAppMessages;
using FinancialCopilot.Infrastructure.Authentication;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 175, slice 2: <see cref="EfCoreSystemMessageStore"/>, the general-purpose mechanism behind Feature
/// 175's alert thread. One thread per tenant, recipient and thread key, replies off, never shown to staff.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class MonthlyActivityAlerts175SystemMessagesPostgreSqlTests(PostgreSqlIntegrationFixture postgres)
{
    private static CancellationToken Ct => CancellationToken.None;
    private const string ThreadKey = "monthly-activity-alerts";

    [SkippableFact]
    public async Task EachCallWritesOnce_AppendsToOneThread_AndStaffNeverSeesIt()
    {
        await using var database = await postgres.CreateBillingDatabaseAsync("feature175_system_messages");
        await using var auth = database.CreateAuthContext();
        await auth.Database.MigrateAsync(Ct);
        var tenant = Guid.NewGuid();
        var recipient = Guid.NewGuid();
        var staff = Guid.NewGuid();
        await SeedAsync(auth, tenant, (recipient, true, null), (staff, true, null));
        var store = Store(auth);
        var first = new SystemThreadMessage(tenant, recipient, ThreadKey, "هشدار", "پیام یک", Guid.NewGuid());

        var written = await store.PublishAsync(first, Ct);
        var replayed = await store.PublishAsync(first, Ct); // Same key as a retry after a crash.
        var second = await store.PublishAsync(first with { Body = "پیام دو", IdempotencyKey = Guid.NewGuid() }, Ct);

        Assert.Equal((SystemMessageResult.Written, SystemMessageResult.Written, SystemMessageResult.Written),
            (written, replayed, second));
        var messages = UseCases(auth);
        var inbox = await messages.ListAsync(
            Recipient(tenant, recipient), MessageAudience.Recipient, new(MessageListFilter.All, 25, null), Ct);
        var thread = Assert.Single(inbox.Items);
        Assert.False(thread.RepliesEnabled);
        var detail = await messages.DetailAsync(
            Recipient(tenant, recipient), MessageAudience.Recipient, thread.ConversationId, 25, null, "read", Ct);
        Assert.Equal(["پیام یک", "پیام دو"], detail.Messages.Items.Select(item => item.Body));
        Assert.All(detail.Messages.Items, item => Assert.True(item.FromStaff));
        Assert.Equal(2, (await messages.GetSummaryAsync(Recipient(tenant, recipient), Ct)).UnreadCount);

        var staffQueue = await messages.ListAsync(
            Recipient(tenant, staff), MessageAudience.Staff, new(MessageListFilter.Pending, 25, null), Ct);
        Assert.Empty(staffQueue.Items);
        var refused = await Assert.ThrowsAsync<InAppMessageException>(() => messages.DetailAsync(
            Recipient(tenant, staff), MessageAudience.Staff, thread.ConversationId, 25, null, "staff-peek", Ct));
        Assert.Equal(MessageFailure.NotFound, refused.Failure);

        var reply = await Assert.ThrowsAsync<InAppMessageException>(() => messages.ReplyAsync(
            Recipient(tenant, recipient),
            new(thread.ConversationId, "چرا؟", Guid.NewGuid(), MessageAudience.Recipient), "reply", Ct));
        Assert.Equal("message-replies-disabled", reply.Code);
    }

    [SkippableFact]
    public async Task DifferentThreadKeysOrRecipients_NeverShareAConversation()
    {
        await using var database = await postgres.CreateBillingDatabaseAsync("feature175_system_messages");
        await using var auth = database.CreateAuthContext();
        await auth.Database.MigrateAsync(Ct);
        var tenant = Guid.NewGuid();
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        await SeedAsync(auth, tenant, (alice, true, null), (bob, true, null));
        var store = Store(auth);

        await store.PublishAsync(new(tenant, alice, ThreadKey, "s", "برای آلیس در این موضوع", Guid.NewGuid()), Ct);
        await store.PublishAsync(new(tenant, alice, "another-feature", "s", "برای آلیس در موضوع دیگر", Guid.NewGuid()), Ct);
        await store.PublishAsync(new(tenant, bob, ThreadKey, "s", "برای باب", Guid.NewGuid()), Ct);

        var messages = UseCases(auth);
        var aliceInbox = await messages.ListAsync(Recipient(tenant, alice), MessageAudience.Recipient, new(MessageListFilter.All, 25, null), Ct);
        var bobInbox = await messages.ListAsync(Recipient(tenant, bob), MessageAudience.Recipient, new(MessageListFilter.All, 25, null), Ct);
        Assert.Equal(2, aliceInbox.Items.Count);
        Assert.Single(bobInbox.Items);
        Assert.Equal(3, await auth.Set<InAppConversationRow>().CountAsync(Ct));
    }

    [SkippableFact]
    public async Task TwoWritersRacingToCreateTheSameThread_StillGiveEachMessageItsOwnSequence()
    {
        await using var database = await postgres.CreateBillingDatabaseAsync("feature175_system_messages");
        await using var seed = database.CreateAuthContext();
        await seed.Database.MigrateAsync(Ct);
        var tenant = Guid.NewGuid();
        var recipient = Guid.NewGuid();
        await SeedAsync(seed, tenant, (recipient, true, null));

        await using var first = database.CreateAuthContext();
        await using var second = database.CreateAuthContext();
        var results = await Task.WhenAll(
            Store(first).PublishAsync(new(tenant, recipient, ThreadKey, "s", "اول", Guid.NewGuid()), Ct),
            Store(second).PublishAsync(new(tenant, recipient, ThreadKey, "s", "دوم", Guid.NewGuid()), Ct));

        Assert.All(results, result => Assert.Equal(SystemMessageResult.Written, result));
        await using var verify = database.CreateAuthContext();
        Assert.Equal(1, await verify.Set<InAppConversationRow>().CountAsync(row => row.TenantId == tenant, Ct));
        var sequences = await verify.Set<InAppMessageRow>().Select(row => row.Sequence).OrderBy(sequence => sequence).ToListAsync(Ct);
        Assert.Equal(new long[] { 1, 2 }, sequences);
    }

    [SkippableFact]
    public async Task ADisabledOrLockedRecipient_GetsNothing_AndTooLongTextIsRefused()
    {
        await using var database = await postgres.CreateBillingDatabaseAsync("feature175_system_messages");
        await using var auth = database.CreateAuthContext();
        await auth.Database.MigrateAsync(Ct);
        var tenant = Guid.NewGuid();
        var disabled = Guid.NewGuid();
        var locked = Guid.NewGuid();
        var fine = Guid.NewGuid();
        await SeedAsync(auth, tenant,
            (disabled, false, null), (locked, true, DateTimeOffset.UtcNow.AddDays(1)), (fine, true, null));
        var store = Store(auth);

        var disabledResult = await store.PublishAsync(new(tenant, disabled, ThreadKey, "s", "x", Guid.NewGuid()), Ct);
        var lockedResult = await store.PublishAsync(new(tenant, locked, ThreadKey, "s", "x", Guid.NewGuid()), Ct);
        var tooLong = await store.PublishAsync(
            new(tenant, fine, ThreadKey, "s", new string('ا', InAppMessageUseCases.BodyLimit + 1), Guid.NewGuid()), Ct);

        Assert.Equal(SystemMessageResult.RecipientIneligible, disabledResult);
        Assert.Equal(SystemMessageResult.RecipientIneligible, lockedResult);
        Assert.Equal(SystemMessageResult.TooLong, tooLong);
        Assert.Empty(await auth.Set<InAppConversationRow>().ToListAsync(Ct));
    }

    private static EfCoreSystemMessageStore Store(AuthDbContext auth) => new(auth, TimeProvider.System);

    private InAppMessageUseCases UseCases(AuthDbContext auth) =>
        new(new EfCoreInAppMessageStore(auth, TimeProvider.System, new EphemeralDataProtectionProvider()));

    private static CurrentActor Recipient(Guid tenant, Guid userId) =>
        new(ActorType.User, userId, tenant, AuthenticationMode.WebAppUser);

    private static async Task SeedAsync(
        AuthDbContext auth, Guid tenant, params (Guid UserId, bool Enabled, DateTimeOffset? LockoutEnd)[] users)
    {
        auth.Tenants.Add(new TenantRow { Id = tenant, Name = "Test tenant" });
        auth.Users.AddRange(users.Select(user => new FinancialCopilotUser
        {
            Id = user.UserId, IsEnabled = user.Enabled, LockoutEnd = user.LockoutEnd
        }));
        auth.UserTenants.AddRange(users.Select(user => new UserTenantRow { TenantId = tenant, UserId = user.UserId }));
        await auth.SaveChangesAsync(Ct);
    }
}
