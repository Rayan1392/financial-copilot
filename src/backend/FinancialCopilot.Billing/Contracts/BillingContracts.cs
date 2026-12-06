using FinancialCopilot.Billing.Accounts;
using FinancialCopilot.Billing.Pricing;
using FinancialCopilot.Billing.Purchases;
using FinancialCopilot.Billing.Usage;

namespace FinancialCopilot.Billing.Contracts;

public sealed record BillableActorContext(
    Guid ActorId,
    Guid TenantId,
    Guid? UserId,
    Guid? ApiClientId,
    string? ExternalUserId);

public interface IBillableAccountResolver
{
    Task<CustomerAccount> ResolveAsync(
        BillableActorContext actor,
        CancellationToken cancellationToken);
}

public interface IWalletService
{
    Task<WalletSnapshot> GetSnapshotAsync(
        Guid customerAccountId,
        CancellationToken cancellationToken);
}

public interface IExpiryAwareWalletReadService
{
    Task<WalletSnapshot> GetSpendableSnapshotAsync(Guid customerAccountId, CancellationToken cancellationToken);
}

public interface ICustomerAccountRepository
{
    Task<CustomerAccount?> FindAsync(Guid customerAccountId, CancellationToken cancellationToken);

    Task<CustomerAccount?> FindOrganizationByTenantAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    Task<CustomerAccount?> FindIndividualByUserAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken);
}

public interface IWalletProjectionRepository : IWalletService
{
    Task SaveAsync(WalletSnapshot snapshot, CancellationToken cancellationToken);
}

public interface IUsageLedgerRepository
{
    Task<UsageLedgerEntry?> FindByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken);

    Task AppendAsync(UsageLedgerEntry entry, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<UsageLedgerEntry>> QueryAsync(
        Guid customerAccountId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    Task<IReadOnlyCollection<UsageLedgerEntry>> QueryForApiClientAsync(
        Guid customerAccountId,
        Guid apiClientId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);
}

public interface IFinancialTransactionRepository
{
    Task<FinancialTransaction?> FindByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken);

    Task AppendAsync(FinancialTransaction transaction, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<FinancialTransaction>> QueryAsync(
        Guid customerAccountId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);
}

public interface IFinancialAccountingService
{
    Task RecordAsync(FinancialTransaction transaction, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<FinancialTransaction>> QueryAsync(
        Guid customerAccountId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);
}

public sealed record BillingOutboxMessage(
    Guid Id,
    string AggregateType,
    Guid AggregateId,
    string EventType,
    string IdempotencyKey,
    string Payload,
    DateTimeOffset OccurredAt,
    int AttemptCount);

public interface IBillingOutboxDispatcher
{
    Task DispatchAsync(BillingOutboxMessage message, CancellationToken cancellationToken);
}

public interface IBillingOutboxProcessor
{
    Task<int> ProcessPendingAsync(int maximumCount, CancellationToken cancellationToken);
}

public interface IUsageReservationRepository
{
    Task<UsageReservation?> FindByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken);

    Task<IReadOnlyCollection<UsageReservation>> FindExpiredReservedAsync(
        DateTimeOffset asOf,
        int maximumCount,
        CancellationToken cancellationToken);

    Task SaveAsync(UsageReservation reservation, CancellationToken cancellationToken);
}

public interface ICreditReservationService
{
    Task<UsageReservation> ReserveAsync(
        CustomerAccount account,
        WalletSnapshot wallet,
        string operationCode,
        decimal maximumCredits,
        string idempotencyKey,
        CancellationToken cancellationToken);

    Task<UsageReservation> ReserveAsync(
        CustomerAccount account,
        WalletSnapshot wallet,
        string operationCode,
        decimal maximumCredits,
        string idempotencyKey,
        CancellationToken cancellationToken,
        string? requestFingerprint) =>
        ReserveAsync(account, wallet, operationCode, maximumCredits, idempotencyKey, cancellationToken);

    Task<int> ExpireAbandonedAsync(
        int maximumCount,
        CancellationToken cancellationToken);
}

/// <summary>
/// Atomically increases an existing reservation before a more expensive execution path starts.
/// Implementations update the reservation and wallet projection in one persistence unit.
/// </summary>
public interface IUsageReservationUpgradeService
{
    Task<UsageReservation> EnsureReservedCapacityAsync(
        CustomerAccount account,
        string reservationIdempotencyKey,
        decimal requiredCredits,
        CancellationToken cancellationToken);
}

public interface IPricingPolicyProvider
{
    PricingPolicy GetPolicy(string policyVersion);
}

public interface IUsageChargeCalculator
{
    UsageChargeResult Calculate(UsageChargeRequest request);
}

public interface IUsageAccountingService
{
    Task AppendAsync(UsageLedgerEntry entry, CancellationToken cancellationToken);
}

public sealed record CreditAdjustmentCommand(
    Guid CustomerAccountId,
    Guid ActorId,
    Guid TenantId,
    decimal Credits,
    string Reason,
    string IdempotencyKey);

public sealed record CreditAdjustmentResult(
    UsageLedgerEntry LedgerEntry,
    WalletSnapshot Wallet,
    bool AlreadyApplied);

public interface ICreditAdjustmentService
{
    Task<CreditAdjustmentResult> ApplyAsync(
        CreditAdjustmentCommand command,
        CancellationToken cancellationToken);
}

public sealed record UsageRefundCommand(
    Guid CustomerAccountId,
    Guid ActorId,
    Guid TenantId,
    string OriginalChargeIdempotencyKey,
    decimal Credits,
    string Reason,
    string IdempotencyKey);

public sealed record UsageRefundResult(
    UsageLedgerEntry LedgerEntry,
    WalletSnapshot Wallet,
    bool AlreadyApplied);

public interface IUsageRefundService
{
    Task<UsageRefundResult> RefundAsync(
        UsageRefundCommand command,
        CancellationToken cancellationToken);
}

public sealed record UsageCommitCommand(
    Guid CustomerAccountId,
    Guid ActorId,
    Guid TenantId,
    Guid? ApiClientId,
    string? ExternalUserId,
    string ReservationIdempotencyKey,
    string LedgerIdempotencyKey,
    UsageChargeResult ActualCharge,
    string CompletionStatus = "Completed",
    string? ProviderName = null,
    string? ModelName = null,
    int? PromptTokens = null,
    int? CompletionTokens = null,
    int? TotalTokens = null,
    decimal? EstimatedCost = null,
    string? AllocationSource = null,
    string? AllowanceDateKey = null,
    // Feature 185: why the charge differs from the normal price (fund fair-use), shown in the admin ledger.
    string? AuditDescription = null);

public sealed record UsageReleaseCommand(
    Guid CustomerAccountId,
    Guid TenantId,
    string ReservationIdempotencyKey,
    string Reason);

public sealed record UsageFinalizationResult(
    UsageReservation Reservation,
    WalletSnapshot Wallet,
    UsageLedgerEntry? LedgerEntry,
    bool AlreadyFinalized);

public interface IUsageFinalizationService
{
    Task<UsageFinalizationResult> CommitAsync(
        UsageCommitCommand command,
        CancellationToken cancellationToken);

    Task<UsageFinalizationResult> ReleaseAsync(
        UsageReleaseCommand command,
        CancellationToken cancellationToken);
}

public interface IEntitlementService
{
    Task ValidateCanExecuteAsync(
        CustomerAccount account,
        string operationCode,
        CancellationToken cancellationToken);
}

public sealed record DailyFreeAllowanceGrantResult(
    bool Granted,
    decimal Amount,
    string AllowanceDateKey,
    string PolicyVersion,
    DateTimeOffset ExpiresAtUtc,
    decimal RemainingCredits);

public sealed record DailyFreeAllowanceBucket(
    string AllowanceDateKey,
    string PolicyVersion,
    decimal TotalCredits,
    decimal UsedCredits,
    decimal RemainingCredits,
    DateTimeOffset ExpiresAtUtc);

public interface IDailyFreeAllowanceService
{
    Task<DailyFreeAllowanceGrantResult> EnsureAsync(
        BillableActorContext actor,
        CustomerAccount account,
        string correlationId,
        CancellationToken cancellationToken);

    Task<DailyFreeAllowanceBucket> GetBucketAsync(
        BillableActorContext actor,
        CustomerAccount account,
        CancellationToken cancellationToken);
}

/// <summary>The outcome of a channel gift check; <see cref="Granted"/> is true only when credits were added now.</summary>
public sealed record TelegramChannelGiftResult(
    bool Granted,
    FinancialCopilot.Billing.Services.TelegramChannelGiftKind? Kind,
    decimal Amount,
    string? MonthKey)
{
    public static TelegramChannelGiftResult None { get; } = new(false, null, 0m, null);
}

/// <summary>Grants the welcome or monthly gift for membership of the required Telegram channel when one is due.</summary>
public interface ITelegramChannelGiftService
{
    Task<TelegramChannelGiftResult> EnsureAsync(
        BillableActorContext actor,
        CustomerAccount account,
        string correlationId,
        CancellationToken cancellationToken);
}

public interface IPlanCapabilityService
{
    Task ValidateCanExecuteAsync(
        CustomerAccount account,
        string operationCode,
        CancellationToken cancellationToken);

    Task<decimal?> GetLimitAsync(
        CustomerAccount account,
        string capabilityCode,
        CancellationToken cancellationToken);

    /// <summary>
    /// True only when the account's effective plan is set and has an enabled row for <paramref name="capabilityCode"/>.
    /// Unlike <see cref="ValidateCanExecuteAsync"/>, an account without a plan is not allowed (fail closed), so this is
    /// the check for paid content (Feature 159 change «max-plan-full-analysis-text»).
    /// </summary>
    Task<bool> IsEnabledAsync(
        CustomerAccount account,
        string capabilityCode,
        CancellationToken cancellationToken) => Task.FromResult(false);
}

public interface IWalletProjectionBuilder
{
    WalletSnapshot Rebuild(
        Guid customerAccountId,
        decimal openingBalance,
        decimal reservedAmount,
        IReadOnlyCollection<UsageLedgerEntry> usageEntries,
        DateTimeOffset asOf);
}

public sealed record CreditLineReservationAssessment(
    bool Approved,
    decimal AvailableSpendingCapacity,
    decimal RemainingSpendingCapacity,
    decimal CreditLineUsedAfterReservation,
    bool WarningThresholdReached);

public interface ICreditLinePolicyService
{
    CreditLineReservationAssessment AssessReservation(
        CustomerAccount account,
        WalletSnapshot wallet,
        decimal requestedCredits);

    bool CanReserve(
        CustomerAccount account,
        WalletSnapshot wallet,
        decimal requestedCredits);
}

public interface IInvoiceService
{
    Task<InvoiceAccount> GetInvoiceAccountAsync(
        Guid customerAccountId,
        CancellationToken cancellationToken);
}

public interface IInvoiceAccountRepository
{
    Task<InvoiceAccount?> FindAsync(Guid customerAccountId, CancellationToken cancellationToken);
}

public interface ISubscriptionPlanRepository
{
    Task<SubscriptionPlan?> FindForCustomerAsync(
        Guid customerAccountId,
        CancellationToken cancellationToken);
}

public interface IPartnerAccountService
{
    Task<CustomerAccount> GetOrganizationAccountAsync(
        Guid tenantId,
        CancellationToken cancellationToken);
}

public interface IBillingAdministrationService
{
    Task<CustomerAccount> GetTenantAccountAsync(
        Guid tenantId,
        Guid customerAccountId,
        CancellationToken cancellationToken);
}

public interface IApiUsageReportService
{
    Task<IReadOnlyCollection<UsageLedgerEntry>> QueryUsageAsync(
        Guid customerAccountId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    Task<IReadOnlyCollection<UsageLedgerEntry>> QueryApiClientUsageAsync(
        Guid customerAccountId,
        Guid apiClientId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);
}

public interface ISubscriptionService
{
    Task<SubscriptionPlan> GetActivePlanAsync(
        Guid customerAccountId,
        CancellationToken cancellationToken);
}

public interface ITopUpService
{
    Task RequestTopUpAsync(
        Guid customerAccountId,
        decimal amount,
        CancellationToken cancellationToken);
}

public interface IPaymentGatewayService
{
    Task<string> CreatePaymentRequestAsync(
        Guid customerAccountId,
        decimal amount,
        string idempotencyKey,
        CancellationToken cancellationToken);
}

public interface IPaymentReconciliationService
{
    Task ReconcileAsync(string callbackId, CancellationToken cancellationToken);
}

public sealed record BillingCatalogProductView(
    string Code,
    BillingPurchaseProductType ProductType,
    string Version,
    string DisplayName,
    decimal Amount,
    string Currency,
    decimal Credits,
    string? PlanCode,
    int? DurationDays,
    string Channel);

public sealed record BillingCatalogView(
    IReadOnlyCollection<BillingCatalogProductView> Products,
    DateTimeOffset GeneratedAtUtc);

public sealed record BillingCheckoutView(
    Guid Id,
    Guid CustomerAccountId,
    Guid ActorId,
    Guid TenantId,
    BillingPurchaseProductType ProductType,
    string ProductCode,
    string ProductVersion,
    string ProductDisplayName,
    decimal Amount,
    string Currency,
    string PaymentReference,
    BillingCheckoutStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset? ReceiptSubmittedAtUtc,
    DateTimeOffset? ReviewedAtUtc,
    DateTimeOffset? FulfilledAtUtc,
    string? ReceiptAttachmentKind,
    string? ReceiptAttachmentReference,
    string? ReviewReason,
    int Version,
    bool AlreadyApplied = false);

public sealed record BillingCheckoutPage(
    IReadOnlyCollection<BillingCheckoutView> Items,
    int Offset,
    int PageSize,
    bool HasMore);

public sealed record CreateBillingCheckoutCommand(
    BillableActorContext Actor,
    string ProductCode,
    string IdempotencyKey,
    string CorrelationId,
    string Channel = "Telegram");

public sealed record SubmitBillingReceiptCommand(
    BillableActorContext Actor,
    Guid CheckoutId,
    int ExpectedVersion,
    string AttachmentKind,
    string AttachmentReference,
    string? ProviderReference,
    string IdempotencyKey,
    string CorrelationId);

public sealed record CancelBillingCheckoutCommand(
    BillableActorContext Actor,
    Guid CheckoutId,
    int ExpectedVersion,
    string Reason,
    string CorrelationId);

public sealed record ReviewBillingReceiptCommand(
    Guid ReviewerActorId,
    Guid TenantId,
    Guid CheckoutId,
    int ExpectedVersion,
    bool Approved,
    string Reason,
    string IdempotencyKey,
    string CorrelationId);

public sealed record PaymentCallbackCommand(
    string Provider,
    string ProviderReference,
    string PaymentReference,
    decimal Amount,
    string Currency,
    string Signature,
    DateTimeOffset TimestampUtc,
    string Nonce,
    string CorrelationId);

public sealed record PaymentCallbackResult(
    string Status,
    Guid? CheckoutId,
    bool Fulfilled,
    string Reason);

public sealed record BillingReconciliationSummary(
    int AwaitingPayment,
    int UnderReview,
    int Fulfilled,
    int Rejected,
    int Expired,
    decimal FulfilledAmount,
    decimal RefundedAmount,
    DateTimeOffset GeneratedAtUtc);

public interface IBillingPurchaseUseCases
{
    Task<BillingCatalogView> GetCatalogAsync(string channel, CancellationToken cancellationToken);

    Task<BillingCheckoutView> CreateCheckoutAsync(
        CreateBillingCheckoutCommand command,
        CancellationToken cancellationToken);

    Task<BillingCheckoutView?> GetCheckoutAsync(
        BillableActorContext actor,
        Guid checkoutId,
        CancellationToken cancellationToken);

    Task<BillingCheckoutPage> GetMyCheckoutsAsync(
        BillableActorContext actor,
        int offset,
        int pageSize,
        CancellationToken cancellationToken);

    Task<BillingCheckoutView> SubmitReceiptAsync(
        SubmitBillingReceiptCommand command,
        CancellationToken cancellationToken);

    Task<BillingCheckoutView> CancelCheckoutAsync(
        CancelBillingCheckoutCommand command,
        CancellationToken cancellationToken);

    Task<BillingCheckoutView> ReviewReceiptAsync(
        ReviewBillingReceiptCommand command,
        CancellationToken cancellationToken);

    Task<PaymentCallbackResult> ProcessPaymentCallbackAsync(
        PaymentCallbackCommand command,
        CancellationToken cancellationToken);

    Task<BillingReconciliationSummary> ReconcileAsync(
        Guid tenantId,
        CancellationToken cancellationToken);
}
