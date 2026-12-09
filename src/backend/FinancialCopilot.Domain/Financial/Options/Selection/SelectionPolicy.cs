using System;
using System.Collections.Generic;
using System.Linq;

namespace FinancialCopilot.Domain.Financial.Options.Selection;

/// <summary>
/// Gate condition C9: every threshold of the selection engine (design §8.4–§8.6), validated once. Defaults are the
/// approved design values; the application maps configuration onto this record.
/// </summary>
public sealed record SelectionPolicy
{
    /// <summary>|Δ| bands: ≥ Low is low risk, ≥ Medium medium, ≥ High high; below High is very high (far out of the money).</summary>
    public decimal DeltaLow { get; init; } = 0.60m;
    public decimal DeltaMedium { get; init; } = 0.35m;
    public decimal DeltaHigh { get; init; } = 0.10m;

    /// <summary>Break-even distance in σ to expiry: ≤ Low low, ≤ Medium medium, ≤ High high; above very high.</summary>
    public decimal ZLow { get; init; } = 0.25m;
    public decimal ZMedium { get; init; } = 0.75m;
    public decimal ZHigh { get; init; } = 1.5m;

    /// <summary>Sessions to expiry: &gt; Low low, ≥ Medium medium, ≥ High high; fewer very high.</summary>
    public int SessionsLow { get; init; } = 20;
    public int SessionsMedium { get; init; } = 10;
    public int SessionsHigh { get; init; } = 5;

    /// <summary>Liquidity floor: relative spread at most this, and at least one contract on the ask side.</summary>
    public decimal MaximumRelativeSpread { get; init; } = 0.10m;

    /// <summary>Capital at risk (max loss ÷ allocation or capital): ≤ Low low, ≤ Medium medium, ≤ High high; above very high.</summary>
    public decimal CapitalAtRiskLow { get; init; } = 0.10m;
    public decimal CapitalAtRiskMedium { get; init; } = 0.25m;
    public decimal CapitalAtRiskHigh { get; init; } = 0.50m;

    /// <summary>Hypothetical allocation rows when only capital is known (OQ-449 rev 2).</summary>
    public IReadOnlyList<decimal> HypotheticalAllocations { get; init; } = [0.10m, 0.25m, 0.50m, 1.00m];

    /// <summary>Statistical grid of underlying moves at expiry (design §8.5).</summary>
    public IReadOnlyList<decimal> ScenarioGrid { get; init; } = [-0.20m, -0.10m, -0.05m, 0m, 0.05m, 0.10m, 0.20m, 0.30m];

    /// <summary>
    /// A stated move (or target) further than this many 90-day-HV σ to expiry is still computed but marked «فراتر از
    /// دامنهٔ معمول نوسان» (design §7 step 5; no fixed ±90% window).
    /// </summary>
    public decimal UnusualMoveSigmas { get; init; } = 3m;

    /// <summary>Alternatives listed per group and expiry beside the leaders.</summary>
    public int AlternativesPerGroup { get; init; } = 2;

    public static SelectionPolicy Default { get; } = new();

    public SelectionPolicy Validated()
    {
        if (!(1 >= DeltaLow && DeltaLow > DeltaMedium && DeltaMedium > DeltaHigh && DeltaHigh > 0))
            throw new ArgumentException("Delta bands must fall strictly from 1 to 0.");
        if (!(0 < ZLow && ZLow < ZMedium && ZMedium < ZHigh))
            throw new ArgumentException("Break-even σ bands must rise strictly from 0.");
        if (!(SessionsLow > SessionsMedium && SessionsMedium > SessionsHigh && SessionsHigh > 0))
            throw new ArgumentException("Session bands must fall strictly to a positive value.");
        if (!(MaximumRelativeSpread is > 0 and < 1))
            throw new ArgumentException("The liquidity spread limit must be in (0, 1).");
        if (!(0 < CapitalAtRiskLow && CapitalAtRiskLow < CapitalAtRiskMedium && CapitalAtRiskMedium < CapitalAtRiskHigh && CapitalAtRiskHigh <= 1))
            throw new ArgumentException("Capital-at-risk bands must rise strictly within (0, 1].");
        if (HypotheticalAllocations.Count == 0 || HypotheticalAllocations.Any(share => share is <= 0 or > 1) ||
            HypotheticalAllocations.Distinct().Count() != HypotheticalAllocations.Count)
            throw new ArgumentException("Hypothetical allocations must be distinct shares in (0, 1].");
        if (ScenarioGrid.Count == 0 || ScenarioGrid.Any(move => move <= -1) || ScenarioGrid.Distinct().Count() != ScenarioGrid.Count)
            throw new ArgumentException("The scenario grid must hold distinct moves above −100%.");
        if (UnusualMoveSigmas is <= 0 or > 10)
            throw new ArgumentException("The unusual-move σ multiple must be in (0, 10].");
        if (AlternativesPerGroup is < 0 or > 10)
            throw new ArgumentException("Alternatives per group must be between 0 and 10.");
        return this;
    }
}
