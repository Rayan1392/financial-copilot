using FinancialCopilot.Domain.Financial.Services;

namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>
/// Feature 181: the name of a major shareholder as TSETMC publishes it, and the key that matches it across days. TSETMC
/// writes Arabic «ي» and «ك», irregular spaces and punctuation («شركت سرمايه گذاري .ا.فارس»); the key folds them.
/// </summary>
public sealed record ShareholderName
{
    private ShareholderName(string display, string key) => (Display, Key) = (display, key);

    /// <summary>The name with Persian letters and single spaces, as shown to the admin.</summary>
    public string Display { get; }

    /// <summary>Matching key: no spaces, punctuation or invisible marks, Persian letters.</summary>
    public string Key { get; }

    /// <summary>Null when the name has no letter or digit left after folding.</summary>
    public static ShareholderName? Create(string? raw)
    {
        var key = PersianSymbolNormalizer.Normalize(raw);
        if (key.Length == 0) return null;

        var display = string.Join(' ', raw!
            .Replace('ي', 'ی')
            .Replace('ك', 'ک')
            .Replace('‌', ' ')
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return new ShareholderName(display, key);
    }

    /// <summary>A name read back from storage with the key it was stored with.</summary>
    public static ShareholderName Stored(string display, string key)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A stored holder needs its key.", nameof(key));
        return new ShareholderName(display, key);
    }

    /// <summary>
    /// TSETMC lists every natural person as «شخص حقیقی» without a name, so one such key stands for different people in
    /// different shares; across shares it must not be read as one holder.
    /// </summary>
    /// <remarks>Also true for a row key of one individual (<see cref="HolderRowKeys"/>, «key#n»).</remarks>
    public static bool IsUnnamedIndividual(string key) =>
        string.Equals(HolderRowKeys.NameKey(key), UnnamedIndividualKey, StringComparison.Ordinal);

    private static readonly string UnnamedIndividualKey = PersianSymbolNormalizer.Normalize("شخص حقیقی");

    public bool Equals(ShareholderName? other) => other is not null && other.Key == Key;

    public override int GetHashCode() => Key.GetHashCode(StringComparison.Ordinal);
}

/// <summary>
/// BUG-149: the key of one row of a list. A named holder has one row, keyed by its name key. «شخص حقیقی» rows are
/// different people with one name key, so each gets «key#n», n its rank among the list's individuals (1 = largest); an
/// individual of the earlier list that is in no row of the current one gets «key#pn». Name keys hold no punctuation, so
/// «#» never comes from a name.
/// </summary>
public static class HolderRowKeys
{
    public const char Separator = '#';

    /// <summary>The row keys of a list, in its order.</summary>
    public static string[] Of(IReadOnlyList<MajorShareholding> holdings)
    {
        var rank = 0;
        return holdings
            .Select(holding => ShareholderName.IsUnnamedIndividual(holding.Name.Key) ? Current(holding.Name.Key, ++rank) : holding.Name.Key)
            .ToArray();
    }

    public static string Current(string nameKey, int rank) => $"{nameKey}{Separator}{rank}";

    public static string Previous(string nameKey, int rank) => $"{nameKey}{Separator}p{rank}";

    /// <summary>The rank n of a current individual's row key «key#n»; null for any other key.</summary>
    public static int? CurrentRank(string rowKey)
    {
        var at = rowKey.IndexOf(Separator, StringComparison.Ordinal);
        return at >= 0 && int.TryParse(rowKey.AsSpan(at + 1), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var rank) ? rank : null;
    }

    /// <summary>
    /// BUG-149 (owner, 2026-12-14): when one card shows more than one «شخص حقیقی», each is named with a number so two people
    /// are not read as one: «شخص حقیقی ۱» for the largest in the current list, and so on; one that left the list continues
    /// the numbers after the current individuals.
    /// </summary>
    public static string NumberedIndividual(string display, int number) =>
        $"{display} {string.Concat(number.ToString(System.Globalization.CultureInfo.InvariantCulture).Select(digit => (char)('۰' + (digit - '0'))))}";

    /// <summary>The name key of a row key.</summary>
    public static string NameKey(string rowKey)
    {
        var at = rowKey.IndexOf(Separator, StringComparison.Ordinal);
        return at < 0 ? rowKey : rowKey[..at];
    }
}

/// <summary>One holder of 1% or more of an instrument: number of shares and percent of the instrument's shares.</summary>
public sealed record MajorShareholding(ShareholderName Name, decimal Shares, decimal Percent);

/// <summary>A row as the provider gave it, before validation.</summary>
public sealed record ShareholderSourceRow(string? Name, decimal Shares, decimal Percent);

/// <summary>
/// Feature 181: ordinary shares are the instruments whose ISIN starts with «IRO» and whose market character is 1 (TSE),
/// 3 (Fara Bourse), 5 or 7 (Fara Bourse base market). Checked against the TSETMC market watch on 2026-12-03: these are
/// the share types 300, 303, 313 and 309; «IRO9», «IROA», «IROB», «IROF» (options), «IRO4», «IRO6» are other types.
/// </summary>
public static class OrdinaryShareIsin
{
    public static bool Matches(string? isin) =>
        isin is { Length: 12 } &&
        isin.StartsWith("IRO", StringComparison.Ordinal) &&
        isin[3] is '1' or '3' or '5' or '7';

    /// <summary>ISIN prefixes for a database query; each is followed by the issuer code.</summary>
    public static readonly IReadOnlyList<string> Prefixes = ["IRO1", "IRO3", "IRO5", "IRO7"];
}
