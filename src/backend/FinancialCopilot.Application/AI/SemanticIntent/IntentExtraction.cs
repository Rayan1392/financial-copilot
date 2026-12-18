namespace FinancialCopilot.Application.AI.SemanticIntent;

/// <summary>One extraction call: the static prompt and schema of the pack, and this turn's user message.</summary>
public sealed record IntentExtractionRequest(
    string PackCode,
    string ContractName,
    string SystemPrompt,
    string SchemaJson,
    IReadOnlyList<string> RequiredFields,
    string UserMessage,
    Guid TenantId,
    string CorrelationId,
    string? ModelKey,
    int MaxOutputTokens,
    string? ReasoningEffort);

/// <summary>
/// Usage of one model call, for telemetry (C5, C7). Never contains the question. <see cref="AttemptNumber"/> is the provider
/// attempt that answered (2 when the Feature 195 fallback was used; Feature 217 counts every provider call, S5).
/// </summary>
public sealed record IntentCallUsage(
    string? ProviderKey,
    string? ModelKey,
    int? InputTokens,
    int? OutputTokens,
    int? CachedInputTokens,
    TimeSpan Latency,
    decimal? ProviderReportedCost = null,
    string? ProviderReportedCurrency = null,
    string? FailureCode = null,
    int? AttemptNumber = null);

public sealed record IntentExtractionResult(string? Json, IntentCallUsage Usage);

/// <summary>Thrown by an extractor when the call failed; <see cref="Code"/> is the provider failure code for telemetry.</summary>
public sealed class IntentExtractionException(string code, IntentCallUsage? usage, Exception? inner = null)
    : Exception("Intent extraction failed: " + code, inner)
{
    public string Code { get; } = code;

    public IntentCallUsage? Usage { get; } = usage;

    public bool Truncated => Code == "ModelOutputTruncated";
}

/// <summary>Port of the structured-output extraction call (task 1.3); the adapter lives in Infrastructure.</summary>
public interface IIntentExtractor
{
    Task<IntentExtractionResult> ExtractAsync(IntentExtractionRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Task 1.8: splits a message longer than the model input budget into order-preserving chunks at sentence or word
/// boundaries. Nothing is dropped: the chunks joined are the whole message.
/// </summary>
public static class IntentChunker
{
    private static readonly char[] SentenceEnds = ['.', '؟', '?', '!', '\n', '؛', ';', '،', ','];

    public static IReadOnlyList<string> Split(string text, int budget)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(budget, 1);
        if (text.Length <= budget)
            return [text];
        var chunks = new List<string>();
        var start = 0;
        while (start < text.Length)
        {
            var remaining = text.Length - start;
            if (remaining <= budget)
            {
                chunks.Add(text[start..]);
                break;
            }

            var window = text.Substring(start, budget);
            var cut = window.LastIndexOfAny(SentenceEnds);
            if (cut < budget / 2)
                cut = window.LastIndexOf(' ');
            var length = cut < budget / 4 ? budget : cut + 1;
            chunks.Add(text.Substring(start, length));
            start += length;
        }

        return chunks;
    }
}

/// <summary>
/// Circuit breaker of the extraction call (design §6): after N failures inside the window the layer is
/// deterministic-only for the open period. Thread-safe; time from <see cref="TimeProvider"/>.
/// </summary>
public sealed class SemanticIntentCircuit(SemanticIntentOptions options, TimeProvider timeProvider)
{
    private readonly object _gate = new();
    private readonly Queue<DateTimeOffset> _failures = new();
    private DateTimeOffset? _openUntil;

    public bool IsOpen
    {
        get
        {
            lock (_gate)
            {
                if (_openUntil is { } until && timeProvider.GetUtcNow() < until)
                    return true;
                _openUntil = null;
                return false;
            }
        }
    }

    public string State => IsOpen ? "open" : "closed";

    public void RecordSuccess()
    {
        lock (_gate)
            _failures.Clear();
    }

    public void RecordFailure()
    {
        lock (_gate)
        {
            var now = timeProvider.GetUtcNow();
            _failures.Enqueue(now);
            while (_failures.Count > 0 && now - _failures.Peek() > TimeSpan.FromSeconds(options.CircuitWindowSeconds))
                _failures.Dequeue();
            if (_failures.Count >= options.CircuitFailureThreshold)
            {
                _openUntil = now.AddSeconds(options.CircuitOpenSeconds);
                _failures.Clear();
            }
        }
    }
}
