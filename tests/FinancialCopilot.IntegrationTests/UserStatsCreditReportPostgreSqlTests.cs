using FinancialCopilot.Application.Administration;
using FinancialCopilot.Application.Authentication.TahlilApp;
using FinancialCopilot.Domain.Identity.TahlilApp;
using FinancialCopilot.Infrastructure.Administration;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using FinancialCopilot.Infrastructure.Billing.Persistence;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 146 change user-stats-credit-report: remaining credit per plan and per user, last login and last question,
/// one remaining-credit rule shared with the user directory.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class UserStatsCreditReportPostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    [SkippableFact]
    public async Task Report_list_directory_and_export_agree_on_remaining_credit()
    {
        await using var database = await fixture.CreateBillingDatabaseAsync("credit_report");
        await using (var migrationContext = database.CreateAuthContext())
            await migrationContext.Database.MigrateAsync();
        await using (var conversations = database.CreateConversationContext())
            await conversations.Database.MigrateAsync();

        var tenantId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var freeActive = NewUser("free-active@example.test");
        var freeZero = NewUser("free-zero@example.test");
        var plusTahlil = NewUser("plus-tahlil@example.test");
        var maxUser = NewUser("max-user@example.test");
        var noAccount = NewUser("no-account@example.test");
        var all = new[] { freeActive, freeZero, plusTahlil, maxUser, noAccount };

        await using (var auth = database.CreateAuthContext())
        {
            auth.Tenants.Add(new TenantRow { Id = tenantId, Name = "Credit report tenant" });
            foreach (var user in all)
            {
                auth.Users.Add(user);
                auth.UserTenants.Add(new UserTenantRow { TenantId = tenantId, UserId = user.Id });
            }

            auth.UserOperationalMetadata.AddRange(
                Metadata(freeActive.Id, now.AddDays(-2), UserOperationalMetadataCodes.Native),
                Metadata(plusTahlil.Id, now.AddDays(-40), UserOperationalMetadataCodes.TahlilApp),
                Metadata(maxUser.Id, now.AddHours(-1), UserOperationalMetadataCodes.TahlilApp));
            auth.TahlilAppExternalIdentities.Add(new TahlilAppExternalIdentityRow
            {
                Id = Guid.NewGuid(),
                Provider = ExternalUserId.Provider,
                ExternalUserId = "ext-plus",
                LocalUserId = plusTahlil.Id,
                TenantId = tenantId,
                Status = TahlilAppIdentityStatus.Active,
                LinkedAtUtc = now.AddDays(-60),
                LastEntitlementSyncAtUtc = now.AddHours(-3),
                LastSyncedPlanCode = "Plus"
            });
            await auth.SaveChangesAsync();
        }

        await using (var billing = database.CreateBillingContext())
        {
            var freeActiveAccount = Account(tenantId, freeActive.Id, "Free", external: false);
            var freeZeroAccount = Account(tenantId, freeZero.Id, "Free", external: false);
            var plusAccount = Account(tenantId, plusTahlil.Id, null, external: true);
            var maxAccount = Account(tenantId, maxUser.Id, null, external: true);
            billing.CustomerAccounts.AddRange(freeActiveAccount, freeZeroAccount, plusAccount, maxAccount);
            var plusWindow = Window(plusAccount.Id, "Plus", now.AddDays(-10), now.AddDays(80));
            billing.ExternalPlanSubscriptions.AddRange(plusWindow, Window(maxAccount.Id, "Max", now.AddDays(-5), now.AddDays(25)));
            billing.WalletProjections.AddRange(
                Wallet(freeActiveAccount.Id, balance: 70m, reserved: 10m),
                Wallet(freeZeroAccount.Id, balance: 0m, reserved: 0m),
                Wallet(plusAccount.Id, balance: 300m, reserved: 0m),
                Wallet(maxAccount.Id, balance: 0m, reserved: 0m));
            billing.SubscriptionCreditPeriods.AddRange(
                // 50 left, expiring in 3 days; 20 left on a period that already expired and is not held.
                Period(freeActiveAccount.Id, "Free", 1, now.AddDays(-27), now.AddDays(3), remaining: 50m),
                Period(freeActiveAccount.Id, "Free", 0, now.AddDays(-57), now.AddDays(-1), remaining: 20m),
                Period(plusAccount.Id, "Plus", 1, now.AddDays(-10), now.AddDays(20), remaining: 260m));
            billing.TopUpCreditSources.Add(new TopUpCreditSourceRow
            {
                Id = Guid.NewGuid(),
                CustomerAccountId = plusAccount.Id,
                ExternalPlanSubscriptionId = plusWindow.Id,
                PurchaseId = Guid.NewGuid(),
                GrantLedgerEntryId = Guid.NewGuid(),
                GrantedCredits = 40m,
                RemainingCredits = 40m,
                ExpiresAtUtc = now.AddDays(5),
                Status = SubscriptionCreditLifecycleService.ActiveStatus,
                CreatedAtUtc = now.AddDays(-2)
            });
            await billing.SaveChangesAsync();
        }

        await using (var conversations = database.CreateConversationContext())
        {
            var conversationId = Guid.NewGuid();
            conversations.Conversations.Add(new ConversationRow
            {
                Id = conversationId, TenantId = tenantId, ActorId = plusTahlil.Id, StartedAt = now.AddDays(-1),
                UpdatedAt = now.AddDays(-1), MessageCount = 1, Title = "q"
            });
            conversations.Messages.Add(new MessageRow
            {
                Id = Guid.NewGuid(), ConversationId = conversationId, Role = "User", Content = "قیمت فولاد",
                CreatedAt = now.AddDays(-1)
            });
            await conversations.SaveChangesAsync();
        }

        await using var queryAuth = database.CreateAuthContext();
        await using var queryBilling = database.CreateBillingContext();
        var queries = new EfCoreAdminUserQueries(
            queryAuth, queryBilling, TimeProvider.System, new EphemeralDataProtectionProvider(),
            NullLogger<EfCoreAdminUserQueries>.Instance);

        // AC-2 / AC-4: per-plan rows, unlimited Max left out of every credit figure.
        var report = await queries.GetCreditReportAsync(tenantId, CancellationToken.None);
        Assert.Equal(new[] { "Max", "Plus", "Free", AdminUserAnalytics.NoPlan }, report.Plans.Select(row => row.PlanCode));
        Assert.Equal(new[] { "Max" }, report.UnlimitedPlanCodes);

        var free = report.Plans.Single(row => row.PlanCode == "Free");
        Assert.Equal(2, free.Users);
        Assert.Equal(2, free.ManualUsers);
        Assert.Equal(40m, free.RemainingCredits);
        Assert.Equal(20m, free.AverageCredits);
        Assert.Equal(20m, free.MedianCredits);
        Assert.Equal(1, free.UsersWithoutCredit);
        Assert.Equal(50m, free.ExpiringWithin7Days);
        Assert.Equal(1, free.LoggedInWithin30Days);
        Assert.Equal(new AdminCreditBuckets(1, 0, 1, 0), free.Buckets);

        var plus = report.Plans.Single(row => row.PlanCode == "Plus");
        Assert.Equal(1, plus.TahlilAppUsers);
        Assert.Equal(300m, plus.RemainingCredits);
        Assert.Equal(40m, plus.ExpiringWithin7Days);
        Assert.Equal(0, plus.LoggedInWithin30Days);
        Assert.Equal(new AdminCreditBuckets(0, 0, 0, 1), plus.Buckets);

        var max = report.Plans.Single(row => row.PlanCode == "Max");
        Assert.True(max.IsUnlimited);
        Assert.Equal(1, max.Users);
        Assert.Null(max.AverageCredits);
        Assert.Equal(0, max.UsersWithoutCredit);
        Assert.Equal(1, max.LoggedInWithin30Days);

        Assert.Equal(5, report.Totals.Users);
        Assert.Equal(1, report.Totals.UnlimitedUsers);
        Assert.Equal(340m, report.Totals.RemainingCredits);
        Assert.Equal(85m, report.Totals.AverageCredits);
        Assert.Equal(20m, report.Totals.MedianCredits);
        Assert.Equal(2, report.Totals.UsersWithoutCredit);
        Assert.Equal(90m, report.Totals.ExpiringWithin7Days);
        Assert.Equal(2, report.Totals.LoggedInWithin30Days);

        // AC-5: keyset pages in credit order with no gap or duplicate; unlimited users sort last.
        var seen = new List<AdminCreditUserItem>();
        string? cursor = null;
        do
        {
            var page = await queries.GetCreditUsersAsync(
                tenantId, new AdminCreditUsersQuery(PageSize: 2, Cursor: cursor), CancellationToken.None);
            Assert.Equal(5, page.TotalMatches);
            seen.AddRange(page.Items);
            cursor = page.NextCursor;
        } while (cursor is not null);
        Assert.Equal(5, seen.Select(item => item.UserId).Distinct().Count());
        Assert.Equal(
            new[] { freeZero.Id, noAccount.Id }.OrderBy(id => id.ToString(), StringComparer.Ordinal).Concat([freeActive.Id, plusTahlil.Id, maxUser.Id]),
            seen.Select(item => item.UserId));

        var plusItem = seen.Single(item => item.UserId == plusTahlil.Id);
        Assert.Equal(300m, plusItem.RemainingCredits);
        Assert.Equal(260m, plusItem.PlanCredits);
        Assert.Equal(40m, plusItem.TopUpCredits);
        Assert.True(Math.Abs((plusItem.NextExpiryUtc!.Value - now.AddDays(5)).TotalSeconds) < 1);
        Assert.Equal(AdminPlanSources.TahlilApp, plusItem.PlanSource);
        Assert.NotNull(plusItem.LastExternalSyncAtUtc);
        Assert.True(Math.Abs((plusItem.LastQuestionAtUtc!.Value - now.AddDays(-1)).TotalSeconds) < 1);
        Assert.Equal(UserOperationalMetadataCodes.TahlilApp, plusItem.LastLoginProviderCode);

        var maxItem = seen.Single(item => item.UserId == maxUser.Id);
        Assert.True(maxItem.IsUnlimited);
        Assert.Null(maxItem.RemainingCredits);

        // AC-6: never logged in.
        var noAccountItem = seen.Single(item => item.UserId == noAccount.Id);
        Assert.Null(noAccountItem.LastSuccessfulLoginAtUtc);
        Assert.False(noAccountItem.HasWallet);
        Assert.Equal(AdminUserAnalytics.NoPlan, noAccountItem.PlanCode);

        async Task<Guid[]> Ids(AdminCreditUsersQuery query) =>
            (await queries.GetCreditUsersAsync(tenantId, query, CancellationToken.None))
            .Items.Select(item => item.UserId).OrderBy(id => id).ToArray();

        Assert.Equal(new[] { freeActive.Id, freeZero.Id }.OrderBy(id => id), await Ids(new(Plan: "Free")));
        Assert.Equal(new[] { plusTahlil.Id, maxUser.Id }.OrderBy(id => id), await Ids(new(Source: "tahlilapp")));
        Assert.Equal(new[] { freeZero.Id, noAccount.Id }.OrderBy(id => id), await Ids(new(CreditBucket: "zero")));
        Assert.Equal(new[] { maxUser.Id }, await Ids(new(CreditBucket: "unlimited")));
        Assert.Equal(new[] { freeZero.Id, noAccount.Id }.OrderBy(id => id), await Ids(new(LastLogin: AdminUserAnalytics.NeverLoggedIn)));
        Assert.Equal(new[] { plusTahlil.Id }, await Ids(new(LastLogin: AdminUserAnalytics.ActiveLast90Days)));
        Assert.Equal(new[] { plusTahlil.Id }, await Ids(new(Search: "PLUS-tahlil")));
        Assert.Equal(new[] { plusTahlil.Id }, await Ids(new(Search: plusTahlil.Id.ToString().ToUpperInvariant())));

        var byQuestion = await queries.GetCreditUsersAsync(
            tenantId, new AdminCreditUsersQuery(Sort: AdminCreditReportRules.SortLastQuestionDescending), CancellationToken.None);
        Assert.Equal(plusTahlil.Id, byQuestion.Items.First().UserId);
        var byLogin = await queries.GetCreditUsersAsync(
            tenantId, new AdminCreditUsersQuery(Sort: AdminCreditReportRules.SortLastLoginDescending), CancellationToken.None);
        Assert.Equal(new[] { maxUser.Id, freeActive.Id, plusTahlil.Id }, byLogin.Items.Take(3).Select(item => item.UserId));

        var invalid = await Assert.ThrowsAsync<AdminManagementException>(() => queries.GetCreditUsersAsync(
            tenantId, new AdminCreditUsersQuery(Sort: "email-asc"), CancellationToken.None));
        Assert.Equal(400, invalid.StatusCode);

        // AC-3: the user directory shows the same remaining credit (and the plan credit it used to miss).
        var directory = await queries.GetDirectoryAsync(
            tenantId, new AdminUserDirectoryQuery(PageSize: 50), true, true, true, CancellationToken.None);
        var freeDirectory = directory.Items.Single(item => item.UserId == freeActive.Id).Credits.Data!;
        Assert.Equal(40m, freeDirectory.SpendableCredits);
        Assert.Equal(50m, freeDirectory.ActiveSubscriptionCredits);
        Assert.Equal(300m, directory.Items.Single(item => item.UserId == plusTahlil.Id).Credits.Data!.SpendableCredits);
        Assert.Equal(seen.Single(item => item.UserId == freeActive.Id).RemainingCredits, freeDirectory.SpendableCredits);

        // AC-7: export honours the filters and the cap.
        var export = await queries.ExportCreditUsersAsync(tenantId, new AdminCreditUsersQuery(), 2, CancellationToken.None);
        Assert.Equal(2, export.Items.Count);
        Assert.Equal(5, export.TotalMatches);
        Assert.True(export.IsTruncated);
        var freeExport = await queries.ExportCreditUsersAsync(tenantId, new AdminCreditUsersQuery(Plan: "Free"), 100, CancellationToken.None);
        Assert.Equal(2, freeExport.Items.Count);
        Assert.False(freeExport.IsTruncated);
    }

    /// <summary>Change customer-credit-top-ups: the user page credit card lists purchased top-ups.</summary>
    [SkippableFact]
    public async Task Customer360_credit_card_lists_purchased_top_ups_with_invoice_status_and_next_expiry()
    {
        await using var database = await fixture.CreateBillingDatabaseAsync("credit_top_ups");
        await using (var migrationContext = database.CreateAuthContext())
            await migrationContext.Database.MigrateAsync();

        var tenantId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var user = NewUser("plus-top-up@example.test");
        await using (var auth = database.CreateAuthContext())
        {
            auth.Tenants.Add(new TenantRow { Id = tenantId, Name = "Top-up tenant" });
            auth.Users.Add(user);
            auth.UserTenants.Add(new UserTenantRow { TenantId = tenantId, UserId = user.Id });
            await auth.SaveChangesAsync();
        }

        Guid activeId, usedUpId, expiredId;
        await using (var billing = database.CreateBillingContext())
        {
            var account = Account(tenantId, user.Id, null, external: true);
            billing.CustomerAccounts.Add(account);
            var window = Window(account.Id, "Plus", now.AddDays(-5), now.AddDays(85));
            billing.ExternalPlanSubscriptions.Add(window);
            // Plan credits spent; spendable credit comes from the active top-up only.
            billing.WalletProjections.Add(Wallet(account.Id, balance: 397m, reserved: 0m));
            billing.SubscriptionCreditPeriods.Add(Period(account.Id, "Plus", 1, now.AddDays(-5), now.AddDays(25), remaining: 0m));
            var purchaseId = Guid.NewGuid();
            billing.TahlilAppTopUpPurchases.Add(new TahlilAppTopUpPurchaseRow
            {
                Id = purchaseId,
                InvoiceId = "TA-TEST-1",
                RequestFingerprint = new string('a', 64),
                CustomerAccountId = account.Id,
                ExternalUserId = "ext-top-up",
                ExternalPlanSubscriptionId = window.Id,
                CreditsPurchased = 500,
                PaidAtUtc = now.AddHours(-1),
                Status = "Granted",
                ReceivedAtUtc = now.AddHours(-1)
            });
            TopUpCreditSourceRow Source(Guid purchase, decimal granted, decimal remaining, DateTimeOffset createdAt, DateTimeOffset expiresAt) => new()
            {
                Id = Guid.NewGuid(),
                CustomerAccountId = account.Id,
                ExternalPlanSubscriptionId = window.Id,
                PurchaseId = purchase,
                GrantLedgerEntryId = Guid.NewGuid(),
                GrantedCredits = granted,
                RemainingCredits = remaining,
                ExpiresAtUtc = expiresAt,
                Status = SubscriptionCreditLifecycleService.ActiveStatus,
                CreatedAtUtc = createdAt
            };
            var active = Source(purchaseId, 500m, 397m, now.AddHours(-1), now.AddDays(10));
            var usedUp = Source(Guid.NewGuid(), 100m, 0m, now.AddDays(-3), now.AddDays(40));
            // Past its expiry but not yet swept by the lifecycle job: listed as Expired, not counted.
            var expired = Source(Guid.NewGuid(), 50m, 20m, now.AddDays(-60), now.AddDays(-1));
            (activeId, usedUpId, expiredId) = (active.Id, usedUp.Id, expired.Id);
            billing.TopUpCreditSources.AddRange(active, usedUp, expired);
            await billing.SaveChangesAsync();
        }

        await using var queryAuth = database.CreateAuthContext();
        await using var queryBilling = database.CreateBillingContext();
        var queries = new EfCoreAdminUserQueries(
            queryAuth, queryBilling, TimeProvider.System, new EphemeralDataProtectionProvider(),
            NullLogger<EfCoreAdminUserQueries>.Instance);

        var view = await queries.GetCustomer360Async(
            tenantId, user.Id, new AdminCustomer360Permissions(false, true, false), CancellationToken.None);
        var credits = view.Credits.Data!;

        Assert.Equal(397m, credits.ActiveTopUpCredits);
        Assert.Equal(0m, credits.ActiveSubscriptionCredits);
        Assert.Equal(new[] { activeId, usedUpId, expiredId }, credits.TopUps!.Select(topUp => topUp.Id));
        var activeView = credits.TopUps!.First();
        Assert.Equal("TA-TEST-1", activeView.InvoiceId);
        Assert.Equal(500m, activeView.GrantedCredits);
        Assert.Equal("Active", activeView.Status);
        Assert.Equal("UsedUp", credits.TopUps!.Single(topUp => topUp.Id == usedUpId).Status);
        Assert.Null(credits.TopUps!.Single(topUp => topUp.Id == usedUpId).InvoiceId);
        Assert.Equal(SubscriptionCreditLifecycleService.ExpiredStatus, credits.TopUps!.Single(topUp => topUp.Id == expiredId).Status);
        // The top-up expires before the plan period (the spent period is not an active period).
        Assert.True(Math.Abs((credits.NextExpiryUtc!.Value - now.AddDays(10)).TotalSeconds) < 1);
        // Spendable credit is still the wallet rule, minus the expired top-up's unheld remainder.
        Assert.Equal(377m, credits.SpendableCredits);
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

    private static UserOperationalMetadataRow Metadata(Guid userId, DateTimeOffset lastLogin, string provider) => new()
    {
        UserId = userId,
        AcquisitionSourceCode = provider,
        RegisteredAtUtc = lastLogin.AddDays(-30),
        LastSuccessfulLoginAtUtc = lastLogin,
        LastLoginProviderCode = provider
    };

    private static CustomerAccountRow Account(Guid tenantId, Guid userId, string? plan, bool external) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        UserId = userId,
        AccountType = "user",
        BillingMode = "wallet",
        SubscriptionPlanCode = plan,
        ExternalSubscriptionManaged = external
    };

    private static WalletProjectionRow Wallet(Guid accountId, decimal balance, decimal reserved) => new()
    {
        CustomerAccountId = accountId,
        Balance = balance,
        ReservedAmount = reserved,
        UpdatedAt = DateTimeOffset.UtcNow
    };

    private static SubscriptionCreditPeriodRow Period(
        Guid accountId, string plan, long number, DateTimeOffset startsAt, DateTimeOffset expiresAt, decimal remaining) => new()
    {
        Id = Guid.NewGuid(),
        CustomerAccountId = accountId,
        PlanCode = plan,
        SubscriptionIdentity = $"identity-{accountId:N}",
        IdempotencyKey = $"period-{accountId:N}-{number}",
        AnchorAtUtc = startsAt,
        PeriodNumber = number,
        StartsAtUtc = startsAt,
        ExpiresAtUtc = expiresAt,
        GrantedCredits = 250m,
        AllowanceCredits = 250m,
        RemainingCredits = remaining,
        GrantLedgerEntryId = Guid.NewGuid(),
        Status = SubscriptionCreditLifecycleService.ActiveStatus,
        CreatedAtUtc = startsAt
    };

    private static ExternalPlanSubscriptionRow Window(
        Guid accountId, string plan, DateTimeOffset startsAt, DateTimeOffset expiresAt) => new()
    {
        Id = Guid.NewGuid(),
        CustomerAccountId = accountId,
        IdentityKey = $"sapio_{plan.ToLowerInvariant()}:{startsAt.ToUnixTimeMilliseconds()}:{expiresAt.ToUnixTimeMilliseconds()}",
        PlanCode = plan,
        StartsAtUtc = startsAt,
        ExpiresAtUtc = expiresAt
    };
}
