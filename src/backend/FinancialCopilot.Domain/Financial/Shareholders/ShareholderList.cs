using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>
/// Feature 181: the major shareholders of one instrument as read once. Rows without a name, with no shares or with a
/// percent outside (0, 100] are dropped and counted; rows whose names fold to the same key are merged by summing
/// (OQ-328). The fingerprint identifies the content (keys and share counts), so an unchanged list is recognised.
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
    }

    /// <summary>Largest holding first, then by key.</summary>
    public IReadOnlyList<MajorShareholding> Holdings { get; }

    public int DroppedRows { get; }

    public decimal TotalPercent { get; }

    /// <summary>SHA-256 (hex) of the sorted «key|shares» lines; percent is left out because it follows from shares.</summary>
    public string Fingerprint { get; }

    public bool IsEmpty => Holdings.Count == 0;

    public bool ExceedsTotal => TotalPercent > MaximumTotalPercent;

    public static ShareholderList From(IEnumerable<ShareholderSourceRow> rows)
    {
        var dropped = 0;
        var merged = new Dictionary<string, MajorShareholding>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var name = ShareholderName.Create(row.Name);
            if (name is null || row.Shares <= 0 || row.Percent <= 0 || row.Percent > 100)
            {
                dropped++;
                continue;
            }

            merged[name.Key] = merged.TryGetValue(name.Key, out var existing)
                ? existing with { Shares = existing.Shares + row.Shares, Percent = existing.Percent + row.Percent }
                : new MajorShareholding(name, row.Shares, row.Percent);
        }

        var holdings = merged.Values
            .OrderByDescending(holding => holding.Shares)
            .ThenBy(holding => holding.Name.Key, StringComparer.Ordinal)
            .ToArray();
        return new ShareholderList(holdings, dropped);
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
