using System;
using System.Collections.Generic;
using System.Linq;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Domain.Financial.Options.Selection;

/// <summary>What the user wants from the options (design §8.1).</summary>
public enum SelectionGoal
{
    TradeProfit,
    AcquireUnderlying
}

/// <summary>One ask level of the book: price per share and contracts offered.</summary>
public sealed record BookLevel(decimal Price, long Contracts)
{
    public BookLevel Validated() =>
        Price > 0 && Contracts > 0 ? this : throw new ArgumentOutOfRangeException(nameof(Price), "A book level needs a positive price and size.");
}

/// <summary>
/// Gate condition C8: the money limits the user stated, checked together on every sizing path. Capital is never used
/// as an allocation (OQ-449 rev 2).
/// </summary>
public sealed record SpendingLimits(decimal? Capital, decimal? Allocation, decimal? MaxLoss)
{
    public static SpendingLimits None { get; } = new(null, null, null);

    public bool IsEmpty => Capital is null && Allocation is null && MaxLoss is null;

    public SpendingLimits Validated()
    {
        if (Capital is <= 0 || Allocation is <= 0 || MaxLoss is <= 0)
            throw new ArgumentOutOfRangeException(nameof(Capital), "Money limits must be positive.");
        return this;
    }
}

/// <summary>Which limit stopped the fill.</summary>
public enum FillStop
{
    Allocation,
    Capital,
    MaxLoss,
    BookDepth,
    PositionLimit,
    HoldingShares,
    SharesTarget
}

/// <summary>The contracts a limit allows, walking the ask levels from the cheapest.</summary>
/// <param name="ExerciseCash">Cash a call holder pays to exercise all bought contracts (acquisition path; 0 otherwise).</param>
public sealed record BudgetFillResult(
    long Contracts,
    decimal PremiumCost,
    decimal AveragePrice,
    decimal ExerciseCash,
    decimal Remaining,
    FillStop Stop);

/// <summary>
/// Task 5.5: the largest number of contracts that every present limit allows at the book's prices. Both costs grow
/// with each contract and the ask levels are walked cheapest first, so the greedy walk is exact.
/// <list type="bullet">
/// <item>trade_profit: premium cost ≤ min(allocation, capital, max loss).</item>
/// <item>acquire_underlying: premium cost + exercise cash ≤ min(allocation, capital) and premium cost ≤ max loss (an
/// unexercised option loses its premium). A put delivers shares: contracts × size ≤ shares held.</item>
/// </list>
/// </summary>
public static class BudgetFill
{
    public static BudgetFillResult Fill(
        OptionRight right,
        decimal strike,
        int contractSize,
        IReadOnlyList<BookLevel> asks,
        OptionTradingCosts costs,
        SelectionGoal goal,
        SpendingLimits limits,
        long? positionLimit = null,
        long? sharesHeld = null,
        long? sharesToAcquire = null)
    {
        if (contractSize <= 0) throw new ArgumentOutOfRangeException(nameof(contractSize));
        limits.Validated();
        var levels = asks.Select(level => level.Validated()).OrderBy(level => level.Price).ToArray();

        // The cash limit both paths spend from, and the limit that binds when it is reached.
        var cashLimits = new List<(decimal Amount, FillStop Stop)>();
        if (limits.Allocation is { } allocation) cashLimits.Add((allocation, FillStop.Allocation));
        if (limits.Capital is { } capital) cashLimits.Add((capital, FillStop.Capital));
        if (goal == SelectionGoal.TradeProfit && limits.MaxLoss is { } loss) cashLimits.Add((loss, FillStop.MaxLoss));
        if (cashLimits.Count == 0)
            throw new InvalidOperationException("Sizing needs at least one money limit.");
        var cash = cashLimits.OrderBy(limit => limit.Amount).ThenBy(limit => limit.Stop).First();
        var premiumCap = goal == SelectionGoal.AcquireUnderlying ? limits.MaxLoss : null;

        long maxContracts = long.MaxValue;
        var countStop = FillStop.BookDepth;
        if (positionLimit is { } position)
        {
            if (position < 0) throw new ArgumentOutOfRangeException(nameof(positionLimit));
            maxContracts = position;
            countStop = FillStop.PositionLimit;
        }

        if (goal == SelectionGoal.AcquireUnderlying && right == OptionRight.Put)
        {
            if (sharesHeld is not { } held || held < 0) throw new ArgumentException("A put acquisition needs the shares held.", nameof(sharesHeld));
            var deliverable = held / contractSize;
            if (deliverable < maxContracts)
            {
                maxContracts = deliverable;
                countStop = FillStop.HoldingShares;
            }
        }

        // BUG-140 (OQ-463): «۵۰۰ هزار سهم بخرم» — never more contracts than the shares asked need (rounded up).
        if (goal == SelectionGoal.AcquireUnderlying && right == OptionRight.Call && sharesToAcquire is { } wanted)
        {
            if (wanted <= 0) throw new ArgumentOutOfRangeException(nameof(sharesToAcquire));
            var needed = (wanted + contractSize - 1) / contractSize;
            if (needed < maxContracts)
            {
                maxContracts = needed;
                countStop = FillStop.SharesTarget;
            }
        }

        var exercisePerContract = goal == SelectionGoal.AcquireUnderlying
            ? SelectionFormulas.ExerciseCash(right, strike, contractSize, 1, costs)
            : 0m;
        long contracts = 0;
        decimal premium = 0;
        FillStop? stop = null;
        foreach (var level in levels)
        {
            var premiumPerContract = SelectionFormulas.PremiumPaid(level.Price, costs) * contractSize;
            var perContract = premiumPerContract + exercisePerContract;
            var byCash = (long)Math.Floor((cash.Amount - premium - contracts * exercisePerContract) / perContract);
            var byPremium = premiumCap is { } cap ? (long)Math.Floor((cap - premium) / premiumPerContract) : long.MaxValue;
            var take = Math.Min(Math.Min(level.Contracts, maxContracts - contracts), Math.Max(0, Math.Min(byCash, byPremium)));
            contracts += take;
            premium += take * premiumPerContract;
            if (take < level.Contracts)
            {
                stop = contracts == maxContracts ? countStop
                    : byPremium < byCash ? FillStop.MaxLoss
                    : cash.Stop;
                break;
            }
        }

        stop ??= contracts == maxContracts ? countStop : FillStop.BookDepth;
        var exerciseCash = contracts * exercisePerContract;
        var spendable = premiumCap is { } premiumLimit && goal == SelectionGoal.AcquireUnderlying
            ? Math.Min(cash.Amount - premium - exerciseCash, premiumLimit - premium)
            : cash.Amount - premium - exerciseCash;
        var average = contracts == 0 ? 0m : premium / (contracts * contractSize * (1 + costs.TradeRate));
        return new BudgetFillResult(contracts, premium, average, exerciseCash, spendable, stop.Value);
    }
}
