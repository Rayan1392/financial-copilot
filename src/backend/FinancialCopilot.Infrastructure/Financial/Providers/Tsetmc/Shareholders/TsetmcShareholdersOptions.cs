using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.Shareholders;

/// <summary>
/// Feature 181: major shareholders from the public TSETMC CDN API (no credentials). Everything is off by default.
/// The API (manual runs) and the worker (queued and scheduled runs) read the same section.
/// </summary>
public sealed class TsetmcShareholdersOptions
{
    public const string SectionName = "TsetmcShareholders";

    /// <summary>Master switch. Off: no request at all, manual runs included.</summary>
    public bool Enabled { get; init; }

    /// <summary>The scheduled moments of <see cref="ScheduleTehran"/>. Manual runs work without it.</summary>
    public bool ScheduleEnabled { get; init; }

    /// <summary>
    /// «Day HH:mm» moments, Tehran time. Empty: <see cref="ShareholderAttemptSchedule.DefaultSlots"/>. No default here,
    /// because the configuration binder would add the configured entries to it instead of replacing it.
    /// </summary>
    public string[]? ScheduleTehran { get; init; }

    public IReadOnlyList<string> EffectiveSchedule =>
        ScheduleTehran is { Length: > 0 } ? ScheduleTehran : ShareholderAttemptSchedule.DefaultSlots;

    /// <summary>
    /// Change «schedule-retry» (owner, 2026-12-05): when a moment finds no new list, try again every this many minutes until
    /// 24:00 Tehran; stops once a run of that moment completed. 0 turns follow-ups off; otherwise 5 to 180.
    /// </summary>
    public int ScheduleRetryMinutes { get; init; } = (int)ShareholderAttemptSchedule.DefaultFollowUpInterval.TotalMinutes;

    /// <summary>
    /// Change «partial-publication» (BUG-126): «Day HH:mm» morning moments (Tehran) at which the session the last run
    /// stored is read once more. Empty: <see cref="ShareholderAttemptSchedule.DefaultVerifySlots"/>.
    /// </summary>
    public string[]? VerifyTehran { get; init; }

    public IReadOnlyList<string> EffectiveVerifySchedule =>
        VerifyTehran is { Length: > 0 } ? VerifyTehran : ShareholderAttemptSchedule.DefaultVerifySlots;

    /// <summary>
    /// Change «partial-publication» (BUG-126, owner 2026-12-08): minutes a newly published date must have shown before a
    /// scheduled run reads it, because TSETMC writes a session's lists row by row. 0 reads at once; at most 240.
    /// </summary>
    public int PublicationSettleMinutes { get; init; } = (int)ShareholderPublicationSettle.Default.TotalMinutes;

    public string BaseUrl { get; init; } = "https://cdn.tsetmc.com/api/";

    public int RequestTimeoutSeconds { get; init; } = 10;

    public int DelayBetweenRequestsMilliseconds { get; init; } = 300;

    /// <summary>Retries of a read after a timeout, a 5xx or a 429; other failures are not retried.</summary>
    public int MaxRetries { get; init; } = 2;

    /// <summary>Pause before the first retry; doubled for the next, plus up to half of it at random.</summary>
    public int RetryDelayMilliseconds { get; init; } = 1000;

    public int MaxConsecutiveFailures { get; init; } = 20;

    public int MaxResponseBytes { get; init; } = 1024 * 1024;

    /// <summary>
    /// Change «history-backfill»: the furthest day back a backfill may ask for. The provider's date convention is
    /// verified for the last two years only (OQ-345), so 400 is also the upper limit.
    /// </summary>
    public int BackfillMaxDays { get; init; } = 400;

    /// <summary>Instruments whose dated lists show whether new lists are published. Empty: فولاد, فملی, شستا.</summary>
    public long[]? ProbeInstrumentCodes { get; init; }

    public static readonly IReadOnlyList<long> DefaultProbeInstrumentCodes = [46348559193224090, 35425587644337450, 2400322364771558];

    public IReadOnlyList<long> EffectiveProbeInstrumentCodes =>
        ProbeInstrumentCodes is { Length: > 0 } ? ProbeInstrumentCodes : DefaultProbeInstrumentCodes;

    public bool HasValidBaseUrl =>
        Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && BaseUrl.EndsWith('/');

    public bool HasValidLimits =>
        RequestTimeoutSeconds is >= 1 and <= 60 &&
        DelayBetweenRequestsMilliseconds >= 100 &&
        MaxRetries is >= 0 and <= 3 &&
        RetryDelayMilliseconds is >= 0 and <= 30_000 &&
        MaxConsecutiveFailures >= 5 &&
        MaxResponseBytes >= 16 * 1024 &&
        BackfillMaxDays is >= 1 and <= 400 &&
        ScheduleRetryMinutes is 0 or (>= 5 and <= 180) &&
        PublicationSettleMinutes is >= 0 and <= 240 &&
        EffectiveProbeInstrumentCodes.All(code => code > 0);

    public bool HasValidSchedule =>
        ShareholderAttemptSchedule.TryParse(EffectiveSchedule, out _) &&
        ShareholderAttemptSchedule.TryParse(EffectiveVerifySchedule, out _);

    public ShareholderSyncSettings ToSettings()
    {
        if (!ShareholderAttemptSchedule.TryParse(EffectiveSchedule, out var schedule))
            throw new InvalidOperationException("TsetmcShareholders:ScheduleTehran is not valid.");
        if (!ShareholderAttemptSchedule.TryParse(EffectiveVerifySchedule, out var verify))
            throw new InvalidOperationException("TsetmcShareholders:VerifyTehran is not valid.");
        return new ShareholderSyncSettings(
            Enabled, ScheduleEnabled,
            schedule.WithVerifySlots(verify).WithFollowUps(TimeSpan.FromMinutes(ScheduleRetryMinutes)), EffectiveProbeInstrumentCodes,
            TimeSpan.FromMilliseconds(DelayBetweenRequestsMilliseconds), MaxConsecutiveFailures)
        {
            BackfillMaxDays = BackfillMaxDays,
            PublicationSettle = TimeSpan.FromMinutes(PublicationSettleMinutes)
        };
    }
}
