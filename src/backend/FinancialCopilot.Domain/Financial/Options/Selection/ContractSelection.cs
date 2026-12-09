using System;
using System.Collections.Generic;
using System.Linq;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Domain.Financial.Options.Selection;

/// <summary>Absolute risk level of a contract or an expiry (design §8.4).</summary>
public enum RiskLevel
{
    Low,
    Medium,
    High,
    VeryHigh
}

/// <summary>Answer group, formed per expiry from the relative risk (Gate condition C2).</summary>
public enum RiskGroup
{
    Conservative,
    Balanced,
    Aggressive
}

/// <summary>Objectives a leader is named for (design §8.5).</summary>
public enum SelectionObjective
{
    NearestBreakEven,
    LowestEffectiveCost,
    BestScenarioReturn,
    CheapestVsTheoretical,
    MostLiquid
}

/// <summary>What is missing or stale in a contract's data (design §8.2). Nothing is filled in.</summary>
public enum ContractDataIssue
{
    StaleBook,
    NoAsk,
    NoBid,
    ImpliedVolatilityNotConverged,
    NoHistoricalVolatility,
    MissingOpenInterest,
    MissingLastTrade,
    MissingTradeValue,
    BelowLiquidityFloor
}

/// <summary>Why a contract is left out of the analysis entirely.</summary>
public enum ContractExclusion
{
    Expired,
    NotTradable
}

/// <summary>Where Δ came from.</summary>
public enum DeltaSource
{
    ImpliedAtAsk,
    Historical
}

/// <summary>One contract of the requested side and expiries, as the market data reader gives it.</summary>
/// <param name="Asks">Up to five ask levels; empty when nobody sells.</param>
/// <param name="BookCurrent">The order book was synced in the underlying's current session.</param>
public sealed record SelectionContract(
    string Symbol,
    ListedOptionTerms Terms,
    IReadOnlyList<BookLevel> Asks,
    decimal? Bid,
    bool BookCurrent,
    DateTimeOffset? BookTime,
    decimal? LastPrice,
    long? OpenInterest,
    decimal? TradeValueToday,
    bool Tradable);

/// <summary>The underlying and the rates every contract shares.</summary>
/// <param name="HistoricalVolatility">The 90-day annualized HV, or null when unavailable.</param>
public sealed record SelectionMarket(
    string Underlying,
    decimal Spot,
    DateOnly ValuationDate,
    decimal? AnnualRiskFreeRate,
    double? HistoricalVolatility,
    OptionTradingCosts Costs,
    bool UnderlyingIsFundUnit);

/// <summary>The user's stated criteria. Anything not stated stays null; nothing is assumed (OQ-449 rev 2).</summary>
/// <param name="ExpectedMove">Underlying move to expiry as a fraction (0.15 = +15%).</param>
public sealed record SelectionRequest(
    OptionRight Right,
    SelectionGoal Goal,
    bool GoalStated,
    SpendingLimits Limits,
    decimal? ExpectedMove = null,
    decimal? TargetPrice = null,
    RiskLevel? Appetite = null,
    long? PositionLimit = null,
    long? SharesHeld = null,
    long? SharesToAcquire = null)
{
    public decimal? ScenarioPrice(decimal spot) => TargetPrice ?? (ExpectedMove is { } move ? spot * (1 + move) : null);

    public bool HasQuantitativeCriterion => Limits.Allocation is not null || Limits.MaxLoss is not null ||
                                           ExpectedMove is not null || TargetPrice is not null || Appetite is not null;
}

/// <summary>The absolute risk of a contract by dimension; the level is the highest dimension (design §8.4).</summary>
public sealed record RiskAssessment(
    RiskLevel? Delta,
    RiskLevel? BreakEven,
    RiskLevel Time,
    RiskLevel Liquidity,
    RiskLevel? CapitalAtRisk)
{
    public RiskLevel Level => new[] { Delta, BreakEven, Time, Liquidity, CapitalAtRisk }.Where(level => level is not null).Max()!.Value;
}

/// <summary>A P&amp;L point at expiry for one contract (premium included), per contract and as a share of the premium paid.</summary>
public sealed record ScenarioPoint(decimal Move, decimal Price, decimal ProfitLossPerContract, decimal ReturnOnPremium);

/// <summary>One hypothetical allocation row (capital known, no allocation): «فرضی؛ پیشنهاد تخصیص نیست».</summary>
public sealed record HypotheticalAllocation(decimal Share, decimal Allocation, BudgetFillResult Fill);

/// <summary>Every figure of one contract; a missing figure is null with its issue listed.</summary>
public sealed record ContractCandidate(
    string Symbol,
    ListedOptionTerms Terms,
    int Sessions,
    IReadOnlyList<ContractDataIssue> Issues,
    bool Executable,
    decimal? Ask,
    decimal? ReferencePrice,
    decimal? BreakEven,
    decimal? BreakEvenDistance,
    decimal? BreakEvenSigma,
    decimal Intrinsic,
    decimal? TimeValue,
    OptionMoneyness Moneyness,
    double? Delta,
    DeltaSource? DeltaSource,
    double? ImpliedVolatility,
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
    IReadOnlyList<ScenarioPoint> Grid,
    ScenarioPoint? UserScenario,
    bool FarOutOfTheMoney,
    RiskAssessment Risk,
    RiskGroup Group,
    BudgetFillResult? Sizing,
    IReadOnlyList<HypotheticalAllocation> Hypothetical,
    PostExerciseRisk? AfterExercise = null);

/// <summary>The leading contract of one objective in one group of one expiry.</summary>
public sealed record SelectionLeader(DateOnly Expiry, RiskGroup Group, SelectionObjective Objective, string Symbol);

/// <summary>Why the «مناسب‌تر برای هدف شما» line is (not) shown, and on what criteria.</summary>
public sealed record SelectionFit(string? Symbol, SelectionObjective? Objective, IReadOnlyList<string> Criteria, string? NotShownReason);

/// <summary>One expiry: its absolute time risk and the HV ±1σ statistical range (a reference, never a leader).</summary>
/// <param name="SigmaMove">The 90-day HV ±1σ move to expiry, a statistical reference only.</param>
/// <param name="StatedMoveInSigmas">The user's stated move (or target) in σ units to this expiry; null without both.</param>
/// <param name="StatedMoveUnusual">True when |stated move| exceeds the policy's σ multiple: still computed, but marked.</param>
public sealed record SelectionExpiry(
    DateOnly Expiry,
    int Sessions,
    RiskLevel TimeRisk,
    decimal? SigmaMove,
    decimal? StatedMoveInSigmas = null,
    bool StatedMoveUnusual = false);

/// <summary>The whole engine result over one snapshot (design §8). Deterministic for the same inputs.</summary>
public sealed record ContractSelectionResult(
    IReadOnlyList<ContractCandidate> Candidates,
    IReadOnlyList<SelectionExpiry> Expiries,
    IReadOnlyList<SelectionLeader> Leaders,
    SelectionFit Fit,
    IReadOnlyDictionary<ContractExclusion, int> Excluded,
    SettlementCheck? Acquisition,
    bool AcquisitionExecutable);

/// <summary>
/// Feature 196 task 5.6: the contract selection engine. Contracts are analyzed independently of any budget, risk is
/// split into a relative group (per expiry) and an absolute level, leaders are named per objective among executable
/// contracts, sizing runs only against an allocation (or capital for a stated acquisition), and the «fit» line needs a
/// stated goal plus a quantitative criterion. Ties go to the contract symbol (ordinal).
/// </summary>
public static class ContractSelector
{
    public static ContractSelectionResult Select(
        SelectionMarket market,
        IReadOnlyList<SelectionContract> contracts,
        SelectionRequest request,
        SettlementTerms settlement,
        SelectionPolicy? policy = null)
    {
        policy = (policy ?? SelectionPolicy.Default).Validated();
        request.Limits.Validated();
        if (market.Spot <= 0) throw new ArgumentOutOfRangeException(nameof(market), "The underlying price must be positive.");

        var excluded = new Dictionary<ContractExclusion, int>();
        var analyzed = new List<SelectionContract>();
        foreach (var contract in contracts.Where(contract => contract.Terms.Right == request.Right).OrderBy(contract => contract.Symbol, StringComparer.Ordinal))
        {
            ContractExclusion? reason = contract.Terms.ExpiryDate < market.ValuationDate ? ContractExclusion.Expired
                : !contract.Tradable ? ContractExclusion.NotTradable
                : null;
            if (reason is { } exclusion)
                excluded[exclusion] = excluded.GetValueOrDefault(exclusion) + 1;
            else
                analyzed.Add(contract);
        }

        var acquisition = request.Goal == SelectionGoal.AcquireUnderlying
            ? settlement.CheckForAcquisition(market.ValuationDate, needsTransferTax: request.Right == OptionRight.Put && !market.UnderlyingIsFundUnit)
            : null;
        var acquisitionCosts = acquisition is { IsVerified: true, Version: { } version }
            ? new OptionTradingCosts(market.Costs.TradeRate, version.ExerciseFeeRate!.Value,
                market.UnderlyingIsFundUnit ? 0m : version.TransferTaxRate ?? 0m)
            : null;

        var measured = analyzed.Select(contract => Measure(market, contract, request, policy, acquisitionCosts)).ToList();
        var grouped = measured
            .GroupBy(candidate => candidate.Terms.ExpiryDate)
            .SelectMany(expiry => WithRelativeGroups(expiry.ToList()))
            .OrderBy(candidate => candidate.Terms.ExpiryDate)
            .ThenBy(candidate => candidate.Symbol, StringComparer.Ordinal)
            .ToArray();

        var expiries = grouped
            .GroupBy(candidate => candidate.Terms.ExpiryDate)
            .Select(expiry =>
            {
                var sessions = expiry.First().Sessions;
                decimal? sigma = market.HistoricalVolatility is { } hv && hv > 0
                    ? (decimal)(hv * Math.Sqrt(Math.Max(sessions, 0) / (double)PricingConventions.TradingDaysPerYear))
                    : null;
                decimal? statedSigmas = sigma is > 0 && request.ScenarioPrice(market.Spot) is { } scenario
                    ? Math.Round((scenario / market.Spot - 1) / sigma.Value, 2, MidpointRounding.AwayFromZero)
                    : null;
                return new SelectionExpiry(expiry.Key, sessions, TimeLevel(sessions, policy), sigma,
                    statedSigmas, statedSigmas is { } z && Math.Abs(z) > policy.UnusualMoveSigmas);
            })
            .ToArray();

        var leaders = Leaders(grouped, request, market.Spot).ToArray();
        var fit = Fit(grouped, request, market.Spot);
        return new ContractSelectionResult(grouped, expiries, leaders, fit, excluded, acquisition, acquisitionCosts is not null);
    }

    private static ContractCandidate Measure(
        SelectionMarket market, SelectionContract contract, SelectionRequest request, SelectionPolicy policy, OptionTradingCosts? acquisitionCosts)
    {
        var terms = contract.Terms;
        var right = terms.Right;
        var spot = market.Spot;
        var issues = new List<ContractDataIssue>();
        var asks = contract.BookCurrent ? contract.Asks.Select(level => level.Validated()).OrderBy(level => level.Price).ToArray() : [];
        decimal? ask = asks.Length > 0 ? asks[0].Price : null;
        decimal? bid = contract.BookCurrent ? contract.Bid : null;
        if (!contract.BookCurrent) issues.Add(ContractDataIssue.StaleBook);
        else
        {
            if (ask is null) issues.Add(ContractDataIssue.NoAsk);
            if (bid is null) issues.Add(ContractDataIssue.NoBid);
        }

        if (contract.OpenInterest is null) issues.Add(ContractDataIssue.MissingOpenInterest);
        if (contract.LastPrice is null) issues.Add(ContractDataIssue.MissingLastTrade);
        if (contract.TradeValueToday is null) issues.Add(ContractDataIssue.MissingTradeValue);

        // Measures use the ask when one can buy now; otherwise the last price, labeled by the issues above.
        var reference = ask ?? (contract.LastPrice is > 0 ? contract.LastPrice : null);
        decimal? spread = ask is { } a && bid is { } b && a + b > 0 ? (a - b) / ((a + b) / 2) : null;
        var depth = asks.Sum(level => level.Contracts);
        var passesFloor = ask is not null && bid is not null && spread <= policy.MaximumRelativeSpread && depth >= 1;
        if (contract.BookCurrent && ask is not null && !passesFloor) issues.Add(ContractDataIssue.BelowLiquidityFloor);
        var executable = contract.BookCurrent && passesFloor;

        var sessions = TradingSessions.Between(market.ValuationDate, terms.ExpiryDate);
        var calendarDays = terms.ExpiryDate.DayNumber - market.ValuationDate.DayNumber;
        var years = PricingConventions.YearsFromCalendarDays(Math.Max(calendarDays, 0));
        var rate = market.AnnualRiskFreeRate is { } annual ? PricingConventions.ContinuousRateFromAnnualEffective((double)annual) : 0;
        var intrinsic = SelectionFormulas.Intrinsic(right, spot, terms.Strike);

        double? iv = null;
        if (ask is { } askPrice)
        {
            var solved = ImpliedVolatilitySolver.Solve(right, (double)askPrice, (double)spot, (double)terms.Strike, years, rate);
            iv = solved.Volatility;
            if (!solved.IsSolved) issues.Add(ContractDataIssue.ImpliedVolatilityNotConverged);
        }

        if (market.HistoricalVolatility is not > 0) issues.Add(ContractDataIssue.NoHistoricalVolatility);
        double? delta = null;
        DeltaSource? deltaSource = null;
        decimal? theoretical = null;
        if (years > 0 && market.HistoricalVolatility is > 0 and var hv &&
            PricingInputs.TryCreate((double)spot, (double)terms.Strike, years, hv, rate, 0, out var hvInputs) == PricingInputsRejection.None)
        {
            var valuation = BlackScholesMerton.Value(right, hvInputs!);
            theoretical = (decimal)valuation.Price;
            delta = valuation.Greeks.Delta;
            deltaSource = Selection.DeltaSource.Historical;
        }

        if (years > 0 && iv is { } impliedVolatility &&
            PricingInputs.TryCreate((double)spot, (double)terms.Strike, years, impliedVolatility, rate, 0, out var ivInputs) == PricingInputsRejection.None)
        {
            delta = BlackScholesMerton.Greeks(right, ivInputs!).Delta;
            deltaSource = Selection.DeltaSource.ImpliedAtAsk;
        }

        var absDelta = delta is { } d ? (decimal)Math.Abs(d) : (decimal?)null;
        var farOtm = absDelta < policy.DeltaHigh;

        decimal? breakEven = null, distance = null, sigmaDistance = null, effectiveCost = null, sharePrice = null;
        decimal? simpleLeverage = null, effectiveLeverage = null, cheap = null, costOfOne = null;
        var grid = new List<ScenarioPoint>();
        ScenarioPoint? userScenario = null;
        if (reference is { } price)
        {
            breakEven = SelectionFormulas.BreakEven(right, terms.Strike, price, market.Costs);
            distance = SelectionFormulas.BreakEvenDistance(right, spot, breakEven.Value);
            if (market.HistoricalVolatility is > 0 and var vol && sessions > 0)
                sigmaDistance = distance / (decimal)(vol * Math.Sqrt(sessions / (double)PricingConventions.TradingDaysPerYear));
            effectiveCost = SelectionFormulas.EffectiveCost(right, spot, terms.Strike, price, market.Costs);
            if (acquisitionCosts is not null)
                sharePrice = SelectionFormulas.EffectiveSharePrice(right, terms.Strike, price, acquisitionCosts);
            simpleLeverage = SelectionFormulas.SimpleLeverage(spot, price);
            effectiveLeverage = absDelta is { } ad ? ad * simpleLeverage : null;
            cheap = theoretical is > 0 ? (price - theoretical.Value) / theoretical.Value : null;
            costOfOne = SelectionFormulas.PremiumPaid(price, market.Costs) * terms.ContractSize;
            foreach (var move in policy.ScenarioGrid)
                grid.Add(Point(right, terms, price, move, spot * (1 + move), market.Costs, spot));
            if (request.ScenarioPrice(spot) is { } scenarioPrice && scenarioPrice >= 0)
                userScenario = Point(right, terms, price, scenarioPrice / spot - 1, scenarioPrice, market.Costs, spot);
        }

        // Sizing: against an allocation; for a stated acquisition also against capital, only with verified terms.
        BudgetFillResult? sizing = null;
        var hypothetical = new List<HypotheticalAllocation>();
        if (executable)
        {
            var limits = request.Limits;
            var canSize = request.Goal == SelectionGoal.TradeProfit
                ? limits.Allocation is not null
                : acquisitionCosts is not null && (limits.Allocation is not null || limits.Capital is not null) &&
                  (right == OptionRight.Call || request.SharesHeld is not null);
            var costs = request.Goal == SelectionGoal.AcquireUnderlying ? acquisitionCosts ?? market.Costs : market.Costs;
            if (canSize)
                sizing = BudgetFill.Fill(right, terms.Strike, terms.ContractSize, asks, costs, request.Goal, limits, request.PositionLimit, request.SharesHeld,
                    request.SharesToAcquire);
            else if (request.Goal == SelectionGoal.TradeProfit && limits.Capital is { } capital)
                foreach (var share in policy.HypotheticalAllocations)
                    hypothetical.Add(new HypotheticalAllocation(share, capital * share,
                        BudgetFill.Fill(right, terms.Strike, terms.ContractSize, asks, costs, request.Goal,
                            new SpendingLimits(capital, capital * share, limits.MaxLoss), request.PositionLimit)));
        }

        var afterExercise = request.Goal == SelectionGoal.AcquireUnderlying && sizing is not null
            ? PostExerciseRisk.For(right, terms.ContractSize, sizing, spot, policy.ScenarioGrid, request.ScenarioPrice(spot))
            : null;
        var risk = Assess(absDelta, sigmaDistance, sessions, contract.BookCurrent, ask is not null, passesFloor, depth, sizing,
            costOfOne, request.Limits, policy);
        return new ContractCandidate(
            contract.Symbol, terms, sessions, issues, executable, ask, reference, breakEven, distance, sigmaDistance, intrinsic,
            reference is { } r ? Math.Max(r - intrinsic, 0m) : null,
            OptionMoneynessRule.Of(right == OptionRight.Call, spot, terms.Strike),
            delta, deltaSource, iv, theoretical, cheap, effectiveCost, sharePrice, simpleLeverage, effectiveLeverage, spread, depth,
            contract.OpenInterest, contract.TradeValueToday, costOfOne, grid, userScenario, farOtm, risk, RiskGroup.Balanced, sizing, hypothetical,
            afterExercise);
    }

    private static ScenarioPoint Point(OptionRight right, ListedOptionTerms terms, decimal premium, decimal move, decimal price, OptionTradingCosts costs, decimal spot)
    {
        var perShare = SelectionFormulas.ExpiryProfitLoss(right, terms.Strike, premium, price, costs);
        return new ScenarioPoint(move, price, perShare * terms.ContractSize, perShare / SelectionFormulas.PremiumPaid(premium, costs));
    }

    private static RiskAssessment Assess(
        decimal? absDelta, decimal? sigmaDistance, int sessions, bool bookCurrent, bool hasAsk, bool passesFloor, long depth,
        BudgetFillResult? sizing, decimal? costOfOne, SpendingLimits limits, SelectionPolicy policy)
    {
        RiskLevel? deltaLevel = absDelta is not { } ad ? null
            : ad >= policy.DeltaLow ? RiskLevel.Low
            : ad >= policy.DeltaMedium ? RiskLevel.Medium
            : ad >= policy.DeltaHigh ? RiskLevel.High
            : RiskLevel.VeryHigh;
        RiskLevel? breakEvenLevel = sigmaDistance is not { } z ? null
            : z <= policy.ZLow ? RiskLevel.Low
            : z <= policy.ZMedium ? RiskLevel.Medium
            : z <= policy.ZHigh ? RiskLevel.High
            : RiskLevel.VeryHigh;
        var liquidity = !bookCurrent || !hasAsk ? RiskLevel.VeryHigh
            : !passesFloor ? RiskLevel.High
            : sizing is { Contracts: > 0 } fill && depth >= fill.Contracts && fill.Stop != FillStop.BookDepth ? RiskLevel.Low
            : RiskLevel.Medium;
        var basis = limits.Allocation ?? limits.Capital;
        var atRisk = sizing is { Contracts: > 0 } sized && basis is { } allocation ? sized.PremiumCost / allocation
            : costOfOne is { } one && basis is { } money ? one / money
            : (decimal?)null;
        RiskLevel? capitalLevel = atRisk is not { } share ? null
            : share <= policy.CapitalAtRiskLow ? RiskLevel.Low
            : share <= policy.CapitalAtRiskMedium ? RiskLevel.Medium
            : share <= policy.CapitalAtRiskHigh ? RiskLevel.High
            : RiskLevel.VeryHigh;
        return new RiskAssessment(deltaLevel, breakEvenLevel, TimeLevel(sessions, policy), liquidity, capitalLevel);
    }

    private static RiskLevel TimeLevel(int sessions, SelectionPolicy policy) =>
        sessions > policy.SessionsLow ? RiskLevel.Low
        : sessions >= policy.SessionsMedium ? RiskLevel.Medium
        : sessions >= policy.SessionsHigh ? RiskLevel.High
        : RiskLevel.VeryHigh;

    /// <summary>
    /// C2: the group is the contract's place among the contracts of its own expiry: the mean of its |Δ| percentile
    /// (higher |Δ| = safer) and its break-even σ percentile (nearer = safer). A far out-of-the-money contract is always
    /// aggressive. A near-expiry chain therefore still splits into three groups; its absolute risk is labeled apart.
    /// </summary>
    private static IEnumerable<ContractCandidate> WithRelativeGroups(IReadOnlyList<ContractCandidate> expiry)
    {
        var deltaRank = Percentiles(expiry, candidate => candidate.Delta is { } d ? -(decimal)Math.Abs(d) : null);
        var sigmaRank = Percentiles(expiry, candidate => candidate.BreakEvenSigma ?? candidate.BreakEvenDistance);
        foreach (var candidate in expiry)
        {
            var ranks = new[] { deltaRank.GetValueOrDefault(candidate.Symbol), sigmaRank.GetValueOrDefault(candidate.Symbol) }
                .Where(rank => rank is not null).Select(rank => rank!.Value).ToArray();
            var score = ranks.Length == 0 ? 1m : ranks.Average();
            var group = candidate.FarOutOfTheMoney || score >= 2m / 3 ? RiskGroup.Aggressive
                : score >= 1m / 3 ? RiskGroup.Balanced
                : RiskGroup.Conservative;
            yield return candidate with { Group = group };
        }
    }

    /// <summary>Rank ÷ (n − 1) of each value ascending (ties share the lower rank); 0.5 when only one value exists.</summary>
    private static Dictionary<string, decimal?> Percentiles(IReadOnlyList<ContractCandidate> candidates, Func<ContractCandidate, decimal?> key)
    {
        var known = candidates.Where(candidate => key(candidate) is not null)
            .OrderBy(candidate => key(candidate)).ThenBy(candidate => candidate.Symbol, StringComparer.Ordinal).ToArray();
        var result = new Dictionary<string, decimal?>(StringComparer.Ordinal);
        for (var index = 0; index < known.Length; index++)
        {
            var first = Array.FindIndex(known, candidate => key(candidate) == key(known[index]));
            result[known[index].Symbol] = known.Length == 1 ? 0.5m : (decimal)first / (known.Length - 1);
        }

        return result;
    }

    /// <summary>The user's scenario puts the contract in the money at expiry (the only way a far-OTM contract can lead).</summary>
    private static bool ScenarioInTheMoney(ContractCandidate candidate, SelectionRequest request, decimal spot) =>
        request.ScenarioPrice(spot) is { } price &&
        (candidate.Terms.Right == OptionRight.Call ? price > candidate.Terms.Strike : price < candidate.Terms.Strike);

    private static IEnumerable<SelectionLeader> Leaders(IReadOnlyList<ContractCandidate> candidates, SelectionRequest request, decimal spot)
    {
        foreach (var expiry in candidates.Where(candidate => candidate.Executable).GroupBy(candidate => candidate.Terms.ExpiryDate))
        foreach (var group in expiry.GroupBy(candidate => candidate.Group).OrderBy(group => group.Key))
        foreach (var objective in Enum.GetValues<SelectionObjective>())
        {
            if (objective == SelectionObjective.BestScenarioReturn && request.ScenarioPrice(spot) is null)
                continue;
            var eligible = group.Where(candidate => !candidate.FarOutOfTheMoney ||
                                                    objective == SelectionObjective.BestScenarioReturn && ScenarioInTheMoney(candidate, request, spot));
            var leader = Order(eligible, objective, request.Goal, spot).FirstOrDefault();
            if (leader is not null)
                yield return new SelectionLeader(expiry.Key, group.Key, objective, leader.Symbol);
        }
    }

    /// <summary>Ordering of one objective; contracts without the measure are left out; ties by symbol.</summary>
    private static IEnumerable<ContractCandidate> Order(IEnumerable<ContractCandidate> candidates, SelectionObjective objective, SelectionGoal goal, decimal spot)
    {
        var list = candidates.ToArray();
        return objective switch
        {
            SelectionObjective.NearestBreakEven => list.Where(c => (c.BreakEvenSigma ?? c.BreakEvenDistance) is not null)
                .OrderBy(c => c.BreakEvenSigma ?? c.BreakEvenDistance).ThenBy(c => c.Symbol, StringComparer.Ordinal),
            SelectionObjective.LowestEffectiveCost when goal == SelectionGoal.AcquireUnderlying => list.Where(c => c.EffectiveSharePrice is not null)
                .OrderBy(c => c.Terms.Right == OptionRight.Call ? c.EffectiveSharePrice / spot : 2 - c.EffectiveSharePrice / spot)
                .ThenBy(c => c.Symbol, StringComparer.Ordinal),
            SelectionObjective.LowestEffectiveCost => list.Where(c => c.EffectiveCost is not null)
                .OrderBy(c => c.EffectiveCost).ThenBy(c => c.Symbol, StringComparer.Ordinal),
            SelectionObjective.BestScenarioReturn => list.Where(c => c.UserScenario is not null)
                .OrderByDescending(c => c.UserScenario!.ReturnOnPremium).ThenBy(c => c.Symbol, StringComparer.Ordinal),
            SelectionObjective.CheapestVsTheoretical => list.Where(c => c.CheapVsTheoretical is not null)
                .OrderBy(c => c.CheapVsTheoretical).ThenBy(c => c.Symbol, StringComparer.Ordinal),
            _ => list.Where(c => c.RelativeSpread is not null)
                .OrderBy(c => c.RelativeSpread).ThenByDescending(c => c.AskDepth).ThenByDescending(c => c.TradeValueToday ?? 0)
                .ThenBy(c => c.Symbol, StringComparer.Ordinal)
        };
    }

    /// <summary>
    /// Owner item 7: «مناسب‌تر برای هدف شما» only with a stated goal and a quantitative criterion. Constraints first
    /// (executable, within the money limits, risk level ≤ appetite), then the goal's objective.
    /// </summary>
    private static SelectionFit Fit(IReadOnlyList<ContractCandidate> candidates, SelectionRequest request, decimal spot)
    {
        if (!request.GoalStated) return new SelectionFit(null, null, [], "goal_not_stated");
        if (!request.HasQuantitativeCriterion) return new SelectionFit(null, null, [], "no_quantitative_criterion");

        var criteria = new List<string> { "executable" };
        var moneyLimit = new[] { request.Limits.Allocation, request.Limits.MaxLoss }.Where(limit => limit is not null).Min();
        if (moneyLimit is not null) criteria.Add("within_money_limits");
        if (request.Appetite is not null) criteria.Add("risk_within_appetite");
        var eligible = candidates.Where(candidate =>
            candidate.Executable &&
            (!candidate.FarOutOfTheMoney || ScenarioInTheMoney(candidate, request, spot)) &&
            (request.Appetite is not { } appetite || candidate.Risk.Level <= appetite) &&
            (moneyLimit is not { } limit || (candidate.Sizing is { } sizing ? sizing.Contracts > 0 : candidate.CostOfOneContract <= limit)));

        var objective = request.Goal == SelectionGoal.AcquireUnderlying ? SelectionObjective.LowestEffectiveCost
            : request.ScenarioPrice(spot) is not null ? SelectionObjective.BestScenarioReturn
            : SelectionObjective.NearestBreakEven;
        criteria.Add(objective switch
        {
            SelectionObjective.LowestEffectiveCost => "effective_share_price",
            SelectionObjective.BestScenarioReturn => "return_at_your_scenario",
            _ => "nearest_break_even"
        });
        var best = Order(eligible, objective, request.Goal, spot).FirstOrDefault();
        return best is null
            ? new SelectionFit(null, objective, criteria, "no_contract_meets_the_criteria")
            : new SelectionFit(best.Symbol, objective, criteria, null);
    }
}
