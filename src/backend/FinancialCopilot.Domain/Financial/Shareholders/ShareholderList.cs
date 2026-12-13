using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>
/// Feature 181: the major shareholders of one instrument as read once. Rows without a name, with no shares or with a
/// percent outside (0, 100] are dropped and counted; rows whose names fold to the same key are merged by summing
/// (OQ-328), except «شخص حقیقی»: TSETMC names every natural person so, with no holder id, and each such row is a different
/// person (BUG-149). The fingerprint identifies the content (keys and share counts), so an unchanged list is recognised.
/// </summary>
public sealed class ShareholderList
{
    /// <summary>A list above this total is not trusted (rounding of each percent allows a little over 100).</summary>
    public const decimal MaximumTotalPercent = 100.5m;

    private ShareholderList(IReadOnlyList<MajorShareholding> holdings, int droppedRows)
    {
        Holdings = holdings;
        DroppedRows = droppedRows;
        TotalPercent = holdings.Sum(holding => holding.Percent);
        Fingerprint = ComputeFingerprint(holdings);
        LegacyFingerprint = ComputeFingerprint(MergeIndividuals(holdings));
    }

    /// <summary>Largest holding first, then by key.</summary>
    public IReadOnlyList<MajorShareholding> Holdings { get; }

    public int DroppedRows { get; }

    public decimal TotalPercent { get; }

    /// <summary>SHA-256 (hex) of the sorted «key|shares» lines; percent is left out because it follows from shares.</summary>
    public string Fingerprint { get; }

    /// <summary>
    /// BUG-149: the fingerprint the list had before «شخص حقیقی» rows were kept apart (all of them summed into one). A
    /// stored snapshot with this fingerprint holds the same list in the old merged form.
    /// </summary>
    public string LegacyFingerprint { get; }

    /// <summary>BUG-149: more than one «شخص حقیقی» row, so the old merged form differs from this one.</summary>
    public bool HasSeveralIndividuals => Fingerprint != LegacyFingerprint;

    public bool IsEmpty => Holdings.Count == 0;

    public bool ExceedsTotal => TotalPercent > MaximumTotalPercent;

    public static ShareholderList From(IEnumerable<ShareholderSourceRow> rows)
    {
        var dropped = 0;
        var merged = new Dictionary<string, MajorShareholding>(StringComparer.Ordinal);
        var individuals = new List<MajorShareholding>();
        foreach (var row in rows)
        {
            var name = ShareholderName.Create(row.Name);
            if (name is null || row.Shares <= 0 || row.Percent <= 0 || row.Percent > 100)
            {
                dropped++;
                continue;
            }

            if (ShareholderName.IsUnnamedIndividual(name.Key))
            {
                individuals.Add(new MajorShareholding(name, row.Shares, row.Percent));
                continue;
            }

            merged[name.Key] = merged.TryGetValue(name.Key, out var existing)
                ? existing with { Shares = existing.Shares + row.Shares, Percent = existing.Percent + row.Percent }
                : new MajorShareholding(name, row.Shares, row.Percent);
        }

        return new ShareholderList(Ordered(merged.Values.Concat(individuals)), dropped);
    }

    /// <summary>A stored list read back (holdings as stored), for a fingerprint or a comparison.</summary>
    public static ShareholderList Of(IEnumerable<MajorShareholding> holdings) => new(Ordered(holdings), 0);

    /// <summary>Largest holding first, then by key; equal individuals keep a stable order by percent.</summary>
    private static MajorShareholding[] Ordered(IEnumerable<MajorShareholding> holdings) => holdings
        .OrderByDescending(holding => holding.Shares)
        .ThenBy(holding => holding.Name.Key, StringComparer.Ordinal)
        .ThenByDescending(holding => holding.Percent)
        .ToArray();

    /// <summary>The old rule (OQ-328 for every name): all «شخص حقیقی» rows summed into one.</summary>
    private static IEnumerable<MajorShareholding> MergeIndividuals(IReadOnlyList<MajorShareholding> holdings)
    {
        var individuals = holdings.Where(holding => ShareholderName.IsUnnamedIndividual(holding.Name.Key)).ToArray();
        var others = holdings.Where(holding => !ShareholderName.IsUnnamedIndividual(holding.Name.Key));
        return individuals.Length <= 1
            ? holdings
            : others.Append(individuals[0] with
            {
                Shares = individuals.Sum(holding => holding.Shares),
                Percent = individuals.Sum(holding => holding.Percent)
            });
    }

    public static string ComputeFingerprint(IEnumerable<MajorShareholding> holdings)
    {
        var text = new StringBuilder();
        foreach (var holding in holdings.OrderBy(holding => holding.Name.Key, StringComparer.Ordinal))
            text.Append(holding.Name.Key).Append('|')
                .Append(decimal.Round(holding.Shares).ToString(CultureInfo.InvariantCulture)).Append('\n');
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}

/// <summary>What the BUG-149 repair does with one stored snapshot.</summary>
public enum IndividualsRepairOutcome
{
    /// <summary>Rewrite the snapshot with <see cref="IndividualsRepairChoice.List"/>: the same list with separate individuals.</summary>
    Rewrite,

    /// <summary>The snapshot already holds a list TSETMC published (one or no «شخص حقیقی», or already separate).</summary>
    AlreadySeparate,

    /// <summary>No list TSETMC gave sums to the stored one; the snapshot is left as it is.</summary>
    Mismatch
}

public sealed record IndividualsRepairChoice(IndividualsRepairOutcome Outcome, ShareholderList? List = null);

/// <summary>A list of the dated service with its provider date.</summary>
public sealed record DatedShareholderList(DateOnly ProviderDate, ShareholderList List);

/// <summary>
/// BUG-149: which list TSETMC gave for a stored snapshot's day is the one the snapshot holds in the old merged form. The
/// dated service answers with the list on or before the day and the next one; a snapshot read from it holds the next
/// one (or the one of its own provider date, for a backfilled snapshot), an older snapshot read from the latest service may
/// hold either. Only a list whose merged form has exactly the stored fingerprint is used, so a wrong guess writes nothing.
/// </summary>
public static class IndividualsRepairRule
{
    public static IndividualsRepairChoice Choose(
        DateOnly observedOn, DateOnly? providerDate, string storedFingerprint, IReadOnlyList<DatedShareholderList> lists)
    {
        var ordered = lists
            .OrderBy(list => providerDate is { } own && list.ProviderDate == own ? 0 : 1)
            .ThenBy(list => list.ProviderDate > observedOn ? 0 : 1)
            .ThenBy(list => list.ProviderDate > observedOn ? list.ProviderDate.DayNumber : -list.ProviderDate.DayNumber)
            .ToArray();
        if (ordered.Any(list => list.List.Fingerprint == storedFingerprint))
            return new IndividualsRepairChoice(IndividualsRepairOutcome.AlreadySeparate);
        var match = ordered.FirstOrDefault(list => list.List.HasSeveralIndividuals && list.List.LegacyFingerprint == storedFingerprint);
        return match is null
            ? new IndividualsRepairChoice(IndividualsRepairOutcome.Mismatch)
            : new IndividualsRepairChoice(IndividualsRepairOutcome.Rewrite, match.List);
    }
}
