using System.Text.Json;
using FinancialCopilot.Application.Notifications;
using FinancialCopilot.Domain.Financial.Insights;
using FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;

namespace FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;

/// <summary>
/// Feature 175, one bounded pass: evaluate newly received reports once for everybody, queue one message per
/// subscribed user and report, then charge the messages that were delivered. Every step has a unique key, so a
/// pass that stops half-way is simply run again.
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
    TimeProvider timeProvider) : IMonthlyActivityAlertRunner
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

            var stored = await evaluations.TryAddAsync(
                ToStored(report, month, figures, evaluation, median, MonthlyActivityEvaluationOrigin.Live),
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
        MonthlyActivityEvaluationOrigin origin) =>
        new(Guid.NewGuid(), report.ProviderName, report.ExternalCompanyId, figures.Symbol, figures.CompanyName,
            report.PeriodEnd, month, report.RevisionFingerprint, origin, evaluation.Measure, median,
            evaluation.Signals, timeProvider.GetUtcNow());

    // ── 2. Fan-out ───────────────────────────────────────────────────────────

    private async Task FanOutAsync(Counts counts, CancellationToken cancellationToken)
    {
        var waiting = await evaluations.GetAwaitingFanOutAsync(options.MaxEvaluationsFannedOutPerRun, cancellationToken);
        foreach (var evaluation in waiting)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reason = FirstMessageReason;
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

            return;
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

            return;
        }

        var delivery = await deliveries.GetOrCreateAsync(candidate, cancellationToken);
        if (delivery.NotificationIntentId is not null)
        {
            return;
        }

        var text = MonthlyActivityAlertMessageComposer.ComposeAlert(
            evaluation, reason != FirstMessageReason, options.MaxProductsInMessage, options.AppUrl);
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

    private Task QueueNoticeAsync(
        AlertActor actor, string eventType, string text, string deduplicationKey, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return notifications.EnqueueAsync(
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

            var charge = await credits.ChargeAsync(
                delivery.Actor, delivery.Credits, $"monthly-activity-alert:{delivery.Id:N}", cancellationToken);
            if (charge == AlertChargeResult.Charged)
            {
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
            else
            {
                await deliveries.SettleAsync(delivery.Id, AlertDeliveryStatus.Unpaid, timeProvider.GetUtcNow(), cancellationToken);
                counts.Unpaid++;
            }
        }
    }

    private sealed class Counts
    {
        public int Evaluated, Backfilled, WithSignals, FannedOut, Queued, CapStops, NoCreditStops, Charged, NotDelivered, Unpaid;

        public MonthlyActivityRunResult ToResult() =>
            new(Evaluated, Backfilled, WithSignals, FannedOut, Queued, CapStops, NoCreditStops, Charged, NotDelivered, Unpaid);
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
            ]);
    }

    private static decimal Round(decimal value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);
}
