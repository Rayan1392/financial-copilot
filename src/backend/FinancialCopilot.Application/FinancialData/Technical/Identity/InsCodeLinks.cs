using FinancialCopilot.Domain.Financial.MarketPrices.Technical;

namespace FinancialCopilot.Application.FinancialData.Technical.Identity;

/// <summary>
/// Feature 199 B10 inputs: the stored history span of every instrument code whose normalized symbol is shared by more
/// than one code (catalogue trades and backfill orphans). Codes with a symbol of their own are left out; they cannot
/// be linked by this rule.
/// </summary>
public interface IInstrumentHistorySpans
{
    Task<IReadOnlyList<InstrumentHistorySpan>> ListSharedSymbolSpansAsync(CancellationToken cancellationToken);
}

public enum InsCodeLinkStatus
{
    Proposed,
    Confirmed,
    Rejected
}

public sealed record InsCodeLink(
    Guid Id,
    string Symbol,
    long OldInsCode,
    HistorySpanSource OldSource,
    DateOnly OldFirstDay,
    DateOnly OldLastDay,
    int OldBars,
    decimal OldLastClose,
    long NewInsCode,
    HistorySpanSource NewSource,
    DateOnly NewFirstDay,
    DateOnly NewLastDay,
    int NewBars,
    decimal? NewFirstYesterday,
    decimal NewFirstClose,
    int GapCalendarDays,
    decimal? BaseChangePercent,
    decimal FirstCloseChangePercent,
    ContinuityEvidence Evidence,
    InsCodeLinkStatus Status,
    DateTimeOffset ProposedAt,
    DateTimeOffset LastScannedAt,
    bool StillProposedByLastScan,
    DateTimeOffset? DecidedAt,
    string? DecidedBy,
    string? DecisionNote);

public sealed record InsCodeLinkDecision(InsCodeLinkStatus Status, string Actor, string? Note, DateTimeOffset At);

public sealed record InsCodeLinkDetail(InsCodeLink Link, IReadOnlyList<InsCodeLinkDecision> Decisions);

public sealed record InsCodeLinkScanSave(int Added, int Refreshed, int DecidedUnchanged, int NoLongerProposed);

/// <summary>Stored links and their decision log. Decided links keep their evidence; a scan never changes a decision.</summary>
public interface IInsCodeLinkStore
{
    Task<IReadOnlyList<InsCodeLink>> ListAsync(InsCodeLinkStatus? status, CancellationToken cancellationToken);

    Task<InsCodeLinkDetail?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Adds new pairs as <see cref="InsCodeLinkStatus.Proposed"/>, refreshes the evidence of pairs still proposed, and
    /// marks stored pairs the scan no longer finds (they stay listed with <c>StillProposedByLastScan = false</c>).
    /// </summary>
    Task<InsCodeLinkScanSave> SaveScanAsync(IReadOnlyList<InsCodeLinkProposal> proposals, DateTimeOffset scannedAt, CancellationToken cancellationToken);

    /// <summary>Sets the status and appends the decision to the log, in one transaction.</summary>
    Task SaveDecisionAsync(Guid id, InsCodeLinkDecision decision, CancellationToken cancellationToken);
}

public sealed record InsCodeLinkScanResult(
    int Spans,
    int SymbolsWithSeveralCodes,
    int Proposals,
    int SkippedOverlapping,
    int SkippedGapTooLong,
    int SkippedPriceDiscontinuous,
    InsCodeLinkScanSave Saved);

public enum InsCodeLinkDecisionOutcome
{
    Saved,
    NotFound,
    Conflict,
    Invalid
}

/// <summary>
/// Feature 199 B10 use cases: scan for proposals, list them, confirm or reject one. A confirmed link is the only kind
/// any later history join may use.
/// </summary>
public sealed class InsCodeContinuityService(
    IInstrumentHistorySpans spans,
    IInsCodeLinkStore store,
    InsCodeContinuitySettings settings,
    TimeProvider timeProvider)
{
    public const int MaxNoteLength = 500;

    public async Task<InsCodeLinkScanResult> ScanAsync(CancellationToken cancellationToken)
    {
        var history = await spans.ListSharedSymbolSpansAsync(cancellationToken);
        var result = InsCodeContinuityRules.Find(history, settings);
        var saved = await store.SaveScanAsync(result.Proposals, timeProvider.GetUtcNow(), cancellationToken);
        return new InsCodeLinkScanResult(
            history.Count,
            result.SymbolsWithSeveralCodes,
            result.Proposals.Count,
            result.Skipped[ContinuitySkipReason.Overlapping],
            result.Skipped[ContinuitySkipReason.GapTooLong],
            result.Skipped[ContinuitySkipReason.PriceDiscontinuous],
            saved);
    }

    public async Task<(InsCodeLinkDecisionOutcome Outcome, string? Reason)> DecideAsync(
        Guid id, bool confirm, string actor, string? note, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(actor))
            return (InsCodeLinkDecisionOutcome.Invalid, "An actor is required.");
        if (note is { Length: > MaxNoteLength })
            return (InsCodeLinkDecisionOutcome.Invalid, $"The note is longer than {MaxNoteLength} characters.");

        var detail = await store.GetAsync(id, cancellationToken);
        if (detail is null)
            return (InsCodeLinkDecisionOutcome.NotFound, null);

        if (confirm)
        {
            var confirmed = await store.ListAsync(InsCodeLinkStatus.Confirmed, cancellationToken);
            if (ConflictWith(detail.Link, confirmed) is { } other)
                return (InsCodeLinkDecisionOutcome.Conflict,
                    $"Code {other.OldInsCode} → {other.NewInsCode} is already confirmed; a code can be the old side of one link and the new side of one link only.");
        }

        var status = confirm ? InsCodeLinkStatus.Confirmed : InsCodeLinkStatus.Rejected;
        await store.SaveDecisionAsync(id, new InsCodeLinkDecision(status, actor.Trim(), string.IsNullOrWhiteSpace(note) ? null : note.Trim(), timeProvider.GetUtcNow()), cancellationToken);
        return (InsCodeLinkDecisionOutcome.Saved, null);
    }

    /// <summary>
    /// A history chain must stay linear: no code may continue into two codes or receive two predecessors, otherwise a
    /// join would be ambiguous.
    /// </summary>
    public static InsCodeLink? ConflictWith(InsCodeLink link, IEnumerable<InsCodeLink> confirmed) =>
        confirmed.FirstOrDefault(other => other.Id != link.Id
            && (other.OldInsCode == link.OldInsCode || other.NewInsCode == link.NewInsCode));
}
