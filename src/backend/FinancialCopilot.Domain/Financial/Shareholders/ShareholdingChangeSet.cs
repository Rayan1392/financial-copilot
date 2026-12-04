namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>Feature 182: the period a set of holder changes covers.</summary>
public enum ShareholdingWindow
{
    /// <summary>
    /// The latest trading session: the newest stored list against the one before it when the list changed on that
    /// session, else no change (change 181 «latest-session-date»).
    /// </summary>
    Latest,
    Days7,
    Days30,
    Days90
}

/// <summary>The one owner of the window codes of the card and of the task state.</summary>
public static class ShareholdingWindows
{
    private static readonly (ShareholdingWindow Window, string Code, int? Days)[] Known =
    [
        (ShareholdingWindow.Latest, "latest", null),
        (ShareholdingWindow.Days7, "d7", 7),
        (ShareholdingWindow.Days30, "d30", 30),
        (ShareholdingWindow.Days90, "d90", 90)
    ];

    /// <summary>In card order: the latest change, then the growing periods.</summary>
    public static IReadOnlyList<ShareholdingWindow> All { get; } = Known.Select(item => item.Window).ToArray();

    public static string Code(ShareholdingWindow window) => Known.First(item => item.Window == window).Code;

    /// <summary>Null for <see cref="ShareholdingWindow.Latest"/>.</summary>
    public static int? Days(ShareholdingWindow window) => Known.First(item => item.Window == window).Days;

    public static ShareholdingWindow? Parse(string? code) =>
        Known.Where(item => string.Equals(item.Code, code, StringComparison.Ordinal))
            .Select(item => (ShareholdingWindow?)item.Window)
            .FirstOrDefault();

    public static ShareholdingWindow? FromDays(int days) =>
        Known.Where(item => item.Days == days).Select(item => (ShareholdingWindow?)item.Window).FirstOrDefault();
}

/// <param name="Date">The day of the snapshot the newest list is compared with.</param>
/// <param name="Partial">The share has been tracked for less than the period: the base is its oldest snapshot.</param>
public sealed record ShareholdingWindowBase(DateOnly Date, bool Partial);

public static class ShareholdingWindowBases
{
    /// <summary>
    /// The snapshot the newest one is compared with. For the latest change it is the snapshot before the newest. For a
    /// period of N days it is the newest snapshot on or before (anchor − N days), the list that was in force then; the
    /// anchor is the later of the newest snapshot's day and its confirmed session (change 181 «latest-session-date»).
    /// When that base is the newest snapshot itself the period brought no change (an empty set); when the share was not
    /// tracked that long ago, its oldest snapshot. Null when the share has fewer than two snapshots.
    /// </summary>
    /// <param name="confirmedThrough">The confirmed session of the newest snapshot; null when none.</param>
    public static ShareholdingWindowBase? Choose(
        IEnumerable<DateOnly> snapshotDays, ShareholdingWindow window, DateOnly? confirmedThrough = null)
    {
        var days = snapshotDays.Distinct().OrderDescending().ToArray();
        if (days.Length < 2) return null;
        if (ShareholdingWindows.Days(window) is not { } length) return new ShareholdingWindowBase(days[1], false);

        var anchor = confirmedThrough is { } confirmed && confirmed > days[0] ? confirmed : days[0];
        var limit = anchor.AddDays(-length);
        foreach (var day in days)
            if (day <= limit)
                return new ShareholdingWindowBase(day, false);
        return new ShareholdingWindowBase(days[^1], true);
    }
}

/// <summary>
/// Feature 182 (OQ-335): share counts of every holder change without a trade when the company's share count changes
/// (a capital increase). The share count a list implies is the sum of its holders' shares over the sum of their percents;
/// when two lists imply counts further apart than the threshold, their difference must not be read as buying or selling.
/// The sums keep the rounding of one small holder's percent from deciding it.
/// </summary>
public static class CapitalChangeGuard
{
    public const decimal Threshold = 0.005m;

    /// <summary>For a list of fewer than <see cref="ShortList"/> holders the rounding of a percent weighs more.</summary>
    public const decimal ShortListThreshold = 0.01m;

    public const int ShortList = 3;

    /// <summary>Null when the list has no percent to divide by.</summary>
    public static decimal? ImpliedShareCount(IReadOnlyCollection<MajorShareholding> holdings)
    {
        var percent = holdings.Sum(holding => holding.Percent);
        return percent > 0 ? holdings.Sum(holding => holding.Shares) / percent * 100m : null;
    }

    public static bool HasChanged(IReadOnlyCollection<MajorShareholding> previous, IReadOnlyCollection<MajorShareholding> current)
    {
        if (ImpliedShareCount(previous) is not { } before || ImpliedShareCount(current) is not { } after) return false;
        var larger = Math.Max(before, after);
        if (larger <= 0) return false;
        var threshold = previous.Count < ShortList || current.Count < ShortList ? ShortListThreshold : Threshold;
        return Math.Abs(after - before) / larger > threshold;
    }
}

/// <summary>
/// One holder's change inside a change set. For a holder that entered or left the list the deltas are null: its holding
/// below 1% is not published. In a set marked as a capital change only <see cref="PercentDelta"/> is given.
/// </summary>
/// <param name="ValueToman">|change in shares| × the closing price, in Toman; null without a price.</param>
public sealed record ShareholdingChangeItem(
    string Key,
    string Name,
    HolderChangeKind Kind,
    decimal? PreviousShares,
    decimal? CurrentShares,
    decimal? PreviousPercent,
    decimal? CurrentPercent,
    decimal? SharesDelta,
    decimal? PercentDelta,
    decimal? ValueToman);

/// <param name="Shares">Sum of the share-count changes; null in a capital change.</param>
/// <param name="ValueToman">Null without a price or in a capital change.</param>
public sealed record ShareholdingChangeTotal(int Holders, decimal? Shares, decimal? ValueToman);

/// <summary>
/// Feature 182: what changed between two stored lists of one share. Unchanged holders are left out. Buyers and holders
/// that entered come first, then sellers and holders that left; inside each group the largest change first.
/// </summary>
public sealed record ShareholdingChangeSet(
    ShareholdingWindow Window,
    DateOnly BaseDay,
    DateOnly CurrentDay,
    bool Partial,
    bool CapitalChanged,
    IReadOnlyList<ShareholdingChangeItem> Items,
    ShareholdingChangeTotal Bought,
    ShareholdingChangeTotal Sold,
    int Entered,
    int Left)
{
    /// <summary>A change of percent below this is rounding, in a set that can only be read in percentage points.</summary>
    public const decimal SmallestPercentChange = 0.01m;

    private const decimal RialPerToman = 10m;

    /// <param name="closingPriceRial">The closing price to value share-count changes with; null when none is on file.</param>
    public static ShareholdingChangeSet Build(
        ShareholdingWindow window,
        ShareholdingWindowBase @base,
        DateOnly currentDay,
        IReadOnlyList<MajorShareholding> previous,
        IReadOnlyList<MajorShareholding> current,
        decimal? closingPriceRial)
    {
        var capitalChanged = CapitalChangeGuard.HasChanged(previous, current);
        var items = ShareholdingComparison.Compare(previous, current)
            .Select(change => capitalChanged ? InPercentagePoints(change) : InShares(change, closingPriceRial))
            .OfType<ShareholdingChangeItem>()
            .OrderBy(item => item.Kind is HolderChangeKind.Increased or HolderChangeKind.Entered ? 0 : 1)
            .ThenByDescending(item => Size(item, capitalChanged))
            .ThenBy(item => item.Key, StringComparer.Ordinal)
            .ToArray();
        return new ShareholdingChangeSet(
            window, @base.Date, currentDay, @base.Partial, capitalChanged, items,
            Total(items, HolderChangeKind.Increased, capitalChanged),
            Total(items, HolderChangeKind.Decreased, capitalChanged),
            items.Count(item => item.Kind == HolderChangeKind.Entered),
            items.Count(item => item.Kind == HolderChangeKind.Left));
    }

    private static ShareholdingChangeItem? InShares(HolderChange change, decimal? closingPriceRial)
    {
        switch (change.Kind)
        {
            case HolderChangeKind.Unchanged:
                return null;
            case HolderChangeKind.Entered or HolderChangeKind.Left:
                return new ShareholdingChangeItem(change.Key, change.Name, change.Kind, change.PreviousShares, change.CurrentShares,
                    change.PreviousPercent, change.CurrentPercent, null, null, null);
            default:
                var delta = change.CurrentShares!.Value - change.PreviousShares!.Value;
                return new ShareholdingChangeItem(change.Key, change.Name, change.Kind, change.PreviousShares, change.CurrentShares,
                    change.PreviousPercent, change.CurrentPercent, delta, change.CurrentPercent - change.PreviousPercent,
                    closingPriceRial is { } price ? Math.Abs(delta) * price / RialPerToman : null);
        }
    }

    /// <summary>In a capital change the share counts of both lists are not comparable; the percent of ownership is.</summary>
    private static ShareholdingChangeItem? InPercentagePoints(HolderChange change)
    {
        if (change.Kind is HolderChangeKind.Entered or HolderChangeKind.Left)
            return new ShareholdingChangeItem(change.Key, change.Name, change.Kind, change.PreviousShares, change.CurrentShares,
                change.PreviousPercent, change.CurrentPercent, null, null, null);

        var delta = change.CurrentPercent!.Value - change.PreviousPercent!.Value;
        if (Math.Abs(delta) < SmallestPercentChange) return null;
        return new ShareholdingChangeItem(change.Key, change.Name, delta > 0 ? HolderChangeKind.Increased : HolderChangeKind.Decreased,
            change.PreviousShares, change.CurrentShares, change.PreviousPercent, change.CurrentPercent, null, delta, null);
    }

    /// <summary>What a row is ordered by: the size of its change, or for an entry or exit the holding that crossed 1%.</summary>
    private static decimal Size(ShareholdingChangeItem item, bool capitalChanged) => item.Kind switch
    {
        HolderChangeKind.Entered => (capitalChanged ? item.CurrentPercent : item.CurrentShares) ?? 0,
        HolderChangeKind.Left => (capitalChanged ? item.PreviousPercent : item.PreviousShares) ?? 0,
        _ => Math.Abs((capitalChanged ? item.PercentDelta : item.SharesDelta) ?? 0)
    };

    private static ShareholdingChangeTotal Total(IReadOnlyList<ShareholdingChangeItem> items, HolderChangeKind kind, bool capitalChanged)
    {
        var rows = items.Where(item => item.Kind == kind).ToArray();
        if (capitalChanged) return new ShareholdingChangeTotal(rows.Length, null, null);
        return new ShareholdingChangeTotal(
            rows.Length,
            rows.Sum(item => Math.Abs(item.SharesDelta ?? 0)),
            rows.Length > 0 && rows.All(item => item.ValueToman is not null) ? rows.Sum(item => item.ValueToman!.Value) : null);
    }
}
