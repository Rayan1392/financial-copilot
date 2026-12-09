namespace FinancialCopilot.Application.AI.SemanticIntent;

/// <summary>Feature 196: how the Semantic Intent Layer takes part in a turn.</summary>
public enum SemanticIntentMode
{
    /// <summary>Today's behavior; the layer does nothing.</summary>
    Off,

    /// <summary>The layer reads the question after the answer is decided and only records what it understood.</summary>
    Shadow,

    /// <summary>The layer decides for the canary cohort only.</summary>
    Canary,

    /// <summary>The layer decides for every user.</summary>
    Primary
}

/// <summary>
/// Feature 196 switches and limits (section <c>SemanticIntent</c>). Every threshold is here so it can be changed
/// without a release (Gate B condition C9).
/// </summary>
public sealed class SemanticIntentOptions
{
    public const string SectionName = "SemanticIntent";

    public SemanticIntentMode Mode { get; set; } = SemanticIntentMode.Off;

    /// <summary>Model of the extraction call; empty uses the route's default model (the interpretation model).</summary>
    public string? ModelKey { get; set; }

    public int TimeoutMilliseconds { get; set; } = 6000;

    public int MaxOutputTokens { get; set; } = 1200;

    /// <summary>Sent to providers that support it; empty sends none.</summary>
    public string? ReasoningEffort { get; set; } = "low";

    /// <summary>
    /// The longest text (characters) one extraction call reads; a longer message is read in order-preserving chunks.
    /// This is a model input budget, never a limit on what the user may ask.
    /// </summary>
    public int ModelInputBudgetCharacters { get; set; } = 4000;

    /// <summary>Most extraction calls one turn may make (first call, overflow passes and chunks together).</summary>
    public int MaxCallsPerTurn { get; set; } = 3;

    /// <summary>Most intents one schema response may carry (a JSON size guard; overflow is flagged, never dropped).</summary>
    public int MaxIntentsPerResponse { get; set; } = 8;

    /// <summary>Most tool steps one answer executes; the rest are listed with their parameters.</summary>
    public int ExecutionLimit { get; set; } = 3;

    public int CircuitFailureThreshold { get; set; } = 5;

    public int CircuitWindowSeconds { get; set; } = 120;

    public int CircuitOpenSeconds { get; set; } = 300;

    /// <summary>Percent of users (0–100) the layer decides for in <see cref="SemanticIntentMode.Canary"/>.</summary>
    public int CanaryPercent { get; set; }

    /// <summary>Shadow work waiting at once; when full, new shadow work is dropped and counted.</summary>
    public int ShadowQueueCapacity { get; set; } = 64;

    /// <summary>Turn-log records waiting to be stored at once (task 10.1); when full, new records are dropped and counted.</summary>
    public int TurnLogQueueCapacity { get; set; } = 2000;

    /// <summary>Days the turn log behind the admin tab is kept (task 10.1).</summary>
    public int TurnLogRetentionDays { get; set; } = 90;

    /// <summary>Model confidence under which the answer is conditional and asks one question (never the bare table).</summary>
    public decimal LowConfidence { get; set; } = 0.5m;

    public bool IsValid(out string? error)
    {
        error = TimeoutMilliseconds is < 500 or > 15000 ? "TimeoutMilliseconds must be 500-15000."
            : MaxOutputTokens is < 200 or > 4000 ? "MaxOutputTokens must be 200-4000."
            : ModelInputBudgetCharacters is < 500 or > 20000 ? "ModelInputBudgetCharacters must be 500-20000."
            : MaxCallsPerTurn is < 1 or > 6 ? "MaxCallsPerTurn must be 1-6."
            : TurnLogQueueCapacity is < 10 or > 100000 ? "TurnLogQueueCapacity must be 10-100000."
            : TurnLogRetentionDays is < 1 or > 365 ? "TurnLogRetentionDays must be 1-365."
            : MaxIntentsPerResponse is < 1 or > 16 ? "MaxIntentsPerResponse must be 1-16."
            : ExecutionLimit is < 1 or > 6 ? "ExecutionLimit must be 1-6."
            : CircuitFailureThreshold is < 1 or > 100 ? "CircuitFailureThreshold must be 1-100."
            : CircuitWindowSeconds is < 10 or > 3600 ? "CircuitWindowSeconds must be 10-3600."
            : CircuitOpenSeconds is < 10 or > 3600 ? "CircuitOpenSeconds must be 10-3600."
            : CanaryPercent is < 0 or > 100 ? "CanaryPercent must be 0-100."
            : ShadowQueueCapacity is < 1 or > 10000 ? "ShadowQueueCapacity must be 1-10000."
            : LowConfidence is < 0 or > 1 ? "LowConfidence must be 0-1."
            : null;
        return error is null;
    }
}
