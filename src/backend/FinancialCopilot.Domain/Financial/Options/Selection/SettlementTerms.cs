using System;
using System.Collections.Generic;
using System.Linq;

namespace FinancialCopilot.Domain.Financial.Options.Selection;

/// <summary>A settlement term an acquisition result depends on (task 5.4).</summary>
public enum SettlementTerm
{
    ExerciseFeeRate,
    TransferTaxRate,
    PhysicalSettlement
}

/// <summary>
/// One owner-approved version of the settlement rules (Gate B addition G6: never assumed). A version holds the values,
/// the dates it is in force and the source the owner confirmed; <see cref="OwnerConfirmed"/> false keeps every
/// acquisition result non-executable.
/// </summary>
/// <param name="PhysicalSettlementAvailable">
/// Physical settlement is open to the holder whatever the moneyness (SEO option trading instruction 1397/02/26, art. 37
/// and art. 38 note 5); the exercise timetable itself is in each contract group's specification.
/// </param>
public sealed record SettlementTermsVersion(
    string Version,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    decimal? ExerciseFeeRate,
    decimal? TransferTaxRate,
    bool? PhysicalSettlementAvailable,
    string Source,
    bool OwnerConfirmed)
{
    public bool IsInForce(DateOnly date) => date >= EffectiveFrom && (EffectiveTo is null || date <= EffectiveTo);
}

/// <summary>The terms that apply to one contract on one date, or what is not verified.</summary>
public sealed record SettlementCheck(SettlementTermsVersion? Version, IReadOnlyList<SettlementTerm> Unverified)
{
    public bool IsVerified => Version is not null && Unverified.Count == 0;
}

/// <summary>The versioned, owner-approved settlement rules (task 5.4).</summary>
public sealed class SettlementTerms
{
    private readonly IReadOnlyList<SettlementTermsVersion> _versions;

    public SettlementTerms(IEnumerable<SettlementTermsVersion> versions)
    {
        _versions = versions.OrderBy(version => version.EffectiveFrom).ToArray();
        foreach (var version in _versions)
        {
            if (version.EffectiveTo is { } to && to < version.EffectiveFrom)
                throw new ArgumentException($"Settlement terms {version.Version} end before they start.");
            if (version.ExerciseFeeRate is < 0 or >= 1 || version.TransferTaxRate is < 0 or >= 1)
                throw new ArgumentException($"Settlement terms {version.Version} have a rate outside [0, 1).");
        }

        for (var index = 1; index < _versions.Count; index++)
            if (_versions[index - 1].EffectiveTo is not { } end || end >= _versions[index].EffectiveFrom)
                throw new ArgumentException("Settlement term versions overlap.");
    }

    public static SettlementTerms None { get; } = new([]);

    /// <summary>
    /// Checks the terms an acquisition through exercise needs on <paramref name="date"/>. Every missing, unconfirmed or
    /// out-of-date term is listed; a transfer tax is needed only when the holder delivers shares (a put on a share).
    /// </summary>
    public SettlementCheck CheckForAcquisition(DateOnly date, bool needsTransferTax)
    {
        var version = _versions.LastOrDefault(candidate => candidate.IsInForce(date));
        if (version is null || !version.OwnerConfirmed)
            return new SettlementCheck(null, needsTransferTax
                ? [SettlementTerm.ExerciseFeeRate, SettlementTerm.TransferTaxRate, SettlementTerm.PhysicalSettlement]
                : [SettlementTerm.ExerciseFeeRate, SettlementTerm.PhysicalSettlement]);

        var unverified = new List<SettlementTerm>();
        if (version.ExerciseFeeRate is null) unverified.Add(SettlementTerm.ExerciseFeeRate);
        if (needsTransferTax && version.TransferTaxRate is null) unverified.Add(SettlementTerm.TransferTaxRate);
        if (version.PhysicalSettlementAvailable != true) unverified.Add(SettlementTerm.PhysicalSettlement);
        return new SettlementCheck(version, unverified);
    }
}
