using System.Text.Json;
using FinancialCopilot.Application.FinancialData.CodalAlerts;
using FinancialCopilot.Application.FinancialData.Insights;
using FinancialCopilot.Application.Notifications;
using FinancialCopilot.Domain.Financial.CodalAlerts;
using FinancialCopilot.Domain.Financial.Insights;
using FinancialCopilot.Domain.Notifications;
using FinancialCopilot.Infrastructure.Financial.CodalAlerts;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Insights;
using FinancialCopilot.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-121: a matched Codal announcement reached Telegram as the generic English payload dump (ids, correlation id,
/// evidence key), and one Codal publication (فاذر, audited 6-month 1405/06/31: three statements × separate and
/// consolidated) queued six alerts, five of them stopped only by the cooldown.
/// </summary>
public sealed class CodalAnnouncementAlert121Tests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-07T08:44:21Z");
    private const string Provider = "NoavaranCurrentApi";
    private const string CompanyId = "290";
    private static readonly DateOnly PeriodEnd = new(2026, 9, 22);
    private static readonly DateOnly PublishedAt = new(2026, 12, 6);

    [Fact]
    public void Statement_card_is_persian_and_carries_no_identifiers()
    {
        var text = CodalAnnouncementAlertText.Compose(new CodalAnnouncementAlertFacts(
            "فاذر", "FinancialStatement", PeriodEnd, "SixMonths", true, PublishedAt));

        Assert.Equal(
            """
            📄 فاذر — صورت‌های مالی جدید در کدال
            صورت‌های مالی ۶ ماهه منتهی به ۱۴۰۵/۰۶/۳۱ (حسابرسی‌شده)
            تاریخ انتشار: ۱۴۰۵/۰۹/۱۵
            این پیام فقط اطلاع‌رسانی بر پایه‌ی اطلاعیه‌ی کدال است و توصیه‌ی خرید یا فروش نیست.
            """.ReplaceLineEndings(), text!.ReplaceLineEndings());
    }

    [Fact]
    public void Monthly_card_names_the_jalali_month()
    {
        var text = CodalAnnouncementAlertText.Compose(new CodalAnnouncementAlertFacts(
            "فاذر", "MonthlyActivity", new DateOnly(2026, 11, 21), null, null, null));

        Assert.Contains("📄 فاذر — گزارش فعالیت ماهانه در کدال", text);
        Assert.Contains("گزارش فعالیت ماهانه‌ی آبان ۱۴۰۵ منتشر شد.", text);
        Assert.DoesNotContain("تاریخ انتشار", text);
    }

    [Fact]
    public void Renderer_reads_a_payload_queued_before_the_fix()
    {
        // The exact shape of the payload delivered on 2026-12-07 (no periodType, isAudited or publishedOn).
        var payload = JsonSerializer.Serialize(new
        {
            insightEventId = Guid.NewGuid(),
            subscriptionId = Guid.NewGuid(),
            externalCompanyId = CompanyId,
            symbol = "فاذر",
            announcementType = "FinancialStatement",
            title = "Codal announcement matched for فاذر",
            sourceProvider = Provider,
            sourceEntityId = "556045",
            sourcePeriod = "2026-09-22",
            correlationId = Guid.NewGuid().ToString()
        });

        var text = new CodalAnnouncementTextRenderer().Render("CodalAnnouncementMatched", "290:556045:2026-09-22", payload);

        Assert.NotNull(text);
        Assert.Contains("صورت‌های مالی دوره‌ی منتهی به ۱۴۰۵/۰۶/۳۱", text);
        AssertNoInternals(text!);
    }

    [Fact]
    public async Task One_publication_with_six_statement_rows_queues_one_persian_alert()
    {
        await using var db = CreateDb();
        foreach (var (id, type) in SixStatements) AddStatement(db, id, type);
        var subscriptionId = AddSubscription(db);
        db.SaveChanges();

        var feed = await RunAsync(db);

        Assert.Equal(6, feed.Count(item => item.InsightType == InsightType.CodalAnnouncementMatched));
        var intent = Assert.Single(db.NotificationIntents);
        Assert.Equal($"codal-alert:v2:{subscriptionId}:FinancialStatement:{Provider}:290:2026-09-22:SixMonths:audited:2026-12-06:raw",
            intent.DeduplicationKey);
        var text = new CodalAnnouncementTextRenderer().Render(intent.EventType, intent.EntityKey, intent.PayloadJson);
        Assert.Contains("صورت‌های مالی ۶ ماهه منتهی به ۱۴۰۵/۰۶/۳۱ (حسابرسی‌شده)", text);
        Assert.Contains("تاریخ انتشار: ۱۴۰۵/۰۹/۱۵", text);
        AssertNoInternals(text!);

        // A later sync adding nothing new, and a re-run, do not alert again.
        await RunAsync(db);
        Assert.Single(db.NotificationIntents);
    }

    [Fact]
    public async Task Publication_already_alerted_before_the_fix_is_not_alerted_again()
    {
        await using var db = CreateDb();
        foreach (var (id, type) in SixStatements) AddStatement(db, id, type);
        var subscriptionId = AddSubscription(db);
        db.SaveChanges();
        await new EfCoreNotificationIntentPublisher(db, new FixedTimeProvider(Now)).EnqueueAsync(
            new NotificationIntentRequest(
                new NotificationActor(Guid.NewGuid(), Guid.NewGuid(), "User"), NotificationChannel.Telegram,
                "CodalAnnouncementMatched", "290:556045:2026-09-22",
                $"codal-alert:v1:{subscriptionId}:FinancialStatement:{Provider}:556045:2026-09-22:raw",
                InsightSeverity.Important, "{}", Now, Now.AddDays(30), "legacy"),
            CancellationToken.None);

        await RunAsync(db);

        Assert.Single(db.NotificationIntents);
    }

    [Fact]
    public async Task Generic_fallback_never_prints_internal_keys()
    {
        await using var db = CreateDb();
        var clock = new FixedTimeProvider(Now);
        await new EfCoreNotificationIntentPublisher(db, clock).EnqueueAsync(
            new NotificationIntentRequest(
                new NotificationActor(Guid.NewGuid(), Guid.NewGuid(), "User"), NotificationChannel.Telegram,
                "SomethingWithoutRenderer", "290:556045:2026-09-22", "dedup-generic", InsightSeverity.Important,
                JsonSerializer.Serialize(new
                {
                    symbol = "فاذر",
                    insightEventId = Guid.NewGuid(),
                    subscriptionId = Guid.NewGuid(),
                    sourceEntityId = "556045",
                    correlationId = "corr",
                    insightDeduplicationKey = "dedup",
                    evidence = "x",
                    checksum = "abc"
                }),
                Now, Now.AddDays(1), "corr", EvidenceReference: "CodalAnnouncementMatched:290:NOAVARANCURRENTAPI"),
            CancellationToken.None);
        var transport = new CapturingTransport();
        var dispatcher = new NotificationDispatcher(db, new AllowEntitlement(), new Recipient(), transport,
            Options.Create(new NotificationDispatcherOptions
            {
                BatchSize = 10, LeaseSeconds = 90, MaximumAttempts = 3, InitialBackoffSeconds = 1,
                MaximumBackoffSeconds = 30, DigestMaximumItems = 25, MessagePartLength = 3800,
                TransportErrorRetentionDays = 30, DeliveryAuditRetentionDays = 730
            }), clock, NullLogger<NotificationDispatcher>.Instance);

        await dispatcher.DispatchDueAsync(10, CancellationToken.None);

        var text = Assert.Single(transport.Texts);
        Assert.Contains("symbol: فاذر", text);
        Assert.DoesNotContain("556045", text);
        Assert.DoesNotContain("Evidence:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("NOAVARANCURRENTAPI", text, StringComparison.Ordinal);
        AssertNoInternals(text);
    }

    private static readonly (string Id, string Type)[] SixStatements =
    [
        ("556045", "IncomeStatement"), ("556046", "IncomeStatement"),
        ("411658", "BalanceSheet"), ("411659", "BalanceSheet"),
        ("306930", "CashFlow"), ("306931", "CashFlow")
    ];

    private static void AssertNoInternals(string text)
    {
        foreach (var word in new[] { "correlationId", "insightEventId", "subscriptionId", "sourceEntityId", "NoavaranCurrentApi", "Severity: Important —" })
        {
            Assert.DoesNotContain(word, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static async Task<IReadOnlyList<InsightFeedItem>> RunAsync(FinancialIngestionDbContext db)
    {
        var clock = new FixedTimeProvider(Now);
        var scoring = new DeterministicInsightScoringService();
        var policy = new InsightDeduplicationPolicy();
        IInsightDetector[] detectors =
        [
            new SubscribedCodalAnnouncementDetector(
                db, scoring, policy,
                new EfCoreCodalAlertSubscriptionRepository(db),
                new EfCoreNotificationIntentPublisher(db, clock))
        ];
        var repository = new InsightEventRepository(db, clock);
        await new GenerateMarketInsightsUseCase(detectors, repository, clock, NullLogger<GenerateMarketInsightsUseCase>.Instance)
            .ExecuteAsync(new GenerateMarketInsightsRequest(LookbackDays: 7));
        db.ChangeTracker.Clear();
        return (await repository.QueryAsync(new InsightFeedQuery(Take: 100))).Items;
    }

    private static void AddStatement(FinancialIngestionDbContext db, string id, string type) =>
        db.FinancialStatements.Add(new NormalizedFinancialStatementRow
        {
            Id = Guid.NewGuid(),
            ProviderName = Provider,
            ExternalCompanyId = CompanyId,
            ExternalStatementId = id,
            StatementType = type,
            PeriodType = "SixMonths",
            PeriodStart = new DateOnly(2026, 3, 21),
            PeriodEnd = PeriodEnd,
            SourcePayloadChecksum = id,
            LastSynchronizedAt = Now.AddMinutes(-1),
            PublishedAt = PublishedAt,
            IsAudited = true
        });

    private static Guid AddSubscription(FinancialIngestionDbContext db)
    {
        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, ExternalCompanyId = CompanyId,
            Name = "صنایع آذر آب", CompanySymbol = "فاذر", Ticker = "فاذر", LastSynchronizedAt = Now
        });
        var id = Guid.NewGuid();
        db.CodalAlertSubscriptions.Add(new CodalAlertSubscriptionRow
        {
            Id = id,
            TenantId = Guid.NewGuid(),
            ActorId = Guid.NewGuid(),
            ActorType = "User",
            ExternalCompanyId = CompanyId,
            AnnouncementTypesJson = """["FinancialStatement"]""",
            MinimumImportance = CodalAnnouncementImportance.Notice.ToString(),
            RawAlertEnabled = true,
            AiSummaryEnabled = false,
            State = CodalAlertSubscriptionState.Active.ToString(),
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now
        });
        return id;
    }

    private static FinancialIngestionDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<FinancialIngestionDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class AllowEntitlement : INotificationEntitlementPolicy
    {
        public Task ValidateManageAsync(Application.Authentication.CurrentActor actor, CancellationToken cancellationToken) =>
            Task.CompletedTask;
        public Task<bool> CanDeliverAsync(NotificationActor actor, CancellationToken cancellationToken) =>
            Task.FromResult(true);
    }

    private sealed class Recipient : INotificationRecipientResolver
    {
        public Task<IReadOnlyList<MessengerNotificationRecipient>> ResolveAsync(NotificationActor actor, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MessengerNotificationRecipient>>([new MessengerNotificationRecipient(FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform.Telegram, 123456)]);
    }

    private sealed class CapturingTransport : ITelegramNotificationTransport
    {
        public List<string> Texts { get; } = [];

        public Task<NotificationTransportResult> SendAsync(
            FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform platform, long chatId, string text, string deliveryPartIdempotencyKey, CancellationToken cancellationToken)
        {
            Texts.Add(text);
            return Task.FromResult(new NotificationTransportResult(NotificationTransportOutcome.Delivered, "m1", null, null));
        }
    }
}
