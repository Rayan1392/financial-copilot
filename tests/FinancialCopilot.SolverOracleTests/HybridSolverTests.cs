using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using FinancialCopilot.HedgeSolver;
using FinancialCopilot.HedgeSolver.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FinancialCopilot.SolverOracleTests;

/// <summary>
/// OQ-412: the separate solver service. On chains too large for exhaustive search, the hybrid with CP-SAT forced returns
/// the same hedge as the custom solver whenever the custom solver finishes (values and the B.4.7 tie choice); the wire
/// contract round-trips a plan exactly and refuses a plan that does not match the input; the HTTP endpoint answers.
/// </summary>
public sealed class HybridSolverTests
{
    private static readonly OptionTradingCosts Costs = new(0.001m, 0.0005m, 0.005m);
    private static readonly HedgeScale Scale = HedgeScale.For(Costs);
    private static readonly long[] Sizes = [1_000, 1_100, 1_250, 1_500, 2_000];

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void ForcedCpSat_ReturnsTheCustomSolversTieWinner(int salt, bool mixedSizes)
    {
        var custom = new BranchAndBoundHedgeSolver();
        var hybrid = new CpSatHedgeSolver(new CpSatSettings { ProblemTimeLimitMilliseconds = 60_000, ForceCpSat = true });
        var compared = 0;
        for (var i = 0; i < 60; i++)
        {
            var random = new Random((salt * 7_919) + i);
            var (items, q) = RandomChain(random, mixedSizes);
            var budget = new SearchBudget(10_000_000, 2_000_000, TimeSpan.FromMinutes(5), TimeProvider.System);
            var p1 = custom.MaximizeProtection(items, q, budget.StartProblem());
            compared += Same(p1, hybrid.MaximizeProtection(items, q, budget.StartProblem()), $"case {i} P1");
            if (p1.Solution is not { IsEmpty: false } best)
            {
                continue;
            }

            var target = (Int128)(random.NextDouble() * (double)best.Benefit) + 1;
            compared += Same(custom.MinimizeCost(items, q, target, p1, budget.StartProblem()), hybrid.MinimizeCost(items, q, target, p1, budget.StartProblem()), $"case {i} P2");
            var limit = (Int128)(random.NextDouble() * (double)best.Cost);
            compared += Same(
                custom.MaximizeProtectionWithinCost(items, q, limit, null, budget.StartProblem()),
                hybrid.MaximizeProtectionWithinCost(items, q, limit, null, budget.StartProblem()),
                $"case {i} P3");
        }

        Assert.True(compared > 60, $"only {compared} problems were compared");
    }

    [Fact]
    public void TheHybrid_FinishesWhatTheCustomSolverCannotWithinItsNodeCap()
    {
        var hybrid = new CpSatHedgeSolver(new CpSatSettings { ProblemTimeLimitMilliseconds = 10_000 });
        var random = new Random(42);
        var (items, q) = RandomChain(random, mixedSizes: true, puts: 60);
        var budget = new SearchBudget(1_000_000, 1, TimeSpan.FromMinutes(1), TimeProvider.System);

        var p1 = hybrid.MaximizeProtection(items, q, budget.StartProblem());
        var p2 = hybrid.MinimizeCost(items, q, p1.Solution!.Benefit * 3 / 4, p1, budget.StartProblem());

        Assert.Equal(HedgeSolveStatus.Optimal, p1.Status);
        Assert.Equal(HedgeSolveStatus.Optimal, p2.Status);
        Assert.True(hybrid.CpSatSolves >= 1);
    }

    [Fact]
    public void ThePlan_RoundTripsOverTheWireExactly()
    {
        var input = Input(new Random(5));
        var plan = input.Plan(new BranchAndBoundHedgeSolver(), new SearchBudget(1_000_000, 100_000, TimeSpan.FromMinutes(1), TimeProvider.System));

        var request = JsonSerializer.Deserialize<HedgePlanRequestDto>(
            JsonSerializer.Serialize(HedgePlanWireMapper.ToWire(input, 2_000), HedgePlanWire.JsonOptions), HedgePlanWire.JsonOptions)!;
        var again = HedgePlanWireMapper.FromWire(request);
        var response = JsonSerializer.Deserialize<HedgePlanResponseDto>(
            JsonSerializer.Serialize(HedgePlanWireMapper.ToWire(plan), HedgePlanWire.JsonOptions), HedgePlanWire.JsonOptions)!;
        var rebuilt = HedgePlanWireMapper.FromWire(response, again);

        Assert.Equal(plan.Expiries.Count, rebuilt.Expiries.Count);
        Assert.Equal(plan.OpenExpiry, rebuilt.OpenExpiry);
        Assert.Equal(plan.Emptiness, rebuilt.Emptiness);
        for (var e = 0; e < plan.Expiries.Count; e++)
        {
            var (left, right) = (plan.Expiries[e], rebuilt.Expiries[e]);
            Assert.Equal(left.MaximumProtection.Status, right.MaximumProtection.Status);
            Assert.Equal(left.MaximumProtection.Solution!.Contracts, right.MaximumProtection.Solution!.Contracts);
            Assert.Equal(left.MaximumProtection.Bound, right.MaximumProtection.Bound);
            Assert.Equal(left.ZeroLoss.Select(z => (z.Baseline, z.Result.Status, z.Result.Solution?.Cost)), right.ZeroLoss.Select(z => (z.Baseline, z.Result.Status, z.Result.Solution?.Cost)));
            Assert.Equal(left.Frontier.Select(p => (p.SamplePercent, p.Certified, p.Hedge.Cost, p.Hedge.Benefit)), right.Frontier.Select(p => (p.SamplePercent, p.Certified, p.Hedge.Cost, p.Hedge.Benefit)));
            Assert.Equal(left.BudgetResult?.Solution?.Contracts, right.BudgetResult?.Solution?.Contracts);
            Assert.Equal(left.LossLimitResult?.Solution?.Contracts, right.LossLimitResult?.Solution?.Contracts);
        }
    }

    [Fact]
    public void APlanForOtherItemsOrBreakingCapacity_IsRefused()
    {
        var input = Input(new Random(6));
        var plan = input.Plan(new BranchAndBoundHedgeSolver(), new SearchBudget(1_000_000, 100_000, TimeSpan.FromMinutes(1), TimeProvider.System));
        var wire = HedgePlanWireMapper.ToWire(plan);

        var otherItems = wire with { Expiries = [wire.Expiries[0] with { ItemsFingerprint = "00" }, .. wire.Expiries.Skip(1)] };
        Assert.Throws<HedgePlanWireException>(() => HedgePlanWireMapper.FromWire(otherItems, input));

        var first = wire.Expiries[0];
        var overfull = first.MaximumProtection.Contracts!.Select((n, i) => i == 0 ? n + input.Request.HoldingShares : n).ToList();
        var breaking = wire with { Expiries = [first with { MaximumProtection = first.MaximumProtection with { Contracts = overfull } }, .. wire.Expiries.Skip(1)] };
        Assert.Throws<HedgePlanWireException>(() => HedgePlanWireMapper.FromWire(breaking, input));

        var otherVersion = wire with { Version = 99 };
        Assert.Throws<HedgePlanWireException>(() => HedgePlanWireMapper.FromWire(otherVersion, input));
    }

    [Fact]
    public async Task TheEndpoint_PlansAndRefusesBadBodies()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var input = Input(new Random(7));

        using var health = await client.GetAsync(new Uri(HedgePlanWire.HealthPath, UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        using var planned = await client.PostAsJsonAsync(HedgePlanWire.PlanPath, HedgePlanWireMapper.ToWire(input, 2_000), HedgePlanWire.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, planned.StatusCode);
        var dto = await planned.Content.ReadFromJsonAsync<HedgePlanResponseDto>(HedgePlanWire.JsonOptions);
        var plan = HedgePlanWireMapper.FromWire(dto!, input);
        Assert.Contains(plan.Expiries, expiry => expiry.HasHedge);

        using var garbage = await client.PostAsync(new Uri(HedgePlanWire.PlanPath, UriKind.Relative), new StringContent("{not json", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, garbage.StatusCode);

        var invalid = HedgePlanWireMapper.ToWire(input, 2_000) with { HoldingShares = -1 };
        using var refused = await client.PostAsJsonAsync(HedgePlanWire.PlanPath, invalid, HedgePlanWire.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    private static int Same(HedgeSolveResult custom, HedgeSolveResult hybrid, string where)
    {
        if (custom.Status != HedgeSolveStatus.Optimal)
        {
            return 0;
        }

        Assert.True(hybrid.Status == HedgeSolveStatus.Optimal, $"{where}: hybrid {hybrid.Status}");
        Assert.True(custom.Solution!.Contracts.SequenceEqual(hybrid.Solution!.Contracts), $"{where}: another tie choice");
        return 1;
    }

    private static (IReadOnlyList<HedgeItem> Items, long Q) RandomChain(Random random, bool mixedSizes, int? puts = null)
    {
        var spot = random.Next(800, 3_000);
        var quotes = Quotes(random, spot, puts ?? random.Next(1, 31), mixedSizes);
        var q = (random.NextInt64(1, 400) * 1_000) + random.NextInt64(0, 1_000);
        return (HedgeItemSet.Create(Scale, quotes).Items, q);
    }

    private static List<HedgePutQuote> Quotes(Random random, int spot, int puts, bool mixedSizes)
    {
        var quotes = new List<HedgePutQuote>();
        for (var p = 0; p < puts; p++)
        {
            var strike = (long)(spot * (0.7 + (random.NextDouble() * 0.5)));
            var size = mixedSizes ? Sizes[random.Next(Sizes.Length)] : 1_000;
            var ask = Math.Max(strike - spot, 0) + random.Next(1, Math.Max(2, (int)(spot * 0.08)));
            var levels = new List<HedgeAskLevel>();
            for (var l = random.Next(1, 5); l > 0; l--)
            {
                levels.Add(new HedgeAskLevel(ask, random.NextInt64(1, 60)));
                ask += random.Next(1, 15);
            }

            quotes.Add(new HedgePutQuote($"P{p:D2}", strike, size, levels));
        }

        return quotes;
    }

    private static HedgePlanningInput Input(Random random)
    {
        var spot = random.Next(1_000, 3_000);
        var expiries = Enumerable.Range(0, 3)
            .Select(e => new HedgeExpiryQuotes(new DateOnly(2027, 1 + (e * 2), 20), 10 + (e * 40), Quotes(random, spot, 8, mixedSizes: false)))
            .ToList();
        var request = new HedgeRequest(150_000, spot, spot + 200, 20_000_000, HedgeLossLimit.Percent(12.5m, HedgeBaseline.Entry));
        return new HedgePlanningInput(request, Costs, expiries, 500);
    }
}
