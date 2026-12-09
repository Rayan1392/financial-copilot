using System.Runtime.CompilerServices;

namespace FinancialCopilot.Application.AI.ModelProviders;

/// <summary>
/// Feature 195 (FR-5, FR-7): the model client of one tool-loop run. The first call may fall back once to the next
/// provider on a route failure; after a provider answers, every later call of the run (continuations with
/// previous_response_id included) goes to that provider only, because response ids are not portable between providers.
/// One instance per run: it holds the pinned provider.
/// </summary>
public sealed class PinnedFallbackAiModelClient : IAiModelClient
{
    private readonly IReadOnlyList<IAiModelClient> _candidates;
    private IAiModelClient? _pinned;

    private PinnedFallbackAiModelClient(IReadOnlyList<IAiModelClient> candidates) => _candidates = candidates;

    /// <summary>The run's client: the only candidate as is, or a pinning wrapper over the first two.</summary>
    public static IAiModelClient? Create(IReadOnlyCollection<IAiModelClient> candidates) =>
        candidates.Count switch
        {
            0 => null,
            1 => candidates.First(),
            _ => new PinnedFallbackAiModelClient(candidates.Take(AiProviderFallback.MaxProviderAttempts).ToArray())
        };

    public AiModelProviderDescriptor Descriptor => (_pinned ?? _candidates[0]).Descriptor;

    public async Task<AiModelResult> CompleteAsync(AiModelRequest request, CancellationToken cancellationToken)
    {
        if (_pinned is not null) return await _pinned.CompleteAsync(request, cancellationToken);

        for (var index = 0; ; index++)
        {
            var client = _candidates[index];
            try
            {
                var result = await client.CompleteAsync(request, cancellationToken);
                _pinned = client;
                return result;
            }
            catch (AiModelProviderException exception) when (
                index + 1 < _candidates.Count &&
                request.PreviousResponseId is null &&
                AiProviderFallback.IsEligible(exception))
            {
                // The next provider answers this call; the failure stays visible in the provider telemetry.
            }
        }
    }

    public async IAsyncEnumerable<AiStreamingChunk> StreamAsync(
        AiModelRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var chunk in (_pinned ?? _candidates[0]).StreamAsync(request, cancellationToken))
            yield return chunk;
    }

    public Task<AiEmbeddingResult> CreateEmbeddingsAsync(AiEmbeddingRequest request, CancellationToken cancellationToken) =>
        (_pinned ?? _candidates[0]).CreateEmbeddingsAsync(request, cancellationToken);

    public Task<AiProviderHealthResult> CheckHealthAsync(CancellationToken cancellationToken) =>
        (_pinned ?? _candidates[0]).CheckHealthAsync(cancellationToken);
}
