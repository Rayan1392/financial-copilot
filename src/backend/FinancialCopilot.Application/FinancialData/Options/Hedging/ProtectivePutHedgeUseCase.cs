using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Application.FinancialData.Options.Hedging;

/// <summary>
/// Use case (Feature 188 part B): the protective put hedge optimizer for one holding. Reads the stored chain of every
/// unexpired expiry (one snapshot read plus the Feature 170 context), builds items from current-book ask levels
/// (B.2), asks the <see cref="IHedgePlanner"/> for the plan (request budget B.4.5) and maps the plan to the
/// payload. Stored data only; no provider and no model call. It logs nothing: the payload's metrics (counts, nodes, guard,
/// duration; no input) are logged by the adapters.
/// </summary>
public sealed class ProtectivePutHedgeUseCase(
    IOptionMarketSnapshotReader reader,
    OptionAnalyticsCalculator calculator,
    OptionHedgeOptions options,
    IHedgePlanner planner,
    TimeProvider clock) : IProtectivePutHedgeUseCase
{
    /// <summary>All listed expiries are read (no strike or expiry window, OQ-404).</summary>
    public const int MaxExpiries = 24;

    /// <summary>OQ-409: an amount with an entry price further than this from today's price needs its basis word.</summary>
    public const decimal AmountReadingTolerance = 0.02m;

    private static readonly double[] ScenarioMoves = [0, -0.10, -0.20, -0.30];

    public async Task<OptionHedgeOutcome> ExecuteAsync(OptionHedgeQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var started = clock.GetTimestamp();
        var snapshot = await reader.GetAsync(query.UnderlyingSymbol, null, MaxExpiries, cancellationToken);
        if (snapshot is null || !snapshot.Contracts.Any(contract => contract.Side == OptionSide.Put))
        {
            return new OptionHedgeOutcome(null, OptionHedgeFailure.NoOptionContracts);
        }

        if (snapshot.Underlying is not { LastPrice: > 0 } underlying)
        {
            return new OptionHedgeOutcome(null, OptionHedgeFailure.NoUnderlyingPrice);
        }

        var spot = (long)Math.Round(underlying.LastPrice, MidpointRounding.AwayFromZero);
        if (query.EntryPriceUnitless && query.EntryPriceRial is { } written)
        {
            if (ReadUnitlessPrice(written, spot) is not { } entryRial)
            {
                return new OptionHedgeOutcome(null, OptionHedgeFailure.EntryPriceUnitNeeded);
            }

            query = query with { EntryPriceRial = entryRial, EntryPriceUnitless = false };
        }

        var reading = ReadHolding(query, spot, out var shares);
        if (reading is null)
        {
            return new OptionHedgeOutcome(null, shares < 0 ? OptionHedgeFailure.InvalidInput : OptionHedgeFailure.AmountReadingNeeded);
        }

        HedgeRequest request;
        try
        {
            request = new HedgeRequest(shares, spot, query.EntryPriceRial, query.BudgetRial, LossLimit(query.MaxLoss));
        }
        catch (ArgumentException)
        {
            return new OptionHedgeOutcome(null, OptionHedgeFailure.InvalidInput);
        }

        var context = await calculator.LoadAsync(snapshot, cancellationToken);
        var costs = new OptionTradingCosts(context.Fees.Trade, context.Fees.Exercise, context.Fees.TransferTaxFor(context.UnderlyingClass));
        var underlyingTradable = context.UnderlyingState.Status is not { } status || status == InstrumentTradingStatus.Unknown || status.IsTradable();

        var puts = snapshot.Contracts
            .Where(contract => contract.Side == OptionSide.Put && contract.ExpiryDate > context.TradingDate)
            .Where(contract => query.Expiries is not { Count: > 0 } wanted || wanted.Contains(contract.ExpiryDate))
            .Where(contract => query.JalaliExpiryMonths is not { Count: > 0 } months || months.Contains(JalaliMonth(contract.ExpiryDate)))
            .ToList();
        if (puts.Count == 0 && (query.Expiries is { Count: > 0 } || query.JalaliExpiryMonths is { Count: > 0 }))
        {
            return new OptionHedgeOutcome(null, OptionHedgeFailure.NoExpiryInHorizon);
        }
        var rows = new List<OptionHedgeContractRow>();
        var expiries = new List<HedgeExpiryQuotes>();
        var evaluated = new Dictionary<DateOnly, (int Evaluated, int Executable)>();
        foreach (var group in puts.GroupBy(contract => contract.ExpiryDate).OrderBy(group => group.Key))
        {
            var quotes = new List<HedgePutQuote>();
            foreach (var contract in group.OrderBy(contract => contract.StrikePrice).ThenBy(contract => contract.Symbol, StringComparer.Ordinal))
            {
                var (row, quote) = Row(contract, context, costs, underlyingTradable);
                rows.Add(row);
                if (quote is not null)
                {
                    quotes.Add(quote);
                }
            }

            evaluated[group.Key] = (group.Count(), quotes.Count);
            expiries.Add(new HedgeExpiryQuotes(group.Key, group.Key.DayNumber - context.TradingDate.DayNumber, quotes));
        }

        var plan = await planner.PlanAsync(
            new HedgePlanningInput(request, costs, expiries, options.PositionLimitContracts), cancellationToken);
        var emptiness = Emptiness(plan, puts.Count, underlyingTradable, rows);
        var analysis = Map(plan, snapshot, context, costs, query, reading, rows, evaluated, emptiness, options.Effectiveness, clock.GetElapsedTime(started));

        return new OptionHedgeOutcome(analysis, OptionHedgeFailure.None);
    }

    /// <summary>OQ-403: a unitless price as rial or toman, when exactly one reading lies in [0.5 S, 2 S].</summary>
    internal static long? ReadUnitlessPrice(long written, long spot)
    {
        if (written <= 0 || written > HedgeScale.MaxPriceRial / 10)
        {
            return null;
        }

        bool Near(long price) => 2 * price >= spot && price <= 2 * spot;
        var asRial = Near(written);
        var asToman = Near(written * 10);
        return asRial == asToman ? null : asRial ? written : written * 10;
    }

    private static int JalaliMonth(DateOnly date) =>
        new System.Globalization.PersianCalendar().GetMonth(date.ToDateTime(TimeOnly.MinValue));

    /// <summary>B.1 and OQ-409: shares as given; an amount by its reading; null when a question is needed (shares &lt; 0 = invalid).</summary>
    internal static string? ReadHolding(OptionHedgeQuery query, long spot, out long shares)
    {
        shares = -1;
        var holding = query.Holding;
        if (holding.Shares is { } given)
        {
            if (given < 0 || given > HedgeScale.MaxHoldingShares)
            {
                return null;
            }

            shares = given;
            return "shares";
        }

        if (holding.AmountRial is not { } amount || amount <= 0)
        {
            return null;
        }

        var reading = holding.Reading;
        if (reading is null && query.EntryPriceRial is { } entryPrice
            && Math.Abs(entryPrice - spot) > AmountReadingTolerance * spot)
        {
            shares = 0;
            return null;
        }

        if (reading == OptionHedgeAmountReading.AcquisitionCost)
        {
            if (query.EntryPriceRial is not { } entry || entry <= 0)
            {
                shares = 0;
                return null;
            }

            shares = amount / entry;
            return "acquisition_cost";
        }

        shares = amount / spot;
        return "market_value";
    }

    private static HedgeLossLimit? LossLimit(OptionHedgeLossLimitInput? input) => input switch
    {
        null => null,
        { Percent: { } percent } => HedgeLossLimit.Percent(percent, input.Baseline),
        { AmountRial: { } amount } => HedgeLossLimit.Amount(amount, input.Baseline),
        _ => throw new ArgumentException("A loss limit needs a percent or an amount.", nameof(input))
    };

    /// <summary>
    /// One table row and, when the put is executable (tradable, current book, an ask), its quote for the optimizer.
    /// Prices are whole rial: an ask is rounded up and a strike down, so a fraction can only make a hedge look worse.
    /// </summary>
    private static (OptionHedgeContractRow Row, HedgePutQuote? Quote) Row(
        OptionMarketContract contract, OptionAnalyticsContext context, OptionTradingCosts costs, bool underlyingTradable)
    {
        var level1 = contract.Levels.OrderBy(level => level.Level).FirstOrDefault();
        var offered = contract.Levels.Where(level => level.AskPrice is > 0 && level.AskVolume is > 0).ToList();
        // BUG-143: an ask above the contract's maximum value (put: the strike) is set aside, as in the 168 comparison
        // (BUG-137); it never reaches the optimizer.
        var bound = OptionComparisonPolicy.MaxPlausiblePrice(contract.Side, contract.StrikePrice, context.UnderlyingPrice);
        var asks = offered
            .Where(level => OptionComparisonPolicy.IsPlausible(level.AskPrice!.Value, bound))
            .Select(level => new HedgeAskLevel((long)Math.Ceiling(level.AskPrice!.Value), level.AskVolume!.Value))
            .ToList();
        var contractTradable = contract.InstrumentId is not { } id
            || context.ContractStates.GetValueOrDefault(id)?.Status is not { } status
            || status == InstrumentTradingStatus.Unknown
            || status.IsTradable();
        var state = !underlyingTradable || !contractTradable
            ? "halted"
            : !context.BookIsCurrent ? "stale_book"
            : asks.Count > 0 ? "executable"
            : offered.Count > 0 ? OptionHedgeCodes.RowImplausibleAsk : "no_ask";
        var strike = (long)Math.Floor(contract.StrikePrice);
        var bestAsk = context.BookIsCurrent ? level1?.AskPrice : null;
        var bestBid = context.BookIsCurrent ? level1?.BidPrice : null;
        decimal? spread = bestAsk is > 0 && bestBid is > 0 ? (bestAsk - bestBid) / ((bestAsk + bestBid) / 2) : null;

        var basis = OptionAnalyticsCalculator.Basis(contract, context);
        var analytics = OptionAnalyticsCalculator.Calculate(contract, basis, context, 1);
        var implied = analytics.ImpliedAtBasis.Value;
        var hv90 = context.HistoricalVolatility.FirstOrDefault(estimate => estimate.WindowReturns == 90)?.AnnualizedVolatility;

        var row = new OptionHedgeContractRow(
            contract.Symbol,
            contract.ExpiryDate,
            strike,
            contract.ContractSize,
            contract.OpenInterest,
            state,
            bestAsk,
            state == "executable" ? asks.Sum(level => level.Contracts) : 0,
            bestBid,
            spread is { } value ? Math.Round(value, 4) : null,
            state == "executable" ? costs.PutEffectiveSalePrice(strike, asks.Min(level => level.PriceRial)) : null,
            contract.LastPrice,
            implied is { } iv ? Math.Round((decimal)iv, 4) : null,
            implied is { } ivValue && hv90 is > 0 ? Math.Round((decimal)(ivValue / hv90.Value), 2) : null);
        var quote = state == "executable" && strike > 0
            ? new HedgePutQuote(contract.Symbol, strike, contract.ContractSize, asks)
            : null;
        return (row, quote);
    }

    private static string Emptiness(HedgePlan plan, int puts, bool underlyingTradable, IReadOnlyList<OptionHedgeContractRow> rows)
    {
        if (puts == 0 || !underlyingTradable || rows.All(row => row.Status == "halted"))
        {
            return OptionHedgeCodes.EmptinessNoPut;
        }

        // BUG-143: no usable offer, only offers above the strike.
        if (plan.Emptiness == HedgeEmptiness.NoItems && rows.Any(row => row.Status == OptionHedgeCodes.RowImplausibleAsk))
        {
            return OptionHedgeCodes.EmptinessOnlyImplausibleAsks;
        }

        return plan.Emptiness switch
        {
            HedgeEmptiness.NoItems => OptionHedgeCodes.EmptinessNoCurrentBook,
            HedgeEmptiness.HoldingBelowOneContract => OptionHedgeCodes.EmptinessHoldingBelowOneContract,
            HedgeEmptiness.NoPutLowersLoss => OptionHedgeCodes.EmptinessNoPutLowersLoss,
            _ => OptionHedgeCodes.EmptinessNone
        };
    }

    private static OptionHedgeAnalysis Map(
        HedgePlan plan,
        OptionMarketSnapshot snapshot,
        OptionAnalyticsContext context,
        OptionTradingCosts costs,
        OptionHedgeQuery query,
        string reading,
        IReadOnlyList<OptionHedgeContractRow> rows,
        IReadOnlyDictionary<DateOnly, (int Evaluated, int Executable)> counts,
        string emptiness,
        OptionHedgeEffectivenessOptions effectiveness,
        TimeSpan duration)
    {
        var request = plan.Request;
        var positionLimit = plan.Expiries.Any(expiry => expiry.Items.PositionLimitApplied)
            ? OptionHedgeCodes.PositionLimitWithinConfigured
            : OptionHedgeCodes.PositionLimitNotChecked;
        var mapper = new ResultMapper(plan, positionLimit, costs, context);

        // Version 2 (change investor-centric-hedge-answer): the investor view decides the expiry opened first (OQ-429);
        // with no effective or limited expiry the engine's open expiry stays the one the details show.
        // Change «hedge-cost-and-wording» D2: the same 90-day volatility and rate as the scenario estimate; reference only.
        var hv90 = context.HistoricalVolatility.FirstOrDefault(estimate => estimate.WindowReturns == 90)?.AnnualizedVolatility;
        var market = hv90 is > 0 and <= 10 && context.RiskFreeAnnualRate is { } annualRate && annualRate > -1 && annualRate <= 10
            ? new HedgeMarketReference((decimal)hv90.Value, annualRate)
            : null;
        var insight = new OptionHedgeInsightMapper(plan, costs, effectiveness, rows, mapper.Outcomes, market).Map(emptiness);
        var openExpiry = insight.DisplayExpiry ?? plan.OpenExpiry;
        var expiries = plan.Expiries.Select(expiry =>
        {
            var isOpen = expiry.Expiry == openExpiry;
            var count = counts.GetValueOrDefault(expiry.Expiry);
            var maximum = mapper.Map(expiry, expiry.MaximumProtection, gapIsCost: false, withScenario: isOpen);
            var zeroLoss = expiry.ZeroLoss.Select(zero => new OptionHedgeZeroLossView(
                OptionHedgeCodes.Of(zero.Baseline),
                mapper.ZeroLoss(expiry, zero, isOpen))).ToList();
            var frontier = expiry.Frontier.Select(point => new OptionHedgeFrontierPoint(
                point.SamplePercent,
                point.IsMaximumProtectionSample,
                point.Certified,
                point.Certified || point.CostGap <= 0 ? null : plan.Scale.ToRialCeiling(point.CostGap),
                point.Certified || point.BenefitGap <= 0 ? null : plan.Scale.ToRialCeiling(point.BenefitGap),
                mapper.Map(expiry, new HedgeSolveResult(point.Certified ? HedgeSolveStatus.Optimal : HedgeSolveStatus.WithinGap, point.Hedge, 0, null, 0), false, false)))
                .ToList();
            return new OptionHedgeExpiryView(
                expiry.Expiry,
                expiry.DaysToExpiry,
                count.Evaluated,
                count.Executable,
                isOpen,
                maximum,
                zeroLoss,
                frontier,
                expiry.UndeterminedSamples,
                expiry.BudgetResult is { } budgetResult ? mapper.Map(expiry, budgetResult, false, isOpen) : null,
                expiry.LossLimitResult is { } limitResult ? mapper.Map(expiry, limitResult, true, isOpen) : null);
        }).ToList();

        var executableFirst = rows
            .OrderBy(row => row.Status == "executable" ? 0 : 1)
            .ThenBy(row => row.Expiry)
            .ThenBy(row => row.StrikeRial)
            .ThenBy(row => row.ContractSymbol, StringComparer.Ordinal)
            .ToList();
        var notes = new List<string> { "at_expiry_only", "before_expiry_loss_can_be_larger", "share_sale_fees_not_included", "calculation_not_advice" };
        notes.Add(positionLimit == OptionHedgeCodes.PositionLimitNotChecked ? "position_limit_not_checked" : "existing_positions_not_considered");
        if (query.EntryPriceRial is null)
        {
            notes.Add("entry_price_can_be_added");
        }

        return new OptionHedgeAnalysis(
            OptionHedgeAnalysis.CurrentVersion,
            snapshot.UnderlyingSymbol,
            context.UnderlyingClass,
            context.UnderlyingPrice,
            context.TradingDate,
            context.ObservedAt,
            context.BookIsCurrent,
            context.OrderBookObservedAt,
            new OptionHedgeHoldingView(
                request.HoldingShares,
                query.Holding.AmountRial,
                reading,
                request.EntryPriceRial,
                request.BudgetRial,
                query.MaxLoss?.Percent,
                query.MaxLoss?.AmountRial,
                query.MaxLoss is { } limit ? OptionHedgeCodes.Of(limit.Baseline) : null),
            mapper.Outcomes(null),
            emptiness,
            expiries,
            openExpiry,
            executableFirst,
            positionLimit,
            notes,
            new OptionHedgeMetrics(
                plan.Expiries.Sum(expiry => expiry.Items.Items.Count),
                plan.Expiries.Count,
                plan.NodesUsed,
                plan.GuardFired,
                (long)duration.TotalMilliseconds),
            insight);
    }

    /// <summary>Maps solver results to the payload: legs, outcomes per baseline (B.3), execution facts (B.5), scenario (B.7).</summary>
    private sealed class ResultMapper(HedgePlan plan, string positionLimit, OptionTradingCosts costs, OptionAnalyticsContext context)
    {
        public OptionHedgeResultView Map(ExpiryHedgePlan expiry, HedgeSolveResult result, bool gapIsCost, bool withScenario)
        {
            var hedge = result.Solution is { IsEmpty: false } found && result.Status != HedgeSolveStatus.Undetermined ? found : null;
            var legs = hedge is null
                ? []
                : expiry.Items.Items
                    .Select((item, index) => (item, n: hedge.Contracts[index]))
                    .Where(pair => pair.n > 0)
                    .Select(pair => new OptionHedgeLegView(pair.item.ContractSymbol, pair.item.Level, pair.item.StrikeRial, pair.n, pair.item.AskRial, pair.item.Size))
                    .ToList();
            var q = plan.Request.HoldingShares;
            var gap = result.Status == HedgeSolveStatus.WithinGap && result.Gap > 0 ? plan.Scale.ToRialCeiling(result.Gap) : (long?)null;
            return new OptionHedgeResultView(
                OptionHedgeCodes.Of(result.Status),
                gap,
                gap is null ? null : gapIsCost ? "cost" : "protection",
                legs,
                hedge?.CoveredShares ?? 0,
                q == 0 || hedge is null ? 0 : Math.Round((decimal)hedge.CoveredShares / q, 4),
                hedge is null ? 0 : plan.Scale.ToRial(hedge.Cost),
                result.Status is HedgeSolveStatus.Undetermined or HedgeSolveStatus.Infeasible ? [] : Outcomes(hedge),
                hedge is null ? null : new OptionHedgeExecutionView(OptionHedgeCodes.FillableFromBook, positionLimit, OptionHedgeCodes.SettlementConditions),
                Scenario: withScenario && hedge is not null ? Scenario(expiry, hedge) : null);
        }

        public OptionHedgeResultView ZeroLoss(ExpiryHedgePlan expiry, ZeroLossResult zero, bool withScenario)
        {
            var view = Map(expiry, zero.Result, gapIsCost: true, withScenario);
            if (zero.Result.Status != HedgeSolveStatus.Infeasible)
            {
                return view;
            }

            // Zero loss is not achievable: the minimum loss comes from maximum protection (B.4.7).
            var maximum = expiry.MaximumProtection;
            var value = plan.Scale.HoldingValue(plan.Request.HoldingShares, plan.Request.PriceOf(zero.Baseline)!.Value);
            if (maximum.Status == HedgeSolveStatus.Optimal)
            {
                return view with { MinimumLossRial = plan.Scale.ToRial(value - (maximum.Solution?.Benefit ?? 0)) };
            }

            if (maximum is { Status: HedgeSolveStatus.WithinGap, Bound: { } upper })
            {
                return view with
                {
                    MinimumLossRial = plan.Scale.ToRial(value - upper),
                    MinimumLossUpperRial = plan.Scale.ToRial(value - maximum.Solution!.Benefit)
                };
            }

            return view;
        }

        public IReadOnlyList<OptionHedgeOutcomeView> Outcomes(HedgeSolution? hedge) =>
            plan.Request.Baselines.Select(baseline =>
            {
                var signed = plan.Scale.ToRial(plan.SignedLoss(hedge, baseline));
                var baseValue = (decimal)plan.Request.HoldingShares * plan.Request.PriceOf(baseline)!.Value;
                return new OptionHedgeOutcomeView(
                    OptionHedgeCodes.Of(baseline),
                    signed,
                    signed > 0 ? OptionHedgeCodes.Loss : signed < 0 ? OptionHedgeCodes.Gain : OptionHedgeCodes.BreakEven,
                    Math.Abs(signed),
                    baseValue == 0 ? 0 : Math.Round(signed / baseValue, 4));
            }).ToList();

        /// <summary>Hedged against unhedged from today's price at 0, −10, −20, −30%: today, +14 days, expiry (B.7).</summary>
        private List<OptionHedgeScenarioNode> Scenario(ExpiryHedgePlan expiry, HedgeSolution hedge)
        {
            var q = plan.Request.HoldingShares;
            var spot = plan.Request.CurrentPriceRial;
            var legs = expiry.Items.Items
                .Select((item, index) => (item, n: hedge.Contracts[index]))
                .Where(pair => pair.n > 0)
                .Select(pair => new StrategyOptionLeg(
                    pair.item.ContractSymbol,
                    new ListedOptionTerms(OptionRight.Put, pair.item.StrikeRial, (int)pair.item.Size, expiry.Expiry),
                    OptionStance.Long,
                    pair.n,
                    pair.item.AskRial))
                .ToList();
            var strategy = StrategyPosition.Create(new StrategyShareLeg(q, spot), legs);
            var rate = context.RiskFreeAnnualRate is { } annual ? Math.Log(1 + (double)annual) : (double?)null;
            var hv = context.HistoricalVolatility.FirstOrDefault(estimate => estimate.WindowReturns == 90)?.AnnualizedVolatility;
            var days = new List<int> { expiry.DaysToExpiry };
            if (rate is not null && hv is > 0)
            {
                days.Insert(0, 0);
                if (expiry.DaysToExpiry > 14)
                {
                    days.Insert(1, 14);
                }
            }

            return StrategyScenarioCalculator
                .Evaluate(strategy, costs, spot, context.TradingDate, ScenarioMoves, days, rate, _ => hv ?? 0)
                .Select(node => new OptionHedgeScenarioNode(
                    (decimal)node.Move,
                    node.DayOffset,
                    Math.Round((decimal)node.ProfitLoss, 0),
                    Math.Round(q * (node.UnderlyingPrice - spot), 0),
                    node.IsModelValue))
                .ToList();
        }
    }
}
