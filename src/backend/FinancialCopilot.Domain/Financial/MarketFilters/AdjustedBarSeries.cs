namespace FinancialCopilot.Domain.Financial.MarketFilters;

/// <summary>Which prices an expression reads (Feature 204 phase 3, OQ-535): as published, or adjusted (F199 B5).</summary>
public enum PriceAdjustmentBasis
{
    /// <summary>Prices as published. Comparing prices across an adjustment is refused (<see cref="FilterUnknownReasons.PriceAdjustmentInWindow"/>).</summary>
    Raw,

    /// <summary>Prices multiplied by the stored backward factor and rescaled so the as-of day keeps its published prices.</summary>
    Adjusted
}

/// <summary>Names of <see cref="PriceAdjustmentBasis"/> as callers write them.</summary>
public static class PriceAdjustmentBasisNames
{
    public const string Raw = "raw";
    public const string Adjusted = "adjusted";

    public static bool TryParse(string? text, PriceAdjustmentBasis fallback, out PriceAdjustmentBasis basis)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case null or "":
                basis = fallback;
                return true;
            case Raw:
                basis = PriceAdjustmentBasis.Raw;
                return true;
            case Adjusted:
                basis = PriceAdjustmentBasis.Adjusted;
                return true;
            default:
                basis = fallback;
                return false;
        }
    }

    public static string NameOf(PriceAdjustmentBasis basis) => basis == PriceAdjustmentBasis.Adjusted ? Adjusted : Raw;
}

/// <summary>
/// An instrument's aligned bars with adjusted price levels (Feature 204 phase 3). <c>factors[i]</c> is the stored
/// backward factor (F169/F199 B4: adjusted price = published price × factor) of the bar at offset i, as of the build
/// date. Every price level is multiplied by <c>factors[i] / factors[0]</c>, so the as-of day keeps its published
/// prices and an event after the as-of day changes nothing (no look-ahead, OQ-535 plan item 4).
/// Day percents are each day's own (already relative to that day's base price) and are not touched. Volume follows the
/// stored series (share-count history is not stored yet, so volume is as published); value in rials is never adjusted.
/// A price level on a day without a stored factor is unknown.
/// </summary>
public sealed class AdjustedBarSeries : IInstrumentBarSeries
{
    private readonly IInstrumentBarSeries published;
    private readonly decimal?[] factors;

    private AdjustedBarSeries(IInstrumentBarSeries published, decimal?[] factors)
    {
        this.published = published;
        this.factors = factors;
    }

    /// <summary>Null when the as-of day has no positive stored factor: the instrument cannot be read on this basis.</summary>
    public static AdjustedBarSeries? Create(IInstrumentBarSeries published, IReadOnlyList<decimal?> factorsByOffset)
    {
        ArgumentNullException.ThrowIfNull(published);
        ArgumentNullException.ThrowIfNull(factorsByOffset);
        if (factorsByOffset.Count == 0 || factorsByOffset[0] is not > 0)
            return null;
        var copy = new decimal?[published.Length];
        for (var i = 0; i < copy.Length; i++)
            copy[i] = i < factorsByOffset.Count && factorsByOffset[i] is > 0 ? factorsByOffset[i] : null;
        return new AdjustedBarSeries(published, copy);
    }

    public int Length => published.Length;

    public double? Get(BarField field, int offset)
    {
        var value = published.Get(field, offset);
        if (!FilterLanguage.IsPriceLevel(field) || value is null)
            return value;
        if (offset < 0 || offset >= factors.Length || factors[offset] is not { } factor)
            return null;
        return value.Value * (double)(factor / factors[0]!.Value);
    }
}
