using System.Text;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using FinancialCopilot.Domain.Financial.Options.Selection;

namespace FinancialCopilot.Application.FinancialData.Options.Selection;

/// <summary>
/// Feature 196 task 7.3 (design §9.1): the contract selection answer, persisted with the message inside the option
/// analytics envelope (kind <c>Selection</c>). A compatibility contract: add only optional members and bump
/// <see cref="CurrentVersion"/>. Codes are snake_case; the clients own the Persian text. Money is in rial.
/// </summary>
/// <param name="Executable">C4: false when the book was not current (the answer is a simulation).</param>
/// <param name="Rows">Every analyzed contract. Only the shown rows (leaders and alternatives) carry the scenario grid.</param>
public sealed record OptionSelectionAnalysis(
    int Version,
    string Underlying,
    string Right,
    decimal Spot,
    DateOnly ValuationDate,
    DateTimeOffset AsOf,
    bool Executable,
    Guid SnapshotId,
    DateTimeOffset SnapshotExpiresAt,
    OptionSelectionQuestionView Question,
    IReadOnlyList<OptionSelectionExpiryView> Expiries,
    OptionSelectionFitView Fit,
    IReadOnlyList<OptionSelectionRowView> Rows,
    IReadOnlyList<decimal> GridMoves,
    IReadOnlyList<OptionSelectionCountView> Excluded,
    IReadOnlyList<OptionSelectionCountView> Incomplete,
    OptionSelectionSettlementView? Acquisition,
    OptionSelectionFeesView Fees,
    decimal? HistoricalVolatility,
    IReadOnlyList<string> Assumptions)
{
    public const int CurrentVersion = 1;

    /// <summary>Design §10: charged (three credits) only with at least one compared contract.</summary>
    public bool HasComparedContracts => Rows.Count > 0;
}

/// <summary>What was understood, each value with its source; asked parts that did not run are listed with their reason.</summary>
public sealed record OptionSelectionQuestionView(
    string Goal,
    bool GoalStated,
    decimal? Capital,
    decimal? Allocation,
    decimal? MaxLoss,
    decimal? ExpectedMove,
    decimal? TargetPrice,
    string? Appetite,
    long? SharesHeld,
    IReadOnlyList<int> ExpiryMonths,
    IReadOnlyList<OptionSelectionNotRunView> NotRun,
    long? SharesToAcquire = null);

/// <summary>An asked intent that did not run in this answer (C1: each with its own parameters).</summary>
public sealed record OptionSelectionNotRunView(string Intent, string Reason, IReadOnlyDictionary<string, string> Parameters);

/// <summary>One expiry: its time risk, the HV ±1σ statistical reference and its three groups.</summary>
public sealed record OptionSelectionExpiryView(
    DateOnly Expiry,
    int Sessions,
    string TimeRisk,
    decimal? SigmaMove,
    IReadOnlyList<OptionSelectionGroupView> Groups,
    decimal? StatedMoveInSigmas = null,
    bool StatedMoveUnusual = false,
    bool Asked = false);

/// <summary>A risk group of one expiry: its leaders per objective and up to N alternatives (deduplicated).</summary>
public sealed record OptionSelectionGroupView(
    string Group,
    IReadOnlyList<OptionSelectionLeaderView> Leaders,
    IReadOnlyList<string> Alternatives,
    int Contracts);

public sealed record OptionSelectionLeaderView(string Objective, string Symbol);

/// <summary>«مناسب‌تر برای هدف شما»: shown only with a stated goal and a quantitative criterion (design §8.5).</summary>
public sealed record OptionSelectionFitView(string? Symbol, string? Objective, IReadOnlyList<string> Criteria, string? NotShownReason);

public sealed record OptionSelectionRowView(
    string Symbol,
    DateOnly Expiry,
    decimal Strike,
    int ContractSize,
    int Sessions,
    string Group,
    bool Shown,
    bool Executable,
    IReadOnlyList<string> Issues,
    decimal? Ask,
    decimal? ReferencePrice,
    decimal? BreakEven,
    decimal? BreakEvenDistance,
    decimal? BreakEvenSigma,
    decimal Intrinsic,
    decimal? TimeValue,
    string Moneyness,
    decimal? AbsoluteDelta,
    string? DeltaSource,
    decimal? ImpliedVolatility,
    decimal? Theoretical,
    decimal? CheapVsTheoretical,
    decimal? EffectiveCost,
    decimal? EffectiveSharePrice,
    decimal? SimpleLeverage,
    decimal? EffectiveLeverage,
    decimal? RelativeSpread,
    long AskDepth,
    long? OpenInterest,
    decimal? TradeValueToday,
    decimal? CostOfOneContract,
    bool FarOutOfTheMoney,
    OptionSelectionRiskView Risk,
    IReadOnlyList<OptionSelectionPointView> Grid,
    OptionSelectionPointView? UserScenario,
    OptionSelectionSizingView? Sizing,
    IReadOnlyList<OptionSelectionHypotheticalView> Hypothetical,
    OptionSelectionAfterExerciseView? AfterExercise = null);

/// <summary>
/// G2: the shares held after exercising a call bought to acquire the share, apart from the option's own max loss. Value
/// changes are before any later selling costs; the worst case is the whole cash invested.
/// </summary>
public sealed record OptionSelectionAfterExerciseView(
    long Shares,
    decimal CashInvested,
    decimal EffectivePrice,
    decimal MaximumLoss,
    IReadOnlyList<OptionSelectionAfterExercisePointView> Grid,
    OptionSelectionAfterExercisePointView? UserScenario);

public sealed record OptionSelectionAfterExercisePointView(decimal Move, decimal Price, decimal ValueChange);

/// <summary>Absolute risk by dimension; <see cref="Level"/> is the highest. A null dimension had no data.</summary>
public sealed record OptionSelectionRiskView(string Level, string? Delta, string? BreakEven, string Time, string Liquidity, string? CapitalAtRisk);

public sealed record OptionSelectionPointView(decimal Move, decimal Price, decimal ProfitLossPerContract, decimal ReturnOnPremium);

/// <summary>
/// Sizing against the allocated budget (or capital for a stated acquisition). The option max loss is the premium cost;
/// the exercise cash is a separate figure (G2).
/// </summary>
public sealed record OptionSelectionSizingView(
    long Contracts,
    decimal PremiumCost,
    decimal? AveragePrice,
    decimal ExerciseCash,
    decimal? Remaining,
    string Stop,
    decimal OptionMaxLoss);

/// <summary>«فرضی؛ پیشنهاد تخصیص نیست»: a share of the stated capital, never a recommendation.</summary>
public sealed record OptionSelectionHypotheticalView(decimal Share, decimal Allocation, long Contracts, decimal PremiumCost, string Stop);

public sealed record OptionSelectionCountView(string Reason, int Count);

/// <summary>Whether the settlement terms an acquisition needs are owner-confirmed (G6); unverified terms are named.</summary>
public sealed record OptionSelectionSettlementView(bool Verified, string? Version, string? Source, IReadOnlyList<string> Unverified, bool Executable);

public sealed record OptionSelectionFeesView(decimal TradeRate, decimal ExerciseRate, decimal TransferTaxAtExercise);

/// <summary>Maps an engine run to the payload (pure).</summary>
public static class OptionSelectionPayloadMapper
{
    public static OptionSelectionAnalysis Map(
        OptionSelectionRun run,
        OptionSelectionQuery query,
        DateTimeOffset snapshotExpiresAt,
        int alternativesPerGroup,
        IReadOnlyList<OptionSelectionNotRunView>? notRun = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(query);
        var result = run.Result;
        var market = run.Data.Market;
        var request = run.Data.Request;

        var expiries = new List<OptionSelectionExpiryView>();
        DateOnly? askedExpiry = query.NextExpiryAsked && result.Expiries.Count > 0 ? result.Expiries.Min(item => item.Expiry) : null;
        var shown = new HashSet<string>(StringComparer.Ordinal);
        foreach (var expiry in result.Expiries)
        {
            var groups = new List<OptionSelectionGroupView>();
            foreach (var group in Enum.GetValues<RiskGroup>())
            {
                var members = result.Candidates.Where(candidate => candidate.Terms.ExpiryDate == expiry.Expiry && candidate.Group == group).ToArray();
                if (members.Length == 0) continue;
                var leaders = result.Leaders
                    .Where(leader => leader.Expiry == expiry.Expiry && leader.Group == group)
                    .Select(leader => new OptionSelectionLeaderView(Snake(leader.Objective), leader.Symbol))
                    .ToArray();
                var leaderSymbols = leaders.Select(leader => leader.Symbol).ToHashSet(StringComparer.Ordinal);
                var alternatives = members
                    .Where(candidate => candidate.Executable && !leaderSymbols.Contains(candidate.Symbol))
                    .OrderBy(candidate => candidate.BreakEvenSigma ?? decimal.MaxValue)
                    .ThenBy(candidate => candidate.Symbol, StringComparer.Ordinal)
                    .Take(alternativesPerGroup)
                    .Select(candidate => candidate.Symbol)
                    .ToArray();
                shown.UnionWith(leaderSymbols);
                shown.UnionWith(alternatives);
                groups.Add(new OptionSelectionGroupView(Snake(group), leaders, alternatives, members.Length));
            }

            expiries.Add(new OptionSelectionExpiryView(expiry.Expiry, expiry.Sessions, Snake(expiry.TimeRisk), expiry.SigmaMove, groups,
                expiry.StatedMoveInSigmas, expiry.StatedMoveUnusual, expiry.Expiry == askedExpiry));
        }

        if (result.Fit.Symbol is { } fit) shown.Add(fit);
        var rows = result.Candidates.Select(candidate => Row(candidate, shown.Contains(candidate.Symbol))).ToArray();
        var gridMoves = result.Candidates.FirstOrDefault(candidate => candidate.Grid.Count > 0)?.Grid.Select(point => point.Move).ToArray() ?? [];
        var incomplete = result.Candidates
            .SelectMany(candidate => candidate.Issues.Distinct())
            .GroupBy(issue => issue)
            .OrderBy(group => group.Key)
            .Select(group => new OptionSelectionCountView(Snake(group.Key), group.Count()))
            .ToArray();
        var excluded = result.Excluded
            .Where(pair => pair.Value > 0)
            .OrderBy(pair => pair.Key)
            .Select(pair => new OptionSelectionCountView(Snake(pair.Key), pair.Value))
            .ToArray();

        var assumptions = new List<string>();
        if (request.ExpectedMove is null && request.TargetPrice is null) assumptions.Add("no_scenario_stated");
        if (query.ExpiryMonths.Count == 0) assumptions.Add("nearest_expiries");
        if (request.Limits.Capital is not null && request.Limits.Allocation is null) assumptions.Add("capital_not_allocated");
        if (!run.Executable) assumptions.Add("simulation_old_book");
        if (request.Goal == SelectionGoal.AcquireUnderlying) assumptions.Add("exercise_needs_request");

        return new OptionSelectionAnalysis(
            OptionSelectionAnalysis.CurrentVersion,
            market.Underlying,
            request.Right == OptionRight.Call ? "call" : "put",
            market.Spot,
            market.ValuationDate,
            run.AsOf,
            run.Executable,
            run.SnapshotId,
            snapshotExpiresAt,
            new OptionSelectionQuestionView(
                Snake(request.Goal), request.GoalStated, request.Limits.Capital, request.Limits.Allocation, request.Limits.MaxLoss,
                request.ExpectedMove, request.TargetPrice, request.Appetite is { } appetite ? Snake(appetite) : null, request.SharesHeld,
                query.ExpiryMonths, notRun ?? [], request.SharesToAcquire),
            expiries,
            new OptionSelectionFitView(result.Fit.Symbol, result.Fit.Objective is { } objective ? Snake(objective) : null,
                result.Fit.Criteria, result.Fit.NotShownReason),
            rows,
            gridMoves,
            excluded,
            incomplete,
            request.Goal == SelectionGoal.AcquireUnderlying && result.Acquisition is { } check
                ? new OptionSelectionSettlementView(check.IsVerified, check.Version?.Version, check.Version?.Source,
                    check.Unverified.Select(term => Snake(term)).ToArray(), result.AcquisitionExecutable)
                : null,
            new OptionSelectionFeesView(market.Costs.TradeRate, market.Costs.ExerciseRate, market.Costs.TransferTaxAtExercise),
            market.HistoricalVolatility is { } hv ? Math.Round((decimal)hv, 4) : null,
            assumptions);
    }

    private static OptionSelectionRowView Row(ContractCandidate candidate, bool shown) => new(
        candidate.Symbol,
        candidate.Terms.ExpiryDate,
        candidate.Terms.Strike,
        candidate.Terms.ContractSize,
        candidate.Sessions,
        Snake(candidate.Group),
        shown,
        candidate.Executable,
        candidate.Issues.Distinct().Select(issue => Snake(issue)).ToArray(),
        candidate.Ask,
        candidate.ReferencePrice,
        candidate.BreakEven,
        candidate.BreakEvenDistance,
        candidate.BreakEvenSigma,
        candidate.Intrinsic,
        candidate.TimeValue,
        Snake(candidate.Moneyness),
        candidate.Delta is { } delta ? Math.Round((decimal)Math.Abs(delta), 4) : null,
        candidate.DeltaSource is { } source ? Snake(source) : null,
        candidate.ImpliedVolatility is { } iv ? Math.Round((decimal)iv, 4) : null,
        candidate.Theoretical,
        candidate.CheapVsTheoretical,
        candidate.EffectiveCost,
        candidate.EffectiveSharePrice,
        candidate.SimpleLeverage,
        candidate.EffectiveLeverage,
        candidate.RelativeSpread,
        candidate.AskDepth,
        candidate.OpenInterest,
        candidate.TradeValueToday,
        candidate.CostOfOneContract,
        candidate.FarOutOfTheMoney,
        new OptionSelectionRiskView(
            Snake(candidate.Risk.Level),
            candidate.Risk.Delta is { } d ? Snake(d) : null,
            candidate.Risk.BreakEven is { } b ? Snake(b) : null,
            Snake(candidate.Risk.Time),
            Snake(candidate.Risk.Liquidity),
            candidate.Risk.CapitalAtRisk is { } c ? Snake(c) : null),
        shown ? candidate.Grid.Select(Point).ToArray() : [],
        candidate.UserScenario is { } user ? Point(user) : null,
        candidate.Sizing is { } sizing ? Sizing(sizing) : null,
        candidate.Hypothetical
            .Select(row => new OptionSelectionHypotheticalView(row.Share, row.Allocation, row.Fill.Contracts, row.Fill.PremiumCost, Snake(row.Fill.Stop)))
            .ToArray(),
        candidate.AfterExercise is { } after
            ? new OptionSelectionAfterExerciseView(after.Shares, after.CashInvested, after.EffectivePrice, after.MaximumLoss,
                after.Grid.Select(AfterPoint).ToArray(), after.UserScenario is { } point ? AfterPoint(point) : null)
            : null);

    private static OptionSelectionAfterExercisePointView AfterPoint(PostExercisePoint point) =>
        new(point.Move, point.Price, point.ValueChange);

    private static OptionSelectionPointView Point(ScenarioPoint point) =>
        new(point.Move, point.Price, point.ProfitLossPerContract, point.ReturnOnPremium);

    private static OptionSelectionSizingView Sizing(BudgetFillResult fill) =>
        new(fill.Contracts, fill.PremiumCost, fill.AveragePrice, fill.ExerciseCash, fill.Remaining, Snake(fill.Stop), fill.PremiumCost);

    /// <summary>PascalCase enum name → snake_case code («NearestBreakEven» → «nearest_break_even»).</summary>
    public static string Snake<TEnum>(TEnum value) where TEnum : struct, Enum
    {
        var name = value.ToString();
        var builder = new StringBuilder(name.Length + 4);
        for (var index = 0; index < name.Length; index++)
        {
            var character = name[index];
            if (char.IsUpper(character) && index > 0) builder.Append('_');
            builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString();
    }
}
