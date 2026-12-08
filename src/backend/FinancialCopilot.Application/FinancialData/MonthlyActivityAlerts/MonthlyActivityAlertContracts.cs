using System.Globalization;
using FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;

namespace FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;

/// <summary>Feature 175. Switches, bounds and thresholds; validated at startup.</summary>
public sealed class MonthlyActivityAlertOptions
{
    public const string SectionName = "MonthlyActivityAlerts";

    /// <summary>Master switch. Off: nothing is evaluated, queued or charged, and the endpoints answer 404.</summary>
    public bool Enabled { get; set; }

    /// <summary>Off: reports are evaluated and stored, but no message is queued and nothing is charged.</summary>
    public bool DeliveryEnabled { get; set; }

    /// <summary>
    /// On: each alert is written to the user's in-app inbox and charged there; the Telegram copy is free.
    /// Off: Telegram only, charged after delivery (slice 1). Needs <see cref="DeliveryEnabled"/>.
    /// </summary>
    public bool InAppEnabled { get; set; }

    public int IntervalSeconds { get; set; } = 300;

    /// <summary>How far back a report's synchronisation time may lie to count as new.</summary>
    public int LookbackDays { get; set; } = 7;

    public int MaxReportsPerRun { get; set; } = 200;

    public int MaxEvaluationsFannedOutPerRun { get; set; } = 100;

    public int MaxSettlementsPerRun { get; set; } = 1000;

    public int AudiencePageSize { get; set; } = 500;

    /// <summary>Reports a month needs before its own market median is used (OQ-256).</summary>
    public int MinimumMarketReports { get; set; } = 30;

    /// <summary>Earlier months evaluated without any delivery, so the first live month has a median and an estimate.</summary>
    public int BackfillMonths { get; set; } = 3;

    public int EstimateMonths { get; set; } = 3;

    public int MaxProductsInMessage { get; set; } = 5;

    /// <summary>Hours after which an undelivered message is dropped.</summary>
    public int MessageLifetimeHours { get; set; } = 72;

    /// <summary>Optional link placed at the end of a message, for example the app's address.</summary>
    public string? AppUrl { get; set; }

    public decimal ImportantRatio { get; set; } = MonthlyActivitySignalThresholds.Default.ImportantRatio;
    public decimal BigAmountRatio { get; set; } = MonthlyActivitySignalThresholds.Default.BigAmountRatio;
    public decimal BigQuantityRatio { get; set; } = MonthlyActivitySignalThresholds.Default.BigQuantityRatio;
    public decimal LastYearConfirmRatio { get; set; } = MonthlyActivitySignalThresholds.Default.LastYearConfirmRatio;
    public decimal PreviousMonthConfirmRatio { get; set; } = MonthlyActivitySignalThresholds.Default.PreviousMonthConfirmRatio;
    public decimal MajorProductShare { get; set; } = MonthlyActivitySignalThresholds.Default.MajorProductShare;
    public decimal ImportantNewProductShare { get; set; } = MonthlyActivitySignalThresholds.Default.ImportantNewProductShare;
    public decimal BigNewProductShare { get; set; } = MonthlyActivitySignalThresholds.Default.BigNewProductShare;
    public int MinimumEarlierMonths { get; set; } = MonthlyActivitySignalThresholds.Default.MinimumEarlierMonths;

    /// <summary>BUG-133: a report received more than this many hours after its Codal publication is announced as late.</summary>
    public int LateAfterHours { get; set; } = 24;

    /// <summary>BUG-133: a report received more than this many days after its Codal publication is not announced.</summary>
    public int SuppressAfterDays { get; set; } = 7;

    public LateReportThresholds ToLateReportThresholds() => new(LateAfterHours, SuppressAfterDays);

    public MonthlyActivitySignalThresholds ToThresholds() => new(
        ImportantRatio, BigAmountRatio, BigQuantityRatio, LastYearConfirmRatio, PreviousMonthConfirmRatio,
        MajorProductShare, ImportantNewProductShare, BigNewProductShare, MinimumEarlierMonths);

    public bool IsValid() =>
        ToThresholds().IsValid()
        && (!InAppEnabled || DeliveryEnabled)
        && IntervalSeconds is >= 30 and <= 86_400
        && LookbackDays is >= 1 and <= 60
        && MaxReportsPerRun is >= 1 and <= 5_000
        && MaxEvaluationsFannedOutPerRun is >= 1 and <= 5_000
        && MaxSettlementsPerRun is >= 1 and <= 50_000
        && AudiencePageSize is >= 1 and <= 5_000
        && MinimumMarketReports is >= 1 and <= 5_000
        && BackfillMonths is >= 0 and <= 24
        && EstimateMonths is >= 1 and <= 12
        && MaxProductsInMessage is >= 1 and <= 20
        && MessageLifetimeHours is >= 1 and <= 720
        && LateAfterHours is >= 1 and <= 720
        && SuppressAfterDays is >= 1 and <= 60
        && SuppressAfterDays * 24 > LateAfterHours
        && (string.IsNullOrWhiteSpace(AppUrl) || Uri.TryCreate(AppUrl, UriKind.Absolute, out _));
}

/// <summary>The Jalali month a report or a charge belongs to.</summary>
public static class ReportMonthCalendar
{
    private static readonly PersianCalendar Jalali = new();

    public static ReportMonth Of(DateOnly date)
    {
        var value = date.ToDateTime(TimeOnly.MinValue);
        return new ReportMonth(Jalali.GetYear(value), Jalali.GetMonth(value));
    }

    /// <summary>The spending month of an instant, in Tehran time (UTC+03:30, no daylight saving).</summary>
    public static ReportMonth SpendingMonthOf(DateTimeOffset instant) =>
        Of(DateOnly.FromDateTime(instant.ToOffset(TimeSpan.FromMinutes(210)).DateTime));
}

public sealed record AlertActor(Guid TenantId, Guid ActorId, string ActorType);

/// <summary>An accepted single-month production and sales report that has not been evaluated yet.</summary>
public sealed record UnevaluatedMonthlyReport(
    string ProviderName,
    string ExternalCompanyId,
    DateOnly PeriodEnd,
    string RevisionFingerprint,
    DateTimeOffset? ReceivedAtUtc = null);

public sealed record CompanyReportFigures(
    string? Symbol,
    string? CompanyName,
    MonthProductFigures Current,
    IReadOnlyList<MonthProductFigures> History);

public interface IMonthlyActivityReportReader
{
    /// <summary>Reports of each company's latest period, synchronised since <paramref name="sinceUtc"/>, not yet evaluated.</summary>
    Task<IReadOnlyList<UnevaluatedMonthlyReport>> GetNewReportsAsync(
        DateTimeOffset sinceUtc, int take, CancellationToken cancellationToken);

    /// <summary>Every accepted report of a month that has not been evaluated yet (backfill).</summary>
    Task<IReadOnlyList<UnevaluatedMonthlyReport>> GetUnevaluatedReportsOfMonthAsync(
        ReportMonth month, int take, CancellationToken cancellationToken);

    /// <summary>The report's product lines and those of the company's previous 12 months.</summary>
    Task<CompanyReportFigures> GetFiguresAsync(UnevaluatedMonthlyReport report, CancellationToken cancellationToken);

    /// <summary>
    /// BUG-133: the newest Codal letter of the report's company and month published at or before the report was
    /// received; null when none is known.
    /// </summary>
    Task<CodalReportPublication?> GetPublicationAsync(UnevaluatedMonthlyReport report, CancellationToken cancellationToken);
}

public enum MonthlyActivityEvaluationOrigin
{
    /// <summary>A newly received report; may be announced.</summary>
    Live,

    /// <summary>A past month evaluated for the median and the estimate; never announced.</summary>
    Backfill
}

public sealed record StoredMonthlyActivityEvaluation(
    Guid Id,
    string ProviderName,
    string ExternalCompanyId,
    string? Symbol,
    string? CompanyName,
    DateOnly PeriodEnd,
    ReportMonth Month,
    string RevisionFingerprint,
    MonthlyActivityEvaluationOrigin Origin,
    CompanyMonthMeasure Measure,
    MarketMedian MarketMedian,
    IReadOnlyList<MonthlyActivitySignal> Signals,
    DateTimeOffset EvaluatedAtUtc,
    ReportTimeliness? Timeliness = null)
{
    /// <summary>BUG-133: lateness of the report; unknown (normal delivery) for evaluations stored before the change.</summary>
    public ReportTimeliness EffectiveTimeliness => Timeliness ?? ReportTimeliness.Unknown;

    public MonthlyActivitySignalLevel HighestLevel =>
        Signals.Count == 0 ? MonthlyActivitySignalLevel.None : Signals.Max(signal => signal.Level);
}

/// <summary>Reports per month that would have sent a message, averaged over the months counted.</summary>
public sealed record AlertVolumeEstimate(int MonthsCounted, decimal BigReportsPerMonth, decimal AllReportsPerMonth);

public interface IMonthlyActivityEvaluationStore
{
    /// <summary>Stores the evaluation and its signals. False when this report revision was stored before.</summary>
    Task<bool> TryAddAsync(StoredMonthlyActivityEvaluation evaluation, CancellationToken cancellationToken);

    /// <summary>Each company's ratio to its 12-month average for the month (its latest evaluated revision).</summary>
    Task<IReadOnlyList<decimal>> GetRatiosAsync(ReportMonth month, CancellationToken cancellationToken);

    Task<IReadOnlyList<StoredMonthlyActivityEvaluation>> GetAwaitingFanOutAsync(int take, CancellationToken cancellationToken);

    Task MarkFanOutCompletedAsync(Guid evaluationId, DateTimeOffset completedAtUtc, CancellationToken cancellationToken);

    /// <summary>The latest earlier live evaluation of the same company and period, if any (corrections).</summary>
    Task<StoredMonthlyActivityEvaluation?> GetPreviousRevisionAsync(
        StoredMonthlyActivityEvaluation evaluation, CancellationToken cancellationToken);

    /// <summary><paramref name="externalCompanyIds"/> null means all companies.</summary>
    Task<AlertVolumeEstimate> EstimateVolumeAsync(
        IReadOnlyCollection<string>? externalCompanyIds, int months, int minimumReportsPerMonth,
        CancellationToken cancellationToken);
}

public interface IMonthlyActivityAlertSubscriptionRepository
{
    Task<MonthlyActivityAlertSubscription?> FindAsync(AlertActor actor, CancellationToken cancellationToken);

    /// <summary>False when the stored version is not <paramref name="expectedVersion"/>.</summary>
    Task<bool> SaveAsync(MonthlyActivityAlertSubscription subscription, int expectedVersion, CancellationToken cancellationToken);
}

public sealed record AlertAudienceMember(MonthlyActivityAlertSubscription Subscription, int FollowedCompanies);

public sealed record AlertActorContext(IReadOnlyList<string> FollowedCompanyIds, bool TelegramLinked);

public interface IMonthlyActivityAlertAudienceReader
{
    /// <summary>
    /// Enabled subscriptions whose scope covers the company, ordered by actor id, after
    /// <paramref name="afterActorId"/>.
    /// </summary>
    Task<IReadOnlyList<AlertAudienceMember>> GetAudienceAsync(
        string externalCompanyId, Guid? afterActorId, int take, CancellationToken cancellationToken);

    Task<AlertActorContext> GetActorContextAsync(AlertActor actor, CancellationToken cancellationToken);
}

public enum AlertDeliveryStatus
{
    /// <summary>Queued; counts against the cap until it is settled.</summary>
    Pending,
    Charged,

    /// <summary>The message ended without being delivered; nothing was charged.</summary>
    NotDelivered,

    /// <summary>Delivered or written to the inbox, but the credits were gone by then (accepted gap of OQ-261).</summary>
    Unpaid
}

public sealed record AlertDelivery(
    Guid Id,
    AlertActor Actor,
    Guid EvaluationId,
    string ExternalCompanyId,
    DateOnly PeriodEnd,
    string Reason,
    MonthlyActivitySignalLevel Level,
    int Credits,
    ReportMonth SpendingMonth,
    AlertDeliveryStatus Status,
    Guid? NotificationIntentId,
    DateTimeOffset CreatedAtUtc);

public enum AlertMessageOutcome
{
    InProgress,
    Delivered,
    NotDelivered
}

public sealed record UnsettledAlertDelivery(AlertDelivery Delivery, AlertMessageOutcome Outcome);

public interface IMonthlyActivityAlertDeliveryStore
{
    /// <summary>The delivery of this actor, company, period and reason, if one was created before.</summary>
    Task<AlertDelivery?> FindAsync(
        AlertActor actor, string externalCompanyId, DateOnly periodEnd, string reason, CancellationToken cancellationToken);

    /// <summary>The delivery of this actor, company, period and reason; created from <paramref name="candidate"/> if absent.</summary>
    Task<AlertDelivery> GetOrCreateAsync(AlertDelivery candidate, CancellationToken cancellationToken);

    Task AttachIntentAsync(Guid deliveryId, Guid notificationIntentId, CancellationToken cancellationToken);

    /// <summary>Credits of pending and charged deliveries of the spending month.</summary>
    Task<int> SumSpentAsync(AlertActor actor, ReportMonth spendingMonth, CancellationToken cancellationToken);

    /// <summary>Pending deliveries whose Telegram message was queued: the ones charged after delivery (slice 1).</summary>
    Task<IReadOnlyList<UnsettledAlertDelivery>> GetUnsettledAsync(int take, CancellationToken cancellationToken);

    Task SettleAsync(Guid deliveryId, AlertDeliveryStatus status, DateTimeOffset settledAtUtc, CancellationToken cancellationToken);
}

public enum AlertChargeResult
{
    Charged,
    InsufficientCredits
}

/// <summary>Credits of a user, as this feature needs them. The adapter owns the billing details.</summary>
public interface IAlertCreditGateway
{
    Task<bool> CanAffordAsync(AlertActor actor, int credits, CancellationToken cancellationToken);

    /// <summary>Charges once per <paramref name="idempotencyKey"/>; repeating the call charges nothing more.</summary>
    Task<AlertChargeResult> ChargeAsync(AlertActor actor, int credits, string idempotencyKey, CancellationToken cancellationToken);
}

public enum AlertInboxResult
{
    /// <summary>The message is in the user's inbox, now or from an earlier attempt with the same key.</summary>
    Written,

    /// <summary>The user cannot receive it (not a user, disabled, locked) or the text does not fit; nothing was written.</summary>
    NotDeliverable
}

/// <summary>The user's in-app inbox, as this feature needs it. The adapter owns the thread and its subject.</summary>
public interface IAlertInboxPublisher
{
    /// <summary>Writes once per <paramref name="idempotencyKey"/>; repeating the call writes nothing more.</summary>
    Task<AlertInboxResult> PublishAsync(AlertActor recipient, string text, Guid idempotencyKey, CancellationToken cancellationToken);
}

/// <summary>The user's mute of single companies (the notification symbol preference).</summary>
public interface IAlertMuteReader
{
    Task<bool> IsMutedAsync(AlertActor actor, string externalCompanyId, CancellationToken cancellationToken);
}

public static class MonthlyActivityAlertEventTypes
{
    public const string Category = "MonthlyActivity";
    public const string Alert = "MonthlyActivityAlert";
    public const string CapReached = "MonthlyActivityAlertCapReached";
    public const string NoCredits = "MonthlyActivityAlertNoCredits";

    public static bool IsOwned(string eventType) => eventType is Alert or CapReached or NoCredits;
}

public sealed record MonthlyActivityRunResult(
    int ReportsEvaluated,
    int ReportsBackfilled,
    int ReportsWithSignals,
    int EvaluationsFannedOut,
    int MessagesQueued,
    int CapStops,
    int NoCreditStops,
    int Charged,
    int NotDelivered,
    int Unpaid,
    int InboxWritten = 0,
    int InboxNotDeliverable = 0);

public interface IMonthlyActivityAlertRunner
{
    /// <summary>One bounded pass: evaluate new reports, queue messages, settle charges. Each step is idempotent.</summary>
    Task<MonthlyActivityRunResult> RunAsync(CancellationToken cancellationToken);
}

public sealed record MonthlyActivityAlertModeEstimate(
    MonthlyActivityAlertMode Mode, decimal MessagesPerMonth, decimal CreditsPerMonth);

public sealed record MonthlyActivityAlertSettings(
    bool Enabled,
    MonthlyActivityAlertScope Scope,
    MonthlyActivityAlertMode Mode,
    int MonthlyCreditCap,
    int Version,
    int FollowedCompanies,
    int CreditsPerMessage,
    int CreditsUsedThisMonth,
    bool TelegramLinked,
    int EstimateMonths,
    IReadOnlyList<MonthlyActivityAlertModeEstimate> Estimates,
    bool InAppDelivery = false);

public sealed record UpdateMonthlyActivityAlertSettings(
    bool Enabled,
    MonthlyActivityAlertScope Scope,
    MonthlyActivityAlertMode Mode,
    int? MonthlyCreditCap,
    int Version);

public enum UpdateMonthlyActivityAlertOutcome
{
    Saved,
    VersionConflict,
    Invalid
}

public sealed record UpdateMonthlyActivityAlertResult(
    UpdateMonthlyActivityAlertOutcome Outcome, MonthlyActivityAlertSettings? Settings, string? Error = null);

public interface IMonthlyActivityAlertSettingsUseCases
{
    Task<MonthlyActivityAlertSettings> GetAsync(AlertActor actor, CancellationToken cancellationToken);

    Task<UpdateMonthlyActivityAlertResult> UpdateAsync(
        AlertActor actor, UpdateMonthlyActivityAlertSettings command, CancellationToken cancellationToken);
}
