namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>
/// Feature 199 phase 0 (B2) historical backfill settings, section <c>TechnicalBackfill</c>. Nothing runs until an
/// administrator starts a run; <see cref="Enabled"/> only lets the worker pick runs up.
/// </summary>
public sealed class TechnicalBackfillOptions
{
    public const string SectionName = "TechnicalBackfill";

    public bool Enabled { get; init; } = true;

    /// <summary>Market flows read per date. The 2026-12-11 probe found flows 0 and 5 empty in every year.</summary>
    public byte[] Flows { get; init; } = [1, 2, 3, 4, 6, 7];

    public bool IncludeIndices { get; init; } = true;

    /// <summary>Pause between two provider calls.</summary>
    public int DelayBetweenCallsMs { get; init; } = 250;

    /// <summary>Dates processed per worker tick before the run row is re-read (cancellation, quiet windows).</summary>
    public int DatesPerSlice { get; init; } = 10;

    /// <summary>How often the worker looks for an active run (seconds).</summary>
    public int TickSeconds { get; init; } = 20;

    /// <summary>Provider calls allowed per run; a run that reaches it stops as Failed and can be restarted from its cursor.</summary>
    public int MaxCallsPerRun { get; init; } = 40_000;

    /// <summary>Discrepancy rows stored per run; further ones are only counted.</summary>
    public int MaxDiscrepanciesPerRun { get; init; } = 5_000;

    /// <summary>Attempts on one date before it is skipped into the failed list.</summary>
    public int MaxAttemptsPerDate { get; init; } = 3;

    /// <summary>Wait after a failed date before the next attempt (minutes).</summary>
    public int RetryAfterMinutes { get; init; } = 10;

    /// <summary>
    /// Tehran windows (Saturday to Wednesday) without provider calls: the session and the live feed's end-of-day reads.
    /// Feature 207: the first window covers the session up to the read after the close, which ends at 13:30 from
    /// 1405/10/08 (13:00 before), plus a margin.
    /// </summary>
    public string[] QuietWindowsTehran { get; init; } = ["08:30-14:00", "16:50-17:40", "19:50-20:40"];

    public bool IsValid =>
        Flows.Length > 0 && Flows.All(flow => flow <= 7) && Flows.Distinct().Count() == Flows.Length &&
        DelayBetweenCallsMs is >= 0 and <= 10_000 && DatesPerSlice is >= 1 and <= 200 && TickSeconds >= 5 &&
        MaxCallsPerRun > 0 && MaxDiscrepanciesPerRun >= 0 && MaxAttemptsPerDate >= 1 && RetryAfterMinutes >= 1;
}
