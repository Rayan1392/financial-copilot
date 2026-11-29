namespace FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;

/// <summary>One stored row of a group's current revision.</summary>
public sealed record StoredPriceAdjustmentRow(
    Guid Id,
    int GroupOrdinal,
    decimal AdjustedPrice,
    decimal UnadjustedPrice);

/// <summary>
/// The current (not superseded) revision of one group as stored for one source flow.
/// </summary>
public sealed record StoredPriceAdjustmentGroup(
    PriceAdjustmentGroupKey Key,
    int Revision,
    bool IsMissingFromSource,
    IReadOnlyList<StoredPriceAdjustmentRow> Rows);

/// <summary>A row to insert: ordinal inside its group, and the stored row it replaces, if any.</summary>
public sealed record PlannedPriceAdjustmentRow(
    PriceAdjustmentSourceRow Source,
    int GroupOrdinal,
    Guid? SupersedesId);

public sealed record PlannedNewGroup(
    PriceAdjustmentGroupKey Key,
    int Revision,
    IReadOnlyList<PlannedPriceAdjustmentRow> Rows);

public sealed record PlannedRevisedGroup(
    PriceAdjustmentGroupKey Key,
    int Revision,
    IReadOnlyList<Guid> SupersededRowIds,
    IReadOnlyList<PlannedPriceAdjustmentRow> Rows);

/// <summary>A stored group the response repeats with the same values.</summary>
public sealed record PlannedUnchangedGroup(
    PriceAdjustmentGroupKey Key,
    bool ReappearedAfterMissing,
    IReadOnlyList<StoredPriceAdjustmentRow> Rows);

public enum PriceAdjustmentReconciliationRefusal
{
    None,

    /// <summary>The provider returned no rows; an empty history is never trusted.</summary>
    EmptyResponse,

    /// <summary>The response has more than 20% fewer rows than the stored active rows.</summary>
    ResponseShrank
}

public sealed record PriceAdjustmentReconciliationPlan(
    PriceAdjustmentReconciliationRefusal Refusal,
    int RowsRead,
    int DuplicateRows,
    int BaselineRows,
    IReadOnlyList<PlannedNewGroup> NewGroups,
    IReadOnlyList<PlannedRevisedGroup> RevisedGroups,
    IReadOnlyList<PlannedUnchangedGroup> UnchangedGroups,
    IReadOnlyList<StoredPriceAdjustmentGroup> MissingGroups)
{
    public bool IsRefused => Refusal != PriceAdjustmentReconciliationRefusal.None;

    public int RowsRejected =>
        NewGroups.SelectMany(group => group.Rows)
            .Concat(RevisedGroups.SelectMany(group => group.Rows))
            .Count(row => !row.Source.HasPositivePrices);
}

/// <summary>
/// Reconciles the full adjustment history one source flow returned with what is stored for that flow
/// (Feature 169, design 5.6 "Revisions, disappearance and duplicates across syncs"). Pure: the caller
/// loads the stored groups, applies the plan in one transaction and stamps the watermark.
/// <list type="bullet">
/// <item>Rows are grouped by (InsCode, source date). Exact duplicate rows count once.</item>
/// <item>A group whose set of (adjusted, unadjusted) prices equals the stored one is unchanged.</item>
/// <item>A group whose set differs gets a new revision; every row of the old revision is superseded.</item>
/// <item>A stored group the response no longer has is marked missing from the source.</item>
/// <item>An empty response, or one more than 20% smaller than the stored active rows, is refused and
/// nothing is changed.</item>
/// </list>
/// </summary>
public static class PriceAdjustmentReconciliation
{
    /// <summary>Largest accepted drop in row count against the stored active rows.</summary>
    public const decimal MaximumShrinkRatio = 0.20m;

    public static PriceAdjustmentReconciliationPlan Plan(
        IReadOnlyCollection<PriceAdjustmentSourceRow> incoming,
        IReadOnlyCollection<StoredPriceAdjustmentGroup> stored)
    {
        ArgumentNullException.ThrowIfNull(incoming);
        ArgumentNullException.ThrowIfNull(stored);

        var incomingGroups = incoming
            .GroupBy(row => row.Key)
            .ToDictionary(
                group => group.Key,
                group => group
                    .Select(row => (row.AdjustedPrice, row.UnadjustedPrice))
                    .Distinct()
                    .OrderBy(prices => prices.UnadjustedPrice)
                    .ThenBy(prices => prices.AdjustedPrice)
                    .Select(prices => new PriceAdjustmentSourceRow(
                        group.Key.InsCode, group.Key.SourceDate, prices.AdjustedPrice, prices.UnadjustedPrice))
                    .ToArray());

        var distinctRows = incomingGroups.Values.Sum(rows => rows.Length);
        var duplicates = incoming.Count - distinctRows;
        var baseline = stored.Where(group => !group.IsMissingFromSource).Sum(group => group.Rows.Count);

        var refusal = incoming.Count == 0
            ? PriceAdjustmentReconciliationRefusal.EmptyResponse
            : baseline > 0 && distinctRows < baseline * (1 - MaximumShrinkRatio)
                ? PriceAdjustmentReconciliationRefusal.ResponseShrank
                : PriceAdjustmentReconciliationRefusal.None;
        if (refusal != PriceAdjustmentReconciliationRefusal.None)
            return new PriceAdjustmentReconciliationPlan(
                refusal, incoming.Count, duplicates, baseline, [], [], [], []);

        var storedByKey = stored.ToDictionary(group => group.Key);
        var newGroups = new List<PlannedNewGroup>();
        var revisedGroups = new List<PlannedRevisedGroup>();
        var unchangedGroups = new List<PlannedUnchangedGroup>();

        foreach (var (key, rows) in incomingGroups.OrderBy(pair => pair.Key.InsCode).ThenBy(pair => pair.Key.SourceDate))
        {
            if (!storedByKey.TryGetValue(key, out var current))
            {
                newGroups.Add(new PlannedNewGroup(
                    key, 1, rows.Select((row, ordinal) => new PlannedPriceAdjustmentRow(row, ordinal, null)).ToArray()));
                continue;
            }

            var currentRows = current.Rows.OrderBy(row => row.GroupOrdinal).ToArray();
            if (SamePrices(rows, currentRows))
            {
                unchangedGroups.Add(new PlannedUnchangedGroup(key, current.IsMissingFromSource, currentRows));
                continue;
            }

            revisedGroups.Add(new PlannedRevisedGroup(
                key,
                current.Revision + 1,
                currentRows.Select(row => row.Id).ToArray(),
                rows.Select((row, ordinal) => new PlannedPriceAdjustmentRow(
                    row, ordinal, ordinal < currentRows.Length ? currentRows[ordinal].Id : null)).ToArray()));
        }

        var missing = stored
            .Where(group => !group.IsMissingFromSource && !incomingGroups.ContainsKey(group.Key))
            .OrderBy(group => group.Key.InsCode).ThenBy(group => group.Key.SourceDate)
            .ToArray();

        return new PriceAdjustmentReconciliationPlan(
            PriceAdjustmentReconciliationRefusal.None, incoming.Count, duplicates, baseline,
            newGroups, revisedGroups, unchangedGroups, missing);
    }

    private static bool SamePrices(
        IReadOnlyList<PriceAdjustmentSourceRow> incoming,
        IReadOnlyList<StoredPriceAdjustmentRow> stored)
    {
        if (incoming.Count != stored.Count) return false;

        var storedPrices = stored
            .Select(row => (row.AdjustedPrice, row.UnadjustedPrice))
            .OrderBy(prices => prices.UnadjustedPrice)
            .ThenBy(prices => prices.AdjustedPrice)
            .ToArray();
        for (var index = 0; index < incoming.Count; index++)
        {
            if (incoming[index].AdjustedPrice != storedPrices[index].AdjustedPrice ||
                incoming[index].UnadjustedPrice != storedPrices[index].UnadjustedPrice)
                return false;
        }

        return true;
    }
}
