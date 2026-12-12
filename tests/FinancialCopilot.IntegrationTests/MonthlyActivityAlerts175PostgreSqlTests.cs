using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.Notifications;
using FinancialCopilot.Domain.Financial.Insights;
using FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;
using FinancialCopilot.Domain.Notifications;
using FinancialCopilot.Infrastructure.Financial.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts;
using FinancialCopilot.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 175, slice 1: reports → evaluations and signals → one message per subscriber → charge on delivery,
/// on the real tables. Billing and Telegram are replaced: the charge by a counting gateway, the delivery by
/// setting the queued intent's status.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class MonthlyActivityAlerts175PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private const string Provider = ProviderSources.NoavaranCurrentApiName;
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.NewGuid();
    private const int Year = 1405;
    private const byte Month = 7;

    [SkippableFact]
    public async Task ReportsAreEvaluatedOnce_SubscribersGetOneMessage_AndAreChargedOnDelivery()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        SeedMarket(db);
        // «big»: sales amount 2.5x. «important»: 1.6x. «quiet»: unchanged.
        SeedCompany(db, "big", currentAmount: 2500m);
        SeedCompany(db, "important", currentAmount: 1600m);
        SeedCompany(db, "quiet", currentAmount: 1000m);
        var followsBig = Subscribe(db, MonthlyActivityAlertScope.FollowedSymbols, MonthlyActivityAlertMode.BigMoves, "big", "quiet");
        var followsImportantBigOnly = Subscribe(db, MonthlyActivityAlertScope.FollowedSymbols, MonthlyActivityAlertMode.BigMoves, "important");
        var everything = Subscribe(db, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.AllImportantChanges);
        var followsElevenAll = Subscribe(
            db, MonthlyActivityAlertScope.FollowedSymbols, MonthlyActivityAlertMode.AllImportantChanges,
            ["important", .. Enumerable.Range(0, 10).Select(index => $"market-{index:00}")]);
        var disabled = Subscribe(db, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.AllImportantChanges, enabled: false);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var credits = new CountingCredits();

        var first = await Runner(db, credits).RunAsync(default);
        var second = await Runner(db, credits).RunAsync(default);

        // 40 market companies and the three above, each evaluated once; the month before is backfilled once.
        Assert.Equal(43, first.ReportsEvaluated);
        Assert.Equal(43, first.ReportsBackfilled);
        Assert.Equal(2, first.ReportsWithSignals);
        Assert.Equal(2, first.EvaluationsFannedOut);
        Assert.Equal(4, first.MessagesQueued);
        Assert.Equal(new MonthlyActivityRunResult(0, 0, 0, 0, 0, 0, 0, 0, 0, 0), second);

        var evaluations = await db.MonthlyActivityEvaluations.AsNoTracking().Include(row => row.Signals).ToListAsync();
        Assert.Equal(86, evaluations.Count);
        var big = evaluations.Single(row => row.ExternalCompanyId == "big" && row.Origin == "Live");
        // «big» is among the first reports of the month, so it is measured against last month's median (OQ-256);
        // the last market company has more than thirty reports of its own month before it.
        Assert.Equal((2, "PreviousMonth", 12), (big.HighestLevel, big.MarketMedianSource, big.EarlierMonths));
        Assert.Equal("SameMonth", evaluations.Single(row => row.ExternalCompanyId == "market-39" && row.Origin == "Live").MarketMedianSource);
        Assert.Equal(1m, big.MarketMedian);
        Assert.Equal(2.5m, big.RatioToAverage);
        Assert.Equal("CompanySalesAmount", Assert.Single(big.Signals).Kind);
        Assert.All(evaluations.Where(row => row.Origin == "Backfill"), row => Assert.NotNull(row.FanOutCompletedAtUtc));

        var deliveries = await db.MonthlyActivityAlertDeliveries.AsNoTracking().ToListAsync();
        Assert.Equal(
            [(everything, "big", 5), (everything, "important", 5), (followsBig, "big", 1), (followsElevenAll, "important", 2)],
            deliveries.Select(row => (row.ActorId, row.ExternalCompanyId, row.Credits))
                .OrderBy(row => row.ActorId == everything ? 0 : 1).ThenBy(row => row.ExternalCompanyId).ThenBy(row => row.Credits));
        Assert.DoesNotContain(deliveries, row => row.ActorId == followsImportantBigOnly || row.ActorId == disabled);

        var intents = await db.NotificationIntents.AsNoTracking().ToListAsync();
        Assert.Equal(4, intents.Count);
        var message = intents.Single(row => row.ActorId == followsBig);
        Assert.Equal((MonthlyActivityAlertEventTypes.Alert, "big", "Important"), (message.EventType, message.EntityKey, message.Severity));
        var text = new MonthlyActivityAlertTextRenderer().Render(message.EventType, message.EntityKey, message.PayloadJson);
        Assert.Contains("نماد big — گزارش تولید و فروش مهر ۱۴۰۵", text);
        Assert.Contains("مبلغ فروش شرکت: ۲٫۵ برابر میانگین ۱۲ ماهه (میانه‌ی بازار در ماه قبل: ۱ برابر)", text);
        Assert.Contains(MonthlyActivityAlertMessageComposer.Disclaimer, text);

        // Nothing is charged before delivery. One message is delivered, one suppressed, two still wait.
        Assert.Empty(credits.Charges);
        await SetIntentStatusAsync(db, followsBig, "Delivered");
        await SetIntentStatusAsync(db, followsElevenAll, "Suppressed");
        var settled = await Runner(db, credits).RunAsync(default);
        var again = await Runner(db, credits).RunAsync(default);

        Assert.Equal((1, 1, 0), (settled.Charged, settled.NotDelivered, settled.Unpaid));
        Assert.Equal((0, 0), (again.Charged, again.NotDelivered));
        Assert.Equal([(followsBig, 1)], credits.Charges.Select(charge => (charge.Actor.ActorId, charge.Credits)));
        var statuses = await db.MonthlyActivityAlertDeliveries.AsNoTracking()
            .ToDictionaryAsync(row => (row.ActorId, row.ExternalCompanyId), row => row.Status);
        Assert.Equal("Charged", statuses[(followsBig, "big")]);
        Assert.Equal("NotDelivered", statuses[(followsElevenAll, "important")]);
        Assert.Equal("Pending", statuses[(everything, "big")]);
    }

    [SkippableFact]
    public async Task Bug133_TheCodalLetterDecidesLateness_TooLateIsNotAnnounced()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        SeedMarket(db);
        // Each current report is received at Now - 1 h.
        SeedCompany(db, "ontime", currentAmount: 2500m);
        SeedCompany(db, "late", currentAmount: 2600m);
        SeedCompany(db, "toolate", currentAmount: 2700m);
        SeedCompany(db, "unknown", currentAmount: 2800m);
        var received = Now.AddHours(-1);
        AddLetter(db, 101, "ontime", received.AddHours(-2), correction: false);
        AddLetter(db, 102, "late", received.AddDays(-3), correction: true);
        AddLetter(db, 103, "toolate", received.AddDays(-9), correction: false);
        // A letter published after the report was received belongs to a later revision: ignored.
        AddLetter(db, 104, "unknown", received.AddMinutes(10), correction: true);
        var everything = Subscribe(db, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await Runner(db, new CountingCredits()).RunAsync(default);

        var live = await db.MonthlyActivityEvaluations.AsNoTracking()
            .Where(row => row.Origin == "Live" && row.HighestLevel > 0)
            .ToDictionaryAsync(row => row.ExternalCompanyId);
        Assert.Equal(("Normal", 2, 101L, false), (live["ontime"].Delivery, live["ontime"].LateHours!.Value, live["ontime"].CodalTracingNo!.Value, live["ontime"].BasedOnCorrection));
        Assert.Equal(("Late", 72, true), (live["late"].Delivery, live["late"].LateHours!.Value, live["late"].BasedOnCorrection));
        Assert.Equal(("Suppressed", 216), (live["toolate"].Delivery, live["toolate"].LateHours!.Value));
        Assert.NotNull(live["toolate"].FanOutCompletedAtUtc);
        Assert.Equal(("Normal", (long?)null), (live["unknown"].Delivery, live["unknown"].CodalTracingNo));

        var deliveries = await db.MonthlyActivityAlertDeliveries.AsNoTracking().Where(row => row.ActorId == everything).ToListAsync();
        Assert.Equal(["late", "ontime", "unknown"], deliveries.Select(row => row.ExternalCompanyId).Order());
        var intents = await db.NotificationIntents.AsNoTracking().Where(row => row.ActorId == everything).ToListAsync();
        var renderer = new MonthlyActivityAlertTextRenderer();
        var lateText = renderer.Render(MonthlyActivityAlertEventTypes.Alert, "late",
            intents.Single(row => row.EntityKey == "late").PayloadJson);
        Assert.Contains("با تأخیر به دست ما رسیده است", lateText);
        Assert.Contains("بر پایه‌ی اصلاحیه‌ی گزارش این ماه", lateText);
        var onTimeText = renderer.Render(MonthlyActivityAlertEventTypes.Alert, "ontime",
            intents.Single(row => row.EntityKey == "ontime").PayloadJson);
        Assert.DoesNotContain("با تأخیر", onTimeText);
    }

    private static void AddLetter(FinancialIngestionDbContext db, long tracingNo, string company, DateTimeOffset published, bool correction) =>
        db.MonthlyReportPublications.Add(new MonthlyReportPublicationRow
        {
            Id = Guid.NewGuid(), CodalTracingNo = tracingNo, Symbol = $"نماد {company}", CompanyName = $"شرکت {company}",
            ExternalCompanyId = company, JalaliYear = Year, JalaliMonth = Month, IsCorrection = correction,
            PublishedAtUtc = published, Status = "Stored", CreatedAtUtc = Now, UpdatedAtUtc = Now
        });

    [SkippableFact]
    public async Task TheSpendingCapStopsMessages_WithOneFreeNoticeAMonth()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        SeedMarket(db);
        SeedCompany(db, "a", currentAmount: 2500m);
        SeedCompany(db, "b", currentAmount: 2600m);
        SeedCompany(db, "c", currentAmount: 2700m);
        // All companies cost 5 credits a message; a cap of 7 allows exactly one.
        var actor = Subscribe(db, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves, cap: 7);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var result = await Runner(db, new CountingCredits()).RunAsync(default);

        Assert.Equal((1, 2), (result.MessagesQueued, result.CapStops));
        Assert.Single(await db.MonthlyActivityAlertDeliveries.AsNoTracking().ToListAsync());
        var intents = await db.NotificationIntents.AsNoTracking().Where(row => row.ActorId == actor).ToListAsync();
        Assert.Single(intents, row => row.EventType == MonthlyActivityAlertEventTypes.Alert);
        var notice = Assert.Single(intents, row => row.EventType == MonthlyActivityAlertEventTypes.CapReached);
        Assert.Contains("۷ اعتبار", new MonthlyActivityAlertTextRenderer().Render(notice.EventType, notice.EntityKey, notice.PayloadJson));
    }

    [SkippableFact]
    public async Task WithoutCredits_NoMessageIsPrepared_AndTheNoticeIsSentOnceUntilACharge()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        SeedMarket(db);
        SeedCompany(db, "a", currentAmount: 2500m);
        SeedCompany(db, "b", currentAmount: 2600m);
        var actor = Subscribe(db, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var result = await Runner(db, new CountingCredits { CanAfford = false }).RunAsync(default);

        Assert.Equal((0, 2), (result.MessagesQueued, result.NoCreditStops));
        Assert.Empty(await db.MonthlyActivityAlertDeliveries.AsNoTracking().ToListAsync());
        var notice = Assert.Single(await db.NotificationIntents.AsNoTracking().Where(row => row.ActorId == actor).ToListAsync());
        Assert.Equal(MonthlyActivityAlertEventTypes.NoCredits, notice.EventType);
        Assert.True((await db.MonthlyActivityAlertSubscriptions.AsNoTracking().SingleAsync()).NoCreditNoticeSent);
    }

    [SkippableFact]
    public async Task ADeliveredMessageWithNoCreditsLeft_IsRecordedAsUnpaid_AndNotRetried()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        SeedMarket(db);
        SeedCompany(db, "a", currentAmount: 2500m);
        var actor = Subscribe(db, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var credits = new CountingCredits();
        await Runner(db, credits).RunAsync(default);
        await SetIntentStatusAsync(db, actor, "Delivered");

        credits.ChargeResult = AlertChargeResult.InsufficientCredits;
        var first = await Runner(db, credits).RunAsync(default);
        var second = await Runner(db, credits).RunAsync(default);

        Assert.Equal((1, 0), (first.Unpaid, second.Unpaid));
        Assert.Equal("Unpaid", (await db.MonthlyActivityAlertDeliveries.AsNoTracking().SingleAsync()).Status);
    }

    [SkippableFact]
    public async Task ACorrectionIsAnnouncedOnlyWhenItChangesTheResult()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        SeedMarket(db);
        var same = SeedCompany(db, "same", currentAmount: 1600m);
        var grows = SeedCompany(db, "grows", currentAmount: 1600m);
        var actor = Subscribe(db, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.AllImportantChanges);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var credits = new CountingCredits();
        await Runner(db, credits).RunAsync(default);

        // Both reports are corrected: one keeps its level, the other reaches the big level.
        await SupersedeAsync(db, same, "same", 1650m);
        await SupersedeAsync(db, grows, "grows", 2500m);
        var result = await Runner(db, credits, Now.AddHours(2)).RunAsync(default);

        // Only the correction that changes the result is announced; the other is closed without a message.
        Assert.Equal((2, 1, 1), (result.ReportsEvaluated, result.EvaluationsFannedOut, result.MessagesQueued));
        Assert.Empty(await db.MonthlyActivityEvaluations.AsNoTracking().Where(row => row.FanOutCompletedAtUtc == null).ToListAsync());
        var deliveries = await db.MonthlyActivityAlertDeliveries.AsNoTracking().Where(row => row.ActorId == actor).ToListAsync();
        Assert.Equal(3, deliveries.Count);
        var correction = Assert.Single(deliveries, row => row.Reason.StartsWith("correction:", StringComparison.Ordinal));
        Assert.Equal(("grows", 2), (correction.ExternalCompanyId, correction.Level));
        var intent = await db.NotificationIntents.AsNoTracking().SingleAsync(row => row.Id == correction.NotificationIntentId);
        Assert.Contains("اصلاحیه", new MonthlyActivityAlertTextRenderer().Render(intent.EventType, intent.EntityKey, intent.PayloadJson));
    }

    [SkippableFact]
    public async Task WithDeliveryOff_SignalsAreStoredAndNothingIsQueued_AndWithTheFeatureOffNothingHappens()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        SeedMarket(db);
        SeedCompany(db, "a", currentAmount: 2500m);
        Subscribe(db, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var off = await Runner(db, new CountingCredits(), enabled: false).RunAsync(default);
        Assert.Equal(0, off.ReportsEvaluated);
        Assert.Empty(await db.MonthlyActivityEvaluations.AsNoTracking().ToListAsync());

        var evaluationOnly = await Runner(db, new CountingCredits(), delivery: false).RunAsync(default);
        Assert.Equal((41, 1, 0), (evaluationOnly.ReportsEvaluated, evaluationOnly.ReportsWithSignals, evaluationOnly.MessagesQueued));
        Assert.Empty(await db.NotificationIntents.AsNoTracking().ToListAsync());
        Assert.Empty(await db.MonthlyActivityAlertDeliveries.AsNoTracking().ToListAsync());

        // Turning delivery on later announces what was stored.
        var later = await Runner(db, new CountingCredits()).RunAsync(default);
        Assert.Equal(1, later.MessagesQueued);
    }

    [SkippableFact]
    public async Task Settings_AreSavedWithAVersionCheck_AndCarryThePriceAndTheEstimate()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        SeedMarket(db);
        SeedCompany(db, "a", currentAmount: 2500m);
        SeedCompany(db, "b", currentAmount: 1600m);
        var actorId = Guid.NewGuid();
        Follow(db, actorId, "a", "b", "market-00");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await Runner(db, new CountingCredits(), delivery: false).RunAsync(default);
        var actor = new AlertActor(Tenant, actorId, "User");
        var settings = Settings(db);

        var initial = await settings.GetAsync(actor, default);
        Assert.Equal((false, 0, 3, 1, 30, true), (initial.Enabled, initial.Version, initial.FollowedCompanies, initial.CreditsPerMessage, initial.MonthlyCreditCap, initial.TelegramLinked));

        var saved = await settings.UpdateAsync(
            actor, new UpdateMonthlyActivityAlertSettings(true, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves, null, 0), default);
        var stale = await settings.UpdateAsync(
            actor, new UpdateMonthlyActivityAlertSettings(false, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves, null, 0), default);
        var invalid = await settings.UpdateAsync(
            actor, new UpdateMonthlyActivityAlertSettings(true, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves, 6000, 1), default);

        Assert.Equal(UpdateMonthlyActivityAlertOutcome.Saved, saved.Outcome);
        Assert.Equal((true, 1, 5, 150), (saved.Settings!.Enabled, saved.Settings.Version, saved.Settings.CreditsPerMessage, saved.Settings.MonthlyCreditCap));
        Assert.Equal(UpdateMonthlyActivityAlertOutcome.VersionConflict, stale.Outcome);
        Assert.Equal(UpdateMonthlyActivityAlertOutcome.Invalid, invalid.Outcome);

        // Two evaluated months (the live one and the backfilled one); only the live month has signals:
        // one big report and one important report, so 0.5 and 1 report a month at 5 credits each.
        var estimates = saved.Settings.Estimates.ToDictionary(item => item.Mode);
        Assert.Equal(2, saved.Settings.EstimateMonths);
        Assert.Equal((0.5m, 2.5m), (estimates[MonthlyActivityAlertMode.BigMoves].MessagesPerMonth, estimates[MonthlyActivityAlertMode.BigMoves].CreditsPerMonth));
        Assert.Equal((1m, 5m), (estimates[MonthlyActivityAlertMode.AllImportantChanges].MessagesPerMonth, estimates[MonthlyActivityAlertMode.AllImportantChanges].CreditsPerMonth));
    }

    [SkippableFact]
    public async Task TwoRunsAtTheSameTime_EvaluateQueueAndChargeEverythingOnce()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var seed = database.CreateContext();
        SeedMarket(seed);
        SeedCompany(seed, "a", currentAmount: 2500m);
        SeedCompany(seed, "b", currentAmount: 2600m);
        SeedCompany(seed, "c", currentAmount: 1600m);
        var everything = Subscribe(seed, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.AllImportantChanges, cap: 5000);
        var followsA = Subscribe(seed, MonthlyActivityAlertScope.FollowedSymbols, MonthlyActivityAlertMode.BigMoves, "a");
        // All companies at 5 credits with a cap of 7: one message, then the cap notice — which must not be doubled.
        var capped = Subscribe(seed, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves, cap: 7);
        await seed.SaveChangesAsync();
        var credits = new CountingCredits();

        // Two worker instances, each with its own connection, as after a deployment overlap.
        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        var passes = await Task.WhenAll(
            Task.Run(() => Runner(first, credits).RunAsync(default)),
            Task.Run(() => Runner(second, credits).RunAsync(default)));

        await using var verify = database.CreateContext();
        Assert.Equal(43, passes.Sum(pass => pass.ReportsEvaluated));
        Assert.Equal(43, passes.Sum(pass => pass.ReportsBackfilled));
        var evaluations = await verify.MonthlyActivityEvaluations.AsNoTracking().ToListAsync();
        Assert.Equal(86, evaluations.Count);
        Assert.Equal(86, evaluations.Select(row => (row.ExternalCompanyId, row.PeriodEnd)).Distinct().Count());
        Assert.DoesNotContain(evaluations, row => row.FanOutCompletedAtUtc == null);

        // «everything»: a, b, c. «followsA»: a. «capped»: one of the two big reports.
        var deliveries = await verify.MonthlyActivityAlertDeliveries.AsNoTracking().ToListAsync();
        Assert.Equal(5, deliveries.Count);
        Assert.Equal(3, deliveries.Count(row => row.ActorId == everything));
        Assert.Equal("a", Assert.Single(deliveries, row => row.ActorId == followsA).ExternalCompanyId);
        Assert.Single(deliveries, row => row.ActorId == capped);
        Assert.All(deliveries, row => Assert.NotNull(row.NotificationIntentId));

        var intents = await verify.NotificationIntents.AsNoTracking().ToListAsync();
        var alerts = intents.Where(row => row.EventType == MonthlyActivityAlertEventTypes.Alert).ToList();
        Assert.Equal(
            deliveries.Select(row => row.NotificationIntentId!.Value).Order(),
            alerts.Select(row => row.Id).Order());
        Assert.Single(intents, row => row.EventType == MonthlyActivityAlertEventTypes.CapReached && row.ActorId == capped);
        Assert.Equal(6, intents.Count);

        // Every message arrives; both instances settle at the same time.
        await verify.NotificationIntents.Where(row => row.EventType == MonthlyActivityAlertEventTypes.Alert)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, "Delivered"));
        await Task.WhenAll(
            Task.Run(() => Runner(first, credits).RunAsync(default)),
            Task.Run(() => Runner(second, credits).RunAsync(default)));

        Assert.Equal(
            deliveries.Select(row => $"monthly-activity-alert:{row.Id:N}").Order(StringComparer.Ordinal),
            credits.Charges.Select(charge => charge.Key).Order(StringComparer.Ordinal));
        Assert.Equal(3 * 5 + 1 + 5, credits.Charges.Sum(charge => charge.Credits));
        Assert.All(
            await verify.MonthlyActivityAlertDeliveries.AsNoTracking().ToListAsync(),
            row => Assert.Equal("Charged", row.Status));
    }

    [SkippableFact]
    public async Task AMessageAboutAMutedCompany_IsSuppressedByTheDispatcher_AndNeverCharged()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        SeedMarket(db);
        SeedCompany(db, "muted", currentAmount: 2500m);
        SeedCompany(db, "heard", currentAmount: 2600m);
        var actor = Subscribe(db, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves);
        var preferenceId = Guid.NewGuid();
        db.NotificationPreferences.Add(new NotificationPreferenceRow
        {
            Id = preferenceId, TenantId = Tenant, ActorId = actor, ActorType = "User", TimeZoneId = "UTC",
            DeliveryMode = nameof(NotificationDeliveryMode.Immediate), MinimumSeverity = nameof(InsightSeverity.Notice),
            DailyCap = 20, DigestTime = new TimeOnly(18, 0), CooldownMinutes = 0, Version = 1,
            ConcurrencyToken = Guid.NewGuid(), CreatedAtUtc = Now, UpdatedAtUtc = Now
        });
        // The mute is keyed by the external company id, which is the entity key of the alert.
        db.NotificationSymbolPreferences.Add(new NotificationSymbolPreferenceRow
        {
            Id = Guid.NewGuid(), PreferenceId = preferenceId, ExternalCompanyId = "muted", Muted = true
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var credits = new CountingCredits();

        var queued = await Runner(db, credits).RunAsync(default);
        db.ChangeTracker.Clear();
        var transport = new RecordingTransport();
        var dispatched = await Dispatcher(db, transport).DispatchDueAsync(100, default);
        db.ChangeTracker.Clear();
        var settled = await Runner(db, credits).RunAsync(default);

        // The message is prepared (the subscription does not know about mutes) and stopped at delivery.
        Assert.Equal(2, queued.MessagesQueued);
        Assert.Equal((1, 1), (dispatched.Delivered, dispatched.Suppressed));
        Assert.Contains("نماد heard", Assert.Single(transport.Sent));
        var intents = await db.NotificationIntents.AsNoTracking().ToDictionaryAsync(row => row.EntityKey);
        Assert.Equal(("Suppressed", nameof(NotificationSuppressionReason.SymbolMuted)), (intents["muted"].Status, intents["muted"].DecisionReason));
        Assert.Equal("Delivered", intents["heard"].Status);

        Assert.Equal((1, 1, 0), (settled.Charged, settled.NotDelivered, settled.Unpaid));
        var statuses = await db.MonthlyActivityAlertDeliveries.AsNoTracking()
            .ToDictionaryAsync(row => row.ExternalCompanyId, row => row.Status);
        Assert.Equal(("NotDelivered", "Charged"), (statuses["muted"], statuses["heard"]));
        Assert.Equal(5, Assert.Single(credits.Charges).Credits);
        // A message that was not delivered frees its share of the monthly cap.
        Assert.Equal(5, await new EfCoreMonthlyActivityAlertDeliveryStore(db).SumSpentAsync(
            new AlertActor(Tenant, actor, "User"), ReportMonthCalendar.SpendingMonthOf(Now), default));
    }

    // ── Arrangement ──────────────────────────────────────────────────────────

    private static NotificationDispatcher Dispatcher(FinancialIngestionDbContext db, ITelegramNotificationTransport transport) =>
        new(db, new Entitled(), new Recipient(), transport,
            Microsoft.Extensions.Options.Options.Create(new NotificationDispatcherOptions
            {
                BatchSize = 100, LeaseSeconds = 90, MaximumAttempts = 5, InitialBackoffSeconds = 1,
                MaximumBackoffSeconds = 30, DigestMaximumItems = 25, MessagePartLength = 3800,
                TransportErrorRetentionDays = 30, DeliveryAuditRetentionDays = 730
            }),
            new FixedTime(Now.AddMinutes(1)), NullLogger<NotificationDispatcher>.Instance,
            [new MonthlyActivityAlertTextRenderer()]);

    private static MonthlyActivityAlertOptions Options(bool enabled, bool delivery) => new()
    {
        Enabled = enabled, DeliveryEnabled = delivery, BackfillMonths = 1, MinimumMarketReports = 30
    };

    private static MonthlyActivityAlertRunner Runner(
        FinancialIngestionDbContext db, IAlertCreditGateway credits, DateTimeOffset? now = null,
        bool enabled = true, bool delivery = true)
    {
        var time = new FixedTime(now ?? Now);
        return new MonthlyActivityAlertRunner(
            new EfCoreMonthlyActivityReportReader(db),
            new EfCoreMonthlyActivityEvaluationStore(db),
            new EfCoreMonthlyActivityAlertAudienceReader(db, new LinkedTelegram()),
            new EfCoreMonthlyActivityAlertSubscriptionRepository(db, time),
            new EfCoreMonthlyActivityAlertDeliveryStore(db),
            credits,
            new EfCoreNotificationIntentPublisher(db, time),
            Options(enabled, delivery),
            time);
    }

    private static MonthlyActivityAlertSettingsUseCases Settings(FinancialIngestionDbContext db)
    {
        var time = new FixedTime(Now);
        return new MonthlyActivityAlertSettingsUseCases(
            new EfCoreMonthlyActivityAlertSubscriptionRepository(db, time),
            new EfCoreMonthlyActivityAlertAudienceReader(db, new LinkedTelegram()),
            new EfCoreMonthlyActivityAlertDeliveryStore(db),
            new EfCoreMonthlyActivityEvaluationStore(db),
            Options(true, true),
            time);
    }

    /// <summary>Forty companies whose sales never change: the market median of every month is 1.</summary>
    private static void SeedMarket(FinancialIngestionDbContext db)
    {
        for (var index = 0; index < 40; index++)
        {
            SeedCompany(db, $"market-{index:00}", currentAmount: 1000m);
        }
    }

    /// <summary>Thirteen flat months at 1,000 and the current month at the given amount. Returns the current report id.</summary>
    private static Guid SeedCompany(FinancialIngestionDbContext db, string company, decimal currentAmount)
    {
        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, ExternalCompanyId = company, Name = $"شرکت {company}",
            CompanySymbol = $"نماد {company}", LastSynchronizedAt = Now
        });
        for (var back = 13; back >= 1; back--)
        {
            var month = new ReportMonth(Year, Month).AddMonths(-back);
            AddReport(db, company, month, 1000m, Now.AddDays(-30));
        }

        return AddReport(db, company, new ReportMonth(Year, Month), currentAmount, Now.AddHours(-1));
    }

    private static Guid AddReport(
        FinancialIngestionDbContext db, string company, ReportMonth month, decimal amount, DateTimeOffset synchronizedAt)
    {
        var (start, end) = JalaliDateResolver.ResolveMonth(month.Year, (byte)month.Month);
        var id = Guid.NewGuid();
        db.MonthlyReports.Add(new NormalizedMonthlyReportRow
        {
            Id = id, ProviderName = Provider, ExternalCompanyId = company, ExternalReportId = id.ToString("N"),
            PeriodStart = start, PeriodEnd = end, SourcePayloadChecksum = id.ToString("N"), LastSynchronizedAt = synchronizedAt,
            LogicalReportKey = $"{company}:{month}", RevisionFingerprint = id.ToString("N"), IsAccepted = true,
            RevisionStatus = "Accepted", ReportType = "ProductSales", OutputType = 0
        });
        db.MonthlyReportLineItems.Add(new NormalizedMonthlyReportLineItemRow
        {
            Id = Guid.NewGuid(), MonthlyReportId = id, SourceRowFingerprint = id.ToString("N"), ProductCode = "P",
            Title = "محصول", Unit = "تن", ProductionQuantity = 100m, SalesQuantity = 100m, SalesAmount = amount
        });
        // A service-income line: it must change no figure.
        db.MonthlyReportLineItems.Add(new NormalizedMonthlyReportLineItemRow
        {
            Id = Guid.NewGuid(), MonthlyReportId = id, SourceRowFingerprint = id.ToString("N") + "s", ProductCode = "S",
            Title = "سود سرمایه گذاریها درآمد ارائه خدمات", Unit = "تن", ProductionQuantity = 0m, SalesQuantity = 1m,
            SalesAmount = 9_000_000m
        });
        return id;
    }

    private static async Task SupersedeAsync(FinancialIngestionDbContext db, Guid reportId, string company, decimal amount)
    {
        await db.MonthlyReports.Where(row => row.Id == reportId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.IsAccepted, false)
                .SetProperty(row => row.RevisionStatus, "Superseded"));
        AddReport(db, company, new ReportMonth(Year, Month), amount, Now.AddHours(1));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static Guid Subscribe(
        FinancialIngestionDbContext db, MonthlyActivityAlertScope scope, MonthlyActivityAlertMode mode,
        params string[] followed) => Subscribe(db, scope, mode, true, null, followed);

    private static Guid Subscribe(
        FinancialIngestionDbContext db, MonthlyActivityAlertScope scope, MonthlyActivityAlertMode mode,
        bool enabled = true, int? cap = null, params string[] followed)
    {
        var actorId = Guid.NewGuid();
        db.MonthlyActivityAlertSubscriptions.Add(new MonthlyActivityAlertSubscriptionRow
        {
            Id = Guid.NewGuid(), TenantId = Tenant, ActorId = actorId, ActorType = "User", Enabled = enabled,
            Scope = scope.ToString(), Mode = mode.ToString(),
            MonthlyCreditCap = cap ?? MonthlyActivityAlertSubscription.DefaultCap(scope), Version = 1,
            CreatedAtUtc = Now, UpdatedAtUtc = Now
        });
        Follow(db, actorId, followed);
        return actorId;
    }

    private static void Follow(FinancialIngestionDbContext db, Guid actorId, params string[] companies)
    {
        foreach (var company in companies)
        {
            db.FollowedSymbols.Add(new FollowedSymbolRow
            {
                Id = Guid.NewGuid(), TenantId = Tenant, ActorId = actorId, ActorType = "User",
                ExternalCompanyId = company, Symbol = company, CompanyName = company,
                FollowedAtUtc = Now, UpdatedAtUtc = Now
            });
        }
    }

    private static Task SetIntentStatusAsync(FinancialIngestionDbContext db, Guid actorId, string status) =>
        db.NotificationIntents.Where(row => row.ActorId == actorId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, status));

    private sealed class CountingCredits : IAlertCreditGateway
    {
        public bool CanAfford { get; set; } = true;
        public AlertChargeResult ChargeResult { get; set; } = AlertChargeResult.Charged;
        public List<(AlertActor Actor, int Credits, string Key)> Charges { get; } = [];

        public Task<bool> CanAffordAsync(AlertActor actor, int credits, CancellationToken cancellationToken) =>
            Task.FromResult(CanAfford);

        /// <summary>Idempotent by key, like the billing gateway; locked because two runs may settle together.</summary>
        public Task<AlertChargeResult> ChargeAsync(AlertActor actor, int credits, string idempotencyKey, CancellationToken cancellationToken)
        {
            lock (Charges)
            {
                if (ChargeResult == AlertChargeResult.Charged && Charges.All(charge => charge.Key != idempotencyKey))
                {
                    Charges.Add((actor, credits, idempotencyKey));
                }
            }

            return Task.FromResult(ChargeResult);
        }
    }

    private sealed class Entitled : INotificationEntitlementPolicy
    {
        public Task ValidateManageAsync(CurrentActor actor, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> CanDeliverAsync(NotificationActor actor, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class Recipient : INotificationRecipientResolver
    {
        public Task<IReadOnlyList<MessengerNotificationRecipient>> ResolveAsync(NotificationActor actor, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MessengerNotificationRecipient>>([new MessengerNotificationRecipient(FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform.Telegram, 123456)]);
    }

    private sealed class RecordingTransport : ITelegramNotificationTransport
    {
        public List<string> Sent { get; } = [];

        public Task<NotificationTransportResult> SendAsync(
            FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform platform, long chatId, string text, string deliveryPartIdempotencyKey, CancellationToken cancellationToken)
        {
            Sent.Add(text);
            return Task.FromResult(new NotificationTransportResult(NotificationTransportOutcome.Delivered, "1", null, null));
        }
    }

    private sealed class LinkedTelegram : ITelegramIdentityLinkReader, FinancialCopilot.Application.Notifications.INotificationRecipientResolver
    {
        public Task<IReadOnlyList<FinancialCopilot.Application.Notifications.MessengerNotificationRecipient>> ResolveAsync(
            FinancialCopilot.Application.Notifications.NotificationActor actor, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FinancialCopilot.Application.Notifications.MessengerNotificationRecipient>>(
                [new(FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform.Telegram, 1)]);

        public Task<TelegramLinkView?> GetCurrentAsync(CurrentActor actor, CancellationToken cancellationToken) =>
            Task.FromResult<TelegramLinkView?>(new TelegramLinkView(1, 1, null, Now, Now));

        public Task<CurrentActor?> ResolveActorAsync(long telegramUserId, CancellationToken cancellationToken) =>
            Task.FromResult<CurrentActor?>(null);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
