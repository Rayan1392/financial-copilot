namespace FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;

/// <summary>
/// The provider's adjustment date rule (Feature 169, design 5.6, OQ-203 decided 2026-11-29 as H3).
/// <para>
/// TSETMC's <c>DEven</c> is a day the instrument does not trade (the assembly or suspension day). The
/// unadjusted price is the close of the last trading day before it; the adjusted price is the base price
/// (PriceYesterday) of the first trading day after it, which is the ex-date. Because no trade lies between
/// <c>DEven</c> and the ex-date, "before the ex-date" and "on or before <c>DEven</c>" select the same closes.
/// </para>
/// </summary>
public static class AdjustmentBoundaryRule
{
    public const string Name = "SourceDateIsNonTradingEventDay";

    /// <summary>Smallest price difference always accepted as a match (rounding in the source).</summary>
    public const decimal MinimumToleranceRials = 1m;

    /// <summary>Relative tolerance, the same as the reference check (AC-04): 0.1%.</summary>
    public const decimal RelativeTolerance = 0.001m;

    public static decimal Tolerance(decimal expected) =>
        Math.Max(MinimumToleranceRials, Math.Abs(expected) * RelativeTolerance);

    /// <summary>True when <paramref name="observed"/> is a positive price within the tolerance of <paramref name="expected"/>.</summary>
    public static bool Matches(decimal? observed, decimal expected) =>
        observed is > 0 && Math.Abs(observed.Value - expected) <= Tolerance(expected);
}

/// <summary>One stored trading day of an instrument; several source rows of a day are merged by the reader.</summary>
public sealed record DailyPricePoint(DateOnly TradingDate, decimal ClosingPrice, decimal? PriceYesterday);

/// <summary>A stored adjustment row to evaluate (positive prices; not superseded or missing).</summary>
public sealed record PriceAdjustmentCandidate(
    Guid Id,
    DateOnly SourceDate,
    int GroupOrdinal,
    decimal AdjustedPrice,
    decimal UnadjustedPrice)
{
    public decimal Factor => PriceAdjustmentSourceRow.RoundToSignificantDigits(
        AdjustedPrice / UnadjustedPrice, PriceAdjustmentSourceRow.FactorSignificantDigits);
}

/// <summary>Evaluated state of one stored row: status, ex-date (null until known) and why.</summary>
public sealed record PriceAdjustmentEvaluation(
    Guid Id,
    PriceAdjustmentEventStatus Status,
    DateOnly? ExDate,
    string Note);

/// <summary>
/// Event-set rules of design 5.6 under <see cref="AdjustmentBoundaryRule"/>, for one instrument:
/// <list type="bullet">
/// <item>Exact duplicates (also across flows) count once and share one result.</item>
/// <item>Rows before the same ex-date that chain (one row's adjusted price is the next row's unadjusted
/// price) are one event; their ends are verified together.</item>
/// <item>Rows of one date that do not chain are a <see cref="PriceAdjustmentEventStatus.Conflict"/>, unless
/// exactly one of them matches the trades on both sides.</item>
/// <item>Verification: last close before the source date vs the unadjusted price, base price of the
/// ex-date vs the adjusted price. Both → Verified, one → PartiallyVerified, none → Mismatch, nothing to
/// check → Unverified.</item>
/// <item>A factor outside [0.01, 20] is rejected; a factor above 1 needs Verified (OQ-204).</item>
/// <item>An event before the stored price history has no ex-date and no effect (Unverified).</item>
/// </list>
/// </summary>
public static class PriceAdjustmentEventRules
{
    public const decimal MinimumFactor = 0.01m;
    public const decimal MaximumFactor = 20m;

    /// <summary>Most rows of one date tried in every order when looking for a chain.</summary>
    public const int MaximumChainBlockSize = 4;

    public const int MaximumNoteLength = 512;

    /// <summary>States whose factor is applied to prices (when the ex-date is known).</summary>
    public static bool IsApplied(PriceAdjustmentEventStatus status) =>
        status is PriceAdjustmentEventStatus.Verified
            or PriceAdjustmentEventStatus.PartiallyVerified
            or PriceAdjustmentEventStatus.Unverified;

    public static IReadOnlyList<PriceAdjustmentEvaluation> EvaluateInstrument(
        IReadOnlyCollection<PriceAdjustmentCandidate> candidates,
        IReadOnlyCollection<DailyPricePoint> trades)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(trades);
        if (candidates.Any(candidate => candidate.AdjustedPrice <= 0 || candidate.UnadjustedPrice <= 0))
            throw new ArgumentException("Candidates need positive prices; such rows are rejected at ingestion.", nameof(candidates));

        var days = trades
            .Where(point => point.ClosingPrice > 0)
            .GroupBy(point => point.TradingDate)
            .Select(group => new DailyPricePoint(
                group.Key, group.Max(point => point.ClosingPrice), group.Max(point => point.PriceYesterday)))
            .OrderBy(point => point.TradingDate)
            .ToArray();

        var located = candidates
            .GroupBy(candidate => (candidate.SourceDate, candidate.AdjustedPrice, candidate.UnadjustedPrice))
            .Select(group =>
            {
                var first = group.OrderBy(candidate => candidate.GroupOrdinal).First();
                return new LocatedRow(
                    first,
                    group.Select(candidate => candidate.Id).ToArray(),
                    days.LastOrDefault(point => point.TradingDate < first.SourceDate),
                    days.FirstOrDefault(point => point.TradingDate > first.SourceDate),
                    days.Any(point => point.TradingDate == first.SourceDate));
            })
            .OrderBy(row => row.Row.SourceDate)
            .ThenBy(row => row.Row.GroupOrdinal)
            .ToArray();

        var results = new List<PriceAdjustmentEvaluation>(candidates.Count);
        foreach (var row in located.Where(row => row.Previous is null))
            Emit(results, row, PriceAdjustmentEventStatus.Unverified, null,
                "Before the stored price history: no ex-date, no effect on stored prices.");

        foreach (var group in located.Where(row => row.Previous is not null).GroupBy(row => row.Next?.TradingDate))
            EvaluateGroup(results, group.ToArray());

        return results;
    }

    private static void EvaluateGroup(List<PriceAdjustmentEvaluation> results, LocatedRow[] rows)
    {
        var next = rows[0].Next;
        if (FindChain(rows) is { } chain)
        {
            EvaluateUnit(results, chain, next, chain.Length > 1 ? $"Chain of {chain.Length} rows before one ex-date. " : string.Empty);
            return;
        }

        foreach (var block in rows.GroupBy(row => row.Row.SourceDate).Select(block => block.ToArray()))
        {
            if (block.Length == 1)
            {
                EvaluateUnit(results, block, next, rows.Length > 1 ? "Does not chain with the other rows before the same ex-date. " : string.Empty);
                continue;
            }

            if (FindChain(block) is { } blockChain)
            {
                EvaluateUnit(results, blockChain, next, $"Chain of {blockChain.Length} rows of one date; other dates before the same ex-date do not chain. ");
                continue;
            }

            // Rows of one date that do not chain: the trades decide only when exactly one row matches both sides.
            var fullyMatching = block
                .Where(row => Verify(row.Row.UnadjustedPrice, row.Row.AdjustedPrice, row.Previous?.ClosingPrice, next?.PriceYesterday)
                    == PriceAdjustmentEventStatus.Verified)
                .ToArray();
            if (fullyMatching.Length == 1)
            {
                EvaluateUnit(results, fullyMatching, next, $"Chosen among {block.Length} conflicting rows of one date by the trades. ");
                foreach (var other in block.Where(row => !ReferenceEquals(row, fullyMatching[0])))
                    Emit(results, other, PriceAdjustmentEventStatus.Conflict, next?.TradingDate,
                        Inv($"Conflicts with another row of {other.Row.SourceDate:yyyy-MM-dd}; the trades matched the other row."));
                continue;
            }

            foreach (var row in block)
                Emit(results, row, PriceAdjustmentEventStatus.Conflict, next?.TradingDate,
                    Inv($"{block.Length} rows of {row.Row.SourceDate:yyyy-MM-dd} do not chain and the trades do not single one out; an operator decides."));
        }
    }

    private static void EvaluateUnit(List<PriceAdjustmentEvaluation> results, LocatedRow[] unit, DailyPricePoint? next, string prefix)
    {
        var first = unit[0];
        var last = unit[^1];
        var previousClose = first.Previous?.ClosingPrice;
        var basePrice = next?.PriceYesterday;
        var verification = Verify(first.Row.UnadjustedPrice, last.Row.AdjustedPrice, previousClose, basePrice);

        var note = prefix +
                   Inv($"Close {Describe(first.Previous?.TradingDate, previousClose)} vs unadjusted {first.Row.UnadjustedPrice:0.####}; ") +
                   (next is null
                       ? "awaiting the first trading day after the source date."
                       : Inv($"base {Describe(next.TradingDate, basePrice)} vs adjusted {last.Row.AdjustedPrice:0.####}."));
        if (unit.Any(row => row.TradedOnSourceDate))
            note += " Traded on the source date, unlike the boundary rule.";

        foreach (var row in unit)
        {
            var (status, factorNote) = ApplyFactorRules(row.Row.Factor, verification);
            Emit(results, row, status, next?.TradingDate, factorNote is null ? note : $"{factorNote} {note}");
        }
    }

    private static PriceAdjustmentEventStatus Verify(decimal unadjusted, decimal adjusted, decimal? previousClose, decimal? basePrice)
    {
        var closeCheckable = previousClose is > 0;
        var baseCheckable = basePrice is > 0;
        var closeMatches = AdjustmentBoundaryRule.Matches(previousClose, unadjusted);
        var baseMatches = AdjustmentBoundaryRule.Matches(basePrice, adjusted);

        return (closeCheckable, baseCheckable) switch
        {
            (false, false) => PriceAdjustmentEventStatus.Unverified,
            (true, true) when closeMatches && baseMatches => PriceAdjustmentEventStatus.Verified,
            (true, true) when closeMatches || baseMatches => PriceAdjustmentEventStatus.PartiallyVerified,
            (true, true) => PriceAdjustmentEventStatus.Mismatch,
            _ => closeMatches || baseMatches ? PriceAdjustmentEventStatus.PartiallyVerified : PriceAdjustmentEventStatus.Mismatch
        };
    }

    private static (PriceAdjustmentEventStatus Status, string? Note) ApplyFactorRules(decimal factor, PriceAdjustmentEventStatus verification)
    {
        if (factor < MinimumFactor || factor > MaximumFactor)
            return (PriceAdjustmentEventStatus.Rejected, Inv($"Factor {factor:0.############} is outside [{MinimumFactor}, {MaximumFactor}]."));
        if (factor > 1 && verification != PriceAdjustmentEventStatus.Verified)
            return (PriceAdjustmentEventStatus.Rejected, Inv($"Factor {factor:0.############} above 1 needs both sides verified ({verification})."));
        return (verification, null);
    }

    /// <summary>
    /// Orders the rows (dates ascending; rows of one date in any order) so each row's adjusted price is
    /// the next row's unadjusted price. A single row is its own chain. Null when no order chains.
    /// </summary>
    private static LocatedRow[]? FindChain(LocatedRow[] rows)
    {
        if (rows.Length == 1) return rows;
        var blocks = rows.GroupBy(row => row.Row.SourceDate).OrderBy(block => block.Key).Select(block => block.ToArray()).ToArray();
        if (blocks.Any(block => block.Length > MaximumChainBlockSize)) return null;
        return Extend([], blocks, 0);
    }

    private static LocatedRow[]? Extend(LocatedRow[] prefix, LocatedRow[][] blocks, int blockIndex)
    {
        if (blockIndex == blocks.Length) return prefix;
        foreach (var order in Permutations(blocks[blockIndex]))
        {
            var candidate = prefix.Concat(order).ToArray();
            var links = true;
            for (var index = Math.Max(1, prefix.Length); index < candidate.Length && links; index++)
                links = AdjustmentBoundaryRule.Matches(candidate[index - 1].Row.AdjustedPrice, candidate[index].Row.UnadjustedPrice);
            if (links && Extend(candidate, blocks, blockIndex + 1) is { } chain) return chain;
        }

        return null;
    }

    private static IEnumerable<LocatedRow[]> Permutations(LocatedRow[] items)
    {
        if (items.Length <= 1)
        {
            yield return items;
            yield break;
        }

        for (var index = 0; index < items.Length; index++)
        {
            var rest = items.Where((_, position) => position != index).ToArray();
            foreach (var tail in Permutations(rest))
                yield return [items[index], .. tail];
        }
    }

    private static void Emit(
        List<PriceAdjustmentEvaluation> results,
        LocatedRow row,
        PriceAdjustmentEventStatus status,
        DateOnly? exDate,
        string note)
    {
        var bounded = note.Length <= MaximumNoteLength ? note : note[..MaximumNoteLength];
        foreach (var id in row.Ids)
            results.Add(new PriceAdjustmentEvaluation(id, status, exDate, bounded));
    }

    private static string Describe(DateOnly? date, decimal? price) =>
        date is null ? "(none)" : Inv($"{date:yyyy-MM-dd} {(price is { } value ? Inv($"{value:0.####}") : "(none)")}");

    private static string Inv(FormattableString text) => FormattableString.Invariant(text);

    private sealed record LocatedRow(
        PriceAdjustmentCandidate Row,
        Guid[] Ids,
        DailyPricePoint? Previous,
        DailyPricePoint? Next,
        bool TradedOnSourceDate);
}
