using FinancialCopilot.Domain.Financial.Options.Hedging;
using FinancialCopilot.HedgeSolver;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// OQ-412: the linked goldens (G1–G11) and property tests run against the solver service's hybrid with CP-SAT forced on
/// every problem, so CP-SAT's values and tie choices must equal the reference exactly.
/// </summary>
internal static class GoldenSolver
{
    /// <summary>Fewer random cases than the unit tests (2,000): every problem here also runs CP-SAT and its tie rounds.</summary>
    public const int PropertyCases = 150;

    public static bool StopsAtTheNodeLimit => false;

    public static IHedgeSolver Create() => new CpSatHedgeSolver(new CpSatSettings { ProblemTimeLimitMilliseconds = 60_000, ForceCpSat = true });
}
