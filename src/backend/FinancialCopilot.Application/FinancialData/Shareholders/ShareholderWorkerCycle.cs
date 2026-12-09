using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Application.FinancialData.Shareholders;

public enum ShareholderCycleOutcome
{
    /// <summary>Nothing to do: switched off, no queued run, no due moment, or the moment was already recorded.</summary>
    Idle,

    /// <summary>A due moment waits because an all-symbols run is active; it is tried again on the next cycle.</summary>
    Deferred,

    /// <summary>The due moment found no newer list (recorded).</summary>
    NoNewData,

    /// <summary>No probe instrument answered at the due moment (recorded).</summary>
    CheckFailed,

    /// <summary>
    /// Change «partial-publication» (BUG-126): the due moment saw a newer list published for less than the settle time
    /// (recorded); a later moment reads it.
    /// </summary>
    Settling,

    /// <summary>An all-symbols run happened (see <see cref="ShareholderCycleResult.Run"/>).</summary>
    Ran
}

public sealed record ShareholderCycleResult(
    ShareholderCycleOutcome Outcome,
    DateTimeOffset? Slot = null,
    ShareholderPublication? Publication = null,
    ShareholderRunResult? Run = null,
    string? Error = null);

/// <summary>
/// Feature 181: what the worker does on each cycle — first a queued manual all-symbols run, then the due scheduled
/// moment. A scheduled moment reads the dated lists of the probe instruments and starts a run only when a list newer than
/// the one the last completed all-symbols run saw is published (owner's Wednesday rule, Gate A 2026-12-03).
/// </summary>
public sealed class ShareholderWorkerCycle(
    MajorShareholdersSyncUseCase sync,
    IMajorShareholdersSource source,
    IShareholderSyncRunStore runs,
    ShareholderSyncSettings settings,
    TimeProvider timeProvider)
{
    public const string ScheduledRequester = "schedule";

    public Task<int> RecoverAsync(CancellationToken cancellationToken) => runs.AbandonExpiredAsync(cancellationToken);

    /// <summary>Runs the oldest queued manual all-symbols run, if any.</summary>
    public async Task<ShareholderCycleResult> RunQueuedAsync(string owner, CancellationToken cancellationToken)
    {
        if (!settings.Enabled) return new ShareholderCycleResult(ShareholderCycleOutcome.Idle);
        var run = await runs.ClaimQueuedAsync(owner, ShareholderSyncSettings.Lease, cancellationToken);
        if (run is null) return new ShareholderCycleResult(ShareholderCycleOutcome.Idle);

        // Change «partial-publication»: a repair re-reads given sessions and stands for no new publication.
        if (run.Trigger == ShareholderSyncTrigger.Repair)
            return new ShareholderCycleResult(ShareholderCycleOutcome.Ran, null, null, await sync.RepairSessionsAsync(run, cancellationToken));

        // A manual run makes no publication check; it still records the newest published date for the next check.
        var publication = (await CheckPublicationAsync(cancellationToken)).Publication;
        var result = await sync.RunAllAsync(run with { Publication = publication }, cancellationToken);
        return new ShareholderCycleResult(ShareholderCycleOutcome.Ran, null, publication, result);
    }

    /// <summary>Handles the due scheduled moment, if any and not yet recorded.</summary>
    public async Task<ShareholderCycleResult> RunDueSlotAsync(string owner, CancellationToken cancellationToken)
    {
        if (await settings.PendingAttemptAsync(runs, timeProvider.GetUtcNow(), cancellationToken) is not { } attempt)
            return new ShareholderCycleResult(ShareholderCycleOutcome.Idle);
        var slot = attempt.Moment;
        if (await runs.GetActiveAllSymbolsRunAsync(cancellationToken) is not null)
            return new ShareholderCycleResult(ShareholderCycleOutcome.Deferred, slot);

        var (publication, error) = await CheckPublicationAsync(cancellationToken);
        if (publication is null)
        {
            await runs.AddAsync(Attempt(slot, ShareholderSyncStatus.CheckFailed, null, error), null, ShareholderSyncSettings.Lease,
                cancellationToken);
            return new ShareholderCycleResult(ShareholderCycleOutcome.CheckFailed, slot, null, null, error);
        }

        var last = await runs.GetLastCompletedAllSymbolsRunAsync(cancellationToken);
        var onlyWaiting = false;
        var trigger = ShareholderSyncTrigger.Scheduled;
        if (!publication.IsNewerThan(last?.Publication?.PublishedFor))
        {
            // Change «dated-daily-read»: a follow-up of the evening whose run left shares waiting for this publication reads
            // only those; otherwise there is nothing new.
            // BUG-126 follow-up: without the session the published list follows, a run cannot tell which shares are held
            // and would read all of them (and store under the day of the read); such a moment reads nothing.
            var knowsSession = publication.AfterSession is not null;
            // BUG-138: a follow-up whose last run was itself a follow-up of this slot and resolved no share stops the chain;
            // the shares still waiting are left to the next session's read.
            var idle = attempt.IsFollowUp && last is { Slot: { } previous } && previous > attempt.Slot &&
                       last.Counts.Changed + last.Counts.Unchanged == 0;
            onlyWaiting = !idle && knowsSession && attempt.IsFollowUp && last is { Counts.Waiting: > 0, Slot: { } lastSlot } &&
                          lastSlot >= attempt.Slot && last.Publication!.PublishedFor == publication.PublishedFor;
            // Change «partial-publication» (BUG-126): at a verify moment, the session the last run stored is read once more,
            // all shares, now that TSETMC has finished writing it; a part list stored in the evening is replaced.
            if (!onlyWaiting && !idle && knowsSession && settings.Schedule.IsVerifySlot(attempt.Slot) &&
                !await runs.HasCompletedVerifyRunAsync(publication.PublishedFor, cancellationToken))
                trigger = ShareholderSyncTrigger.Verify;
            else if (!onlyWaiting)
            {
                await runs.AddAsync(Attempt(slot, ShareholderSyncStatus.NoNewData, publication, null), null,
                    ShareholderSyncSettings.Lease, cancellationToken);
                return new ShareholderCycleResult(ShareholderCycleOutcome.NoNewData, slot, publication);
            }
        }
        else
        {
            // Change «partial-publication» (BUG-126): a session first seen less than the settle time ago may still be
            // half written; record the sighting and let a later moment read it.
            var now = timeProvider.GetUtcNow();
            var firstSeen = await runs.GetFirstSightingAsync(publication.PublishedFor, cancellationToken);
            if (!ShareholderPublicationSettle.IsSettled(firstSeen, now, settings.PublicationSettle))
            {
                await runs.AddAsync(Attempt(slot, ShareholderSyncStatus.Settling, publication, null), null,
                    ShareholderSyncSettings.Lease, cancellationToken);
                return new ShareholderCycleResult(ShareholderCycleOutcome.Settling, slot, publication);
            }
        }

        var run = await runs.AddAsync(Attempt(slot, ShareholderSyncStatus.Running, publication, null, trigger), owner,
            ShareholderSyncSettings.Lease, cancellationToken);
        if (run is null)
            return new ShareholderCycleResult(ShareholderCycleOutcome.Deferred, slot, publication);

        var result = await sync.RunAllAsync(run, cancellationToken, onlyWaiting);
        return new ShareholderCycleResult(ShareholderCycleOutcome.Ran, slot, publication, result);
    }

    private async Task<(ShareholderPublication? Publication, string? Error)> CheckPublicationAsync(CancellationToken cancellationToken)
    {
        var day = MajorShareholdersSyncUseCase.TehranDay(timeProvider.GetUtcNow());
        var dates = new List<DateOnly>();
        var errors = new List<string>();
        foreach (var code in settings.ProbeInstrumentCodes)
        {
            var answer = await source.GetListDatesAsync(code, day, cancellationToken);
            if (answer.Dates is null) errors.Add($"{code}: {answer.Error}");
            else dates.AddRange(answer.Dates);
        }

        var publication = ShareholderPublication.From(dates);

        // BUG-126 follow-up (2026-12-08): asked with today's date the day after a session, TSETMC answers only with the list
        // that session produced (no newer one exists yet), so the session it follows is unknown. Asking with the day before
        // that list's date returns it together with the list before it, which names the session.
        if (publication is { AfterSession: null } newest)
        {
            foreach (var code in settings.ProbeInstrumentCodes)
            {
                var answer = await source.GetListDatesAsync(code, newest.PublishedFor.AddDays(-1), cancellationToken);
                if (answer.Dates is not null) dates.AddRange(answer.Dates.Where(date => date <= newest.PublishedFor));
            }

            publication = ShareholderPublication.From(dates);
        }

        return publication is null
            ? (null, errors.Count > 0 ? string.Join("; ", errors) : "The probe instruments returned no dated list.")
            : (publication, null);
    }

    private static NewShareholderSyncRun Attempt(
        DateTimeOffset slot, ShareholderSyncStatus status, ShareholderPublication? publication, string? error,
        ShareholderSyncTrigger trigger = ShareholderSyncTrigger.Scheduled) =>
        new(trigger, ShareholderSyncScope.AllSymbols, null, slot, ScheduledRequester, status, publication, error);
}
