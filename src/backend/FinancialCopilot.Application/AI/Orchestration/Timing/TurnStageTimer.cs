using System.Diagnostics;

namespace FinancialCopilot.Application.AI.Orchestration.Timing;

/// <summary>How long one stage of an answer took, in whole milliseconds (admin diagnostics only).</summary>
public sealed record TurnStageTiming(string Stage, int Milliseconds);

/// <summary>Stage names written by the chat turn. Short and stable: the admin log shows them.</summary>
public static class TurnStages
{
    public const string Total = "total";
    public const string BillingReserve = "billing_reserve";
    public const string ReportDiscussion = "report_discussion";
    public const string Gate = "gate";
    public const string Memory = "memory";
    public const string Execute = "execute";
    public const string Results = "results";
    public const string SideEffects = "side_effects";
    public const string Persist = "persist";
    public const string ValuationRead = "valuation_read";
    public const string SnapshotsRead = "snapshots_read";
    public const string NamesRead = "names_read";
    public const string ScreenMatch = "screen_match";
}

/// <summary>
/// Change «first-answer-speed» (owner 2026-12-16): times the stages of one chat turn so the admin log shows where the
/// time of a slow answer goes. One instance per request scope. Repeated stages add up. At most
/// <see cref="MaxStages"/> distinct stages are kept; later new names are dropped. Never throws into the answer.
/// </summary>
public sealed class TurnStageTimer
{
    public const int MaxStages = 24;

    private readonly long _started = Stopwatch.GetTimestamp();
    private readonly object _gate = new();
    private readonly List<string> _order = [];
    private readonly Dictionary<string, double> _elapsed = new(StringComparer.Ordinal);

    /// <summary>Times the stage until the returned scope is disposed.</summary>
    public Scope Measure(string stage) => new(this, stage, Stopwatch.GetTimestamp());

    public void Record(string stage, TimeSpan elapsed)
    {
        if (string.IsNullOrWhiteSpace(stage) || elapsed < TimeSpan.Zero)
            return;
        lock (_gate)
        {
            if (_elapsed.TryGetValue(stage, out var existing))
            {
                _elapsed[stage] = existing + elapsed.TotalMilliseconds;
                return;
            }

            if (_order.Count >= MaxStages)
                return;
            _order.Add(stage);
            _elapsed[stage] = elapsed.TotalMilliseconds;
        }
    }

    /// <summary>
    /// The stages in the order they first finished (a nested stage such as «snapshots_read» inside «screen_match» comes
    /// first and is part of it), followed by the time since the timer started as «total».
    /// </summary>
    public IReadOnlyList<TurnStageTiming> Snapshot()
    {
        var total = Stopwatch.GetElapsedTime(_started).TotalMilliseconds;
        lock (_gate)
        {
            return _order.Select(stage => new TurnStageTiming(stage, Round(_elapsed[stage])))
                .Append(new TurnStageTiming(TurnStages.Total, Round(total)))
                .ToArray();
        }
    }

    /// <summary>One line for the structured log, e.g. «gate=310 execute=2600 total=4200».</summary>
    public static string Describe(IReadOnlyList<TurnStageTiming> timings) =>
        string.Join(' ', timings.Select(timing => $"{timing.Stage}={timing.Milliseconds}"));

    private static int Round(double milliseconds) =>
        (int)Math.Clamp(Math.Round(milliseconds, MidpointRounding.AwayFromZero), 0, int.MaxValue);

    public readonly struct Scope(TurnStageTimer timer, string stage, long started) : IDisposable
    {
        public void Dispose() => timer?.Record(stage, Stopwatch.GetElapsedTime(started));
    }
}
