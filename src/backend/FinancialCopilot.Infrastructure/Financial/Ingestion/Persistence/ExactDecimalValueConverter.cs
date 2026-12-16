using System.Globalization;
using System.Numerics;
using FinancialCopilot.Domain.Financial.CyclicalWavesV2;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>
/// Maps an exact decimal to bounded PostgreSQL numeric coefficient chunks and a scale. PostgreSQL
/// permits at most 131072 integer digits in a numeric value, while the coefficient of a valid
/// value can be as large as 147455 digits (integer digits plus fractional scale). Splitting the
/// coefficient keeps each stored numeric within PostgreSQL's limit without losing precision.
/// </summary>
public static class ExactDecimalValueConverter
{
    public const int ChunkDigits = 60_000;

    /// <summary>10^<see cref="ChunkDigits"/>: one chunk is below it. Computed once.</summary>
    private static readonly BigInteger ChunkLimit = BigInteger.Pow(10, ChunkDigits);

    public readonly record struct Parts(short Sign, BigInteger High, BigInteger Middle, BigInteger Low, short Scale);

    public static Parts Split(ExactDecimal value)
    {
        var digits = BigInteger.Abs(value.UnscaledValue).ToString(CultureInfo.InvariantCulture);
        var lowStart = Math.Max(0, digits.Length - ChunkDigits);
        var low = ParseChunk(digits[lowStart..]);
        var middleStart = Math.Max(0, lowStart - ChunkDigits);
        var middle = lowStart == 0 ? BigInteger.Zero : ParseChunk(digits[middleStart..lowStart]);
        var high = middleStart == 0 ? BigInteger.Zero : ParseChunk(digits[..middleStart]);
        return new Parts((short)value.UnscaledValue.Sign, high, middle, low, (short)value.Scale);
    }

    public static ExactDecimal? Restore(
        BigInteger? high,
        BigInteger? middle,
        BigInteger? low,
        short? sign,
        short? scale)
    {
        if (high is null && middle is null && low is null && sign is null && scale is null)
            return null;
        if (high is null || middle is null || low is null || sign is null || scale is null)
            throw new InvalidDataException("Exact decimal storage parts must be all null or all present.");
        if (sign is < -1 or > 1 || high < 0 || middle < 0 || low < 0 ||
            high >= ChunkLimit || middle >= ChunkLimit || low >= ChunkLimit)
            throw new InvalidDataException("Exact decimal storage parts are outside the supported range.");

        // BUG-162: rebuild the coefficient arithmetically. Padding each chunk to 60,000 digits and parsing the joined
        // 120,000-digit text cost ~16 ms per value, even for «7.43», and ~80 s for one market-wide P/E list.
        var coefficient = low.Value;
        if (!middle.Value.IsZero || !high.Value.IsZero)
            coefficient += middle.Value * ChunkLimit + high.Value * ChunkLimit * ChunkLimit;
        if (sign == -1) coefficient = BigInteger.Negate(coefficient);
        if (sign == 0 && !coefficient.IsZero || sign != 0 && coefficient.IsZero)
            throw new InvalidDataException("Exact decimal sign does not match its coefficient.");
        return new ExactDecimal(coefficient, scale.Value);
    }

    private static BigInteger ParseChunk(string digits) =>
        BigInteger.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
}
