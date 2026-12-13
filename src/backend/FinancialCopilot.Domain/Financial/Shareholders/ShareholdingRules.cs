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
    /// <summary>
    /// Every holder of either list: current holders in their order, then the holders who left. Named holders are matched
    /// by name key. «شخص حقیقی» rows are matched by <see cref="UnnamedIndividualMatcher"/> (BUG-149); each change carries
    /// the row key of <see cref="HolderRowKeys"/>.
    /// </summary>
    public static IReadOnlyList<HolderChange> Compare(
        IReadOnlyList<MajorShareholding> previous,
        IReadOnlyList<MajorShareholding> current)
    {
        var currentKeys = HolderRowKeys.Of(current);
        var before = previous
            .Where(holding => !ShareholderName.IsUnnamedIndividual(holding.Name.Key))
            .ToDictionary(holding => holding.Name.Key, StringComparer.Ordinal);

        var previousIndividuals = previous.Where(holding => ShareholderName.IsUnnamedIndividual(holding.Name.Key)).ToArray();
        var currentIndividuals = current.Where(holding => ShareholderName.IsUnnamedIndividual(holding.Name.Key)).ToArray();
        var pairs = UnnamedIndividualMatcher.Match(
            previousIndividuals.Select(holding => holding.Shares).ToArray(),
            currentIndividuals.Select(holding => holding.Shares).ToArray());

        var changes = new List<HolderChange>(current.Count + previous.Count);
        var individual = 0;
        for (var index = 0; index < current.Count; index++)
        {
            var holding = current[index];
            MajorShareholding? old;
            if (ShareholderName.IsUnnamedIndividual(holding.Name.Key))
            {
                old = pairs[individual++] is { } paired ? previousIndividuals[paired] : null;
            }
            else
            {
                old = before.Remove(holding.Name.Key, out var named) ? named : null;
            }

            changes.Add(Change(holding.Name.Display, currentKeys[index], old, holding));
        }

        changes.AddRange(previous
            .Where(holding => !ShareholderName.IsUnnamedIndividual(holding.Name.Key) && before.ContainsKey(holding.Name.Key))
            .Select(holding => Change(holding.Name.Display, holding.Name.Key, holding, null)));
        var pairedBefore = pairs.OfType<int>().ToHashSet();
        changes.AddRange(previousIndividuals
            .Select((holding, rank) => (holding, rank))
            .Where(item => !pairedBefore.Contains(item.rank))
            .Select(item => Change(item.holding.Name.Display, HolderRowKeys.Previous(item.holding.Name.Key, item.rank + 1), item.holding, null)));
        return changes;
    }

    private static HolderChange Change(string name, string key, MajorShareholding? old, MajorShareholding? now)
    {
        if (now is null)
            return new HolderChange(name, key, HolderChangeKind.Left, old!.Shares, null, old.Percent, null);
        if (old is null)
            return new HolderChange(name, key, HolderChangeKind.Entered, null, now.Shares, null, now.Percent);

        var kind = now.Shares.CompareTo(old.Shares) switch
        {
            > 0 => HolderChangeKind.Increased,
            < 0 => HolderChangeKind.Decreased,
            _ => HolderChangeKind.Unchanged
        };
        return new HolderChange(name, key, kind, old.Shares, now.Shares, old.Percent, now.Percent);
    }
}

/// <summary>
/// BUG-149: TSETMC gives natural persons no name and no id, so the «شخص حقیقی» rows of two lists are paired by share count.
/// First rows with the same count (a person who did not trade, by far the usual case); then the rest by nearest count,
/// with the smallest total difference; rows left over entered or left the list. A heuristic: two people who both traded
/// between the lists can be paired the wrong way round, but two people are never summed into one.
/// </summary>
public static class UnnamedIndividualMatcher
{
    /// <returns>For each current row, the index of its previous row, or null when it entered.</returns>
    public static int?[] Match(IReadOnlyList<decimal> previous, IReadOnlyList<decimal> current)
    {
        var result = new int?[current.Count];
        var freePrevious = Enumerable.Range(0, previous.Count).ToList();
        var freeCurrent = new List<int>();
        for (var index = 0; index < current.Count; index++)
        {
            var same = freePrevious.FindIndex(candidate => previous[candidate] == current[index]);
            if (same < 0)
            {
                freeCurrent.Add(index);
                continue;
            }

            result[index] = freePrevious[same];
            freePrevious.RemoveAt(same);
        }

        foreach (var (now, before) in Nearest(freePrevious.Select(index => (index, previous[index])).ToArray(),
                     freeCurrent.Select(index => (index, current[index])).ToArray()))
            result[now] = before;
        return result;
    }

    /// <summary>
    /// Minimum total |difference| pairing of every row of the shorter side with a row of the longer side. On sorted
    /// counts an optimal pairing keeps the order, so a DP over both sorted sides finds it.
    /// </summary>
    private static IEnumerable<(int Current, int Previous)> Nearest((int Index, decimal Shares)[] previous, (int Index, decimal Shares)[] current)
    {
        if (previous.Length == 0 || current.Length == 0) yield break;
        var swap = previous.Length > current.Length;
        var shorter = (swap ? current : previous).OrderBy(row => row.Shares).ThenBy(row => row.Index).ToArray();
        var longer = (swap ? previous : current).OrderBy(row => row.Shares).ThenBy(row => row.Index).ToArray();

        // cost[i, j]: best pairing of the first i shorter rows within the first j longer rows (j >= i).
        var cost = new decimal[shorter.Length + 1, longer.Length + 1];
        for (var i = 1; i <= shorter.Length; i++)
        for (var j = 0; j <= longer.Length; j++)
            cost[i, j] = j < i
                ? decimal.MaxValue
                : Math.Min(
                    j > i ? cost[i, j - 1] : decimal.MaxValue,
                    cost[i - 1, j - 1] == decimal.MaxValue ? decimal.MaxValue : cost[i - 1, j - 1] + Math.Abs(shorter[i - 1].Shares - longer[j - 1].Shares));

        var pairs = new List<(int Current, int Previous)>(shorter.Length);
        for (int i = shorter.Length, j = longer.Length; i > 0; j--)
        {
            if (j > i && cost[i, j] == cost[i, j - 1]) continue;
            pairs.Add(swap ? (shorter[i - 1].Index, longer[j - 1].Index) : (longer[j - 1].Index, shorter[i - 1].Index));
            i--;
        }

        foreach (var pair in pairs) yield return pair;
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
    RemoveDay,

    /// <summary>
    /// BUG-149: the stored snapshot of <see cref="ShareholdingDecision.UpgradeDay"/> holds this same list in the old form
    /// with every «شخص حقیقی» summed into one row; rewrite its holdings with the separate rows, keeping its day.
    /// </summary>
    UpgradeInPlace
}

/// <summary>A stored snapshot, as far as the decision needs it.</summary>
public sealed record StoredShareholdingSnapshot(DateOnly ObservedOn, string Fingerprint, int HolderCount);

/// <param name="UpgradeDay">The snapshot to rewrite for <see cref="ShareholdingSnapshotAction.UpgradeInPlace"/>.</param>
public sealed record ShareholdingDecision(ShareholderReadOutcome Outcome, ShareholdingSnapshotAction Action, DateOnly? UpgradeDay = null);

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

        // BUG-149: the same list stored in the old merged form is not a change; its snapshot gets the separate rows.
        if (list.HasSeveralIndividuals && (sameDay ?? earlier) is { } stored && stored.Fingerprint == list.LegacyFingerprint)
            return new(ShareholderReadOutcome.Unchanged, ShareholdingSnapshotAction.UpgradeInPlace, stored.ObservedOn);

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
