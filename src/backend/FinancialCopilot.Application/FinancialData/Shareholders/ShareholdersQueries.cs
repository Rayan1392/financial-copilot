using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Application.FinancialData.Shareholders;

/// <param name="Latest">The newest stored list; null when none is stored.</param>
/// <param name="PreviousObservedOn">The date of the snapshot before it; null when there is only one.</param>
/// <param name="Changes">
/// Latest against previous when the list changed on the latest session; otherwise (or when there is no previous) every
/// holder as Unchanged (change 181 «latest-session-date»).
/// </param>
/// <param name="AsOf">The latest day the newest list is known to hold; null when none is stored.</param>
/// <param name="ListSince">The day the newest list started; null when none is stored.</param>
/// <param name="ChangedOnLatestSession">False when a later session confirmed the newest list unchanged.</param>
public sealed record InstrumentShareholdersView(
    ShareholderInstrument Instrument,
    StoredShareholdingList? Latest,
    DateOnly? PreviousObservedOn,
    IReadOnlyList<HolderChange> Changes,
    IReadOnlyList<DateOnly> SnapshotDates,
    ShareholdingDay? AsOf = null,
    ShareholdingDay? ListSince = null,
    bool ChangedOnLatestSession = true);

public sealed record ShareholderSyncStatusView(
    bool Enabled,
    bool ScheduleEnabled,
    IReadOnlyList<string> ScheduleTehran,
    DateTimeOffset? NextAttempt,
    ShareholderPublication? LastPublication,
    ShareholderSyncRun? ActiveRun,
    IReadOnlyList<ShareholderSyncRun> RecentRuns)
{
    /// <summary>Change «schedule-retry»: minutes between follow-ups of a moment that found nothing new; 0 when off.</summary>
    public int FollowUpMinutes { get; init; }
}

public enum QueueAllSymbolsOutcome
{
    Queued,
    AlreadyActive,
    SwitchedOff
}

/// <summary>Feature 181: what the admin page reads and asks for.</summary>
public sealed class ShareholdersQueries(
    IShareholderInstrumentCatalog catalog,
    IShareholdingSnapshotStore snapshots,
    IShareholderSyncRunStore runs,
    ShareholderSyncSettings settings,
    TimeProvider timeProvider)
{
    public const int RecentRunCount = 20;
    private const int MaximumSnapshotDates = 60;

    public async Task<ShareholderSyncStatusView> GetStatusAsync(CancellationToken cancellationToken)
    {
        var recent = await runs.ListRecentAsync(RecentRunCount, cancellationToken);
        var active = await runs.GetActiveAllSymbolsRunAsync(cancellationToken);
        var last = await runs.GetLastCompletedPublicationAsync(cancellationToken);
        var next = await settings.NextAttemptAsync(runs, timeProvider.GetUtcNow(), cancellationToken);
        var slots = settings.Schedule.Slots.Select(slot => $"{slot.Day} {slot.Time:HH\\:mm}").ToArray();
        return new ShareholderSyncStatusView(settings.Enabled, settings.ScheduleEnabled, slots, next, last, active, recent)
        {
            FollowUpMinutes = (int)settings.Schedule.FollowUpInterval.TotalMinutes
        };
    }

    /// <summary>Queues a manual all-symbols run for the worker, or returns the run already queued or running.</summary>
    public async Task<(QueueAllSymbolsOutcome Outcome, ShareholderSyncRun? Run)> QueueAllSymbolsAsync(
        string requestedBy, CancellationToken cancellationToken)
    {
        if (!settings.Enabled) return (QueueAllSymbolsOutcome.SwitchedOff, null);
        var queued = await runs.QueueAllSymbolsAsync(requestedBy, cancellationToken);
        if (queued is not null) return (QueueAllSymbolsOutcome.Queued, queued);
        return (QueueAllSymbolsOutcome.AlreadyActive, await runs.GetActiveAllSymbolsRunAsync(cancellationToken));
    }

    /// <summary>
    /// Change «partial-publication» (BUG-126): queues a re-read of given sessions; it runs on the worker like a manual run.
    /// </summary>
    public async Task<(QueueAllSymbolsOutcome Outcome, ShareholderSyncRun? Run)> QueueRepairAsync(
        string requestedBy, ShareholderRepairRequest request, CancellationToken cancellationToken)
    {
        if (!settings.Enabled) return (QueueAllSymbolsOutcome.SwitchedOff, null);
        var queued = await runs.QueueRepairAsync(requestedBy, request, cancellationToken);
        if (queued is not null) return (QueueAllSymbolsOutcome.Queued, queued);
        return (QueueAllSymbolsOutcome.AlreadyActive, await runs.GetActiveAllSymbolsRunAsync(cancellationToken));
    }

    /// <summary>The admin page's symbol search; queries shorter than two letters find nothing.</summary>
    public async Task<IReadOnlyList<ShareholderInstrument>> SearchInstrumentsAsync(string? query, int limit, CancellationToken cancellationToken)
    {
        var text = query?.Trim() ?? "";
        return text.Length < 2 ? [] : await catalog.SearchOrdinarySharesAsync(text, Math.Clamp(limit, 1, 20), cancellationToken);
    }

    /// <summary>Null when the instrument is not an active ordinary share.</summary>
    public async Task<InstrumentShareholdersView?> GetInstrumentAsync(long instrumentCode, CancellationToken cancellationToken)
    {
        var instrument = await catalog.FindOrdinaryShareAsync(instrumentCode, cancellationToken);
        return instrument is null ? null : await BuildViewAsync(snapshots, instrument, cancellationToken);
    }

    internal static async Task<InstrumentShareholdersView> BuildViewAsync(
        IShareholdingSnapshotStore snapshots, ShareholderInstrument instrument, CancellationToken cancellationToken)
    {
        var (latest, dates) = await snapshots.GetHistoryAsync(instrument.InstrumentCode, MaximumSnapshotDates, cancellationToken);
        if (latest.Count == 0) return new InstrumentShareholdersView(instrument, null, null, [], dates);

        var newest = latest[0];
        var previous = latest.Count > 1 ? latest[1] : null;
        var listDates = newest.Dates;
        // A list the latest session left unchanged shows no change; the page names the last change on its own line.
        var compared = listDates.ChangedOnLatestSession ? previous?.Holdings ?? newest.Holdings : newest.Holdings;
        var changes = ShareholdingComparison.Compare(compared, newest.Holdings);
        return new InstrumentShareholdersView(instrument, newest, previous?.ObservedOn, changes, dates,
            listDates.AsOf, listDates.ListSince, listDates.ChangedOnLatestSession);
    }
}
