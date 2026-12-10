using FinancialCopilot.Application.AI.ModelProviders;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.AI.ModelProviders;

/// <summary>
/// OpenAI-compatible chat-completions transport for ArvanCloud AI Gateway ("Abravran" registration).
/// The gateway requires an <c>Authorization: apikey &lt;key&gt;</c> header. Change «claude-chat-fallback»: the request
/// and response handling lives in <see cref="ChatCompletionsHostedAiModelTransport"/>; this registration keeps its own
/// <c>AiProvider:Abravran</c> max tokens and temperature, and always asks for <c>json_object</c> as before.
/// </summary>
public sealed class AbravranHostedAiModelTransport(
    HttpClient httpClient,
    IOptions<AiProviderOptions> providerOptions) : IHostedAiModelTransport
{
    private readonly ChatCompletionsHostedAiModelTransport inner = new(
        httpClient,
        new ChatCompletionsTransportSettings(
            "Abravran",
            providerOptions.Value.Abravran.MaxTokens,
            providerOptions.Value.Abravran.Temperature,
            JsonSchemaOutput: false));

    public Task<HostedAiCompletionResponse> CompleteAsync(
        string modelKey,
        AiModelRequest request,
        CancellationToken cancellationToken) =>
        inner.CompleteAsync(modelKey, request, cancellationToken);

    public IAsyncEnumerable<AiStreamingChunk> StreamAsync(
        string modelKey,
        AiModelRequest request,
        CancellationToken cancellationToken) =>
        inner.StreamAsync(modelKey, request, cancellationToken);

    public Task<HostedAiEmbeddingResponse> CreateEmbeddingsAsync(
        string modelKey,
        AiEmbeddingRequest request,
        CancellationToken cancellationToken) =>
        inner.CreateEmbeddingsAsync(modelKey, request, cancellationToken);

    public Task<bool> CheckAvailabilityAsync(string modelKey, CancellationToken cancellationToken) =>
        inner.CheckAvailabilityAsync(modelKey, cancellationToken);
}
