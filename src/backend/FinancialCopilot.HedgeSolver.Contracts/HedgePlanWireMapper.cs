using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.HedgeSolver.Contracts;

/// <summary>The wire data does not describe a valid plan for the input (version, items, counts or constraints).</summary>
public sealed class HedgePlanWireException(string message) : Exception(message);

/// <summary>
/// Maps the planning input and the plan to and from the wire. Both sides build the items from the same quotes with the
/// same Domain code; the response carries a fingerprint of each expiry's items, and every hedge is rebuilt from its
/// counts and checked against the capacity and its problem's constraint, so a mismatched or corrupt answer is refused.
/// </summary>
public static class HedgePlanWireMapper
{
    public static HedgePlanRequestDto ToWire(HedgePlanningInput input, int timeMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(input);
        var request = input.Request;
        return new HedgePlanRequestDto(
            HedgePlanWire.Version,
            request.HoldingShares,
            request.CurrentPriceRial,
            request.EntryPriceRial,
            request.BudgetRial,
            request.LossLimit is { } limit ? new HedgeLossLimitDto(limit.Baseline.ToString(), limit.BasisPoints, limit.AmountRial) : null,
            new HedgeCostsDto(input.Costs.TradeRate, input.Costs.ExerciseRate, input.Costs.TransferTaxAtExercise),
            input.PositionLimitContracts,
            input.Expiries.Select(expiry => new HedgeExpiryQuotesDto(
                expiry.Expiry,
                expiry.DaysToExpiry,
                expiry.Quotes.Select(quote => new HedgePutQuoteDto(
                    quote.ContractSymbol,
                    quote.StrikeRial,
                    quote.ContractSize,
                    quote.Asks.Select(level => new HedgeAskLevelDto(level.PriceRial, level.Contracts)).ToList())).ToList())).ToList(),
            new HedgeServiceBudgetDto(timeMilliseconds));
    }

    /// <summary>The Domain input of a request; Domain validation errors surface as <see cref="ArgumentException"/>.</summary>
    public static HedgePlanningInput FromWire(HedgePlanRequestDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        if (dto.Version != HedgePlanWire.Version)
        {
            throw new HedgePlanWireException("Unsupported contract version.");
        }

        if (dto.Costs is null || dto.Expiries is null || dto.Budget is null)
        {
            throw new HedgePlanWireException("Costs, expiries and budget are required.");
        }

        HedgeLossLimit? limit = null;
        if (dto.LossLimit is { } wire)
        {
            var baseline = ParseEnum<HedgeBaseline>(wire.Baseline);
            limit = (wire.BasisPoints, wire.AmountRial) switch
            {
                ({ } bp, null) => HedgeLossLimit.Percent(bp / 100m, baseline),
                (null, { } rial) => HedgeLossLimit.Amount(rial, baseline),
                _ => throw new HedgePlanWireException("A loss limit needs exactly one of percent and amount.")
            };
        }

        var request = new HedgeRequest(dto.HoldingShares, dto.CurrentPriceRial, dto.EntryPriceRial, dto.BudgetRial, limit);
        var expiries = dto.Expiries.Select(expiry => new HedgeExpiryQuotes(
            expiry.Expiry,
            expiry.DaysToExpiry,
            (expiry.Quotes ?? []).Select(quote => new HedgePutQuote(
                quote.ContractSymbol,
                quote.StrikeRial,
                quote.ContractSize,
                (quote.Asks ?? []).Select(level => new HedgeAskLevel(level.PriceRial, level.Contracts)).ToList())).ToList())).ToList();
        return new HedgePlanningInput(
            request,
            new OptionTradingCosts(dto.Costs.TradeRate, dto.Costs.ExerciseRate, dto.Costs.TransferTaxAtExercise),
            expiries,
            dto.PositionLimitContracts);
    }

    public static HedgePlanResponseDto ToWire(HedgePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return new HedgePlanResponseDto(
            HedgePlanWire.Version,
            plan.NodesUsed,
            plan.GuardFired,
            plan.Expiries.Select(expiry => new HedgeExpiryPlanDto(
                expiry.Expiry,
                Fingerprint(expiry.Items.Items),
                ToWire(expiry.MaximumProtection),
                expiry.ZeroLoss.Select(zero => new HedgeZeroLossDto(zero.Baseline.ToString(), ToWire(zero.Result))).ToList(),
                expiry.Frontier.Select(point => new HedgeFrontierPointDto(
                    point.SamplePercent,
                    point.IsMaximumProtectionSample,
                    point.Hedge.Contracts.ToList(),
                    point.Certified,
                    Text(point.CostGap),
                    Text(point.BenefitGap))).ToList(),
                expiry.UndeterminedSamples,
                expiry.BudgetResult is { } budget ? ToWire(budget) : null,
                expiry.LossLimitResult is { } loss ? ToWire(loss) : null)).ToList());
    }

    /// <summary>
    /// Rebuilds the plan of <paramref name="input"/> from a response. Throws <see cref="HedgePlanWireException"/> when the
    /// response does not match the input's items or a hedge breaks its constraints.
    /// </summary>
    public static HedgePlan FromWire(HedgePlanResponseDto dto, HedgePlanningInput input)
    {
        ArgumentNullException.ThrowIfNull(dto);
        ArgumentNullException.ThrowIfNull(input);
        if (dto.Version != HedgePlanWire.Version)
        {
            throw new HedgePlanWireException("Unsupported contract version.");
        }

        var (scale, built) = input.Build();
        var ordered = built.OrderBy(expiry => expiry.Expiry).ToList();
        var wireExpiries = dto.Expiries ?? [];
        if (wireExpiries.Count != ordered.Count)
        {
            throw new HedgePlanWireException("The plan has another number of expiries.");
        }

        var request = input.Request;
        var q = request.HoldingShares;
        var plans = new List<ExpiryHedgePlan>(ordered.Count);
        for (var index = 0; index < ordered.Count; index++)
        {
            var expiry = ordered[index];
            var wire = wireExpiries[index];
            var items = expiry.Items.Items;
            if (wire.Expiry != expiry.Expiry || wire.ItemsFingerprint != Fingerprint(items))
            {
                throw new HedgePlanWireException("The plan was built from other items.");
            }

            var maximum = FromWire(wire.MaximumProtection, items, q);
            var zeroLoss = (wire.ZeroLoss ?? []).Select(zero =>
            {
                var baseline = ParseEnum<HedgeBaseline>(zero.Baseline);
                var price = request.PriceOf(baseline) ?? throw new HedgePlanWireException("A zero-loss baseline has no price.");
                var result = FromWire(zero.Result, items, q);
                RequireAtLeast(result, scale.HoldingValue(q, price));
                return new ZeroLossResult(baseline, result);
            }).ToList();
            if (!zeroLoss.Select(zero => zero.Baseline).SequenceEqual(request.Baselines))
            {
                throw new HedgePlanWireException("The zero-loss baselines do not match the request.");
            }

            var frontier = (wire.Frontier ?? []).Select(point => new FrontierPoint(
                point.SamplePercent,
                point.IsMaximumProtectionSample,
                Solution(items, point.Contracts, q),
                point.Certified,
                NonNegative(point.CostGap),
                NonNegative(point.BenefitGap))).ToList();

            HedgeSolveResult? budgetResult = null;
            if (request.BudgetRial is { } budgetRial)
            {
                budgetResult = FromWire(wire.Budget ?? throw new HedgePlanWireException("The budget result is missing."), items, q);
                if (budgetResult.Solution is { } within && within.Cost > scale.FromRial(budgetRial))
                {
                    throw new HedgePlanWireException("The budget hedge costs more than the budget.");
                }
            }

            HedgeSolveResult? lossLimitResult = null;
            if (request.LossLimit is { } limit)
            {
                lossLimitResult = FromWire(wire.LossLimit ?? throw new HedgePlanWireException("The loss-limit result is missing."), items, q);
                var baselineValue = scale.HoldingValue(q, request.PriceOf(limit.Baseline)!.Value);
                var allowed = limit.BasisPoints is { } bp ? baselineValue * bp / 10_000 : scale.FromRial(limit.AmountRial!.Value);
                RequireAtLeast(lossLimitResult, baselineValue - allowed);
            }

            plans.Add(new ExpiryHedgePlan(
                expiry.Expiry, expiry.DaysToExpiry, expiry.Items, maximum, zeroLoss, frontier, Math.Max(wire.UndeterminedSamples, 0), budgetResult, lossLimitResult));
        }

        return new HedgePlan(
            request,
            scale,
            plans,
            ProtectivePutHedgeOptimizer.OpenExpiryOf(ordered),
            ProtectivePutHedgeOptimizer.EmptinessOf(request, ordered),
            Math.Max(dto.NodesUsed, 0),
            dto.GuardFired);
    }

    /// <summary>A stable digest of the items (symbol, level, ask, size, depth, net floor) in their fixed order.</summary>
    public static string Fingerprint(IReadOnlyList<HedgeItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var text = new StringBuilder();
        foreach (var item in items)
        {
            text.Append(item.ContractSymbol).Append('|')
                .Append(item.Level.ToString(CultureInfo.InvariantCulture)).Append('|')
                .Append(item.AskRial.ToString(CultureInfo.InvariantCulture)).Append('|')
                .Append(item.Size.ToString(CultureInfo.InvariantCulture)).Append('|')
                .Append(item.Depth.ToString(CultureInfo.InvariantCulture)).Append('|')
                .Append(item.NetFloorPerShare.ToString(CultureInfo.InvariantCulture)).Append(';');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static HedgeSolveDto ToWire(HedgeSolveResult result) => new(
        result.Status.ToString(),
        result.Solution?.Contracts.ToList(),
        Text(result.Gap),
        result.Bound is { } bound ? Text(bound) : null,
        result.Nodes);

    private static HedgeSolveResult FromWire(HedgeSolveDto dto, IReadOnlyList<HedgeItem> items, long capacity)
    {
        if (dto is null)
        {
            throw new HedgePlanWireException("A result is missing.");
        }

        var status = ParseEnum<HedgeSolveStatus>(dto.Status);
        var solution = dto.Contracts is { } counts ? Solution(items, counts, capacity) : null;
        if (status is HedgeSolveStatus.Optimal or HedgeSolveStatus.WithinGap && solution is null)
        {
            throw new HedgePlanWireException("A result with a figure has no hedge.");
        }

        if (status == HedgeSolveStatus.Infeasible && solution is not null)
        {
            throw new HedgePlanWireException("An infeasible result carries a hedge.");
        }

        var bound = dto.Bound is { } text ? Parse(text) : (Int128?)null;
        return new HedgeSolveResult(status, solution, NonNegative(dto.Gap), bound, Math.Max(dto.Nodes, 0));
    }

    private static HedgeSolution Solution(IReadOnlyList<HedgeItem> items, IReadOnlyList<long>? counts, long capacity)
    {
        if (counts is null || counts.Count != items.Count)
        {
            throw new HedgePlanWireException("A hedge has another number of counts than items.");
        }

        HedgeSolution solution;
        try
        {
            solution = HedgeSolution.From(items, counts);
        }
        catch (Exception exception) when (exception is ArgumentException or OverflowException)
        {
            throw new HedgePlanWireException("A hedge is outside the items' depths.");
        }

        if (solution.CoveredShares > capacity)
        {
            throw new HedgePlanWireException("A hedge covers more shares than the holding.");
        }

        return solution;
    }

    private static void RequireAtLeast(HedgeSolveResult result, Int128 target)
    {
        if (result.Solution is { } solution && target > 0 && solution.Benefit < target)
        {
            throw new HedgePlanWireException("A hedge does not reach its target.");
        }
    }

    private static TEnum ParseEnum<TEnum>(string? text)
        where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(text, ignoreCase: false, out var value) && Enum.IsDefined(value)
            ? value
            : throw new HedgePlanWireException("An unknown name.");

    private static string Text(Int128 value) => value.ToString(CultureInfo.InvariantCulture);

    private static Int128 Parse(string? text) =>
        Int128.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new HedgePlanWireException("A number is not an integer.");

    private static Int128 NonNegative(string? text)
    {
        var value = Parse(text);
        return value >= 0 ? value : throw new HedgePlanWireException("A gap is negative.");
    }
}
