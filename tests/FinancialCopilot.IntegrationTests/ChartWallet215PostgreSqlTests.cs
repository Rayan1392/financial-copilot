using FinancialCopilot.Billing.Accounts;
using FinancialCopilot.Billing.Contracts;
using FinancialCopilot.Billing.Pricing;
using FinancialCopilot.Billing.Services;
using FinancialCopilot.Billing.Usage;
using FinancialCopilot.Infrastructure.Billing.Persistence;
using Microsoft.EntityFrameworkCore;


using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.Technical.Chart;
using FinancialCopilot.Domain.Financial.ValueObjects;

namespace FinancialCopilot.IntegrationTests;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class ChartWallet215PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    [SkippableFact]
    public async Task Two_devices_reserve_and_settle_one_chart_credit()
    {
        await using var database = await fixture.CreateBillingDatabaseAsync("feature215_billing");
        var accountId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var actor = new CurrentActor(ActorType.User, Guid.NewGuid(), tenantId, AuthenticationMode.WebAppUser, Guid.NewGuid());
        var day = new DateOnly(2026, 12, 18);
        var operation = ChartStructureBilling.OperationId(actor, 215, day, 0);
        Assert.Equal(operation, ChartStructureBilling.OperationId(actor with { ActorId = Guid.NewGuid() }, 215, day, 0));
        var key = $"{operation:N}:reservation";
        const string fingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
        await using (var seed = database.CreateBillingContext())
        {
            seed.CustomerAccounts.Add(new CustomerAccountRow
            {
                Id = accountId,
                TenantId = tenantId,
                AccountType = CustomerAccountType.Organization.ToString(),
                BillingMode = BillingMode.Prepaid.ToString()
            });
            seed.WalletProjections.Add(new WalletProjectionRow
            {
                CustomerAccountId = accountId,
                Balance = 10m,
                ReservedAmount = 0m,
                UpdatedAt = now,
                Revision = 0
            });
            await seed.SaveChangesAsync();
        }

        var account = new CustomerAccount(accountId, tenantId, CustomerAccountType.Organization, BillingMode.Prepaid);
        var initialWallet = new WalletSnapshot(accountId, 10m, 0m, now, Revision: 0);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<UsageReservation> ReserveAsync()
        {
            await using var context = database.CreateBillingContext();
            var service = new UsageReservationAuthorizationService(context, new CreditLinePolicyService(), TimeProvider.System);
            await start.Task;
            return await service.ReserveAsync(
                account, initialWallet, "AiQuery.Scanner", ChartStructureBilling.Price, key, CancellationToken.None, fingerprint);
        }

        var first = ReserveAsync();
        var second = ReserveAsync();
        start.SetResult();
        var reservations = await Task.WhenAll(first, second);
        Assert.Equal(reservations[0].Id, reservations[1].Id);

        var ledgerKey = $"{operation:N}:charge";
        var command = new UsageCommitCommand(accountId, actor.ActorId, tenantId, Guid.NewGuid(),
            ExternalUserId: null, key, ledgerKey, new UsageChargeResult(ChartStructureBilling.Price, "v1", Cached: false),
            CompletionStatus: ChartStructureBilling.Completion, ProviderName: "Chart", ModelName: "structure",
            PromptTokens: 0, CompletionTokens: 0, TotalTokens: 0);
        async Task<UsageFinalizationResult> Settle()
        {
            await using var context = database.CreateBillingContext();
            return await new UsageFinalizationService(context, TimeProvider.System).CommitAsync(command, CancellationToken.None);
        }

        var attempts = await Task.WhenAll(Settle(), Settle());
        Assert.Single(attempts, x => !x.AlreadyFinalized);
        Assert.True((await Settle()).AlreadyFinalized);
        await using var verify = database.CreateBillingContext();
        var wallet = await verify.WalletProjections.SingleAsync(x => x.CustomerAccountId == accountId);
        Assert.Equal(9m, wallet.Balance);
        Assert.Equal(0m, wallet.ReservedAmount);
        Assert.Equal(1, await verify.UsageLedgerEntries.CountAsync(x => x.IdempotencyKey == ledgerKey));
    }
}
