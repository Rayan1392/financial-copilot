namespace FinancialCopilot.Application.AI.SemanticIntent;

/// <summary>
/// Gate B addition G1: how the money limits the user gave once apply to several steps. <see cref="Alternatives"/>
/// (default): the steps compare options for the same money, each may use the whole allocation. <see cref="Allocation"/>:
/// the user takes the positions together, so the shared capital, allocation and maximum loss are split and consumed once.
/// </summary>
public enum IntentPlanMode
{
    Alternatives,
    Allocation
}

public enum IntentStepStatus
{
    /// <summary>Runs in this answer.</summary>
    Execute,

    /// <summary>Runnable, but over the per-turn execution limit: listed with its parameters and a chip.</summary>
    NotExecutedLimit,

    /// <summary>No tool answers it yet (or its switch is off): announced with its parameters, never dropped.</summary>
    Unsupported,

    /// <summary>A required value is missing (Gate B addition G5): the answer asks for it, the rest is kept.</summary>
    NeedsInput
}

/// <summary>
/// One asked intent as a step. <see cref="Parameters"/> are the understood values as display pairs (kept for the chip and
/// the task state); <see cref="Payload"/> is the pack's request for an executor; <see cref="Credits"/> its price.
/// </summary>
public sealed record IntentPlanStep(
    int Order,
    string IntentType,
    string? CapabilityCode,
    IntentStepStatus Status,
    IReadOnlyDictionary<string, string> Parameters,
    string? Reason = null,
    int Credits = 0,
    IntentStepPayload? Payload = null,
    IReadOnlyList<string>? MissingInputs = null);

/// <summary>
/// The plan of one turn (design §7): every asked intent is a step, in the order asked. Only execution is limited;
/// billing is the most expensive executed step (OQ-455).
/// </summary>
public sealed record IntentPlan(
    string PackCode,
    IReadOnlyList<IntentPlanStep> Steps,
    IntentPlanMode Mode,
    int ExecutionLimit,
    IReadOnlyList<string> Assumptions,
    IReadOnlyList<IntentDroppedField> Dropped,
    IReadOnlyList<string> UnsupportedParts)
{
    public IReadOnlyList<IntentPlanStep> Executed => Steps.Where(step => step.Status == IntentStepStatus.Execute).ToArray();

    public IReadOnlyList<IntentPlanStep> NotExecuted => Steps.Where(step => step.Status != IntentStepStatus.Execute).ToArray();

    public IntentPlanStep? PrimaryStep => Steps.FirstOrDefault();

    public int BillingCredits => Executed.Select(step => step.Credits).DefaultIfEmpty(0).Max();

    /// <summary>
    /// Keeps every candidate step; the first <paramref name="executionLimit"/> runnable steps run, the rest are marked
    /// <see cref="IntentStepStatus.NotExecutedLimit"/>. Orders are renumbered from 1.
    /// </summary>
    public static IntentPlan Create(
        string packCode,
        IEnumerable<IntentPlanStep> candidates,
        IntentPlanMode mode,
        int executionLimit,
        IReadOnlyList<string>? assumptions = null,
        IReadOnlyList<IntentDroppedField>? dropped = null,
        IReadOnlyList<string>? unsupportedParts = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(executionLimit, 1);
        var steps = new List<IntentPlanStep>();
        var executed = 0;
        foreach (var candidate in candidates)
        {
            var step = candidate with { Order = steps.Count + 1 };
            if (step.Status == IntentStepStatus.Execute)
            {
                if (executed < executionLimit)
                    executed++;
                else
                    step = step with { Status = IntentStepStatus.NotExecutedLimit, Reason = "execution_limit" };
            }

            steps.Add(step);
        }

        return new IntentPlan(packCode, steps, mode, executionLimit, assumptions ?? [], dropped ?? [], unsupportedParts ?? []);
    }
}
