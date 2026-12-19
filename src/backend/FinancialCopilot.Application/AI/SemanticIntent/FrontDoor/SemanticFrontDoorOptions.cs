namespace FinancialCopilot.Application.AI.SemanticIntent.FrontDoor;

/// <summary>
/// Feature 217 phase 0 settings (section <c>SemanticFrontDoor</c>). The reader is reachable only from the admin eval
/// endpoint, which is off by default (OQ-643). Limits protect production chat (review R11/R12, safeguard S5).
/// </summary>
public sealed class SemanticFrontDoorOptions
{
    public const string SectionName = "SemanticFrontDoor";

    /// <summary>Turns the admin eval endpoint on. Off by default; the owner turns it on only for a run.</summary>
    public bool EvalEnabled { get; set; }

    /// <summary>Model of the reading call; empty uses the route's default model.</summary>
    public string? ModelKey { get; set; }

    public string? ReasoningEffort { get; set; } = "low";

    public int MaxOutputTokens { get; set; } = 1200;

    /// <summary>Time limit of one model call.</summary>
    public int CallTimeoutMilliseconds { get; set; } = 8000;

    /// <summary>Time limit of one whole reading: first call, repair and validation.</summary>
    public int ReadingTimeoutMilliseconds { get; set; } = 20000;

    /// <summary>Repair calls after a reading with validation errors (0 or 1).</summary>
    public int MaxRepairs { get; set; } = 1;

    /// <summary>Longest question (characters) the reader accepts.</summary>
    public int MaxQuestionCharacters { get; set; } = 4000;

    public int CircuitFailureThreshold { get; set; } = 5;

    public int CircuitWindowSeconds { get; set; } = 120;

    public int CircuitOpenSeconds { get; set; } = 300;

    /// <summary>Pause between two eval items, so the run never competes with chat traffic.</summary>
    public int DelayBetweenItemsMilliseconds { get; set; } = 2000;

    public int MaxItemsPerRun { get; set; } = 600;

    /// <summary>Most provider calls (first, repair and fallback calls together) one run may make.</summary>
    public int MaxProviderCallsPerRun { get; set; } = 2500;

    /// <summary>Cost cap of one run in US dollars (OQ-648); every provider call counts.</summary>
    public decimal MaxCostUsdPerRun { get; set; } = 3m;

    public int MaxRunMinutes { get; set; } = 90;

    /// <summary>Prices used when the provider does not report a cost in USD (estimate; conservative defaults).</summary>
    public decimal InputUsdPerMillionTokens { get; set; } = 2m;

    public decimal CachedInputUsdPerMillionTokens { get; set; } = 0.5m;

    public decimal OutputUsdPerMillionTokens { get; set; } = 8m;

    public bool IsValid(out string? error)
    {
        error = MaxOutputTokens is < 100 or > 4000 ? "MaxOutputTokens must be 100-4000."
            : CallTimeoutMilliseconds is < 1000 or > 60000 ? "CallTimeoutMilliseconds must be 1000-60000."
            : ReadingTimeoutMilliseconds < CallTimeoutMilliseconds || ReadingTimeoutMilliseconds > 120000 ? "ReadingTimeoutMilliseconds must be between CallTimeoutMilliseconds and 120000."
            : MaxRepairs is < 0 or > 1 ? "MaxRepairs must be 0 or 1."
            : MaxQuestionCharacters is < 100 or > 20000 ? "MaxQuestionCharacters must be 100-20000."
            : CircuitFailureThreshold < 1 || CircuitWindowSeconds < 1 || CircuitOpenSeconds < 1 ? "Circuit settings must be positive."
            : DelayBetweenItemsMilliseconds is < 0 or > 60000 ? "DelayBetweenItemsMilliseconds must be 0-60000."
            : MaxItemsPerRun is < 1 or > 2000 ? "MaxItemsPerRun must be 1-2000."
            : MaxProviderCallsPerRun is < 1 or > 20000 ? "MaxProviderCallsPerRun must be 1-20000."
            : MaxCostUsdPerRun is <= 0 or > 100 ? "MaxCostUsdPerRun must be above 0 and at most 100."
            : MaxRunMinutes is < 1 or > 600 ? "MaxRunMinutes must be 1-600."
            : InputUsdPerMillionTokens < 0 || CachedInputUsdPerMillionTokens < 0 || OutputUsdPerMillionTokens < 0 ? "Prices must not be negative."
            : null;
        return error is null;
    }

    /// <summary>The circuit settings in the shape of the F196 circuit, for a separate instance (review R11).</summary>
    public SemanticIntentOptions CircuitSettings() => new()
    {
        CircuitFailureThreshold = CircuitFailureThreshold,
        CircuitWindowSeconds = CircuitWindowSeconds,
        CircuitOpenSeconds = CircuitOpenSeconds
    };
}
