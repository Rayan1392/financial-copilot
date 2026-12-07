using FinancialCopilot.Application.AI.Orchestration;
using Microsoft.Extensions.DependencyInjection;

namespace FinancialCopilot.IntegrationTests;

// Feature 190 change «paged-paid-list» (AC-01, AC-05): a page of the all-green list holds and settles at three credits in
// every UsageBasedCredits:Mode, whatever model calls the turn recorded; a balance under three fails at the hold.

public abstract class GreenValuationRankingBillingModeTests<TFactory>(TFactory factory) : IClassFixture<TFactory>
    where TFactory : UsageBasedCreditBillingApiFactory
{
    private readonly BillingHookHarness _billing = new(factory);

    [Fact]
    public async Task APage_ChargesThreeCredits()
    {
        var account = await _billing.CreateAccountAsync(balance: 50m);
        var correlationId = $"gr-page-{Guid.NewGuid():N}";
        _billing.RecordCall(correlationId, "premium-model", 200_000, 50_000);

        var handle = await EnsureAsync(await _billing.ReserveAsync(account, correlationId),
            GreenValuationRankingBillingPolicy.CreditsPerPage);
        var usage = await _billing.FinalizeAsync(handle, GreenValuationRankingBillingPolicy.AnsweredStatus,
            "semantic:green_valuation_ranking");

        Assert.Equal(3m, usage!.CreditsCharged);
        Assert.Equal(47m, _billing.ReadWallet(account.AccountId).Balance);
        Assert.Equal(0m, _billing.ReadWallet(account.AccountId).ReservedAmount);
    }

    [Fact]
    public async Task ABalanceUnderThree_FailsAtTheHold_AndReleasesIt()
    {
        var account = await _billing.CreateAccountAsync(balance: 2m);
        var handle = await _billing.ReserveAsync(account, $"gr-short-{Guid.NewGuid():N}");

        await Assert.ThrowsAsync<FinancialCopilot.Billing.InsufficientCreditException>(
            () => EnsureAsync(handle, GreenValuationRankingBillingPolicy.CreditsPerPage));
        Assert.Equal(2m, _billing.ReadWallet(account.AccountId).Balance);
        Assert.Equal(0m, _billing.ReadWallet(account.AccountId).ReservedAmount);
    }

    private async Task<BillingReservationHandle> EnsureAsync(BillingReservationHandle handle, decimal credits)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IBillingFacadeHook>()
            .EnsureReservedCapacityAsync(handle, credits, CancellationToken.None);
    }
}

public sealed class GreenValuationRankingEnforcedBillingTests(UsageBasedCreditBillingApiFactory factory)
    : GreenValuationRankingBillingModeTests<UsageBasedCreditBillingApiFactory>(factory);

public sealed class GreenValuationRankingShadowBillingTests(UsageBasedCreditShadowApiFactory factory)
    : GreenValuationRankingBillingModeTests<UsageBasedCreditShadowApiFactory>(factory);

public sealed class GreenValuationRankingLegacyBillingTests(UsageBasedCreditLegacyApiFactory factory)
    : GreenValuationRankingBillingModeTests<UsageBasedCreditLegacyApiFactory>(factory);
