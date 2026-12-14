using FinancialCopilot.Domain.Financial.Services;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical;

/// <summary>Where the history of one instrument code is stored.</summary>
public enum HistorySpanSource
{
    /// <summary>Daily trades of a code in the instrument catalogue.</summary>
    Catalogue,

    /// <summary>Backfilled rows of a code the catalogue does not know (Feature 199 B2 orphan table).</summary>
    Orphan
}

/// <summary>
/// The stored daily history of one TSETMC instrument code: its first and last trading days with the prices needed to
/// judge continuity. <c>FirstYesterday</c> is the base price TSETMC published for the first day (it carries the last
/// close of the previous code when the code was only renumbered).
/// </summary>
public sealed record InstrumentHistorySpan(
    long InsCode,
    string Symbol,
    HistorySpanSource Source,
    DateOnly FirstDay,
    DateOnly LastDay,
    int Bars,
    decimal FirstClose,
    decimal? FirstYesterday,
    decimal LastClose)
{
    public string SymbolKey { get; } = PersianSymbolNormalizer.Normalize(Symbol);
}

public enum ContinuityEvidence
{
    /// <summary>The new code's first base price equals the old code's last close (within the base tolerance).</summary>
    BasePriceMatches,

    /// <summary>Only the first close of the new code lies within the allowed jump from the old code's last close.</summary>
    PriceWithinJump
}

/// <summary>Thresholds of the continuity check; all come from configuration.</summary>
public sealed record InsCodeContinuitySettings(
    int MaxGapCalendarDays = 180,
    decimal BaseTolerancePercent = 0.5m,
    decimal MaxPriceJumpPercent = 10m)
{
    public string? Validate() =>
        MaxGapCalendarDays is < 0 or > 3650 ? "MaxGapCalendarDays must be between 0 and 3650."
        : BaseTolerancePercent is < 0 or > 10 ? "BaseTolerancePercent must be between 0 and 10."
        : MaxPriceJumpPercent is < 0 or > 100 ? "MaxPriceJumpPercent must be between 0 and 100."
        : null;
}

/// <summary>
/// A proposed link: <paramref name="Old"/> stopped trading before <paramref name="New"/> started, both under the same
/// Persian symbol, and the price continued. A proposal joins nothing until an administrator confirms it.
/// </summary>
public sealed record InsCodeLinkProposal(
    InstrumentHistorySpan Old,
    InstrumentHistorySpan New,
    int GapCalendarDays,
    decimal? BaseChangePercent,
    decimal FirstCloseChangePercent,
    ContinuityEvidence Evidence);

/// <summary>Why a same-symbol pair was not proposed; counted so the administrator sees what the check skipped.</summary>
public enum ContinuitySkipReason
{
    Overlapping,
    GapTooLong,
    PriceDiscontinuous
}

public sealed record InsCodeContinuityResult(
    IReadOnlyList<InsCodeLinkProposal> Proposals,
    IReadOnlyDictionary<ContinuitySkipReason, int> Skipped,
    int SymbolsWithSeveralCodes);

/// <summary>
/// Feature 199 B10: finds instrument codes that look like one instrument renumbered by TSETMC (market transfer,
/// relisting). Rule: same normalized symbol, disjoint date ranges in time order, a gap no longer than the setting,
/// and price continuity (base price equal to the old last close, or first close within the allowed jump). Only
/// consecutive spans of one symbol are compared, so a chain A → B → C gives two proposals.
/// </summary>
public static class InsCodeContinuityRules
{
    public static InsCodeContinuityResult Find(IEnumerable<InstrumentHistorySpan> spans, InsCodeContinuitySettings settings)
    {
        ArgumentNullException.ThrowIfNull(spans);
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Validate() is { } error)
            throw new ArgumentException(error, nameof(settings));

        var proposals = new List<InsCodeLinkProposal>();
        var skipped = Enum.GetValues<ContinuitySkipReason>().ToDictionary(reason => reason, _ => 0);
        var symbols = 0;

        foreach (var group in spans
                     .Where(span => span.SymbolKey.Length > 0 && span.Bars > 0)
                     .GroupBy(span => span.SymbolKey, StringComparer.Ordinal))
        {
            var ordered = group
                .GroupBy(span => span.InsCode)
                .Select(byCode => byCode.OrderBy(span => span.Source).First())
                .OrderBy(span => span.FirstDay)
                .ThenBy(span => span.InsCode)
                .ToList();
            if (ordered.Count < 2)
                continue;

            symbols++;
            for (var index = 1; index < ordered.Count; index++)
            {
                var (proposal, reason) = Judge(ordered[index - 1], ordered[index], settings);
                if (proposal is not null)
                    proposals.Add(proposal);
                else
                    skipped[reason!.Value]++;
            }
        }

        return new InsCodeContinuityResult(proposals, skipped, symbols);
    }

    public static (InsCodeLinkProposal? Proposal, ContinuitySkipReason? Reason) Judge(
        InstrumentHistorySpan old, InstrumentHistorySpan next, InsCodeContinuitySettings settings)
    {
        if (old.LastDay >= next.FirstDay)
            return (null, ContinuitySkipReason.Overlapping);

        var gap = next.FirstDay.DayNumber - old.LastDay.DayNumber;
        if (gap > settings.MaxGapCalendarDays)
            return (null, ContinuitySkipReason.GapTooLong);

        if (old.LastClose <= 0 || next.FirstClose <= 0)
            return (null, ContinuitySkipReason.PriceDiscontinuous);

        decimal? baseChange = next.FirstYesterday is > 0 ? ChangePercent(old.LastClose, next.FirstYesterday.Value) : null;
        var closeChange = ChangePercent(old.LastClose, next.FirstClose);

        ContinuityEvidence? evidence =
            baseChange is { } value && Math.Abs(value) <= settings.BaseTolerancePercent ? ContinuityEvidence.BasePriceMatches
            : Math.Abs(closeChange) <= settings.MaxPriceJumpPercent ? ContinuityEvidence.PriceWithinJump
            : null;

        return evidence is null
            ? (null, ContinuitySkipReason.PriceDiscontinuous)
            : (new InsCodeLinkProposal(old, next, gap, baseChange, closeChange, evidence.Value), null);
    }

    private static decimal ChangePercent(decimal from, decimal to) => Math.Round((to / from - 1m) * 100m, 3);
}
