using System.Runtime.CompilerServices;
using FinancialCopilot.Application.AI.ModelProviders;

namespace FinancialCopilot.Infrastructure.AI.ModelProviders;

public interface IHostedAiModelTransport
{
    Task<HostedAiCompletionResponse> CompleteAsync(
        string modelKey,
        AiModelRequest request,
        CancellationToken cancellationToken);

    IAsyncEnumerable<AiStreamingChunk> StreamAsync(
        string modelKey,
        AiModelRequest request,
        CancellationToken cancellationToken);

    Task<HostedAiEmbeddingResponse> CreateEmbeddingsAsync(
        string modelKey,
        AiEmbeddingRequest request,
        CancellationToken cancellationToken);

    Task<bool> CheckAvailabilityAsync(string modelKey, CancellationToken cancellationToken);
}

public sealed record HostedAiCompletionResponse(
    string? Text,
    string? StructuredJson,
    IReadOnlyCollection<AiToolCall> ToolCalls,
    int? InputTokens,
    int? OutputTokens,
    bool CacheHit = false,
    decimal? ProviderReportedCost = null,
    string? ProviderReportedCurrency = null,
    string? ResponseId = null,
    int? CachedInputTokens = null,
    int? CacheWriteInputTokens = null,
    int? CacheWrite30mInputTokens = null,
    int? CacheWrite12hInputTokens = null,
    int? ReasoningTokens = null,
    int? WebSearchCalls = null,
    IReadOnlyCollection<string>? ConsultedSources = null);

public sealed record HostedAiEmbeddingResponse(
    IReadOnlyCollection<IReadOnlyList<float>> Vectors,
    int? InputTokens,
    decimal? ProviderReportedCost = null,
    string? ProviderReportedCurrency = null);

public sealed class ConfiguredHostedAiModelClient(
    AiModelProviderDescriptor descriptor,
    IHostedAiModelTransport transport,
    TimeProvider timeProvider,
    IReadOnlyDictionary<string, string>? providerModelNames = null) : IAiModelClient
{
    public AiModelProviderDescriptor Descriptor { get; } = descriptor;

    public async Task<AiModelResult> CompleteAsync(AiModelRequest request, CancellationToken cancellationToken)
    {
        Require(AiModelCapability.ChatCompletion);
        // Change «sol-deep-analysis-web-search» (FR-5): a provider without the web search capability never silently
        // drops the tool; the caller settles the turn at zero.
        if (request.WebSearch is not null) Require(AiModelCapability.WebSearch);
        var startedAt = timeProvider.GetUtcNow();
        var modelKey = ModelKeyFor(request);

        try
        {
            var response = await transport.CompleteAsync(ProviderModelName(modelKey), request, cancellationToken);
            return new AiModelResult(
                response.Text,
                response.StructuredJson,
                response.ToolCalls,
                new AiExecutionUsageFacts(
                    request.CorrelationId,
                    Descriptor.ProviderKey,
                    modelKey,
                    AiExecutionStatus.Completed,
                    timeProvider.GetUtcNow() - startedAt,
                    AttemptNumber: 0,
                    response.InputTokens,
                    response.OutputTokens,
                    response.CacheHit,
                    response.ToolCalls.Count > 0,
                    ProviderReportedCost: response.ProviderReportedCost,
                    ProviderReportedCurrency: response.ProviderReportedCurrency,
                    CachedInputTokens: response.CachedInputTokens,
                    CacheWriteInputTokens: response.CacheWriteInputTokens,
                    CacheWrite30mInputTokens: response.CacheWrite30mInputTokens,
                    CacheWrite12hInputTokens: response.CacheWrite12hInputTokens,
                    Workload: request.Workload,
                    ReasoningTokens: response.ReasoningTokens,
                    WebSearchCalls: response.WebSearchCalls),
                ResponseId: response.ResponseId,
                ConsultedSources: response.ConsultedSources);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AiModelProviderException(
                AiExecutionStatus.TimedOut,
                "hosted_provider_timeout",
                "Hosted AI provider request timed out.",
                exception);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (AiModelProviderException)
        {
            throw;
        }
        catch (HttpRequestException exception)
        {
            throw new AiModelProviderException(
                AiExecutionStatus.RuntimeUnavailable,
                "hosted_provider_transport_failed",
                "The hosted AI request failed before an HTTP response was received.",
                exception,
                httpStatusCode: (int?)exception.StatusCode,
                providerErrorCode: exception.HttpRequestError.ToString());
        }
        catch (System.Text.Json.JsonException exception)
        {
            throw new AiModelProviderException(
                AiExecutionStatus.InvalidStructuredOutput,
                "hosted_request_serialization_failed",
                "The hosted AI request or response could not be processed as JSON.",
                exception);
        }
        catch (Exception exception)
        {
            throw new AiModelProviderException(
                AiExecutionStatus.Failed,
                "hosted_client_internal_error",
                "The hosted AI client failed before returning a provider response.",
                exception);
        }
    }

    public async IAsyncEnumerable<AiStreamingChunk> StreamAsync(
        AiModelRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Require(AiModelCapability.Streaming);
        if (request.WebSearch is not null) Require(AiModelCapability.WebSearch);

        await foreach (var chunk in transport.StreamAsync(ProviderModelName(ModelKeyFor(request)), request, cancellationToken))
        {
            yield return chunk;
        }
    }

    public async Task<AiEmbeddingResult> CreateEmbeddingsAsync(
        AiEmbeddingRequest request,
        CancellationToken cancellationToken)
    {
        Require(AiModelCapability.Embeddings);
        var startedAt = timeProvider.GetUtcNow();
        var response = await transport.CreateEmbeddingsAsync(Descriptor.ModelKey, request, cancellationToken);
        return new AiEmbeddingResult(
            response.Vectors,
            new AiExecutionUsageFacts(
                request.CorrelationId,
                Descriptor.ProviderKey,
                Descriptor.ModelKey,
                AiExecutionStatus.Completed,
                timeProvider.GetUtcNow() - startedAt,
                AttemptNumber: 0,
                response.InputTokens,
                EmbeddingOperation: true,
                ProviderReportedCost: response.ProviderReportedCost,
                ProviderReportedCurrency: response.ProviderReportedCurrency));
    }

    public async Task<AiProviderHealthResult> CheckHealthAsync(CancellationToken cancellationToken) =>
        new(
            Descriptor.ProviderKey,
            Descriptor.ModelKey,
            await transport.CheckAvailabilityAsync(ProviderModelName(Descriptor.ModelKey), cancellationToken),
            timeProvider.GetUtcNow());

    /// <summary>The descriptor model unless the request names another model of this provider (FR-1).</summary>
    private string ModelKeyFor(AiModelRequest request) =>
        string.IsNullOrWhiteSpace(request.ModelKeyOverride) ? Descriptor.ModelKey : request.ModelKeyOverride.Trim();

    /// <summary>
    /// Feature 195 (FR-2): the name this provider knows the logical model by. Usage and telemetry keep the logical
    /// name so credit prices and dashboards stay per model, not per gateway spelling.
    /// </summary>
    public string ProviderModelName(string logicalModelKey)
    {
        if (providerModelNames is null) return logicalModelKey;
        foreach (var (logical, providerName) in providerModelNames)
        {
            if (string.Equals(logical, logicalModelKey, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(providerName))
                return providerName.Trim();
        }

        return logicalModelKey;
    }

    private void Require(AiModelCapability capability)
    {
        if ((Descriptor.Capabilities & capability) != capability)
        {
            throw new AiModelProviderException(
                AiExecutionStatus.CapabilityUnavailable,
                "capability_unavailable",
                $"Hosted provider '{Descriptor.ProviderKey}' does not expose '{capability}'.");
        }
    }
}
