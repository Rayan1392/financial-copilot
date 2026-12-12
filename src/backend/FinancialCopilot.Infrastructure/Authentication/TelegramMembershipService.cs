using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Billing.Accounts;
using FinancialCopilot.Billing.Contracts;
using FinancialCopilot.Billing.Services;
using FinancialCopilot.Billing.Usage;
using FinancialCopilot.Domain.Identity;
using FinancialCopilot.Domain.Identity.Telegram;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using FinancialCopilot.Infrastructure.Billing.Persistence;
using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Authentication;

public sealed class TelegramMembershipService(
    AuthDbContext authDbContext,
    BillingDbContext billingDbContext,
    ITelegramIdentityLinkReader linkReader,
    ITelegramChannelMembershipProvider membershipProvider,
    IBillableAccountResolver accountResolver,
    IWalletService wallets,
    IOptions<TelegramMembershipOptions> options,
    TimeProvider timeProvider,
    ILogger<TelegramMembershipService> logger,
    IExpiryAwareWalletReadService? spendableWallets = null,
    ISubscriptionPlanRepository? subscriptionPlans = null,
    // Feature 202: the messenger whose channel this instance checks; Bale's instance gets Bale's link reader,
    // membership provider and channel. The channel gift is per Sapio account, whichever messenger earned it.
    MessengerPlatform platform = MessengerPlatform.Telegram)
    : ITelegramMembershipService, IDailyFreeAllowanceService, ITelegramChannelGiftService
{
    private readonly string platformValue = platform.ToStorage();

    private const string GiftOperationCode = "Telegram.ChannelGift";
    private const string GiftAllocationSource = "TelegramChannelGift";
    private const string GrantOperationCode = "Telegram.DailyFreeAllowance";
    private const string ExpiryOperationCode = "Telegram.DailyFreeAllowanceExpiry";
    private const string AllocationSource = "TelegramDailyFreeAllowance";
    private static readonly Meter Meter = new("FinancialCopilot.TelegramMembership");
    private static readonly Counter<long> VerificationCounter = Meter.CreateCounter<long>("telegram.membership.verifications");
    private static readonly Counter<long> GrantCounter = Meter.CreateCounter<long>("telegram.membership.daily_grants");
    private static readonly Counter<long> GiftGrantCounter = Meter.CreateCounter<long>("telegram.membership.channel_gift_grants");
    private static readonly Counter<long> DuplicateGrantPreventionCounter = Meter.CreateCounter<long>("telegram.membership.duplicate_grant_prevented");
    private static readonly Counter<long> CacheHitCounter = Meter.CreateCounter<long>("telegram.membership.cache_hits");
    private static readonly Counter<long> CacheMissCounter = Meter.CreateCounter<long>("telegram.membership.cache_misses");
    private static readonly Counter<long> ProviderFailureCounter = Meter.CreateCounter<long>("telegram.membership.provider_failures");
    private static readonly Histogram<double> ProviderLatencyMs = Meter.CreateHistogram<double>("telegram.membership.provider_latency_ms");

    public async Task<TelegramMembershipVerificationResult> VerifyRequiredChannelMembershipAsync(
        CurrentActor actor,
        string correlationId,
        CancellationToken cancellationToken)
    {
        RequireWebUser(actor);
        var link = await linkReader.GetCurrentAsync(actor, cancellationToken) ??
            throw new InvalidOperationException("A linked Telegram account is required before membership verification.");
        return await VerifyAndPersistAsync(
            actor.ActorId,
            actor.TenantId,
            link.TelegramUserId,
            correlationId,
            updateSchedule: true,
            cancellationToken);
    }

    public async Task<TelegramMembershipVerificationResult> RevalidateLatestMembershipAsync(
        Guid actorId,
        Guid tenantId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var link = await GetActiveLinkAsync(actorId, tenantId, cancellationToken) ??
            throw new InvalidOperationException("A linked Telegram account is required before membership verification.");
        var result = await VerifyAndPersistAsync(
            actorId,
            tenantId,
            link.TelegramUserId,
            correlationId,
            updateSchedule: false,
            cancellationToken);
        if (result.IsEligible)
        {
            await TryGrantGiftAsync(new BillableActorContext(actorId, tenantId, actorId, null, null), correlationId, cancellationToken);
        }

        return result;
    }

    public async Task<TelegramEntitlementView> GetMyTelegramEntitlementAsync(
        CurrentActor actor,
        string correlationId,
        CancellationToken cancellationToken)
    {
        RequireWebUser(actor);
        var link = await linkReader.GetCurrentAsync(actor, cancellationToken);
        var account = await accountResolver.ResolveAsync(
            new BillableActorContext(actor.ActorId, actor.TenantId, actor.UserId, null, null),
            cancellationToken);
        var wallet = await wallets.GetSnapshotAsync(account.Id, cancellationToken);
        var membership = await GetLatestVerificationAsync(actor.ActorId, actor.TenantId, cancellationToken);
        var bucket = await GetBucketAsync(
            new BillableActorContext(actor.ActorId, actor.TenantId, actor.UserId, null, null),
            account,
            cancellationToken);

        return new TelegramEntitlementView(
            link,
            membership,
            new TelegramDailyFreeAllowanceView(
                bucket.AllowanceDateKey,
                bucket.PolicyVersion,
                bucket.TotalCredits,
                bucket.UsedCredits,
                bucket.RemainingCredits,
                bucket.ExpiresAtUtc),
            account.GetAvailableSpendingCapacity(wallet),
            "Free daily allowance, then active subscription allowance, then purchased credits.",
            DetermineNextAction(link, membership, bucket),
            BuildActions(link, membership),
            timeProvider.GetUtcNow());
    }

    /// <summary>
    /// The daily allowance was retired on 2026-12-06 (replaced by the channel gift). This only expires leftover daily
    /// grants and reports a bucket granted before the change, so a reservation can still draw on it the same day.
    /// </summary>
    public async Task<DailyFreeAllowanceGrantResult> EnsureAsync(
        BillableActorContext actor,
        CustomerAccount account,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (actor.UserId is null || actor.ActorId == Guid.Empty)
        {
            return EmptyGrant();
        }

        var now = timeProvider.GetUtcNow();
        await ExpireOldAllowancesAsync(account.Id, actor.ActorId, actor.TenantId, now, cancellationToken);

        var (dateKey, _) = GetTehranDay(now);
        var existing = await billingDbContext.DailyFreeAllowanceGrants
            .AsNoTracking()
            .SingleOrDefaultAsync(row =>
                row.CustomerAccountId == account.Id &&
                row.ActorId == actor.ActorId &&
                row.AllowanceDateKey == dateKey &&
                row.PolicyVersion == options.Value.PolicyVersion,
                cancellationToken);
        if (existing is null)
        {
            return EmptyGrant();
        }

        var bucket = await GetBucketAsync(actor, account, cancellationToken);
        return new DailyFreeAllowanceGrantResult(false, existing.Amount, dateKey, existing.PolicyVersion, existing.ExpiresAtUtc, bucket.RemainingCredits);
    }

    /// <summary>
    /// Grants the welcome or monthly channel gift when the actor's linked Telegram account has a fresh eligible
    /// membership check and <see cref="TelegramChannelGiftPolicy"/> says one is due. Unique per Telegram account.
    /// </summary>
    async Task<TelegramChannelGiftResult> ITelegramChannelGiftService.EnsureAsync(
        BillableActorContext actor,
        CustomerAccount account,
        string correlationId,
        CancellationToken cancellationToken) =>
        await GrantGiftAsync(actor, account, correlationId, cancellationToken);

    private async Task<TelegramChannelGiftResult> GrantGiftAsync(
        BillableActorContext actor,
        CustomerAccount account,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (actor.UserId is null || actor.ActorId == Guid.Empty || string.IsNullOrWhiteSpace(options.Value.RequiredChannelId))
        {
            return TelegramChannelGiftResult.None;
        }

        var link = await GetActiveLinkAsync(actor.ActorId, actor.TenantId, cancellationToken);
        if (link is null)
        {
            return TelegramChannelGiftResult.None;
        }

        var now = timeProvider.GetUtcNow();
        var verification = await GetLatestVerificationAsync(actor.ActorId, actor.TenantId, cancellationToken);
        var isVerifiedMember = verification is not null && verification.IsEligible && verification.ValidUntilUtc > now;
        if (!isVerifiedMember)
        {
            return TelegramChannelGiftResult.None;
        }

        var history = await LoadGiftHistoryAsync(account.Id, link.TelegramUserId, cancellationToken);
        var decision = TelegramChannelGiftPolicy.Decide(
            isVerifiedMember,
            history,
            TehranPersianMonth.Containing(now),
            options.Value.WelcomeGiftCredits,
            options.Value.MonthlyGiftCredits);
        if (decision is null)
        {
            return TelegramChannelGiftResult.None;
        }

        var walletRow = await billingDbContext.WalletProjections.SingleAsync(
            row => row.CustomerAccountId == account.Id,
            cancellationToken);
        var policyVersion = options.Value.GiftPolicyVersion;
        var kind = decision.Kind.ToString();
        var entry = new UsageLedgerEntry(
            Guid.NewGuid(),
            account.Id,
            actor.ActorId,
            actor.TenantId,
            ApiClientId: null,
            UsageLedgerEntryType.Adjustment,
            GiftOperationCode,
            decision.Amount,
            policyVersion,
            $"{platform.Key()}-channel-gift:{link.TelegramUserId}:{kind}:{decision.PeriodKey}",
            now,
            AuditDescription: decision.Kind == TelegramChannelGiftKind.Welcome
                ? "Telegram channel membership welcome gift."
                : "Telegram channel membership monthly gift.",
            AllocationSource: GiftAllocationSource);
        var currentWallet = new WalletSnapshot(walletRow.CustomerAccountId, walletRow.Balance, walletRow.ReservedAmount, walletRow.UpdatedAt, walletRow.Revision);
        var ledgerRow = MapLedgerRow(entry);
        var giftRow = new TelegramChannelGiftGrantRow
        {
            Id = Guid.NewGuid(),
            Platform = platformValue,
            TelegramUserId = link.TelegramUserId,
            GiftKind = kind,
            PeriodKey = decision.PeriodKey,
            MonthKey = decision.MonthKey,
            CustomerAccountId = account.Id,
            ActorId = actor.ActorId,
            TenantId = actor.TenantId,
            Amount = decision.Amount,
            PolicyVersion = policyVersion,
            LedgerEntryId = entry.Id,
            GrantedAtUtc = now,
            CorrelationId = correlationId.Length > 160 ? correlationId[..160] : correlationId
        };
        billingDbContext.UsageLedgerEntries.Add(ledgerRow);
        billingDbContext.TelegramChannelGiftGrants.Add(giftRow);
        ApplyWallet(walletRow, currentWallet.AddCredits(decision.Amount, now));
        BillingOutboxWriter.Add(
            billingDbContext,
            "UsageLedgerEntry",
            entry.Id,
            "Billing.TelegramChannelGiftGranted",
            $"{entry.IdempotencyKey}:granted",
            new { entry.CustomerAccountId, entry.ActorId, entry.CreditsCharged, GiftKind = kind, decision.PeriodKey },
            now);

        try
        {
            await billingDbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            // Another request granted the same gift first (unique Telegram account, kind and period). Drop this
            // attempt's pending changes so a later save in the same scope does not retry them.
            foreach (var tracked in billingDbContext.ChangeTracker.Entries().Where(item => item.State == EntityState.Added).ToList())
            {
                tracked.State = EntityState.Detached;
            }

            await billingDbContext.Entry(walletRow).ReloadAsync(cancellationToken);
            DuplicateGrantPreventionCounter.Add(1, new KeyValuePair<string, object?>("gift", kind));
            logger.LogInformation(
                exception,
                "Telegram channel gift {GiftKind} for period {PeriodKey} was already granted; correlation {CorrelationId}.",
                kind,
                decision.PeriodKey,
                correlationId);
            return TelegramChannelGiftResult.None;
        }

        GiftGrantCounter.Add(1, new KeyValuePair<string, object?>("gift", kind));
        logger.LogInformation(
            "Telegram channel gift {GiftKind} of {Amount} credits granted to actor {ActorId}; correlation {CorrelationId}.",
            kind,
            decision.Amount,
            actor.ActorId,
            correlationId);
        return new TelegramChannelGiftResult(true, decision.Kind, decision.Amount, decision.MonthKey);
    }

    /// <summary>Grants a due gift and never fails the caller: a gift is a bonus, not part of the caller's work.</summary>
    private async Task<TelegramChannelGiftResult> TryGrantGiftAsync(
        BillableActorContext actor,
        string correlationId,
        CancellationToken cancellationToken)
    {
        try
        {
            var account = await accountResolver.ResolveAsync(actor, cancellationToken);
            return await GrantGiftAsync(actor, account, correlationId, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidOperationException or DbUpdateException)
        {
            logger.LogWarning(exception, "Telegram channel gift could not be granted; correlation {CorrelationId}.", correlationId);
            return TelegramChannelGiftResult.None;
        }
    }

    /// <summary>
    /// Feature 202: gifts already given to this Sapio account on any messenger, or to this messenger user on any
    /// account, so linking a second messenger (or relinking) never earns a second welcome or monthly gift.
    /// </summary>
    private async Task<IReadOnlyCollection<TelegramChannelGiftHistoryItem>> LoadGiftHistoryAsync(
        Guid customerAccountId,
        long telegramUserId,
        CancellationToken cancellationToken)
    {
        var rows = await billingDbContext.TelegramChannelGiftGrants.AsNoTracking()
            .Where(row => row.CustomerAccountId == customerAccountId ||
                (row.Platform == platformValue && row.TelegramUserId == telegramUserId))
            .Select(row => new { row.GiftKind, row.MonthKey })
            .ToListAsync(cancellationToken);
        return rows
            .Select(row => new TelegramChannelGiftHistoryItem(Enum.Parse<TelegramChannelGiftKind>(row.GiftKind), row.MonthKey))
            .ToArray();
    }

    public async Task<TelegramCreditStatusView> GetMyTelegramCreditStatusAsync(
        CurrentActor actor,
        string correlationId,
        CancellationToken cancellationToken)
    {
        RequireWebUser(actor);
        var billableActor = new BillableActorContext(actor.ActorId, actor.TenantId, actor.UserId, null, null);
        var account = await accountResolver.ResolveAsync(billableActor, cancellationToken);
        var link = await linkReader.GetCurrentAsync(actor, cancellationToken);
        var channelId = options.Value.RequiredChannelId?.Trim() ?? string.Empty;

        var membership = TelegramChannelMembershipOutcome.NotLinked;
        var gift = TelegramChannelGiftResult.None;
        if (link is not null && string.IsNullOrWhiteSpace(channelId))
        {
            membership = TelegramChannelMembershipOutcome.NoChannel;
        }
        else if (link is not null)
        {
            membership = await RefreshMembershipOutcomeAsync(actor, link.TelegramUserId, correlationId, cancellationToken);
            if (membership == TelegramChannelMembershipOutcome.Member)
            {
                gift = await TryGrantGiftAsync(billableActor, correlationId, cancellationToken);
            }
        }

        var giftReceivedThisMonth = false;
        if (link is not null && membership == TelegramChannelMembershipOutcome.Member)
        {
            var monthKey = TehranPersianMonth.Containing(timeProvider.GetUtcNow()).Key;
            giftReceivedThisMonth = await billingDbContext.TelegramChannelGiftGrants.AsNoTracking()
                .AnyAsync(row => row.MonthKey == monthKey &&
                    (row.CustomerAccountId == account.Id ||
                     row.Platform == platformValue && row.TelegramUserId == link.TelegramUserId), cancellationToken);
        }

        var wallet = spendableWallets is null
            ? await wallets.GetSnapshotAsync(account.Id, cancellationToken)
            : await spendableWallets.GetSpendableSnapshotAsync(account.Id, cancellationToken);
        var plan = subscriptionPlans is null ? null : await subscriptionPlans.FindForCustomerAsync(account.Id, cancellationToken);
        return new TelegramCreditStatusView(
            plan?.Name,
            plan?.SubscriptionExpiresAtUtc,
            plan?.QuotaMode == CreditQuotaMode.Unlimited,
            plan?.IncludedCredits,
            account.GetAvailableSpendingCapacity(wallet),
            membership,
            string.IsNullOrWhiteSpace(channelId) ? null : BuildJoinUrl(channelId),
            gift.Granted
                ? gift.Kind == TelegramChannelGiftKind.Welcome ? TelegramChannelGiftGranted.Welcome : TelegramChannelGiftGranted.Monthly
                : TelegramChannelGiftGranted.None,
            gift.Amount,
            giftReceivedThisMonth,
            options.Value.WelcomeGiftCredits,
            options.Value.MonthlyGiftCredits);
    }

    /// <summary>Uses a fresh cached check, otherwise asks Telegram; any failure is reported as unknown.</summary>
    private async Task<TelegramChannelMembershipOutcome> RefreshMembershipOutcomeAsync(
        CurrentActor actor,
        long telegramUserId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        try
        {
            var verification = await GetLatestVerificationAsync(actor.ActorId, actor.TenantId, cancellationToken);
            if (verification is null || verification.ValidUntilUtc <= timeProvider.GetUtcNow())
            {
                verification = await VerifyAndPersistAsync(
                    actor.ActorId,
                    actor.TenantId,
                    telegramUserId,
                    correlationId,
                    updateSchedule: true,
                    cancellationToken);
            }

            return verification.Status == TelegramChannelMembershipStatus.UnknownProviderFailure
                ? TelegramChannelMembershipOutcome.Unknown
                : verification.IsEligible
                    ? TelegramChannelMembershipOutcome.Member
                    : TelegramChannelMembershipOutcome.NotMember;
        }
        catch (Exception exception) when (exception is InvalidOperationException or HttpRequestException or DbUpdateException)
        {
            logger.LogWarning(exception, "Telegram membership could not be refreshed; correlation {CorrelationId}.", correlationId);
            return TelegramChannelMembershipOutcome.Unknown;
        }
    }

    public async Task<DailyFreeAllowanceBucket> GetBucketAsync(
        BillableActorContext actor,
        CustomerAccount account,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var (dateKey, expiresAt) = GetTehranDay(now);
        var policyVersion = options.Value.PolicyVersion;
        var grant = actor.UserId is null
            ? null
            : await billingDbContext.DailyFreeAllowanceGrants.AsNoTracking().SingleOrDefaultAsync(row =>
                row.CustomerAccountId == account.Id &&
                row.ActorId == actor.ActorId &&
                row.AllowanceDateKey == dateKey &&
                row.PolicyVersion == policyVersion,
                cancellationToken);
        if (grant is null)
        {
            return new DailyFreeAllowanceBucket(dateKey, policyVersion, options.Value.DailyFreeCredits, 0, 0, expiresAt);
        }

        var usedEntries = await billingDbContext.UsageLedgerEntries.AsNoTracking()
            .Where(row =>
                row.CustomerAccountId == account.Id &&
                row.ActorId == actor.ActorId &&
                row.EntryType == nameof(UsageLedgerEntryType.Charge))
            .ToListAsync(cancellationToken);
        var used = usedEntries
            .Where(row => row.OccurredAt >= grant.GrantedAtUtc && row.OccurredAt < grant.ExpiresAtUtc)
            .Sum(row => row.CreditsCharged);
        used = Math.Min(grant.Amount, used);
        return new DailyFreeAllowanceBucket(dateKey, policyVersion, grant.Amount, used, Math.Max(0, grant.Amount - used), grant.ExpiresAtUtc);
    }

    private async Task ExpireOldAllowancesAsync(
        Guid customerAccountId,
        Guid actorId,
        Guid tenantId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var expired = await billingDbContext.DailyFreeAllowanceGrants
            .Where(row =>
                row.CustomerAccountId == customerAccountId &&
                row.ActorId == actorId &&
                row.ExpiredAtUtc == null)
            .ToListAsync(cancellationToken);
        expired = expired.Where(row => row.ExpiresAtUtc <= now).ToList();
        if (expired.Count == 0)
        {
            return;
        }

        var walletRow = await billingDbContext.WalletProjections.SingleAsync(row => row.CustomerAccountId == customerAccountId, cancellationToken);
        var balance = walletRow.Balance;
        foreach (var grant in expired)
        {
            var usedEntries = await billingDbContext.UsageLedgerEntries
                .Where(row =>
                    row.CustomerAccountId == customerAccountId &&
                    row.ActorId == actorId &&
                    row.EntryType == nameof(UsageLedgerEntryType.Charge))
                .ToListAsync(cancellationToken);
            var used = usedEntries
                .Where(row => row.OccurredAt >= grant.GrantedAtUtc && row.OccurredAt < grant.ExpiresAtUtc)
                .Sum(row => row.CreditsCharged);
            var unused = Math.Max(0, grant.Amount - Math.Min(grant.Amount, used));
            var expirable = Math.Min(balance, unused);
            grant.ExpiredAtUtc = now;
            grant.ExpiredCredits = expirable;
            if (expirable <= 0)
            {
                continue;
            }

            var entry = new UsageLedgerEntry(
                Guid.NewGuid(),
                customerAccountId,
                actorId,
                tenantId,
                ApiClientId: null,
                UsageLedgerEntryType.Charge,
                ExpiryOperationCode,
                expirable,
                grant.PolicyVersion,
                $"telegram-free-expiry:{actorId:N}:{grant.AllowanceDateKey}:{grant.PolicyVersion}",
                now,
                AuditDescription: "Expired unused Telegram daily free allowance.",
                AllocationSource: AllocationSource,
                AllowanceDateKey: grant.AllowanceDateKey);
            billingDbContext.UsageLedgerEntries.Add(MapLedgerRow(entry));
            balance -= expirable;
        }

        walletRow.Balance = balance;
        walletRow.UpdatedAt = now;
        walletRow.Revision += 1;
        await billingDbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task StoreVerificationAsync(
        Guid actorId,
        Guid tenantId,
        long telegramUserId,
        string channelId,
        TelegramChannelMembershipStatus status,
        bool eligible,
        DateTimeOffset providerObservedAtUtc,
        DateTimeOffset verifiedAtUtc,
        DateTimeOffset expiresAtUtc,
        TelegramMembershipFailureCategory failureCategory,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var previous = await authDbContext.TelegramChannelMembershipVerifications
            .Where(row => row.Platform == platformValue && row.ActorId == actorId && row.TenantId == tenantId && row.ChannelId == channelId && row.IsLatest)
            .ToListAsync(cancellationToken);
        foreach (var row in previous)
        {
            row.IsLatest = false;
        }

        authDbContext.TelegramChannelMembershipVerifications.Add(new TelegramChannelMembershipVerificationRow
        {
            Id = Guid.NewGuid(),
            Platform = platformValue,
            ActorId = actorId,
            TenantId = tenantId,
            TelegramUserId = telegramUserId,
            ChannelId = channelId,
            Status = status.ToString(),
            IsEligible = eligible,
            ProviderObservedAtUtc = providerObservedAtUtc,
            VerifiedAtUtc = verifiedAtUtc,
            ExpiresAtUtc = expiresAtUtc,
            FailureCategory = failureCategory.ToString(),
            CorrelationId = correlationId,
            IsLatest = true
        });
        await authDbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<TelegramMembershipVerificationResult?> GetLatestVerificationAsync(
        Guid actorId,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var channelId = RequireChannelId();
        var row = await authDbContext.TelegramChannelMembershipVerifications.AsNoTracking()
            .SingleOrDefaultAsync(candidate =>
                candidate.Platform == platformValue &&
                candidate.ActorId == actorId &&
                candidate.TenantId == tenantId &&
                candidate.ChannelId == channelId &&
                candidate.IsLatest,
                cancellationToken);
        if (row is null)
        {
            CacheMissCounter.Add(1, new KeyValuePair<string, object?>("channelId", channelId));
            return null;
        }

        CacheHitCounter.Add(
            1,
            new KeyValuePair<string, object?>("channelId", channelId),
            new KeyValuePair<string, object?>("eligible", row.IsEligible),
            new KeyValuePair<string, object?>("fresh", row.ExpiresAtUtc > timeProvider.GetUtcNow()));

        return new TelegramMembershipVerificationResult(
            Enum.Parse<TelegramChannelMembershipStatus>(row.Status),
            row.IsEligible,
            row.VerifiedAtUtc,
            row.ExpiresAtUtc,
            row.ChannelId,
            row.CorrelationId,
            Enum.Parse<TelegramMembershipFailureCategory>(row.FailureCategory),
            BuildActions(Enum.Parse<TelegramChannelMembershipStatus>(row.Status), row.ChannelId));
    }

    private string RequireChannelId() =>
        string.IsNullOrWhiteSpace(options.Value.RequiredChannelId)
            ? throw new InvalidOperationException("Telegram required channel is not configured.")
            : options.Value.RequiredChannelId.Trim();

    private static string DetermineNextAction(
        TelegramLinkView? link,
        TelegramMembershipVerificationResult? membership,
        DailyFreeAllowanceBucket bucket)
    {
        if (link is null) return "LinkTelegramAccount";
        if (membership is null || membership.ValidUntilUtc <= DateTimeOffset.UtcNow) return "VerifyMembership";
        if (!membership.IsEligible) return "JoinRequiredChannel";
        if (bucket.RemainingCredits <= 0) return "UsePaidEntitlement";
        return "Ready";
    }

    private async Task<TelegramMembershipVerificationResult> VerifyAndPersistAsync(
        Guid actorId,
        Guid tenantId,
        long telegramUserId,
        string correlationId,
        bool updateSchedule,
        CancellationToken cancellationToken)
    {
        var channelId = RequireChannelId();
        var started = timeProvider.GetTimestamp();
        var observation = await membershipProvider.GetMembershipAsync(
            telegramUserId,
            channelId,
            correlationId,
            cancellationToken);
        ProviderLatencyMs.Record(timeProvider.GetElapsedTime(started).TotalMilliseconds);
        var now = timeProvider.GetUtcNow();
        var expires = observation.Status == TelegramChannelMembershipStatus.UnknownProviderFailure
            ? now.AddMinutes(Math.Max(1, options.Value.ProviderFailureCacheMinutes))
            : now.AddMinutes(Math.Max(1, options.Value.VerificationCacheMinutes));

        await StoreVerificationAsync(
            actorId,
            tenantId,
            telegramUserId,
            channelId,
            observation.Status,
            observation.Status.IsEligible(),
            observation.ObservedAtUtc,
            now,
            expires,
            observation.FailureCategory,
            correlationId,
            cancellationToken);

        if (updateSchedule)
        {
            await UpsertRevalidationScheduleAsync(
                actorId,
                tenantId,
                telegramUserId,
                channelId,
                expires,
                correlationId,
                cancellationToken);
        }

        VerificationCounter.Add(
            1,
            new KeyValuePair<string, object?>("status", observation.Status.ToString()),
            new KeyValuePair<string, object?>("eligible", observation.Status.IsEligible()),
            new KeyValuePair<string, object?>("failureCategory", observation.FailureCategory.ToString()));
        if (observation.FailureCategory != TelegramMembershipFailureCategory.None)
        {
            ProviderFailureCounter.Add(
                1,
                new KeyValuePair<string, object?>("status", observation.Status.ToString()),
                new KeyValuePair<string, object?>("failureCategory", observation.FailureCategory.ToString()));
        }

        logger.LogInformation(
            "Telegram membership verified for actor {ActorId} with status {Status} and correlation {CorrelationId}.",
            actorId,
            observation.Status,
            correlationId);

        return new TelegramMembershipVerificationResult(
            observation.Status,
            observation.Status.IsEligible(),
            now,
            expires,
            channelId,
            correlationId,
            observation.FailureCategory,
            BuildActions(observation.Status, channelId));
    }

    private async Task<TelegramAccountLinkRow?> GetActiveLinkAsync(
        Guid actorId,
        Guid tenantId,
        CancellationToken cancellationToken) =>
        await authDbContext.Set<TelegramAccountLinkRow>().AsNoTracking()
            .SingleOrDefaultAsync(row =>
                row.Platform == platformValue &&
                row.ActorId == actorId &&
                row.TenantId == tenantId &&
                row.RevokedAtUtc == null,
                cancellationToken);

    private async Task UpsertRevalidationScheduleAsync(
        Guid actorId,
        Guid tenantId,
        long telegramUserId,
        string channelId,
        DateTimeOffset nextDueAtUtc,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var row = await authDbContext.TelegramMembershipRevalidations.SingleOrDefaultAsync(
            candidate => candidate.Platform == platformValue &&
                candidate.ActorId == actorId &&
                candidate.TenantId == tenantId &&
                candidate.ChannelId == channelId,
            cancellationToken);
        if (row is null)
        {
            authDbContext.TelegramMembershipRevalidations.Add(new TelegramMembershipRevalidationRow
            {
                Id = Guid.NewGuid(),
                Platform = platformValue,
                ActorId = actorId,
                TenantId = tenantId,
                TelegramUserId = telegramUserId,
                ChannelId = channelId,
                NextDueAtUtc = nextDueAtUtc,
                CorrelationId = correlationId
            });
        }
        else
        {
            row.TelegramUserId = telegramUserId;
            row.NextDueAtUtc = nextDueAtUtc;
            row.LeaseExpiresAtUtc = null;
            row.LeaseOwner = null;
            row.AttemptCount = 0;
            row.LastAttemptedAtUtc = null;
            row.LastFailureCategory = null;
            row.LastError = null;
            row.DeadLetteredAtUtc = null;
            row.CorrelationId = correlationId;
        }

        await authDbContext.SaveChangesAsync(cancellationToken);
    }

    private IReadOnlyList<TelegramInlineAction> BuildActions(
        TelegramLinkView? link,
        TelegramMembershipVerificationResult? membership)
    {
        if (link is null)
        {
            return [];
        }

        if (membership is null || membership.ValidUntilUtc <= timeProvider.GetUtcNow())
        {
            return
            [
                new TelegramInlineAction("recheck", "بررسی دوباره عضویت", CallbackData: "tgm.recheck.v1", IsPrimary: true),
                new TelegramInlineAction("join", "ورود به کانال", Url: BuildJoinUrl(RequireChannelId()), CallbackData: "tgm.join.v1")
            ];
        }

        return membership.Actions ?? BuildActions(membership.Status, membership.ChannelId);
    }

    private IReadOnlyList<TelegramInlineAction> BuildActions(
        TelegramChannelMembershipStatus status,
        string channelId)
    {
        var recheck = new TelegramInlineAction("recheck", "بررسی دوباره عضویت", CallbackData: "tgm.recheck.v1", IsPrimary: true);
        var join = new TelegramInlineAction("join", "ورود به کانال", Url: BuildJoinUrl(channelId), CallbackData: "tgm.join.v1");
        return status.IsEligible() ? [recheck] : [join, recheck];
    }

    private string? BuildJoinUrl(string channelId)
    {
        var host = platform == MessengerPlatform.Bale ? "https://ble.ir" : "https://t.me";
        var value = channelId.Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (value.StartsWith("@", StringComparison.Ordinal))
        {
            return $"{host}/{value[1..]}";
        }

        return value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                ? value
                : $"{host}/{value.TrimStart('+')}";
    }

    // Feature 185: the day boundary has one owner, shared with the fund fair-use limit.
    private static (string DateKey, DateTimeOffset ExpiresAtUtc) GetTehranDay(DateTimeOffset utcNow)
    {
        var day = FinancialCopilot.Billing.Services.TehranCalendarDay.Containing(utcNow);
        return (day.DateKey, day.EndUtc);
    }

    private static DailyFreeAllowanceGrantResult EmptyGrant() =>
        new(false, 0, string.Empty, string.Empty, DateTimeOffset.MinValue, 0);

    private static void RequireWebUser(CurrentActor actor)
    {
        if (actor.ActorType != ActorType.User || actor.AuthenticationMode != AuthenticationMode.WebAppUser)
        {
            throw new UnauthorizedAccessException("A canonical web user is required.");
        }
    }

    private static void ApplyWallet(WalletProjectionRow row, WalletSnapshot wallet)
    {
        row.Balance = wallet.Balance;
        row.ReservedAmount = wallet.ReservedAmount;
        row.UpdatedAt = wallet.UpdatedAt;
        row.Revision = wallet.Revision;
    }

    private static UsageLedgerEntryRow MapLedgerRow(UsageLedgerEntry entry) =>
        new()
        {
            Id = entry.Id,
            CustomerAccountId = entry.CustomerAccountId,
            ActorId = entry.ActorId,
            TenantId = entry.TenantId,
            ApiClientId = entry.ApiClientId,
            EntryType = entry.EntryType.ToString(),
            OperationCode = entry.OperationCode,
            CreditsCharged = entry.CreditsCharged,
            PricingPolicyVersion = entry.PricingPolicyVersion,
            IdempotencyKey = entry.IdempotencyKey,
            OccurredAt = entry.OccurredAt,
            ExternalUserId = entry.ExternalUserId,
            AuditDescription = entry.AuditDescription,
            RelatedEntryId = entry.RelatedEntryId,
            CompletionStatus = entry.CompletionStatus,
            ProviderName = entry.ProviderName,
            ModelName = entry.ModelName,
            PromptTokens = entry.PromptTokens,
            CompletionTokens = entry.CompletionTokens,
            TotalTokens = entry.TotalTokens,
            EstimatedCost = null,
            AllocationSource = entry.AllocationSource,
            AllowanceDateKey = entry.AllowanceDateKey
        };
}
