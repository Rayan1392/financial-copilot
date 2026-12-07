namespace FinancialCopilot.Domain.Financial.Options.Hedging;

/// <summary>
/// The computation budget of one hedge request (design B.4.5): a deterministic node budget shared by every problem of the
/// request, a per-problem cap, and a wall-clock guard read through an injected clock. The guard is checked in item
/// building, multiplier search, bound computation and branching; when it fires, every later problem stops at once and
/// carries an honest status. Determinism holds whenever the guard does not fire.
/// </summary>
public sealed class SearchBudget
{
    private readonly TimeProvider _clock;
    private readonly long _startedAt;
    private readonly TimeSpan _timeLimit;
    private long _remainingNodes;

    public SearchBudget(long requestNodes, long perProblemNodes, TimeSpan timeLimit, TimeProvider clock)
    {
        if (requestNodes <= 0 || perProblemNodes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(requestNodes), "Node budgets must be positive.");
        }

        if (timeLimit <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeLimit), "The time guard must be positive.");
        }

        ArgumentNullException.ThrowIfNull(clock);
        _remainingNodes = requestNodes;
        PerProblemNodes = perProblemNodes;
        _timeLimit = timeLimit;
        _clock = clock;
        _startedAt = clock.GetTimestamp();
    }

    /// <summary>Per-problem cap (`OptionHedge:MaxSearchNodes`).</summary>
    public long PerProblemNodes { get; }

    /// <summary>Nodes left for the request.</summary>
    public long RemainingNodes => _remainingNodes;

    /// <summary>Nodes used so far by the request.</summary>
    public long UsedNodes { get; private set; }

    /// <summary>True once the wall-clock guard has stopped the request.</summary>
    public bool GuardFired { get; private set; }

    /// <summary>True when no more search can run (no nodes left or the guard fired).</summary>
    public bool IsExhausted => GuardFired || _remainingNodes <= 0;

    /// <summary>Time left before the wall-clock guard fires; zero once it has fired.</summary>
    public TimeSpan RemainingTime
    {
        get
        {
            if (GuardFired)
            {
                return TimeSpan.Zero;
            }

            var left = _timeLimit - _clock.GetElapsedTime(_startedAt);
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>The allowance of the next problem: min(remaining, per-problem cap).</summary>
    public ProblemBudget StartProblem() => new(this, Math.Min(_remainingNodes, PerProblemNodes));

    /// <summary>Reads the clock; returns false (and latches the guard) once the time limit has passed.</summary>
    public bool CheckTime()
    {
        if (GuardFired)
        {
            return false;
        }

        if (_clock.GetElapsedTime(_startedAt) > _timeLimit)
        {
            GuardFired = true;
            return false;
        }

        return true;
    }

    internal bool TryTake()
    {
        if (_remainingNodes <= 0 || !CheckTime())
        {
            return false;
        }

        _remainingNodes--;
        UsedNodes++;
        return true;
    }
}

/// <summary>The node allowance of one problem within the request budget.</summary>
public sealed class ProblemBudget
{
    private readonly SearchBudget _request;
    private long _allowance;

    internal ProblemBudget(SearchBudget request, long allowance)
    {
        _request = request;
        _allowance = allowance;
    }

    /// <summary>Nodes this problem used.</summary>
    public long Used { get; private set; }

    /// <summary>A budget without limits for internal checks (tests and the exhaustive reference).</summary>
    public static ProblemBudget Unlimited() =>
        new SearchBudget(long.MaxValue, long.MaxValue, TimeSpan.MaxValue, TimeProvider.System).StartProblem();

    /// <summary>Takes one node; false when the problem's allowance, the request budget or the time guard is spent.</summary>
    public bool TryTakeNode()
    {
        if (_allowance <= 0 || !_request.TryTake())
        {
            return false;
        }

        _allowance--;
        Used++;
        return true;
    }

    /// <summary>Reads the request's time guard without taking a node.</summary>
    public bool CheckTime() => _request.CheckTime();

    /// <summary>Time left in the request before its guard fires (an external solver uses it as its time limit).</summary>
    public TimeSpan RemainingTime => _request.RemainingTime;
}
