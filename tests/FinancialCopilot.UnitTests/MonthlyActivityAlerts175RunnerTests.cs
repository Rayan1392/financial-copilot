using FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;
using FinancialCopilot.Application.Notifications;
using FinancialCopilot.Domain.Financial.Insights;
using FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;
using FinancialCopilot.Domain.Notifications;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 175, slice 2: the runner's orchestration (order of steps, mute, the inbox charge, the free Telegram
/// copy, resuming a delivery an earlier pass left half-done), with fakes for every port. No store revisits a
/// completed evaluation in production (<c>FanOutCompletedAtUtc</c>); the fake here always re-offers it, which is
/// the strongest exercise of the per-delivery idempotency these tests are about.
/// </summary>
public sealed class MonthlyActivityAlerts175RunnerTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly AlertActor Actor = new(Tenant, UserId, "User");
    private static readonly ReportMonth Month = new(1405, 7);
    private static readonly DateOnly PeriodEnd = new(2026, 10, 22);
    private const string Company = "c1";

    [Fact]
    public async Task InAppEnabled_WritesTheInbox_ChargesOnce_AndQueuesAFreeTelegramCopy()
    {
        var harness = new Harness(inAppEnabled: true);
        harness.Evaluations.Seed(BigEvaluation());
        harness.Audience.Members.Add(Member(scope: MonthlyActivityAlertScope.FollowedSymbols, followed: 3));

        var result = await harness.Runner.RunAsync(default);

        Assert.Equal(1, result.InboxWritten);
        Assert.Equal(0, result.InboxNotDeliverable);
        Assert.Single(harness.Inbox.Calls);
        Assert.Single(harness.Credits.ChargeKeys);
        var delivery = harness.Deliveries.Single();
        Assert.Equal(AlertDeliveryStatus.Charged, delivery.Status);
        Assert.Equal($"monthly-activity-alert:{delivery.Id:N}", harness.Credits.ChargeKeys[0]);
        var telegram = Assert.Single(harness.Notifications.Requests);
        Assert.Equal(NotificationChannel.Telegram, telegram.Channel);
        Assert.Equal(MonthlyActivityAlertEventTypes.Alert, telegram.EventType);
        Assert.NotNull(harness.Deliveries.Single().NotificationIntentId);
    }

    [Fact]
    public async Task InAppEnabled_RepeatedFanOut_ChargesAndQueuesOnlyOnce()
    {
        var harness = new Harness(inAppEnabled: true);
        harness.Evaluations.Seed(BigEvaluation());
        harness.Audience.Members.Add(Member(scope: MonthlyActivityAlertScope.FollowedSymbols, followed: 3));

        await harness.Runner.RunAsync(default);
        var again = await harness.Runner.RunAsync(default);

        Assert.Equal(0, again.InboxWritten);
        Assert.Single(harness.Inbox.Calls);
        Assert.Single(harness.Credits.ChargeKeys);
        Assert.Single(harness.Notifications.Requests);
        Assert.Single(harness.Deliveries);
    }

    [Fact]
    public async Task AMutedCompany_GetsNoInboxMessage_NoTelegramIntent_AndNoCharge()
    {
        var harness = new Harness(inAppEnabled: true);
        harness.Evaluations.Seed(BigEvaluation());
        harness.Audience.Members.Add(Member(scope: MonthlyActivityAlertScope.AllCompanies, followed: 0));
        harness.Mutes.Muted.Add(Company);

        var result = await harness.Runner.RunAsync(default);

        Assert.Equal((0, 0), (result.InboxWritten, result.MessagesQueued));
        Assert.Empty(harness.Inbox.Calls);
        Assert.Empty(harness.Credits.ChargeKeys);
        Assert.Empty(harness.Notifications.Requests);
        Assert.Empty(harness.Deliveries);
    }

    [Fact]
    public async Task WithInAppDisabled_BehavesAsSlice1_AndNeverAsksAboutMute()
    {
        var harness = new Harness(inAppEnabled: false);
        harness.Evaluations.Seed(BigEvaluation());
        harness.Audience.Members.Add(Member(scope: MonthlyActivityAlertScope.AllCompanies, followed: 0));
        harness.Mutes.Muted.Add(Company); // Would block the inbox path; must not affect this one.

        var result = await harness.Runner.RunAsync(default);

        Assert.Equal(1, result.MessagesQueued);
        Assert.Equal(0, harness.Mutes.Calls);
        Assert.Empty(harness.Inbox.Calls);
        Assert.Empty(harness.Credits.ChargeKeys);
        var delivery = harness.Deliveries.Single();
        Assert.Equal(AlertDeliveryStatus.Pending, delivery.Status);
        Assert.NotNull(delivery.NotificationIntentId);
    }

    [Fact]
    public async Task AnUndeliverableInbox_ClosesTheDelivery_AndChargesAndQueuesNothing()
    {
        var harness = new Harness(inAppEnabled: true);
        harness.Inbox.Result = AlertInboxResult.NotDeliverable;
        harness.Evaluations.Seed(BigEvaluation());
        harness.Audience.Members.Add(Member(scope: MonthlyActivityAlertScope.AllCompanies, followed: 0));

        var result = await harness.Runner.RunAsync(default);

        Assert.Equal(1, result.InboxNotDeliverable);
        Assert.Single(harness.Inbox.Calls);
        Assert.Empty(harness.Credits.ChargeKeys);
        Assert.Empty(harness.Notifications.Requests);
        Assert.Equal(AlertDeliveryStatus.NotDelivered, harness.Deliveries.Single().Status);
    }

    [Fact]
    public async Task ADeliveryChargedButNeverTelegrammed_IsCompletedWithoutARecharge()
    {
        var harness = new Harness(inAppEnabled: true);
        var evaluation = BigEvaluation();
        harness.Evaluations.Seed(evaluation);
        harness.Audience.Members.Add(Member(scope: MonthlyActivityAlertScope.AllCompanies, followed: 0));
        var half = new AlertDelivery(
            Guid.NewGuid(), Actor, evaluation.Id, Company, PeriodEnd, MonthlyActivityAlertRunner.FirstMessageReason,
            MonthlyActivitySignalLevel.Big, 5, Month, AlertDeliveryStatus.Charged, null, DateTimeOffset.UtcNow);
        harness.Deliveries.Seed(half);

        var result = await harness.Runner.RunAsync(default);

        Assert.Equal(0, result.InboxWritten);
        Assert.Empty(harness.Inbox.Calls);
        Assert.Empty(harness.Credits.ChargeKeys);
        var telegram = Assert.Single(harness.Notifications.Requests);
        Assert.Equal(MonthlyActivityAlertEventTypes.Alert, telegram.EventType);
        Assert.NotNull(harness.Deliveries.Single().NotificationIntentId);
        Assert.Equal(AlertDeliveryStatus.Charged, harness.Deliveries.Single().Status);
    }

    // ── Fixtures ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Bug133_SuppressedEvaluation_IsNeverAnnouncedOrCharged()
    {
        var harness = new Harness(inAppEnabled: true);
        var published = DateTimeOffset.UtcNow.AddDays(-9);
        harness.Evaluations.Seed(BigEvaluation() with
        {
            Timeliness = new ReportTimeliness(new CodalReportPublication(1646908, published, false), 216, ReportDeliveryClass.Suppressed)
        });
        harness.Audience.Members.Add(Member(scope: MonthlyActivityAlertScope.AllCompanies, followed: 0));

        var result = await harness.Runner.RunAsync(default);

        Assert.Equal(0, result.InboxWritten);
        Assert.Empty(harness.Inbox.Calls);
        Assert.Empty(harness.Credits.ChargeKeys);
        Assert.Empty(harness.Notifications.Requests);
        Assert.Equal(0, harness.Deliveries.Count);
    }

    [Fact]
    public async Task Bug133_LateEvaluation_IsAnnouncedWithTheLateLine()
    {
        var harness = new Harness(inAppEnabled: true);
        // 1405/09/07 18:10 Tehran.
        var published = new DateTimeOffset(2026, 11, 28, 14, 40, 58, TimeSpan.Zero);
        harness.Evaluations.Seed(BigEvaluation() with
        {
            Timeliness = new ReportTimeliness(new CodalReportPublication(1646908, published, false), 48, ReportDeliveryClass.Late)
        });
        harness.Audience.Members.Add(Member(scope: MonthlyActivityAlertScope.AllCompanies, followed: 0));

        await harness.Runner.RunAsync(default);

        var call = Assert.Single(harness.Inbox.Calls);
        Assert.Contains("این گزارش ۱۴۰۵/۰۹/۰۷ در کدال منتشر شده و با تأخیر به دست ما رسیده است.", call.Text);
        Assert.Single(harness.Credits.ChargeKeys);
    }

    private static StoredMonthlyActivityEvaluation BigEvaluation() => new(
        Guid.NewGuid(), "NoavaranCurrentApi", Company, "نماد۱", "شرکت یک", PeriodEnd, Month,
        Guid.NewGuid().ToString("N"), MonthlyActivityEvaluationOrigin.Live,
        new CompanyMonthMeasure(MonthlyActivityEvaluationStatus.Evaluated, 2500m, 1000m, 12, 2.5m),
        new MarketMedian(1m, MarketMedianSource.SameMonth),
        [new MonthlyActivitySignal(
            MonthlyActivitySignalKind.CompanySalesAmount, MonthlyActivitySignalLevel.Big,
            MonthlyActivitySignalDirection.Rise, null, null, null, 2.5m, null, null)],
        DateTimeOffset.UtcNow);

    private static AlertAudienceMember Member(MonthlyActivityAlertScope scope, int followed) =>
        new(
            MonthlyActivityAlertSubscription.Restore(
                Tenant, UserId, "User", true, scope, MonthlyActivityAlertMode.BigMoves,
                MonthlyActivityAlertSubscription.DefaultCap(scope), null, false, 1),
            followed);

    private sealed class Harness
    {
        public readonly FakeReader Reports = new();
        public readonly FakeEvaluations Evaluations = new();
        public readonly FakeAudience Audience = new();
        public readonly FakeSubscriptions Subscriptions = new();
        public readonly FakeDeliveries Deliveries = new();
        public readonly FakeCredits Credits = new();
        public readonly FakeNotifications Notifications = new();
        public readonly FakeInbox Inbox = new();
        public readonly FakeMutes Mutes = new();
        public readonly MonthlyActivityAlertRunner Runner;

        public Harness(bool inAppEnabled)
        {
            var options = new MonthlyActivityAlertOptions { Enabled = true, DeliveryEnabled = true, InAppEnabled = inAppEnabled };
            Runner = new MonthlyActivityAlertRunner(
                Reports, Evaluations, Audience, Subscriptions, Deliveries, Credits, Notifications,
                options, new FixedTime(new DateTimeOffset(2026, 10, 10, 8, 0, 0, TimeSpan.Zero)), Inbox, Mutes);
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // ── Fakes ────────────────────────────────────────────────────────────────

    private sealed class FakeReader : IMonthlyActivityReportReader
    {
        public Task<IReadOnlyList<UnevaluatedMonthlyReport>> GetNewReportsAsync(DateTimeOffset sinceUtc, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<UnevaluatedMonthlyReport>>([]);
        public Task<IReadOnlyList<UnevaluatedMonthlyReport>> GetUnevaluatedReportsOfMonthAsync(ReportMonth month, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<UnevaluatedMonthlyReport>>([]);
        public Task<CompanyReportFigures> GetFiguresAsync(UnevaluatedMonthlyReport report, CancellationToken ct) =>
            throw new NotSupportedException("No report is read in these tests; evaluations are seeded directly.");
        public Task<CodalReportPublication?> GetPublicationAsync(UnevaluatedMonthlyReport report, CancellationToken ct) =>
            Task.FromResult<CodalReportPublication?>(null);
    }

    /// <summary>Always re-offers every seeded evaluation: the worst case for the delivery-level idempotency.</summary>
    private sealed class FakeEvaluations : IMonthlyActivityEvaluationStore
    {
        private readonly List<StoredMonthlyActivityEvaluation> _awaiting = [];
        public void Seed(StoredMonthlyActivityEvaluation evaluation) => _awaiting.Add(evaluation);

        public Task<bool> TryAddAsync(StoredMonthlyActivityEvaluation evaluation, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<decimal>> GetRatiosAsync(ReportMonth month, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<decimal>>([]);
        public Task<IReadOnlyList<StoredMonthlyActivityEvaluation>> GetAwaitingFanOutAsync(int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<StoredMonthlyActivityEvaluation>>(_awaiting.Take(take).ToArray());
        public Task MarkFanOutCompletedAsync(Guid evaluationId, DateTimeOffset completedAtUtc, CancellationToken ct) =>
            Task.CompletedTask;
        public Task<StoredMonthlyActivityEvaluation?> GetPreviousRevisionAsync(StoredMonthlyActivityEvaluation evaluation, CancellationToken ct) =>
            Task.FromResult<StoredMonthlyActivityEvaluation?>(null);
        public Task<AlertVolumeEstimate> EstimateVolumeAsync(
            IReadOnlyCollection<string>? externalCompanyIds, int months, int minimumReportsPerMonth, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class FakeAudience : IMonthlyActivityAlertAudienceReader
    {
        public readonly List<AlertAudienceMember> Members = [];

        public Task<IReadOnlyList<AlertAudienceMember>> GetAudienceAsync(
            string externalCompanyId, Guid? afterActorId, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AlertAudienceMember>>(afterActorId is null ? Members.Take(take).ToArray() : []);

        public Task<AlertActorContext> GetActorContextAsync(AlertActor actor, CancellationToken ct) =>
            throw new NotSupportedException("Only the settings screen asks for this.");
    }

    private sealed class FakeSubscriptions : IMonthlyActivityAlertSubscriptionRepository
    {
        public Task<MonthlyActivityAlertSubscription?> FindAsync(AlertActor actor, CancellationToken ct) =>
            Task.FromResult<MonthlyActivityAlertSubscription?>(
                MonthlyActivityAlertSubscription.Restore(
                    actor.TenantId, actor.ActorId, actor.ActorType, true, MonthlyActivityAlertScope.AllCompanies,
                    MonthlyActivityAlertMode.BigMoves, 150, null, false, 1));

        public Task<bool> SaveAsync(MonthlyActivityAlertSubscription subscription, int expectedVersion, CancellationToken ct) =>
            Task.FromResult(true);
    }

    private sealed class FakeDeliveries : IMonthlyActivityAlertDeliveryStore, IEnumerable<AlertDelivery>
    {
        private readonly Dictionary<Guid, AlertDelivery> _byId = [];

        public void Seed(AlertDelivery delivery) => _byId[delivery.Id] = delivery;
        public AlertDelivery Single() => Assert.Single(_byId.Values);
        public int Count => _byId.Count;

        public Task<AlertDelivery?> FindAsync(
            AlertActor actor, string externalCompanyId, DateOnly periodEnd, string reason, CancellationToken ct) =>
            Task.FromResult(_byId.Values.SingleOrDefault(row =>
                row.Actor.ActorId == actor.ActorId && row.ExternalCompanyId == externalCompanyId
                && row.PeriodEnd == periodEnd && row.Reason == reason));

        public Task<AlertDelivery> GetOrCreateAsync(AlertDelivery candidate, CancellationToken ct)
        {
            var existing = _byId.Values.SingleOrDefault(row =>
                row.Actor.ActorId == candidate.Actor.ActorId && row.ExternalCompanyId == candidate.ExternalCompanyId
                && row.PeriodEnd == candidate.PeriodEnd && row.Reason == candidate.Reason);
            if (existing is not null) return Task.FromResult(existing);
            _byId[candidate.Id] = candidate;
            return Task.FromResult(candidate);
        }

        public Task AttachIntentAsync(Guid deliveryId, Guid notificationIntentId, CancellationToken ct)
        {
            if (_byId.TryGetValue(deliveryId, out var row) && row.NotificationIntentId is null)
                _byId[deliveryId] = row with { NotificationIntentId = notificationIntentId };
            return Task.CompletedTask;
        }

        public Task<int> SumSpentAsync(AlertActor actor, ReportMonth spendingMonth, CancellationToken ct) =>
            Task.FromResult(_byId.Values.Where(row =>
                    row.Actor.ActorId == actor.ActorId && row.SpendingMonth == spendingMonth
                    && row.Status is AlertDeliveryStatus.Pending or AlertDeliveryStatus.Charged)
                .Sum(row => row.Credits));

        public Task<IReadOnlyList<UnsettledAlertDelivery>> GetUnsettledAsync(int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<UnsettledAlertDelivery>>([]);

        public Task SettleAsync(Guid deliveryId, AlertDeliveryStatus status, DateTimeOffset settledAtUtc, CancellationToken ct)
        {
            if (_byId.TryGetValue(deliveryId, out var row) && row.Status == AlertDeliveryStatus.Pending)
                _byId[deliveryId] = row with { Status = status };
            return Task.CompletedTask;
        }

        public IEnumerator<AlertDelivery> GetEnumerator() => _byId.Values.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class FakeCredits : IAlertCreditGateway
    {
        public bool CanAfford = true;
        public AlertChargeResult ChargeResult = AlertChargeResult.Charged;
        public readonly List<string> ChargeKeys = [];

        public Task<bool> CanAffordAsync(AlertActor actor, int credits, CancellationToken ct) => Task.FromResult(CanAfford);

        public Task<AlertChargeResult> ChargeAsync(AlertActor actor, int credits, string idempotencyKey, CancellationToken ct)
        {
            ChargeKeys.Add(idempotencyKey);
            return Task.FromResult(ChargeResult);
        }
    }

    private sealed class FakeNotifications : INotificationIntentPublisher
    {
        public readonly List<NotificationIntentRequest> Requests = [];

        public Task<NotificationIntentDto> EnqueueAsync(NotificationIntentRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(new NotificationIntentDto(
                Guid.NewGuid(), request.Actor, request.Channel, request.EventType, request.EntityKey,
                request.DeduplicationKey, request.Severity, NotificationIntentState.Pending, DateTimeOffset.UtcNow,
                request.NotBeforeUtc, request.ExpiresAtUtc));
        }
    }

    private sealed class FakeInbox : IAlertInboxPublisher
    {
        public AlertInboxResult Result = AlertInboxResult.Written;
        public readonly List<(AlertActor Recipient, string Text, Guid Key)> Calls = [];

        public Task<AlertInboxResult> PublishAsync(AlertActor recipient, string text, Guid idempotencyKey, CancellationToken ct)
        {
            Calls.Add((recipient, text, idempotencyKey));
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeMutes : IAlertMuteReader
    {
        public readonly HashSet<string> Muted = [];
        public int Calls;

        public Task<bool> IsMutedAsync(AlertActor actor, string externalCompanyId, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(Muted.Contains(externalCompanyId));
        }
    }
}
