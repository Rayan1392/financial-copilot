using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Application.Scanner;

/// <summary>A crossing condition as a parser proposed it, before validation.</summary>
public sealed record ScannerSignalDraft(
    string? SignalType,
    CrossDirection Direction,
    TechnicalTimeframe Timeframe = TechnicalTimeframe.Daily,
    int WithinBars = 1,
    bool ConfirmedOnly = false,
    FilterOrigin Origin = FilterOrigin.Explicit,
    string? OriginReason = null);

/// <summary>Either a valid condition or the clarification to ask instead (never both).</summary>
public sealed record ScannerSignalValidation(ScannerSignalCondition? Condition, ScannerClarificationItem? Clarification)
{
    public bool Succeeded => Condition is not null;
}

/// <summary>
/// Feature 199 F2: validates and evaluates <see cref="ScannerSignalCondition"/>. The rules are the technical screen's
/// own (<see cref="MaCrossCondition"/>): the same crossings, window and confirmation rule, so a crossing list in the
/// scanner and in the technical screen agree.
/// </summary>
public static class ScannerSignalConditions
{
    public static ScannerSignalValidation Validate(ScannerSignalDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var code = draft.SignalType?.Trim().ToUpperInvariant() ?? string.Empty;
        if (MaCrossovers.StandardPairs.All(pair => pair.Code != code))
            return Ask(code, "نوع تقاطع شناخته نشد. یکی از این‌ها را انتخاب کنید:", MaCrossovers.StandardPairs.Select(pair => pair.Code).ToList());
        if (draft.WithinBars is < 1 or > MaCrossCondition.MaxWithinBars)
            return Ask(code, $"بازهٔ تقاطع باید بین ۱ تا {MaCrossCondition.MaxWithinBars} روز معاملاتی (یا هفته) باشد.", []);

        return new ScannerSignalValidation(
            new ScannerSignalCondition(code, draft.Direction, draft.Timeframe, draft.WithinBars, draft.ConfirmedOnly, draft.Origin, draft.OriginReason),
            null);
    }

    /// <summary>The technical screen condition that evaluates a stored scanner condition.</summary>
    public static MaCrossCondition ToScreenCondition(ScannerSignalCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return new MaCrossCondition(condition.Timeframe, condition.SignalType, condition.Direction, condition.WithinBars, condition.ConfirmedOnly);
    }

    private static ScannerSignalValidation Ask(string term, string reason, IReadOnlyCollection<string> candidates) =>
        new(null, new ScannerClarificationItem(term, reason, candidates));
}

/// <param name="Matched">InsCode → one Persian explanation per condition, for eligible instruments that met them all.</param>
/// <param name="Ineligible">Instruments that met every condition but are left out (low trading, halt; B11).</param>
public sealed record ScannerSignalEvaluation(
    DateOnly? AsOf,
    IReadOnlyDictionary<long, IReadOnlyList<string>> Matched,
    int Ineligible);

/// <summary>Evaluates a plan's crossing conditions on the stored technical snapshots and crossings (AND).</summary>
public sealed class ScannerSignalEvaluator(TechnicalScreenQuery screen)
{
    public async Task<ScannerSignalEvaluation> EvaluateAsync(
        IReadOnlyCollection<ScannerSignalCondition> conditions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        if (conditions.Count == 0)
            return new ScannerSignalEvaluation(null, new Dictionary<long, IReadOnlyList<string>>(), 0);

        var found = await screen.MatchAsync(conditions.Select(ScannerSignalConditions.ToScreenCondition).ToList<TechnicalScreenCondition>(), cancellationToken);
        return new ScannerSignalEvaluation(
            found.AsOf,
            found.Matches.Where(match => match.Eligible)
                .ToDictionary(match => match.InsCode, match => (IReadOnlyList<string>)match.Matches.Select(item => item.ExplanationFa).ToList()),
            found.Matches.Count(match => !match.Eligible));
    }
}
