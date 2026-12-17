namespace FinancialCopilot.Infrastructure.Financial.Codal;

/// <summary>Who gets the next request slot toward Codal when several jobs wait.</summary>
public enum CodalRequestPriority
{
    /// <summary>Fund portfolio fetch, monthly-report catch-up and admin one-off actions.</summary>
    High,

    /// <summary>Feature 216 dividend letters: they use only the slots no high-priority request is waiting for.</summary>
    Low
}

/// <summary>
/// Feature 216: the one pace toward Codal in this process (registered as a singleton). Request start times are at least
/// the configured pause apart, one slot at a time, and a <see cref="CodalRequestPriority.Low"/> request never takes a slot
/// while a <see cref="CodalRequestPriority.High"/> request is waiting. Before Feature 216 this was a static gate inside
/// the fund portfolio client (BUG-104: 1 s drew Codal's verification page after about 70 requests; 2 s by default).
/// It is process-wide only: the API process has its own gate for its rare admin one-off requests (OQ-610).
/// </summary>
public sealed class CodalRequestGate(TimeProvider clock)
{
    private readonly SemaphoreSlim _slot = new(1, 1);
    private readonly object _sync = new();
    private int _highWaiting;
    private TaskCompletionSource _highDrained = Completed();
    private DateTimeOffset _lastRequestAt = DateTimeOffset.MinValue;

    /// <summary>High-priority requests waiting for a slot now (for tests and diagnostics).</summary>
    public int HighWaiting
    {
        get { lock (_sync) return _highWaiting; }
    }

    /// <summary>Waits for this request's slot; returns when the request may start.</summary>
    public async Task WaitTurnAsync(CodalRequestPriority priority, TimeSpan spacing, CancellationToken cancellationToken)
    {
        if (priority == CodalRequestPriority.High)
        {
            await WaitHighAsync(spacing, cancellationToken);
            return;
        }

        while (true)
        {
            Task drained;
            lock (_sync) drained = _highDrained.Task;
            await drained.WaitAsync(cancellationToken);

            await _slot.WaitAsync(cancellationToken);
            try
            {
                // A high-priority request that arrives while this one waits for the slot or its pause goes first.
                if (HighWaiting > 0) continue;
                var wait = _lastRequestAt + spacing - clock.GetUtcNow();
                if (wait > TimeSpan.Zero) await Task.Delay(wait, clock, cancellationToken);
                if (HighWaiting > 0) continue;
                _lastRequestAt = clock.GetUtcNow();
                return;
            }
            finally
            {
                _slot.Release();
            }
        }
    }

    private async Task WaitHighAsync(TimeSpan spacing, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            if (_highWaiting++ == 0) _highDrained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        var holdsSlot = false;
        try
        {
            await _slot.WaitAsync(cancellationToken);
            holdsSlot = true;
            LeaveHighQueue();
            await PaceAsync(spacing, cancellationToken);
        }
        finally
        {
            if (!holdsSlot) LeaveHighQueue();
            else _slot.Release();
        }
    }

    private void LeaveHighQueue()
    {
        TaskCompletionSource? drained = null;
        lock (_sync)
        {
            if (--_highWaiting == 0) drained = _highDrained;
        }

        drained?.TrySetResult();
    }

    private async Task PaceAsync(TimeSpan spacing, CancellationToken cancellationToken)
    {
        var wait = _lastRequestAt + spacing - clock.GetUtcNow();
        if (wait > TimeSpan.Zero) await Task.Delay(wait, clock, cancellationToken);
        _lastRequestAt = clock.GetUtcNow();
    }

    private static TaskCompletionSource Completed()
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.SetResult();
        return source;
    }
}
