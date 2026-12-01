namespace FinancialCopilot.Worker;

/// <summary>What became of one dataset sync the worker asked for.</summary>
internal enum DatasetOutcome
{
    /// <summary>The sync has no credentials or is switched off; the provider was not called.</summary>
    NotOperational,
    Succeeded,
    Failed
}

/// <summary>
/// The one read of a dataset after the close (BUG-079): when it is due, how often it may still be tried, and whether a day
/// was left without it. One instance per dataset; it knows nothing of the provider. The state is in memory: a restart
/// inside the window repeats the read, which writes the same rows; a restart after the window neither reads nor warns.
/// </summary>
internal sealed class FinalSessionRead(string dataset, TimeOnly from)
{
    /// <summary>Bounds of the configured time: after the session's last read, before the end of the window.</summary>
    public static readonly TimeOnly Earliest = new(12, 31);
    public static readonly TimeOnly Latest = new(12, 59);
    public static readonly TimeOnly Until = new(13, 0);
    public static readonly TimeSpan AttemptInterval = TimeSpan.FromSeconds(60);
    public const int MaximumAttempts = 3;

    private DateOnly _day;
    private DateTimeOffset _nextAttempt;
    private bool _finished;

    public string Dataset => dataset;

    /// <summary>Attempts of the current day.</summary>
    public int Attempts { get; private set; }

    /// <summary>Called on every tick of a trading day; the first call of a day before the window's end opens that day.</summary>
    public bool IsDue(DateOnly day, TimeOnly time, DateTimeOffset now)
    {
        if (time >= Until) return false;
        if (_day != day)
        {
            _day = day;
            _nextAttempt = DateTimeOffset.MinValue;
            _finished = false;
            Attempts = 0;
        }

        return !_finished && Attempts < MaximumAttempts && time >= from && now >= _nextAttempt;
    }

    public void Report(DatasetOutcome outcome, DateTimeOffset now)
    {
        Attempts++;
        _finished = outcome != DatasetOutcome.Failed;
        _nextAttempt = now + AttemptInterval;
    }

    /// <summary>True once on a day that ends without the read: after the last failed attempt or at the window's end.</summary>
    public bool TakeMissed(DateOnly day, TimeOnly time)
    {
        if (_day != day || _finished || (Attempts < MaximumAttempts && time < Until)) return false;
        _finished = true;
        return true;
    }
}
