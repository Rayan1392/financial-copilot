using FinancialCopilot.Domain.Financial.Options.Hedging;
using FinancialCopilot.HedgeSolver;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// OQ-412: the linked goldens (G1–G11) and property tests run against the solver service's hybrid with CP-SAT forced on
/// every problem, so CP-SAT's values and tie choices must equal the reference exactly.
/// </summary>
internal static class GoldenSolver
{
    public static IHedgeSolver Create() => new CpSatHedgeSolver(new CpSatSettings { ProblemTimeLimitMilliseconds = 60_000, ForceCpSat = true });
}
