using System;
using System.Collections.Generic;
using System.Linq;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Domain.Financial.Options.Selection;

/// <summary>The shares held after exercise, valued at one underlying price at expiry.</summary>
/// <param name="ValueChange">Shares × price − cash invested (premium + exercise cash); before any later selling costs.</param>
public sealed record PostExercisePoint(decimal Move, decimal Price, decimal ValueChange);

/// <summary>
/// Gate B addition G2: for a call bought to acquire the share, the investment risk after physical exercise, kept apart
/// from the option's own max loss (the premium). Once exercised, the holder owns <see cref="Shares"/> shares bought at
/// <see cref="EffectivePrice"/>, so the whole cash invested is exposed to the share price.
/// </summary>
/// <param name="Shares">Contracts × contract size.</param>
/// <param name="CashInvested">Premium cost (with trade fee) + exercise cash (with exercise fee).</param>
/// <param name="EffectivePrice">Cash invested ÷ shares.</param>
/// <param name="Grid">Value change at the statistical grid moves.</param>
/// <param name="UserScenario">Value change at the user's stated move or target, if any.</param>
public sealed record PostExerciseRisk(
    long Shares,
    decimal CashInvested,
    decimal EffectivePrice,
    IReadOnlyList<PostExercisePoint> Grid,
    PostExercisePoint? UserScenario)
{
    /// <summary>The investment's worst case after exercise: the whole cash invested (share price falls to zero).</summary>
    public decimal MaximumLoss => CashInvested;

    /// <summary>
    /// The risk after exercising every bought contract; null unless the fill is a call acquisition with at least one
    /// contract (a put acquisition delivers shares, so nothing is held afterwards).
    /// </summary>
    public static PostExerciseRisk? For(
        OptionRight right,
        int contractSize,
        BudgetFillResult fill,
        decimal spot,
        IEnumerable<decimal> gridMoves,
        decimal? scenarioPrice)
    {
        ArgumentNullException.ThrowIfNull(fill);
        ArgumentNullException.ThrowIfNull(gridMoves);
        if (right != OptionRight.Call || fill.Contracts <= 0 || fill.ExerciseCash <= 0) return null;
        if (contractSize <= 0) throw new ArgumentOutOfRangeException(nameof(contractSize));
        if (spot <= 0) throw new ArgumentOutOfRangeException(nameof(spot), "The underlying price must be positive.");

        var shares = checked(fill.Contracts * contractSize);
        var invested = fill.PremiumCost + fill.ExerciseCash;
        PostExercisePoint At(decimal move, decimal price) => new(move, price, shares * price - invested);
        var grid = gridMoves.Select(move => At(move, spot * (1 + move))).ToArray();
        var user = scenarioPrice is { } target && target >= 0 ? At(target / spot - 1, target) : null;
        return new PostExerciseRisk(shares, invested, invested / shares, grid, user);
    }
}
