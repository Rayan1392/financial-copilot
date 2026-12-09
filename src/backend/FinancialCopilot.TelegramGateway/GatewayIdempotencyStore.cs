using System.Collections.Concurrent;
using System.Text.Json;
using FinancialCopilot.Application.Telegram;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.TelegramGateway;

public sealed class GatewayIdempotencyStore
{
    private readonly string path;
    private readonly ConcurrentDictionary<string, TelegramGatewayOperationResult> entries;
    private readonly ConcurrentQueue<string> order = new();
    private readonly int? maximumEntries;
    private readonly SemaphoreSlim gate = new(1, 1);

    public GatewayIdempotencyStore(IOptions<TelegramGatewaySettings> options, ILogger<GatewayIdempotencyStore> logger)
        : this(options.Value.IdempotencyFilePath, logger)
    {
    }

    /// <summary>
    /// Feature 197: a store in its own file (the support bot). With <paramref name="maximumEntries"/> the oldest keys are
    /// dropped beyond that count, so the file stays small; the primary API's own dedupe covers anything older.
    /// </summary>
    public GatewayIdempotencyStore(string filePath, ILogger logger, int? maximumEntries = null)
    {
        path = Path.GetFullPath(filePath);
        entries = Load(filePath, logger);
        this.maximumEntries = maximumEntries;
        foreach (var key in entries.Keys)
            order.Enqueue(key);
        Trim();
    }

    public bool TryGet(string key, out TelegramGatewayOperationResult result)
    {
        if (entries.TryGetValue(key, out result!) && result.Succeeded)
        {
            return true;
        }

        result = default!;
        return false;
    }

    // Telegram may have accepted a request even when the durable write fails.
    // Remember that confirmed send for this process so the polling loop cannot
    // immediately send the same message again.
    public void Remember(string key, TelegramGatewayOperationResult result)
    {
        if (result.Succeeded && entries.TryAdd(key, result))
        {
            order.Enqueue(key);
            Trim();
        }
    }

    private void Trim()
    {
        if (maximumEntries is not { } maximum)
            return;
        while (entries.Count > maximum && order.TryDequeue(out var oldest))
            entries.TryRemove(oldest, out _);
    }

    public async Task SetAsync(string key, TelegramGatewayOperationResult result, CancellationToken cancellationToken)
    {
        if (!result.Succeeded)
        {
            throw new ArgumentException("Only confirmed Telegram sends can be persisted.", nameof(result));
        }

        await gate.WaitAsync(cancellationToken);
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
            var snapshot = entries.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
            snapshot[key] = result;
            var temporaryPath = path + ".tmp";
            await File.WriteAllTextAsync(temporaryPath, JsonSerializer.Serialize(snapshot), cancellationToken);
            File.Move(temporaryPath, path, true);
            if (entries.TryAdd(key, result))
                order.Enqueue(key);
            else
                entries[key] = result;
            Trim();
        }
        finally { gate.Release(); }
    }

    private static ConcurrentDictionary<string, TelegramGatewayOperationResult> Load(string configuredPath, ILogger logger)
    {
        try
        {
            var path = Path.GetFullPath(configuredPath);
            if (!File.Exists(path)) return new();
            var persisted = JsonSerializer.Deserialize<Dictionary<string, TelegramGatewayOperationResult>>(File.ReadAllText(path)) ?? [];
            return new ConcurrentDictionary<string, TelegramGatewayOperationResult>(
                persisted.Where(entry => entry.Value.Succeeded),
                StringComparer.Ordinal);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Telegram Gateway idempotency store could not be loaded; starting empty.");
            return new();
        }
    }
}
