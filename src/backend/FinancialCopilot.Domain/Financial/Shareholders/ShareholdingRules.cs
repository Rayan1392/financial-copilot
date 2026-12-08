namespace FinancialCopilot.Domain.Financial.Shareholders;

public enum HolderChangeKind
{
    /// <summary>«ورود»: the holder was not in the previous list.</summary>
    Entered,

    /// <summary>«خروج»: the holder is not in the current list (it may have fallen below 1%).</summary>
    Left,

    /// <summary>«افزایش».</summary>
    Increased,

    /// <summary>«کاهش».</summary>
    Decreased,

    Unchanged
}

/// <param name="Name">Display name, from the current list when the holder is in it.</param>
public sealed record HolderChange(
    string Name,
    string Key,
    HolderChangeKind Kind,
    decimal? PreviousShares,
    decimal? CurrentShares,
    decimal? PreviousPercent,
    decimal? CurrentPercent);

public static class ShareholdingComparison
{
    /// <summary>Every holder of either list: current holders in their order, then the holders who left.</summary>
    public static IReadOnlyList<HolderChange> Compare(
        IReadOnlyList<MajorShareholding> previous,
        IReadOnlyList<MajorShareholding> current)
    {
        var before = previous.ToDictionary(holding => holding.Name.Key, StringComparer.Ordinal);
        var changes = new List<HolderChange>(current.Count + previous.Count);
        foreach (var holding in current)
        {
            if (!before.Remove(holding.Name.Key, out var old))
            {
                changes.Add(new HolderChange(holding.Name.Display, holding.Name.Key, HolderChangeKind.Entered,
                    null, holding.Shares, null, holding.Percent));
                continue;
            }

            var kind = holding.Shares.CompareTo(old.Shares) switch
            {
                > 0 => HolderChangeKind.Increased,
                < 0 => HolderChangeKind.Decreased,
                _ => HolderChangeKind.Unchanged
            };
            changes.Add(new HolderChange(holding.Name.Display, holding.Name.Key, kind,
                old.Shares, holding.Shares, old.Percent, holding.Percent));
        }

        changes.AddRange(previous
            .Where(holding => before.ContainsKey(holding.Name.Key))
            .Select(holding => new HolderChange(holding.Name.Display, holding.Name.Key, HolderChangeKind.Left,
                holding.Shares, null, holding.Percent, null)));
        return changes;
    }
}

/// <summary>What a read of one instrument amounted to.</summary>
public enum ShareholderReadOutcome
{
    /// <summary>A snapshot was stored, replaced or removed: the stored latest list changed.</summary>
    Changed,

    /// <summary>Same as the stored latest list; nothing written.</summary>
    Unchanged,

    /// <summary>The provider listed nobody; the stored list is kept (OQ-329).</summary>
    Empty,

    /// <summary>The list was not trusted (total above <see cref="ShareholderList.MaximumTotalPercent"/>); nothing written.</summary>
    Refused,

    /// <summary>The provider did not answer usably; nothing written.</summary>
    Failed,

    /// <summary>
    /// Change «dated-daily-read»: the provider has no list of this share for the run's published date yet (it still
    /// answers with an older one); nothing written, nothing confirmed. A follow-up reads it again.
    /// </summary>
    Waiting
}

public enum ShareholdingSnapshotAction
{
    None,

    /// <summary>Store the whole list as the snapshot of the day of the read.</summary>
    Insert,

    /// <summary>The day already has a snapshot with another list: replace it with this one.</summary>
    ReplaceDay,

    /// <summary>The day's snapshot differs from the list, which is back to the earlier day's: remove the day's snapshot.</summary>
    RemoveDay
}

/// <summary>A stored snapshot, as far as the decision needs it.</summary>
public sealed record StoredShareholdingSnapshot(DateOnly ObservedOn, string Fingerprint, int HolderCount);

public sealed record ShareholdingDecision(ShareholderReadOutcome Outcome, ShareholdingSnapshotAction Action);

/// <summary>
/// Feature 181, owner rule of 2026-12-03 (Gate B): the provider's latest list has no date, so a snapshot carries the
/// Tehran date of the read; it is stored, whole, only when it differs from the latest stored list of an earlier day.
/// A second read on the same day keeps that day's snapshot in step with the latest read.
/// </summary>
public static class ShareholdingStorageRule
{
    /// <param name="earlier">The latest snapshot of a day before <paramref name="day"/>; null when none.</param>
    /// <param name="sameDay">The snapshot of <paramref name="day"/>; null when none.</param>
    /// <param name="datedRead">
    /// Change «partial-publication» (BUG-126): the list was read from the dated service for a run's published date. There an
    /// empty answer for a share whose stored list has holders is the provider still writing the session, not a share
    /// without major holders: <see cref="ShareholderReadOutcome.Waiting"/>.
    /// </param>
    public static ShareholdingDecision Decide(
        ShareholderList list,
        DateOnly day,
        StoredShareholdingSnapshot? earlier,
        StoredShareholdingSnapshot? sameDay,
        bool datedRead = false)
    {
        if (earlier is not null && earlier.ObservedOn >= day)
            throw new ArgumentException("The earlier snapshot must be of a day before the read.", nameof(earlier));
        if (sameDay is not null && sameDay.ObservedOn != day)
            throw new ArgumentException("The same-day snapshot must be of the day of the read.", nameof(sameDay));

        if (list.ExceedsTotal) return new(ShareholderReadOutcome.Refused, ShareholdingSnapshotAction.None);
        if (list.IsEmpty)
            return datedRead && (sameDay ?? earlier) is { HolderCount: > 0 }
                ? new(ShareholderReadOutcome.Waiting, ShareholdingSnapshotAction.None)
                : new(ShareholderReadOutcome.Empty, ShareholdingSnapshotAction.None);

        var matchesEarlier = earlier?.Fingerprint == list.Fingerprint;
        if (sameDay is null)
            return matchesEarlier
                ? new(ShareholderReadOutcome.Unchanged, ShareholdingSnapshotAction.None)
                : new(ShareholderReadOutcome.Changed, ShareholdingSnapshotAction.Insert);

        if (sameDay.Fingerprint == list.Fingerprint)
            return new(ShareholderReadOutcome.Unchanged, ShareholdingSnapshotAction.None);
        return matchesEarlier
            ? new(ShareholderReadOutcome.Changed, ShareholdingSnapshotAction.RemoveDay)
            : new(ShareholderReadOutcome.Changed, ShareholdingSnapshotAction.ReplaceDay);
    }
}

/// <summary>
/// Feature 181: TSETMC's dated shareholder list answers with the last session on or before the asked date and the
/// next session; the list after a session's trades carries the next session's date (owner, OQ-332). The newest date
/// therefore moves forward when the lists of a session are published.
/// </summary>
/// <param name="PublishedFor">The newest date the provider has a list for.</param>
/// <param name="AfterSession">The session whose trades that list follows: the newest earlier date; null when none.</param>
public sealed record ShareholderPublication(DateOnly PublishedFor, DateOnly? AfterSession)
{
    /// <summary>Null when <paramref name="dates"/> is empty.</summary>
    public static ShareholderPublication? From(IEnumerable<DateOnly> dates)
    {
        var distinct = dates.Distinct().OrderDescending().Take(2).ToArray();
        return distinct.Length == 0 ? null : new ShareholderPublication(distinct[0], distinct.Length > 1 ? distinct[1] : null);
    }

    /// <summary>New data: a list dated after the one the last completed all-symbols run saw (or no such run yet).</summary>
    public bool IsNewerThan(DateOnly? lastCompleted) => lastCompleted is null || PublishedFor > lastCompleted.Value;
}
