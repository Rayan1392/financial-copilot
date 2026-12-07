using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// The solver under test of the goldens and property tests. Here the custom branch and bound; the solver-oracle project
/// links the same test files with its own <c>GoldenSolver</c> that returns the CP-SAT hybrid of the solver service.
/// </summary>
internal static class GoldenSolver
{
    public static IHedgeSolver Create() => new BranchAndBoundHedgeSolver();
}
