using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.Notifications;
using FinancialCopilot.Domain.Financial.Insights;
using FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;

namespace FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;

/// <summary>
/// Feature 175, one bounded pass: evaluate newly received reports once for everybody, queue one message per
/// subscribed user and report, then charge the messages that were delivered. Every step has a unique key, so a
/// pass that stops half-way is simply run again.
/// <para>
/// With <see cref="MonthlyActivityAlertOptions.InAppEnabled"/> the message is written to the user's in-app inbox
/// and charged there; the Telegram message is a free copy whose delivery is not followed (slice 2).
/// </para>
/// </summary>
public sealed class MonthlyActivityAlertRunner(
    IMonthlyActivityReportReader reports,
    IMonthlyActivityEvaluationStore evaluations,
    IMonthlyActivityAlertAudienceReader audience,
    IMonthlyActivityAlertSubscriptionRepository subscriptions,
    IMonthlyActivityAlertDeliveryStore deliveries,
    IAlertCreditGateway credits,
    INotificationIntentPublisher notifications,
    MonthlyActivityAlertOptions options,
    TimeProvider timeProvider,
    IAlertInboxPublisher? inbox = null,
    IAlertMuteReader? mutes = null) : IMonthlyActivityAlertRunner
{
    public const string FirstMessageReason = "initial";

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public async Task<MonthlyActivityRunResult> RunAsync(CancellationToken cancellationToken)
    {
        var counts = new Counts();
        if (!options.Enabled)
        {
            return counts.ToResult();
        }

        if (options.InAppEnabled && (inbox is null || mutes is null))
        {
            throw new InvalidOperationException(
                "MonthlyActivityAlerts:InAppEnabled needs the inbox publisher and the mute reader to be registered.");
        }

        await EvaluateAsync(counts, cancellationToken);
        if (options.DeliveryEnabled)
        {
            await FanOutAsync(counts, cancellationToken);
            await SettleAsync(counts, cancellationToken);
        }

        return counts.ToResult();
    }

    // ── 1. Evaluation ────────────────────────────────────────────────────────

    private async Task EvaluateAsync(Counts counts, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var fresh = await reports.GetNewReportsAsync(
            now.AddDays(-options.LookbackDays), options.MaxReportsPerRun, cancellationToken);
        if (fresh.Count == 0)
        {
            return;
        }

        var thresholds = options.ToThresholds();
        var lateThresholds = options.ToLateReportThresholds();

        // The first live month needs last month's median: evaluate the months before it, without any delivery.
        foreach (var month in fresh.Select(report => ReportMonthCalendar.Of(report.PeriodEnd)).Distinct().Order())
        {
            for (var back = options.BackfillMonths; back >= 1; back--)
            {
                counts.Backfilled += await BackfillMonthAsync(month.AddMonths(-back), thresholds, cancellationToken);
            }
        }

        foreach (var report in fresh)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var month = ReportMonthCalendar.Of(report.PeriodEnd);
            var figures = await reports.GetFiguresAsync(report, cancellationToken);
            var measure = MonthlyActivitySignalPolicy.Measure(figures.Current, figures.History, thresholds);

            var sameMonth = (await evaluations.GetRatiosAsync(month, cancellationToken)).ToList();
            if (measure.RatioToAverage is { } ratio)
            {
                sameMonth.Add(ratio);
            }

            var median = MarketMedianPolicy.Decide(
                sameMonth,
                await evaluations.GetRatiosAsync(month.AddMonths(-1), cancellationToken),
                options.MinimumMarketReports);
            var evaluation = MonthlyActivitySignalPolicy.Evaluate(figures.Current, figures.History, median.Value, thresholds);

            // BUG-133: a report that reached us long after Codal published it is announced as late, or not at all.
            var timeliness = LateReportPolicy.Classify(
                await reports.GetPublicationAsync(report, cancellationToken),
                report.ReceivedAtUtc ?? now,
                lateThresholds);
            var stored = await evaluations.TryAddAsync(
                ToStored(report, month, figures, evaluation, median, MonthlyActivityEvaluationOrigin.Live, timeliness),
                cancellationToken);
            if (stored)
            {
                counts.Evaluated++;
                if (evaluation.Signals.Count > 0) counts.WithSignals++;
            }
        }
    }

    /// <summary>A past month is complete, so every report is measured first and the month's own median is used.</summary>
    private async Task<int> BackfillMonthAsync(
        ReportMonth month,
        MonthlyActivitySignalThresholds thresholds,
        CancellationToken cancellationToken)
    {
        var pending = await reports.GetUnevaluatedReportsOfMonthAsync(month, options.MaxReportsPerRun * 5, cancellationToken);
        if (pending.Count == 0)
        {
            return 0;
        }

        var measured = new List<(UnevaluatedMonthlyReport Report, CompanyReportFigures Figures, CompanyMonthMeasure Measure)>();
        foreach (var report in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var figures = await reports.GetFiguresAsync(report, cancellationToken);
            measured.Add((report, figures, MonthlyActivitySignalPolicy.Measure(figures.Current, figures.History, thresholds)));
        }

        var ratios = (await evaluations.GetRatiosAsync(month, cancellationToken))
            .Concat(measured.Where(item => item.Measure.RatioToAverage.HasValue).Select(item => item.Measure.RatioToAverage!.Value))
            .ToArray();
        var median = MarketMedianPolicy.Decide(
            ratios, await evaluations.GetRatiosAsync(month.AddMonths(-1), cancellationToken), options.MinimumMarketReports);

        var stored = 0;
        foreach (var item in measured)
        {
            var evaluation = MonthlyActivitySignalPolicy.Evaluate(item.Figures.Current, item.Figures.History, median.Value, thresholds);
            if (await evaluations.TryAddAsync(
                    ToStored(item.Report, month, item.Figures, evaluation, median, MonthlyActivityEvaluationOrigin.Backfill),
                    cancellationToken))
            {
                stored++;
            }
        }

        return stored;
    }

    private StoredMonthlyActivityEvaluation ToStored(
        UnevaluatedMonthlyReport report,
        ReportMonth month,
        CompanyReportFigures figures,
        MonthlyActivityEvaluation evaluation,
        MarketMedian median,
        MonthlyActivityEvaluationOrigin origin,
        ReportTimeliness? timeliness = null) =>
        new(Guid.NewGuid(), report.ProviderName, report.ExternalCompanyId, figures.Symbol, figures.CompanyName,
            report.PeriodEnd, month, report.RevisionFingerprint, origin, evaluation.Measure, median,
            evaluation.Signals, timeProvider.GetUtcNow(), timeliness);

    // ── 2. Fan-out ───────────────────────────────────────────────────────────

    private async Task FanOutAsync(Counts counts, CancellationToken cancellationToken)
    {
        var waiting = await evaluations.GetAwaitingFanOutAsync(options.MaxEvaluationsFannedOutPerRun, cancellationToken);
        foreach (var evaluation in waiting)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reason = FirstMessageReason;
            if (evaluation.EffectiveTimeliness.Delivery == ReportDeliveryClass.Suppressed)
            {
                // Stored before the persistence marked it completed (it normally never waits); nobody is told.
                await evaluations.MarkFanOutCompletedAsync(evaluation.Id, timeProvider.GetUtcNow(), cancellationToken);
                continue;
            }

            var previous = await evaluations.GetPreviousRevisionAsync(evaluation, cancellationToken);
            if (previous is not null)
            {
                if (!CorrectionPolicy.ShouldNotifyAgain(previous.Signals, evaluation.Signals))
                {
                    await evaluations.MarkFanOutCompletedAsync(evaluation.Id, timeProvider.GetUtcNow(), cancellationToken);
                    continue;
                }

                reason = $"correction:{evaluation.RevisionFingerprint}";
            }

            Guid? cursor = null;
            while (true)
            {
                var page = await audience.GetAudienceAsync(
                    evaluation.ExternalCompanyId, cursor, options.AudiencePageSize, cancellationToken);
                foreach (var member in page)
                {
                    await PrepareMessageAsync(evaluation, reason, member, counts, cancellationToken);
                }

                if (page.Count < options.AudiencePageSize) break;
                cursor = page[^1].Subscription.ActorId;
            }

            await evaluations.MarkFanOutCompletedAsync(evaluation.Id, timeProvider.GetUtcNow(), cancellationToken);
            counts.FannedOut++;
        }
    }

    private async Task PrepareMessageAsync(
        StoredMonthlyActivityEvaluation evaluation,
        string reason,
        AlertAudienceMember member,
        Counts counts,
        CancellationToken cancellationToken)
    {
        var subscription = member.Subscription;
        if (!subscription.Enabled || !subscription.Mode.Covers(evaluation.HighestLevel))
        {
            return;
        }

        var actor = new AlertActor(subscription.TenantId, subscription.ActorId, subscription.ActorType);
        var now = timeProvider.GetUtcNow();

        // A delivery left by a pass that stopped half-way is continued, not judged again: its credits are
        // already counted in the month's spending, so the cap would otherwise turn against it.
        var delivery = await deliveries.FindAsync(
            actor, evaluation.ExternalCompanyId, evaluation.PeriodEnd, reason, cancellationToken);
        if (delivery is null)
        {
            delivery = await DecideDeliveryAsync(evaluation, reason, member, actor, now, counts, cancellationToken);
            if (delivery is null)
            {
                return;
            }
        }

        var text = MonthlyActivityAlertMessageComposer.ComposeAlert(
            evaluation, reason != FirstMessageReason, options.MaxProductsInMessage, options.AppUrl);

        if (delivery.Status != AlertDeliveryStatus.Pending)
        {
            // Settled in the inbox by an earlier pass that stopped before the free Telegram copy was queued.
            if (options.InAppEnabled && delivery.NotificationIntentId is null
                && delivery.Status is AlertDeliveryStatus.Charged or AlertDeliveryStatus.Unpaid)
            {
                await QueueTelegramMessageAsync(evaluation, reason, delivery, text, now, counts, cancellationToken);
            }

            return;
        }

        if (delivery.NotificationIntentId is not null)
        {
            // Queued for Telegram by slice 1; settled after delivery.
            return;
        }

        if (!options.InAppEnabled)
        {
            await QueueTelegramMessageAsync(evaluation, reason, delivery, text, now, counts, cancellationToken);
            return;
        }

        // Slice 2: the inbox message is the delivery. It is charged when written; the Telegram copy is free.
        if (await inbox!.PublishAsync(actor, text, delivery.Id, cancellationToken) == AlertInboxResult.NotDeliverable)
        {
            await deliveries.SettleAsync(delivery.Id, AlertDeliveryStatus.NotDelivered, timeProvider.GetUtcNow(), cancellationToken);
            counts.InboxNotDeliverable++;
            return;
        }

        counts.InboxWritten++;
        await ChargeAndSettleAsync(delivery, counts, cancellationToken);
        await QueueTelegramMessageAsync(evaluation, reason, delivery, text, now, counts, cancellationToken);
    }

    /// <summary>Mute, spending cap and credits, in that order. Null when no message is to be prepared.</summary>
    private async Task<AlertDelivery?> DecideDeliveryAsync(
        StoredMonthlyActivityEvaluation evaluation,
        string reason,
        AlertAudienceMember member,
        AlertActor actor,
        DateTimeOffset now,
        Counts counts,
        CancellationToken cancellationToken)
    {
        var subscription = member.Subscription;

        // On the Telegram-only path the dispatcher applies the mute; the inbox has no dispatcher in front of it.
        if (options.InAppEnabled && await mutes!.IsMutedAsync(actor, evaluation.ExternalCompanyId, cancellationToken))
        {
            return null;
        }

        var spendingMonth = ReportMonthCalendar.SpendingMonthOf(now);
        var price = AlertPriceTierPolicy.CreditsPerMessage(subscription.Scope, member.FollowedCompanies);
        var candidate = new AlertDelivery(
            Guid.NewGuid(), actor, evaluation.Id, evaluation.ExternalCompanyId, evaluation.PeriodEnd, reason,
            evaluation.HighestLevel, price, spendingMonth, AlertDeliveryStatus.Pending, null, now);

        var spent = await deliveries.SumSpentAsync(actor, spendingMonth, cancellationToken);
        if (subscription.DecideSpending(spent, price) == AlertSpendingDecision.CapReached)
        {
            counts.CapStops++;
            var version = subscription.Version;
            if (subscription.TryMarkCapNotice(spendingMonth)
                && await subscriptions.SaveAsync(subscription, version, cancellationToken))
            {
                await QueueNoticeAsync(
                    actor, MonthlyActivityAlertEventTypes.CapReached,
                    MonthlyActivityAlertMessageComposer.ComposeCapReached(subscription.MonthlyCreditCap),
                    $"monthly-activity-alert-cap:v1:{actor.TenantId:N}:{actor.ActorId:N}:{spendingMonth.Ordinal}",
                    cancellationToken);
            }

            return null;
        }

        if (!await credits.CanAffordAsync(actor, price, cancellationToken))
        {
            counts.NoCreditStops++;
            var version = subscription.Version;
            if (subscription.TryMarkNoCreditNotice()
                && await subscriptions.SaveAsync(subscription, version, cancellationToken))
            {
                await QueueNoticeAsync(
                    actor, MonthlyActivityAlertEventTypes.NoCredits,
                    MonthlyActivityAlertMessageComposer.ComposeNoCredits(),
                    $"monthly-activity-alert-no-credits:v1:{actor.TenantId:N}:{actor.ActorId:N}:{subscription.Version}",
                    cancellationToken);
            }

            return null;
        }

        return await deliveries.GetOrCreateAsync(candidate, cancellationToken);
    }

    private async Task QueueTelegramMessageAsync(
        StoredMonthlyActivityEvaluation evaluation,
        string reason,
        AlertDelivery delivery,
        string text,
        DateTimeOffset now,
        Counts counts,
        CancellationToken cancellationToken)
    {
        var actor = delivery.Actor;
        var intent = await notifications.EnqueueAsync(
            new NotificationIntentRequest(
                new NotificationActor(actor.TenantId, actor.ActorId, actor.ActorType),
                NotificationChannel.Telegram,
                MonthlyActivityAlertEventTypes.Alert,
                evaluation.ExternalCompanyId,
                $"monthly-activity-alert:v1:{delivery.Id:N}",
                evaluation.HighestLevel == MonthlyActivitySignalLevel.Big ? InsightSeverity.Important : InsightSeverity.Notice,
                JsonSerializer.Serialize(new
                {
                    text,
                    deliveryId = delivery.Id,
                    evaluationId = evaluation.Id,
                    externalCompanyId = evaluation.ExternalCompanyId,
                    period = evaluation.Month.ToString(),
                    reason
                }, PayloadJson),
                now,
                now.AddHours(options.MessageLifetimeHours),
                delivery.Id.ToString("N"),
                EvidenceReference: $"monthly-activity-evaluation:{evaluation.Id:N}",
                Category: MonthlyActivityAlertEventTypes.Category),
            cancellationToken);
        await deliveries.AttachIntentAsync(delivery.Id, intent.Id, cancellationToken);
        counts.Queued++;
    }

    /// <summary>Charges the delivery once (the key is the delivery) and records the outcome.</summary>
    private async Task ChargeAndSettleAsync(AlertDelivery delivery, Counts counts, CancellationToken cancellationToken)
    {
        var charge = await credits.ChargeAsync(
            delivery.Actor, delivery.Credits, $"monthly-activity-alert:{delivery.Id:N}", cancellationToken);
        if (charge != AlertChargeResult.Charged)
        {
            await deliveries.SettleAsync(delivery.Id, AlertDeliveryStatus.Unpaid, timeProvider.GetUtcNow(), cancellationToken);
            counts.Unpaid++;
            return;
        }

        await deliveries.SettleAsync(delivery.Id, AlertDeliveryStatus.Charged, timeProvider.GetUtcNow(), cancellationToken);
        counts.Charged++;
        var subscription = await subscriptions.FindAsync(delivery.Actor, cancellationToken);
        if (subscription is { NoCreditNoticeSent: true })
        {
            var version = subscription.Version;
            subscription.RecordCharge();
            await subscriptions.SaveAsync(subscription, version, cancellationToken);
        }
    }

    private async Task QueueNoticeAsync(
        AlertActor actor, string eventType, string text, string deduplicationKey, CancellationToken cancellationToken)
    {
        if (options.InAppEnabled)
        {
            await inbox!.PublishAsync(actor, text, DeterministicId(deduplicationKey), cancellationToken);
        }

        var now = timeProvider.GetUtcNow();
        await notifications.EnqueueAsync(
            new NotificationIntentRequest(
                new NotificationActor(actor.TenantId, actor.ActorId, actor.ActorType),
                NotificationChannel.Telegram,
                eventType,
                actor.ActorId.ToString("N"),
                deduplicationKey,
                InsightSeverity.Important,
                JsonSerializer.Serialize(new { text }, PayloadJson),
                now,
                now.AddHours(options.MessageLifetimeHours),
                deduplicationKey,
                Category: MonthlyActivityAlertEventTypes.Category),
            cancellationToken);
    }

    /// <summary>
    /// The same text key always gives the same id, so a repeated notice is written once. Two FNV-1a 64-bit
    /// hashes make sixteen bytes; no cryptographic namespace is pulled into this layer for it (architecture test).
    /// </summary>
    private static Guid DeterministicId(string key)
    {
        var bytes = Encoding.UTF8.GetBytes(key);
        var buffer = new byte[16];
        BitConverter.TryWriteBytes(buffer.AsSpan(0, 8), Fnv1A64(bytes, 0xcbf29ce484222325UL));
        BitConverter.TryWriteBytes(buffer.AsSpan(8, 8), Fnv1A64(bytes, 0x9e3779b97f4a7c15UL));
        return new Guid(buffer);
    }

    private static ulong Fnv1A64(byte[] bytes, ulong seed)
    {
        const ulong prime = 1_099_511_628_211UL;
        var hash = seed;
        foreach (var value in bytes)
        {
            hash ^= value;
            hash *= prime;
        }

        return hash;
    }

    // ── 3. Settlement ────────────────────────────────────────────────────────

    private async Task SettleAsync(Counts counts, CancellationToken cancellationToken)
    {
        var unsettled = await deliveries.GetUnsettledAsync(options.MaxSettlementsPerRun, cancellationToken);
        foreach (var item in unsettled)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var delivery = item.Delivery;
            switch (item.Outcome)
            {
                case AlertMessageOutcome.InProgress:
                    continue;
                case AlertMessageOutcome.NotDelivered:
                    await deliveries.SettleAsync(delivery.Id, AlertDeliveryStatus.NotDelivered, timeProvider.GetUtcNow(), cancellationToken);
                    counts.NotDelivered++;
                    continue;
            }

            await ChargeAndSettleAsync(delivery, counts, cancellationToken);
        }
    }

    private sealed class Counts
    {
        public int Evaluated, Backfilled, WithSignals, FannedOut, Queued, CapStops, NoCreditStops, Charged, NotDelivered, Unpaid;
        public int InboxWritten, InboxNotDeliverable;

        public MonthlyActivityRunResult ToResult() =>
            new(Evaluated, Backfilled, WithSignals, FannedOut, Queued, CapStops, NoCreditStops, Charged, NotDelivered, Unpaid,
                InboxWritten, InboxNotDeliverable);
    }
}

public sealed class MonthlyActivityAlertSettingsUseCases(
    IMonthlyActivityAlertSubscriptionRepository subscriptions,
    IMonthlyActivityAlertAudienceReader audience,
    IMonthlyActivityAlertDeliveryStore deliveries,
    IMonthlyActivityEvaluationStore evaluations,
    MonthlyActivityAlertOptions options,
    TimeProvider timeProvider) : IMonthlyActivityAlertSettingsUseCases
{
    public async Task<MonthlyActivityAlertSettings> GetAsync(AlertActor actor, CancellationToken cancellationToken)
    {
        var subscription = await subscriptions.FindAsync(actor, cancellationToken)
                           ?? MonthlyActivityAlertSubscription.NotSet(actor.TenantId, actor.ActorId, actor.ActorType);
        return await DescribeAsync(actor, subscription, cancellationToken);
    }

    public async Task<UpdateMonthlyActivityAlertResult> UpdateAsync(
        AlertActor actor, UpdateMonthlyActivityAlertSettings command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var subscription = await subscriptions.FindAsync(actor, cancellationToken)
                           ?? MonthlyActivityAlertSubscription.NotSet(actor.TenantId, actor.ActorId, actor.ActorType);
        if (subscription.Version != command.Version)
        {
            return new UpdateMonthlyActivityAlertResult(UpdateMonthlyActivityAlertOutcome.VersionConflict, null);
        }

        try
        {
            subscription.Change(command.Enabled, command.Scope, command.Mode, command.MonthlyCreditCap);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return new UpdateMonthlyActivityAlertResult(UpdateMonthlyActivityAlertOutcome.Invalid, null, exception.ParamName);
        }

        if (!await subscriptions.SaveAsync(subscription, command.Version, cancellationToken))
        {
            return new UpdateMonthlyActivityAlertResult(UpdateMonthlyActivityAlertOutcome.VersionConflict, null);
        }

        return new UpdateMonthlyActivityAlertResult(
            UpdateMonthlyActivityAlertOutcome.Saved, await DescribeAsync(actor, subscription, cancellationToken));
    }

    private async Task<MonthlyActivityAlertSettings> DescribeAsync(
        AlertActor actor, MonthlyActivityAlertSubscription subscription, CancellationToken cancellationToken)
    {
        var context = await audience.GetActorContextAsync(actor, cancellationToken);
        var price = AlertPriceTierPolicy.CreditsPerMessage(subscription.Scope, context.FollowedCompanyIds.Count);
        var spent = await deliveries.SumSpentAsync(
            actor, ReportMonthCalendar.SpendingMonthOf(timeProvider.GetUtcNow()), cancellationToken);
        var volume = await evaluations.EstimateVolumeAsync(
            subscription.Scope == MonthlyActivityAlertScope.AllCompanies ? null : context.FollowedCompanyIds,
            options.EstimateMonths, options.MinimumMarketReports, cancellationToken);

        return new MonthlyActivityAlertSettings(
            subscription.Enabled, subscription.Scope, subscription.Mode, subscription.MonthlyCreditCap,
            subscription.Version, context.FollowedCompanyIds.Count, price, spent, context.TelegramLinked,
            volume.MonthsCounted,
            [
                new MonthlyActivityAlertModeEstimate(
                    MonthlyActivityAlertMode.BigMoves, Round(volume.BigReportsPerMonth), Round(volume.BigReportsPerMonth * price)),
                new MonthlyActivityAlertModeEstimate(
                    MonthlyActivityAlertMode.AllImportantChanges, Round(volume.AllReportsPerMonth), Round(volume.AllReportsPerMonth * price))
            ],
            InAppDelivery: options.DeliveryEnabled && options.InAppEnabled);
    }

    private static decimal Round(decimal value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);
}
