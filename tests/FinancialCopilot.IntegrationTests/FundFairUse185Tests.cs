using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Billing;
using FinancialCopilot.Infrastructure.Billing.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FinancialCopilot.IntegrationTests;

// Feature 185: the fund fair-use limit on the production billing composition (hook, reservation, ledger) with the
// seeded plan limits Free 2 · Plus 5 · Pro 10 and the multiplier ×3.
public sealed class FundFairUseEnforced185Tests(FundFairUseEnforcedApiFactory factory)
    : IClassFixture<FundFairUseEnforcedApiFactory>
{
    private readonly FundFairUseHarness _billing = new(factory);

    [Fact]
    public async Task Plus_FiveNormalAnswers_ThenEachAnswerCostsThreeCredits()
    {
        var account = await _billing.CreateAccountAsync("Plus", balance: 50m);

        var charged = new List<UsageAccountingResult>();
        for (var answer = 1; answer <= 6; answer++)
            charged.Add(await _billing.AnswerAsync(account, FundPortfolioBillingPolicy.AnsweredStatus));

        Assert.All(charged.Take(5), usage => Assert.Equal(1m, usage.CreditsCharged));
        Assert.All(charged.Take(3), usage => Assert.Null(usage.FundFairUseNote));
        Assert.Contains("۱ پرسش دیگر", charged[3].FundFairUseNote);
        Assert.Contains("آخرین پرسش امروز", charged[4].FundFairUseNote);
        Assert.Equal(3m, charged[5].CreditsCharged);
        Assert.Contains("این پاسخ ۳ اعتبار کسر کرد", charged[5].FundFairUseNote);
        Assert.Equal(50m - 8m, _billing.ReadWallet(account.AccountId).Balance);

        var ledger = _billing.ReadCharges(account.AccountId);
        Assert.Equal(6, ledger.Count);
        Assert.Equal(5, ledger.Count(row => row.AuditDescription is null));
        Assert.Equal("fund-fair-use: answer 6 of 5 today (Plus), x3",
            Assert.Single(ledger, row => row.CreditsCharged == 3m).AuditDescription);
    }

    [Fact]
    public async Task FundHoldersAnswers_CountTowardTheSameLimit()
    {
        var account = await _billing.CreateAccountAsync("Free", balance: 20m);

        await _billing.AnswerAsync(account, FundHoldersBillingPolicy.AnsweredStatus);
        await _billing.AnswerAsync(account, FundPortfolioBillingPolicy.AnsweredStatus);
        var third = await _billing.AnswerAsync(account, FundHoldersBillingPolicy.AnsweredStatus);

        Assert.Equal(3m, third.CreditsCharged);
    }

    [Fact]
    public async Task FreeOutcomesOtherAnswersAndRefunds_DoNotCount()
    {
        var account = await _billing.CreateAccountAsync("Free", balance: 20m);

        await _billing.AnswerAsync(account, SemanticBillingCompletionStatus.NoData);
        await _billing.AnswerAsync(account, "Completed");
        await _billing.AnswerAsync(account, MajorShareholdersBillingPolicy.AnsweredStatus);
        var first = await _billing.AnswerAsync(account, FundPortfolioBillingPolicy.AnsweredStatus);
        await _billing.RefundLastChargeAsync(account);
        await _billing.AnswerAsync(account, FundPortfolioBillingPolicy.AnsweredStatus);
        var afterRefund = await _billing.AnswerAsync(account, FundPortfolioBillingPolicy.AnsweredStatus);

        Assert.Equal(1m, first.CreditsCharged);
        Assert.Equal(1m, afterRefund.CreditsCharged);
        Assert.Contains("آخرین پرسش امروز", afterRefund.FundFairUseNote);
    }

    [Fact]
    public async Task PastTheLimit_TheHoldIsRaisedBeforeExecution_AndAShortBalanceIsRefused()
    {
        var account = await _billing.CreateAccountAsync("Free", balance: 4m);
        await _billing.AnswerAsync(account, FundPortfolioBillingPolicy.AnsweredStatus);

        var belowLimit = await _billing.ReserveAndRaiseAsync(account);
        Assert.Equal(1m, belowLimit.ReservedCredits);
        await _billing.FinalizeAsync(belowLimit, FundPortfolioBillingPolicy.AnsweredStatus);

        // Balance 2 left, limit used up: the fund turn needs 3 and is refused before any work, at no charge.
        await Assert.ThrowsAsync<InsufficientCreditException>(() => _billing.ReserveAndRaiseAsync(account));
        Assert.Equal(2, _billing.ReadCharges(account.AccountId).Count);
        Assert.Equal(2m, _billing.ReadWallet(account.AccountId).Balance);
    }

    [Fact]
    public async Task PlanWithoutALimit_IsNeverMultiplied()
    {
        var account = await _billing.CreateAccountAsync(planCode: null, balance: 20m);

        UsageAccountingResult? last = null;
        for (var answer = 1; answer <= 12; answer++)
            last = await _billing.AnswerAsync(account, FundPortfolioBillingPolicy.AnsweredStatus);

        Assert.Equal(1m, last!.CreditsCharged);
        Assert.Null(last.FundFairUseNote);
    }

    [Fact]
    public async Task AdminLimitChange_TakesEffectOnTheNextAnswer()
    {
        var account = await _billing.CreateAccountAsync("Pro", balance: 20m);
        for (var answer = 1; answer <= 2; answer++)
            await _billing.AnswerAsync(account, FundPortfolioBillingPolicy.AnsweredStatus);

        await _billing.SetLimitAsync("Pro", 2m);
        try
        {
            var third = await _billing.AnswerAsync(account, FundPortfolioBillingPolicy.AnsweredStatus);
            Assert.Equal(3m, third.CreditsCharged);
        }
        finally
        {
            await _billing.SetLimitAsync("Pro", 10m);
        }
    }
}

public sealed class FundFairUseShadow185Tests(FundFairUseShadowApiFactory factory)
    : IClassFixture<FundFairUseShadowApiFactory>
{
    private readonly FundFairUseHarness _billing = new(factory);

    [Fact]
    public async Task Shadow_KeepsTheNormalPriceAndShowsNoNote()
    {
        var account = await _billing.CreateAccountAsync("Free", balance: 20m);

        UsageAccountingResult? last = null;
        for (var answer = 1; answer <= 4; answer++)
            last = await _billing.AnswerAsync(account, FundPortfolioBillingPolicy.AnsweredStatus);

        Assert.Equal(1m, last!.CreditsCharged);
        Assert.Null(last.FundFairUseNote);
        Assert.All(_billing.ReadCharges(account.AccountId), row => Assert.Null(row.AuditDescription));
        var raised = await _billing.ReserveAndRaiseAsync(account);
        Assert.Equal(1m, raised.ReservedCredits);
    }
}

public class FundFairUseEnforcedApiFactory : UsageBasedCreditBillingApiFactory
{
    protected override string UsageBillingMode => "Legacy";

    protected virtual string FairUseMode => "Enforced";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Billing:FundFairUse:Mode"] = FairUseMode,
            ["Billing:FundFairUse:Multiplier"] = "3"
        }));
    }
}

public sealed class FundFairUseShadowApiFactory : FundFairUseEnforcedApiFactory
{
    protected override string FairUseMode => "Shadow";
}

internal sealed class FundFairUseHarness(AiFacadeApiFactory factory)
{
    private readonly BillingHookHarness _hook = new(factory);

    public async Task<BillingHookHarness.Account> CreateAccountAsync(string? planCode, decimal balance)
    {
        var account = await _hook.CreateAccountAsync(balance);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var row = await db.CustomerAccounts.SingleAsync(item => item.Id == account.AccountId);
        row.SubscriptionPlanCode = planCode;
        await db.SaveChangesAsync();
        return account;
    }

    public async Task<UsageAccountingResult> AnswerAsync(BillingHookHarness.Account account, string completionStatus)
    {
        var handle = await ReserveAndRaiseAsync(account);
        return (await _hook.FinalizeAsync(handle, completionStatus))!;
    }

    public async Task<BillingReservationHandle> ReserveAndRaiseAsync(BillingHookHarness.Account account)
    {
        var handle = await _hook.ReserveAsync(account, $"f185-{Guid.NewGuid():N}");
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IBillingFacadeHook>()
            .EnsureFundFairUseCapacityAsync(handle, CancellationToken.None);
    }

    public Task<UsageAccountingResult?> FinalizeAsync(BillingReservationHandle handle, string completionStatus) =>
        _hook.FinalizeAsync(handle, completionStatus);

    public WalletProjectionRow ReadWallet(Guid accountId) => _hook.ReadWallet(accountId);

    public IReadOnlyList<UsageLedgerEntryRow> ReadCharges(Guid accountId)
    {
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<BillingDbContext>().UsageLedgerEntries.AsNoTracking()
            .Where(row => row.CustomerAccountId == accountId && row.EntryType == "Charge" && row.CreditsCharged > 0)
            .ToList();
    }

    public async Task RefundLastChargeAsync(BillingHookHarness.Account account)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var charge = await db.UsageLedgerEntries
            .Where(row => row.CustomerAccountId == account.AccountId && row.EntryType == "Charge")
            .OrderByDescending(row => row.OccurredAt)
            .FirstAsync();
        db.UsageLedgerEntries.Add(new UsageLedgerEntryRow
        {
            Id = Guid.NewGuid(),
            CustomerAccountId = account.AccountId,
            ActorId = account.ActorId,
            TenantId = account.TenantId,
            EntryType = "Refund",
            OperationCode = charge.OperationCode,
            CreditsCharged = charge.CreditsCharged,
            PricingPolicyVersion = charge.PricingPolicyVersion,
            IdempotencyKey = $"refund:{charge.Id:N}",
            OccurredAt = DateTimeOffset.UtcNow,
            RelatedEntryId = charge.Id
        });
        await db.SaveChangesAsync();
    }

    public async Task SetLimitAsync(string planCode, decimal limit)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var row = await db.PlanCapabilities.SingleAsync(item =>
            item.PlanCode == planCode && item.CapabilityCode == FundFairUsePolicy.LimitCapabilityCode);
        row.Limit = limit;
        await db.SaveChangesAsync();
    }
}
