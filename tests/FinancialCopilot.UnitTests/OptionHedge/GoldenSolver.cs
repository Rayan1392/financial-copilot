using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// The solver under test of the goldens and property tests. Here the custom branch and bound; the solver-oracle project
/// links the same test files with its own <c>GoldenSolver</c> that returns the CP-SAT hybrid of the solver service.
/// </summary>
internal static class GoldenSolver
{
    /// <summary>Random cases per property.</summary>
    public const int PropertyCases = 2_000;

    /// <summary>True when the solver stops at its node cap (the custom solver); the hybrid continues with CP-SAT.</summary>
    public static bool StopsAtTheNodeLimit => true;

    public static IHedgeSolver Create() => new BranchAndBoundHedgeSolver();
}
