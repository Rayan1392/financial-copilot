using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Billing.Services;
using FinancialCopilot.Billing.Usage;
using FinancialCopilot.Infrastructure.Billing.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Billing;

/// <summary>Feature 185: <c>Billing:FundFairUse</c>. Off by default, so deploying changes nothing.</summary>
public sealed class FundFairUseOptions
{
    public const string SectionName = "Billing:FundFairUse";

    public FundFairUseMode Mode { get; set; } = FundFairUseMode.Off;

    public decimal Multiplier { get; set; } = 3m;

    public bool IsValid() => Mode == FundFairUseMode.Off || FundFairUsePolicy.IsValidMultiplier(Multiplier);
}

/// <summary>
/// Feature 185 (OQ-381): counts the account's charged, not-refunded fund answers on the current Tehran day from the
/// usage ledger (index on CustomerAccountId, OccurredAt) and reads the plan's daily limit from the plan feature matrix.
/// </summary>
internal sealed class EfFundFairUseStandingReader(BillingDbContext dbContext, TimeProvider timeProvider) : IFundFairUseStandingReader
{
    private static readonly string[] CountedStatuses = FundFairUsePolicy.CountedStatuses.ToArray();
    private static readonly string ChargeType = nameof(UsageLedgerEntryType.Charge);
    private static readonly string RefundType = nameof(UsageLedgerEntryType.Refund);

    public async Task<FundFairUseStanding> ReadAsync(Guid customerAccountId, CancellationToken cancellationToken)
    {
        var (planCode, storedLimit) = await new PlanCapabilityService(dbContext, timeProvider)
            .GetEffectivePlanLimitAsync(customerAccountId, FundFairUsePolicy.LimitCapabilityCode, cancellationToken);
        var limit = FundFairUsePolicy.ToDailyLimit(storedLimit);
        if (limit is null)
            return new FundFairUseStanding(0, null, planCode);

        var day = TehranCalendarDay.Containing(timeProvider.GetUtcNow());
        var ledger = dbContext.UsageLedgerEntries.AsNoTracking();
        var answered = await ledger.CountAsync(
            row => row.CustomerAccountId == customerAccountId &&
                row.OccurredAt >= day.StartUtc && row.OccurredAt < day.EndUtc &&
                row.EntryType == ChargeType &&
                row.CompletionStatus != null && CountedStatuses.Contains(row.CompletionStatus) &&
                !ledger.Any(refund => refund.EntryType == RefundType && refund.RelatedEntryId == row.Id),
            cancellationToken);
        return new FundFairUseStanding(answered, limit, planCode);
    }
}
