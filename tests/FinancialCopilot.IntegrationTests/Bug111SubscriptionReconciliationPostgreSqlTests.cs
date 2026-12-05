using FinancialCopilot.Application.Administration;
using FinancialCopilot.Application.Authentication.TahlilApp;
using FinancialCopilot.Domain.Identity.TahlilApp;
using FinancialCopilot.Infrastructure.Administration;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using FinancialCopilot.Infrastructure.Authentication.TahlilApp;
using FinancialCopilot.Infrastructure.Billing.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// BUG-111: the admin active-subscription card, the plan user list and the user directory use one plan rule, and
/// background revalidation also reaches Free TahlilApp identities so purchases are observed without a return visit.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class Bug111SubscriptionReconciliationPostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    [SkippableFact]
    public async Task Card_plan_list_and_directory_resolve_the_same_plan_and_source()
    {
        await using var database = await fixture.CreateBillingDatabaseAsync();
        await using (var migrationContext = database.CreateAuthContext())
            await migrationContext.Database.MigrateAsync();
        await using (var conversations = database.CreateConversationContext())
            await conversations.Database.MigrateAsync();

        var tenantId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var lastSync = now.AddHours(-2);
        // TahlilApp snapshot still Free, but an active Plus window exists (bought and synchronised windows only).
        var staleSnapshotPlus = NewUser("stale-plus@example.test");
        // TahlilApp snapshot says Pro, but every window has expired.
        var expiredWindowsPro = NewUser("expired-pro@example.test");
        // TahlilApp Max and a later Plus overlap: Max wins while its own window is active.
        var maxAndPlus = NewUser("max-plus@example.test");
        // A revoked Pro window is not a plan.
        var revokedPro = NewUser("revoked-pro@example.test");
        // Manual grants: open-ended Pro counts; a lapsed Plus window is Free; a future window is no plan.
        var manualPro = NewUser("manual-pro@example.test");
        var manualLapsed = NewUser("manual-lapsed@example.test");
        var manualFuture = NewUser("manual-future@example.test");

        await using (var auth = database.CreateAuthContext())
        {
            auth.Tenants.Add(new TenantRow { Id = tenantId, Name = "BUG-111 tenant" });
            foreach (var user in new[] { staleSnapshotPlus, expiredWindowsPro, maxAndPlus, revokedPro, manualPro, manualLapsed, manualFuture })
            {
                auth.Users.Add(user);
                auth.UserTenants.Add(new UserTenantRow { TenantId = tenantId, UserId = user.Id });
            }

            auth.TahlilAppExternalIdentities.Add(Identity(tenantId, staleSnapshotPlus.Id, "ext-stale", lastSync, "Plus"));
            await auth.SaveChangesAsync();
        }

        await using (var billing = database.CreateBillingContext())
        {
            var staleAccount = Account(tenantId, staleSnapshotPlus.Id, null, external: true);
            var expiredAccount = Account(tenantId, expiredWindowsPro.Id, "Pro", external: true, to: now.AddDays(10));
            var maxAccount = Account(tenantId, maxAndPlus.Id, "Plus", external: true);
            var revokedAccount = Account(tenantId, revokedPro.Id, "Pro", external: true);
            billing.CustomerAccounts.AddRange(
                staleAccount,
                expiredAccount,
                maxAccount,
                revokedAccount,
                Account(tenantId, manualPro.Id, "Pro", external: false, from: now.AddDays(-100)),
                Account(tenantId, manualLapsed.Id, "Plus", external: false, from: now.AddDays(-100), to: now.AddDays(-1)),
                Account(tenantId, manualFuture.Id, "Plus", external: false, from: now.AddDays(1)));
            billing.ExternalPlanSubscriptions.AddRange(
                Window(staleAccount.Id, "Plus", now.AddDays(-1), now.AddDays(89)),
                Window(expiredAccount.Id, "Pro", now.AddDays(-100), now.AddDays(-10)),
                Window(maxAccount.Id, "Max", now.AddDays(-5), now.AddDays(30)),
                Window(maxAccount.Id, "Plus", now.AddDays(-3), now.AddDays(87)),
                Window(revokedAccount.Id, "Pro", now.AddDays(-3), now.AddDays(87), revoked: true));
            await billing.SaveChangesAsync();
        }

        await using var queryAuth = database.CreateAuthContext();
        await using var queryBilling = database.CreateBillingContext();
        var queries = new EfCoreAdminUserQueries(
            queryAuth, queryBilling, TimeProvider.System, new EphemeralDataProtectionProvider(),
            NullLogger<EfCoreAdminUserQueries>.Instance);

        var analytics = await queries.GetAnalyticsAsync(tenantId, true, CancellationToken.None);
        Assert.Equal(
            new[]
            {
                new AdminUserAnalyticsPlanSource("Free", AdminPlanSources.Manual, 1),
                new AdminUserAnalyticsPlanSource("Free", AdminPlanSources.TahlilApp, 2),
                new AdminUserAnalyticsPlanSource("Max", AdminPlanSources.TahlilApp, 1),
                new AdminUserAnalyticsPlanSource("Plus", AdminPlanSources.TahlilApp, 1),
                new AdminUserAnalyticsPlanSource("Pro", AdminPlanSources.Manual, 1),
            },
            analytics.PlanSources);
        Assert.Equal(1, analytics.Cells.Where(cell => cell.Plan == "Plus").Sum(cell => cell.Users));
        Assert.Equal(1, analytics.Cells.Where(cell => cell.Plan == "Pro").Sum(cell => cell.Users));
        Assert.Equal(1, analytics.Cells.Where(cell => cell.Plan == AdminUserAnalytics.NoPlan).Sum(cell => cell.Users));

        var plus = Assert.Single((await queries.GetSubscriptionUsersAsync(
            tenantId, "Plus", new AdminSubscriptionUsersQuery(PageSize: 10), CancellationToken.None)).Items);
        Assert.Equal(staleSnapshotPlus.Id, plus.UserId);
        Assert.Equal(AdminPlanSources.TahlilApp, plus.Source);
        Assert.NotNull(plus.LastExternalSyncAtUtc);
        Assert.True(Math.Abs((plus.LastExternalSyncAtUtc!.Value - lastSync).TotalSeconds) < 1);
        Assert.True(Math.Abs((plus.EffectiveFromUtc!.Value - now.AddDays(-1)).TotalSeconds) < 1);

        var pro = Assert.Single((await queries.GetSubscriptionUsersAsync(
            tenantId, "Pro", new AdminSubscriptionUsersQuery(PageSize: 10), CancellationToken.None)).Items);
        Assert.Equal(manualPro.Id, pro.UserId);
        Assert.Equal(AdminPlanSources.Manual, pro.Source);
        Assert.Null(pro.LastExternalSyncAtUtc);

        var max = Assert.Single((await queries.GetSubscriptionUsersAsync(
            tenantId, "Max", new AdminSubscriptionUsersQuery(PageSize: 10), CancellationToken.None)).Items);
        Assert.Equal(maxAndPlus.Id, max.UserId);

        async Task<Guid[]> DirectoryIds(string plan) =>
            (await queries.GetDirectoryAsync(
                tenantId,
                new AdminUserDirectoryQuery(PageSize: 50, IncludeUsage: true, QuestionFromUtc: now.AddDays(-30), QuestionToUtc: now.AddDays(1), CurrentPlanCode: plan),
                true, false, false, CancellationToken.None))
            .Items.Select(item => item.UserId).OrderBy(id => id).ToArray();

        Assert.Equal(new[] { staleSnapshotPlus.Id }, await DirectoryIds("Plus"));
        Assert.Equal(new[] { manualPro.Id }, await DirectoryIds("Pro"));
        Assert.Equal(new[] { maxAndPlus.Id }, await DirectoryIds("Max"));
        Assert.Equal(
            new[] { expiredWindowsPro.Id, revokedPro.Id, manualLapsed.Id }.OrderBy(id => id),
            await DirectoryIds("Free"));
    }

    [SkippableFact]
    public async Task Claim_takes_due_paid_first_then_free_identities_past_the_free_ttl()
    {
        await using var database = await fixture.CreateBillingDatabaseAsync();
        await using (var migrationContext = database.CreateAuthContext())
            await migrationContext.Database.MigrateAsync();

        var tenantId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var cutoff = now.AddHours(-6);
        var paidDue = NewUser("paid-due@example.test");
        var freeOld = NewUser("free-old@example.test");
        var freeOlder = NewUser("free-older@example.test");
        var neverSynced = NewUser("never-synced@example.test");
        var freeRecent = NewUser("free-recent@example.test");
        var freeFailing = NewUser("free-failing@example.test");
        var freeSuspended = NewUser("free-suspended@example.test");
        var freeLeased = NewUser("free-leased@example.test");

        await using (var auth = database.CreateAuthContext())
        {
            auth.Tenants.Add(new TenantRow { Id = tenantId, Name = "BUG-111 claim tenant" });
            foreach (var user in new[] { paidDue, freeOld, freeOlder, neverSynced, freeRecent, freeFailing, freeSuspended, freeLeased })
                auth.Users.Add(user);

            auth.TahlilAppExternalIdentities.AddRange(
                Identity(tenantId, paidDue.Id, "paid", now.AddMinutes(-20), "Plus", nextDue: now.AddMinutes(-5)),
                Identity(tenantId, freeOld.Id, "old", now.AddHours(-7), "Free"),
                Identity(tenantId, freeOlder.Id, "older", now.AddHours(-30), "Free"),
                Identity(tenantId, neverSynced.Id, "never", null, null, linkedAt: now.AddHours(-10)),
                Identity(tenantId, freeRecent.Id, "recent", now.AddHours(-1), "Free"),
                Identity(tenantId, freeFailing.Id, "failing", now.AddHours(-48), "Free", nextDue: now.AddMinutes(10)),
                Identity(tenantId, freeSuspended.Id, "suspended", now.AddHours(-48), "Free", status: TahlilAppIdentityStatus.Suspended),
                Identity(tenantId, freeLeased.Id, "leased", now.AddHours(-48), "Free", leaseExpiresAt: now.AddMinutes(1)));
            await auth.SaveChangesAsync();
        }

        await using (var paidOnlyContext = database.CreateAuthContext())
        {
            var paidOnly = await new TahlilAppSyncStateStore(paidOnlyContext).ClaimDueAsync(
                "paid-only", now, now.AddSeconds(90), 10, freeSyncedBefore: null, CancellationToken.None);
            Assert.Equal(new[] { paidDue.Id }, paidOnly.Select(item => item.LocalUserId));
            await new TahlilAppSyncStateStore(paidOnlyContext).ReleaseLeaseAsync(paidDue.Id, "paid-only", CancellationToken.None);
        }

        await using (var batchContext = database.CreateAuthContext())
        {
            var firstBatch = await new TahlilAppSyncStateStore(batchContext).ClaimDueAsync(
                "worker", now, now.AddSeconds(90), 3, cutoff, CancellationToken.None);
            // Paid first, then Free oldest first (a never-synchronised identity is ordered by its link time).
            Assert.Equal(new[] { paidDue.Id, freeOlder.Id, neverSynced.Id }, firstBatch.Select(item => item.LocalUserId));
        }

        await using (var nextContext = database.CreateAuthContext())
        {
            var nextBatch = await new TahlilAppSyncStateStore(nextContext).ClaimDueAsync(
                "worker-2", now, now.AddSeconds(90), 10, cutoff, CancellationToken.None);
            // Leased rows from the first batch, the recent, failing (not yet due), suspended and leased identities stay out.
            Assert.Equal(new[] { freeOld.Id }, nextBatch.Select(item => item.LocalUserId));
        }
    }

    private static FinancialCopilotUser NewUser(string email) => new()
    {
        Id = Guid.NewGuid(),
        UserName = email,
        NormalizedUserName = email.ToUpperInvariant(),
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        SecurityStamp = Guid.NewGuid().ToString("N"),
        ConcurrencyStamp = Guid.NewGuid().ToString("N"),
        IsEnabled = true
    };

    private static TahlilAppExternalIdentityRow Identity(
        Guid tenantId,
        Guid userId,
        string externalUserId,
        DateTimeOffset? lastSync,
        string? lastPlan,
        DateTimeOffset? nextDue = null,
        string status = TahlilAppIdentityStatus.Active,
        DateTimeOffset? leaseExpiresAt = null,
        DateTimeOffset? linkedAt = null) => new()
    {
        Id = Guid.NewGuid(),
        Provider = ExternalUserId.Provider,
        ExternalUserId = externalUserId,
        LocalUserId = userId,
        TenantId = tenantId,
        Status = status,
        LinkedAtUtc = linkedAt ?? DateTimeOffset.UtcNow.AddDays(-30),
        LastEntitlementSyncAtUtc = lastSync,
        NextEntitlementSyncDueAtUtc = nextDue,
        LastSyncedPlanCode = lastPlan,
        LeaseOwner = leaseExpiresAt is null ? null : "someone-else",
        LeaseExpiresAtUtc = leaseExpiresAt
    };

    private static CustomerAccountRow Account(
        Guid tenantId,
        Guid userId,
        string? plan,
        bool external,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        UserId = userId,
        AccountType = "user",
        BillingMode = "wallet",
        SubscriptionPlanCode = plan,
        SubscriptionEffectiveFrom = from,
        SubscriptionEffectiveTo = to,
        ExternalSubscriptionManaged = external
    };

    private static ExternalPlanSubscriptionRow Window(
        Guid accountId, string plan, DateTimeOffset startsAt, DateTimeOffset expiresAt, bool revoked = false) => new()
    {
        Id = Guid.NewGuid(),
        CustomerAccountId = accountId,
        IdentityKey = $"sapio_{plan.ToLowerInvariant()}:{startsAt.ToUnixTimeMilliseconds()}:{expiresAt.ToUnixTimeMilliseconds()}",
        PlanCode = plan,
        StartsAtUtc = startsAt,
        ExpiresAtUtc = expiresAt,
        IsRevoked = revoked,
        RevokedAtUtc = revoked ? DateTimeOffset.UtcNow : null
    };
}
