namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>
/// Change «partial-publication» (BUG-126): TSETMC writes the dated lists of a session row by row over a while, so a list
/// read right after the new date first shows may hold only some of its holders. A scheduled run reads a newly published
/// session only after the date has shown for the settle time (owner, Gate A 2026-12-08: 60 minutes).
/// </summary>
public static class ShareholderPublicationSettle
{
    public static readonly TimeSpan Default = TimeSpan.FromMinutes(60);

    /// <param name="firstSeen">When a scheduled moment first saw the published date; null when none has yet.</param>
    /// <param name="settle">Zero turns the wait off.</param>
    public static bool IsSettled(DateTimeOffset? firstSeen, DateTimeOffset now, TimeSpan settle)
    {
        if (settle < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(settle), settle, "The settle time is not negative.");
        if (settle == TimeSpan.Zero) return true;
        return firstSeen is { } seen && now - seen >= settle;
    }
}
