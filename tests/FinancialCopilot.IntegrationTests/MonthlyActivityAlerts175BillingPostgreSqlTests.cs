using FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;
using FinancialCopilot.Billing.Accounts;
using FinancialCopilot.Billing.Contracts;
using FinancialCopilot.Billing.Pricing;
using FinancialCopilot.Billing.Services;
using FinancialCopilot.Infrastructure.Billing;
using FinancialCopilot.Infrastructure.Billing.Persistence;
using FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 175, OQ-261: <see cref="BillingAlertCreditGateway"/> on the real billing tables, with the real
/// reservation, finalization and pricing services. Only the account lookup is a stand-in.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class MonthlyActivityAlerts175BillingPostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private static readonly AlertActor Actor = new(Guid.NewGuid(), Guid.NewGuid(), "User");

    [SkippableFact]
    public async Task AskingWhetherAMessageIsAffordable_HoldsNothing()
    {
        await using var database = await fixture.CreateBillingDatabaseAsync("feature175_billing");
        var account = await SeedAccountAsync(database, balance: 5m);

        await using var context = database.CreateBillingContext();
        var gateway = Gateway(context, account);
        var fiveTimes = new List<bool>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            fiveTimes.Add(await gateway.CanAffordAsync(Actor, 5, default));
        }

        var tooMuch = await SeedAccountAsync(database, balance: 4m);
        var cannot = await Gateway(context, tooMuch).CanAffordAsync(Actor, 5, default);

        Assert.All(fiveTimes, Assert.True);
        Assert.False(cannot);
        await using var verify = database.CreateBillingContext();
        var wallet = await verify.WalletProjections.AsNoTracking().SingleAsync(row => row.CustomerAccountId == account.Id);
        Assert.Equal((5m, 0m), (wallet.Balance, wallet.ReservedAmount));
        Assert.Empty(await verify.UsageLedgerEntries.AsNoTracking().Where(row => row.CustomerAccountId == account.Id).ToListAsync());
        Assert.DoesNotContain(
            await verify.UsageReservations.AsNoTracking().Where(row => row.CustomerAccountId == account.Id).ToListAsync(),
            row => row.Status == "Reserved");
    }

    [SkippableTheory]
    [InlineData(1, BillingAlertCreditGateway.SmallListOperationCode)]
    [InlineData(2, BillingAlertCreditGateway.MediumListOperationCode)]
    [InlineData(5, BillingAlertCreditGateway.WideOperationCode)]
    public async Task ADeliveredMessage_IsChargedOncePerKey_AtThePriceOfItsTier(int credits, string operationCode)
    {
        await using var database = await fixture.CreateBillingDatabaseAsync("feature175_billing");
        var account = await SeedAccountAsync(database, balance: 10m);
        var key = $"monthly-activity-alert:{Guid.NewGuid():N}";

        AlertChargeResult first, again;
        await using (var context = database.CreateBillingContext())
        {
            first = await Gateway(context, account).ChargeAsync(Actor, credits, key, default);
        }

        await using (var context = database.CreateBillingContext())
        {
            // The same delivery settled a second time, as after a crash between the charge and its record.
            again = await Gateway(context, account).ChargeAsync(Actor, credits, key, default);
        }

        Assert.Equal((AlertChargeResult.Charged, AlertChargeResult.Charged), (first, again));
        await using var verify = database.CreateBillingContext();
        var wallet = await verify.WalletProjections.AsNoTracking().SingleAsync(row => row.CustomerAccountId == account.Id);
        Assert.Equal((10m - credits, 0m), (wallet.Balance, wallet.ReservedAmount));
        var entry = Assert.Single(
            await verify.UsageLedgerEntries.AsNoTracking().Where(row => row.CustomerAccountId == account.Id).ToListAsync());
        Assert.Equal((operationCode, Actor.ActorId, Actor.TenantId), (entry.OperationCode, entry.ActorId, entry.TenantId));
    }

    [SkippableFact]
    public async Task WithoutEnoughCredits_TheChargeIsRefused_AndNothingChanges()
    {
        await using var database = await fixture.CreateBillingDatabaseAsync("feature175_billing");
        var account = await SeedAccountAsync(database, balance: 1m);

        await using var context = database.CreateBillingContext();
        var result = await Gateway(context, account).ChargeAsync(Actor, 2, $"monthly-activity-alert:{Guid.NewGuid():N}", default);

        Assert.Equal(AlertChargeResult.InsufficientCredits, result);
        await using var verify = database.CreateBillingContext();
        var wallet = await verify.WalletProjections.AsNoTracking().SingleAsync(row => row.CustomerAccountId == account.Id);
        Assert.Equal((1m, 0m), (wallet.Balance, wallet.ReservedAmount));
        Assert.Empty(await verify.UsageLedgerEntries.AsNoTracking().Where(row => row.CustomerAccountId == account.Id).ToListAsync());
    }

    [Fact]
    public void ThePricingPolicy_PricesTheThreeOperations_AtTheTierPrices()
    {
        var policy = DefaultPricingPolicy.Create();

        Assert.Equal(1m, policy.OperationCredits[BillingAlertCreditGateway.SmallListOperationCode]);
        Assert.Equal(2m, policy.OperationCredits[BillingAlertCreditGateway.MediumListOperationCode]);
        Assert.Equal(5m, policy.OperationCredits[BillingAlertCreditGateway.WideOperationCode]);
    }

    private static BillingAlertCreditGateway Gateway(BillingDbContext context, CustomerAccount account) =>
        new(new FixedAccount(account),
            new WalletProjectionRepository(context),
            new UsageReservationAuthorizationService(context, new CreditLinePolicyService(), TimeProvider.System),
            new UsageFinalizationService(context, TimeProvider.System),
            new OperationUsageChargeCalculator(new FixedPricing()));

    private static async Task<CustomerAccount> SeedAccountAsync(PostgreSqlTestDatabase database, decimal balance)
    {
        var accountId = Guid.NewGuid();
        await using var seed = database.CreateBillingContext();
        seed.CustomerAccounts.Add(new CustomerAccountRow
        {
            Id = accountId, TenantId = Actor.TenantId,
            AccountType = CustomerAccountType.Organization.ToString(), BillingMode = BillingMode.Prepaid.ToString()
        });
        seed.WalletProjections.Add(new WalletProjectionRow
        {
            CustomerAccountId = accountId, Balance = balance, ReservedAmount = 0m, UpdatedAt = DateTimeOffset.UtcNow, Revision = 0
        });
        await seed.SaveChangesAsync();
        return new CustomerAccount(accountId, Actor.TenantId, CustomerAccountType.Organization, BillingMode.Prepaid);
    }

    private sealed class FixedAccount(CustomerAccount account) : IBillableAccountResolver
    {
        public Task<CustomerAccount> ResolveAsync(BillableActorContext actor, CancellationToken cancellationToken) =>
            Task.FromResult(account);
    }

    private sealed class FixedPricing : IPricingPolicyProvider
    {
        public PricingPolicy GetPolicy(string policyVersion) => DefaultPricingPolicy.Create();
    }
}
