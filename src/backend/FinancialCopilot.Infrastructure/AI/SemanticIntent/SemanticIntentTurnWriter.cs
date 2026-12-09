using System.Threading.Channels;
using FinancialCopilot.Application.AI.SemanticIntent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.AI.SemanticIntent;

/// <summary>
/// Feature 196 task 10.1: the bounded queue between the telemetry sink and the database. A turn never waits on it: when
/// it is full, the record is dropped and counted (the log line and metrics still carry it).
/// </summary>
public sealed class SemanticIntentTurnQueue
{
    private readonly Channel<SemanticIntentTurnEntry> _channel;
    private long _dropped;

    public SemanticIntentTurnQueue(SemanticIntentOptions options) =>
        _channel = Channel.CreateBounded<SemanticIntentTurnEntry>(new BoundedChannelOptions(options.TurnLogQueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

    public ChannelReader<SemanticIntentTurnEntry> Reader => _channel.Reader;

    public long Dropped => Interlocked.Read(ref _dropped);

    public bool TryEnqueue(SemanticIntentTurnEntry entry)
    {
        if (_channel.Writer.TryWrite(entry)) return true;
        Interlocked.Increment(ref _dropped);
        return false;
    }
}

/// <summary>
/// Feature 196 task 10.1: stores queued turn records in batches (up to <see cref="BatchSize"/>, or what arrived within
/// <see cref="BatchWindow"/>) and deletes records older than <see cref="SemanticIntentOptions.TurnLogRetentionDays"/>
/// daily. A failed batch is logged and dropped: the turn log is diagnostics, never worth holding memory or retrying.
/// </summary>
public sealed class SemanticIntentTurnWriter(
    SemanticIntentTurnQueue queue,
    SemanticIntentOptions options,
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<SemanticIntentTurnWriter> logger) : BackgroundService
{
    internal const int BatchSize = 100;
    internal static readonly TimeSpan BatchWindow = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RetentionEvery = TimeSpan.FromHours(24);
    private DateTimeOffset _nextRetention = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _nextRetention = time.GetUtcNow().AddHours(1);
        var batch = new List<SemanticIntentTurnEntry>(BatchSize);
        try
        {
            while (await queue.Reader.WaitToReadAsync(stoppingToken))
            {
                var deadline = time.GetUtcNow() + BatchWindow;
                while (batch.Count < BatchSize)
                {
                    if (queue.Reader.TryRead(out var entry)) { batch.Add(entry); continue; }
                    var left = deadline - time.GetUtcNow();
                    if (left <= TimeSpan.Zero) break;
                    using var wait = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    wait.CancelAfter(left);
                    try
                    {
                        if (!await queue.Reader.WaitToReadAsync(wait.Token)) break;
                    }
                    catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                    {
                        break;
                    }
                }

                await StoreAsync(batch, stoppingToken);
                batch.Clear();
                if (time.GetUtcNow() >= _nextRetention)
                {
                    await PruneAsync(stoppingToken);
                    _nextRetention = time.GetUtcNow() + RetentionEvery;
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    internal async Task StoreAsync(IReadOnlyList<SemanticIntentTurnEntry> batch, CancellationToken cancellationToken)
    {
        if (batch.Count == 0) return;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ISemanticIntentTurnStore>().AddAsync(batch, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Semantic intent turn log: a batch of {Count} records was not stored.", batch.Count);
        }
    }

    internal async Task<int> PruneAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var deleted = await scope.ServiceProvider.GetRequiredService<ISemanticIntentTurnStore>()
                .DeleteOlderThanAsync(time.GetUtcNow().AddDays(-options.TurnLogRetentionDays), cancellationToken);
            if (deleted > 0)
                logger.LogInformation("Semantic intent turn log retention deleted {Deleted} records.", deleted);
            return deleted;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Semantic intent turn log retention failed; it runs again later.");
            return 0;
        }
    }
}
