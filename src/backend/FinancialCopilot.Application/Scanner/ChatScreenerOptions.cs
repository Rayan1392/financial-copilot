using FinancialCopilot.Domain.Financial.MarketFilters;

namespace FinancialCopilot.Application.Scanner;

/// <summary>
/// Feature 204 phase 4: Market Filter Expressions in the chat screener (OQ-551). Off by default; with the switch off the
/// scanner parser's prompt, schema and plans are exactly as before (AC-1).
/// </summary>
public sealed class ChatScreenerOptions
{
    public const string SectionName = "ChatScreener";

    /// <summary>Lets the scanner parser propose one Market Filter Expression beside its metric conditions.</summary>
    public bool ExpressionsEnabled { get; set; }

    /// <summary>Extra model calls to correct an expression that fails validation (0–2). After them, a clarification.</summary>
    public int RepairAttempts { get; set; } = 1;

    /// <summary>Most live model calls one evaluation run may make (slice C).</summary>
    public int LiveEvalLimit { get; set; } = 40;

    public bool IsValid => RepairAttempts is >= 0 and <= 2 && LiveEvalLimit is > 0 and <= 200;

    /// <summary>
    /// Part of the plan cache key: a plan parsed with expressions on, or under another expression language version,
    /// is never reused for a parse under different settings. The readings version changes with the prompt's fixed readings
    /// (BUG-167), so a plan parsed before them is not reused.
    /// </summary>
    public string PlanCacheTag => ExpressionsEnabled ? $"expr-v{FilterLanguage.Version}-r{ReadingsVersion}" : "base";

    /// <summary>Version of <see cref="MarketExpressionReadings"/> in the parser prompt.</summary>
    public const int ReadingsVersion = 1;
}
