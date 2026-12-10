using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using FinancialCopilot.Application.AI.ModelProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.Infrastructure.AI.ModelProviders;

/// <summary>Per-provider request defaults of <see cref="ChatCompletionsHostedAiModelTransport"/>.</summary>
/// <param name="ProviderKey">Names the provider in errors and usage.</param>
/// <param name="DefaultMaxTokens">Sent as <c>max_tokens</c> unless the request sets its own limit.</param>
/// <param name="Temperature">Sent only when set: some models (Claude Haiku 5.5) refuse non-default sampling values.</param>
/// <param name="JsonSchemaOutput">
/// true: a structured request with a schema is sent as <c>response_format: json_schema</c> (strict); false: always
/// <c>json_object</c>. A request without a schema is always <c>json_object</c>.
/// </param>
public sealed record ChatCompletionsTransportSettings(
    string ProviderKey,
    int DefaultMaxTokens = ChatCompletionsTransportSettings.GatewayDefaultMaxTokens,
    double? Temperature = null,
    bool JsonSchemaOutput = true)
{
    public const int GatewayDefaultMaxTokens = 8192;
}

/// <summary>
/// Change «claude-chat-fallback» (Feature 195): an OpenAI-compatible <c>/chat/completions</c> transport for gateways
/// whose models do not answer the Responses API (ArvanCloud's Claude models return 424 there). Stateless: a tool loop
/// replays the whole history, so the registration must say <c>StatefulContinuation = false</c>. Failures carry the HTTP
/// status so <see cref="AiProviderFallback.IsEligible"/> treats them like the Responses transport's.
/// </summary>
public sealed class ChatCompletionsHostedAiModelTransport(
    HttpClient httpClient,
    ChatCompletionsTransportSettings settings,
    ILogger? logger = null) : IHostedAiModelTransport
{
    private const int MaxRateLimitAttempts = 3;
    private readonly ILogger logger = logger ?? NullLogger.Instance;
    private string ProviderKey => settings.ProviderKey;

    public async Task<HostedAiCompletionResponse> CompleteAsync(
        string modelKey,
        AiModelRequest request,
        CancellationToken cancellationToken)
    {
        EnsureCredential();
        // This transport has no hosted web search; never drop the tool silently.
        if (request.WebSearch is not null)
        {
            throw new AiModelProviderException(
                AiExecutionStatus.CapabilityUnavailable,
                "capability_unavailable",
                $"{ProviderKey} does not expose a hosted web search tool.");
        }

        var payload = BuildPayload(modelKey, request);
        for (var attempt = 1; attempt <= MaxRateLimitAttempts; attempt++)
        {
            using var response = await httpClient.PostAsJsonAsync("chat/completions", payload, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return await ReadCompletionAsync(response, request, cancellationToken);
            }

            var failure = await ReadFailureAsync(response, cancellationToken);
            if (failure.Code != "hosted_provider_rate_limited" || attempt == MaxRateLimitAttempts)
            {
                throw failure;
            }

            await Task.Delay(GetRetryDelay(response, attempt), cancellationToken);
        }

        throw Failure($"{ProviderKey} chat completion request failed after bounded retries.");
    }

    public async IAsyncEnumerable<AiStreamingChunk> StreamAsync(
        string modelKey,
        AiModelRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var response = await CompleteAsync(modelKey, request with { Stream = false }, cancellationToken);
        yield return new AiStreamingChunk(
            response.Text,
            null,
            IsComplete: true,
            new AiExecutionUsageFacts(
                request.CorrelationId,
                ProviderKey,
                modelKey,
                AiExecutionStatus.Completed,
                TimeSpan.Zero,
                AttemptNumber: 0,
                response.InputTokens,
                response.OutputTokens,
                UsedTools: response.ToolCalls.Count > 0,
                CachedInputTokens: response.CachedInputTokens,
                Workload: request.Workload));
    }

    public Task<HostedAiEmbeddingResponse> CreateEmbeddingsAsync(
        string modelKey,
        AiEmbeddingRequest request,
        CancellationToken cancellationToken) =>
        throw new AiModelProviderException(
            AiExecutionStatus.CapabilityUnavailable,
            "capability_unavailable",
            $"The configured {ProviderKey} chat model does not expose embeddings.");

    public async Task<bool> CheckAvailabilityAsync(string modelKey, CancellationToken cancellationToken)
    {
        if (!httpClient.DefaultRequestHeaders.Contains("Authorization"))
        {
            return false;
        }

        try
        {
            using var response = await httpClient.GetAsync($"models/{Uri.EscapeDataString(modelKey)}", cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    internal JsonObject BuildPayload(string modelKey, AiModelRequest request)
    {
        var payload = new JsonObject
        {
            ["model"] = modelKey,
            ["messages"] = new JsonArray(request.Messages.Select(MapMessage).ToArray()),
            ["max_tokens"] = request.MaxOutputTokens is > 0 ? request.MaxOutputTokens.Value : settings.DefaultMaxTokens,
            ["stream"] = false
        };
        if (settings.Temperature is { } temperature)
        {
            payload["temperature"] = temperature;
        }

        if (request.StructuredOutput is { } structuredOutput)
        {
            payload["response_format"] = settings.JsonSchemaOutput && structuredOutput.JsonSchema is not null
                ? new JsonObject
                {
                    ["type"] = "json_schema",
                    ["json_schema"] = new JsonObject
                    {
                        ["name"] = structuredOutput.SchemaName,
                        ["strict"] = true,
                        ["schema"] = JsonNode.Parse(structuredOutput.JsonSchema)
                            ?? throw Failure($"Structured output schema '{structuredOutput.SchemaName}' is invalid.")
                    }
                }
                : new JsonObject { ["type"] = "json_object" };
        }

        if (request.Tools is { Count: > 0 })
        {
            payload["tools"] = new JsonArray(request.Tools.Select(MapTool).ToArray());
            payload["tool_choice"] = "auto";
        }

        return payload;
    }

    private async Task<HostedAiCompletionResponse> ReadCompletionAsync(
        HttpResponseMessage response,
        AiModelRequest request,
        CancellationToken cancellationToken)
    {
        ChatCompletionResponse? body;
        try
        {
            body = await response.Content.ReadFromJsonAsync<ChatCompletionResponse>(cancellationToken: cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new AiModelProviderException(
                AiExecutionStatus.Failed,
                "hosted_response_deserialization_failed",
                $"The successful {ProviderKey} response could not be deserialized.",
                exception,
                httpStatusCode: (int)response.StatusCode,
                requestHost: RequestHost(response));
        }

        if (body is null)
        {
            throw new AiModelProviderException(
                AiExecutionStatus.Failed,
                "hosted_response_deserialization_failed",
                $"The successful {ProviderKey} response body was empty.",
                httpStatusCode: (int)response.StatusCode,
                requestHost: RequestHost(response));
        }

        var choice = body.Choices?.OrderBy(item => item.Index).FirstOrDefault();
        var text = choice?.Message?.Content;
        var toolCalls = MapToolCalls(choice?.Message?.ToolCalls);
        string? structuredJson = null;
        if (request.StructuredOutput is not null)
        {
            if (string.Equals(choice?.FinishReason, "length", StringComparison.OrdinalIgnoreCase))
            {
                throw new AiModelProviderException(
                    AiExecutionStatus.InvalidStructuredOutput,
                    "ModelOutputTruncated",
                    $"{ProviderKey} truncated the structured response at the output-token limit.",
                    httpStatusCode: (int)response.StatusCode,
                    requestHost: RequestHost(response),
                    providerResponseId: body.Id,
                    providerReportedInputTokens: body.Usage?.PromptTokens,
                    providerReportedOutputTokens: body.Usage?.CompletionTokens,
                    providerCompletionReason: choice?.FinishReason);
            }

            if (toolCalls.Count > 0 && string.IsNullOrWhiteSpace(text))
            {
                throw new AiModelProviderException(
                    AiExecutionStatus.InvalidStructuredOutput,
                    "structured_output_tool_call",
                    $"{ProviderKey} returned a tool call instead of the requested structured response.");
            }

            structuredJson = ExtractJsonObject(text) ?? throw new AiModelProviderException(
                AiExecutionStatus.InvalidStructuredOutput,
                "structured_output_missing",
                $"{ProviderKey} returned no JSON object for the structured response.");
        }

        return new HostedAiCompletionResponse(
            text,
            structuredJson,
            toolCalls,
            body.Usage?.PromptTokens,
            OutputTokens(body, text, toolCalls),
            ResponseId: body.Id,
            CachedInputTokens: body.Usage?.PromptTokensDetails?.CachedTokens);
    }

    /// <summary>
    /// Some gateway models report 0 output tokens for a real answer (seen on ArvanCloud Claude Sonnet 4/4.5, 2026-12-10);
    /// the usage record then says the answer was free. Estimate from the text instead and say so in the log.
    /// </summary>
    private int? OutputTokens(ChatCompletionResponse body, string? text, IReadOnlyCollection<AiToolCall> toolCalls)
    {
        var reported = body.Usage?.CompletionTokens;
        if (reported is > 0)
        {
            return reported;
        }

        var characters = (text?.Length ?? 0) + toolCalls.Sum(call => call.Name.Length + call.ArgumentsJson.Length);
        if (characters == 0)
        {
            return reported;
        }

        var estimate = Math.Max(1, characters / 3);
        logger.LogWarning(
            "{ProviderKey} reported {ReportedOutputTokens} output tokens for a {Characters}-character answer; recording an estimate of {EstimatedOutputTokens}.",
            ProviderKey,
            reported,
            characters,
            estimate);
        return estimate;
    }

    /// <summary>
    /// The JSON object of a structured answer. Some models wrap it in a Markdown fence (```json … ```) or add a sentence;
    /// the outermost <c>{…}</c> that parses as an object is kept. Schema validation stays with the caller.
    /// </summary>
    internal static string? ExtractJsonObject(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        if (IsJsonObject(trimmed))
        {
            return trimmed;
        }

        var start = trimmed.IndexOf('{');
        var end = trimmed.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return null;
        }

        var candidate = trimmed[start..(end + 1)];
        return IsJsonObject(candidate) ? candidate : null;
    }

    private static bool IsJsonObject(string value)
    {
        try
        {
            using var document = JsonDocument.Parse(value);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private void EnsureCredential()
    {
        if (!httpClient.DefaultRequestHeaders.Contains("Authorization"))
        {
            throw new AiModelProviderException(
                AiExecutionStatus.RuntimeUnavailable,
                "hosted_provider_credentials_missing",
                $"The {ProviderKey} API credential secret is not configured.");
        }
    }

    /// <summary>
    /// Chat Completions messages. An assistant turn that called tools is stored as the JSON array the tool loop writes
    /// (<c>[{"id","function":{"name","arguments"}}]</c>); it becomes <c>tool_calls</c>, so the replayed history pairs
    /// every <c>tool</c> result with its call.
    /// </summary>
    internal static JsonObject MapMessage(AiConversationMessage message)
    {
        if (message.Role == AiMessageRole.Tool)
        {
            return new JsonObject
            {
                ["role"] = "tool",
                ["tool_call_id"] = message.ToolCallId ?? string.Empty,
                ["content"] = message.Content
            };
        }

        if (message.Role == AiMessageRole.Assistant && TryParseToolCalls(message.Content) is { Count: > 0 } toolCalls)
        {
            return new JsonObject { ["role"] = "assistant", ["content"] = null, ["tool_calls"] = toolCalls };
        }

        var role = message.Role switch
        {
            AiMessageRole.System => "system",
            AiMessageRole.Assistant => "assistant",
            _ => "user"
        };
        return new JsonObject { ["role"] = role, ["content"] = message.Content };
    }

    private static JsonArray? TryParseToolCalls(string content)
    {
        if (string.IsNullOrWhiteSpace(content) || content.TrimStart()[0] != '[')
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(content);
            var calls = new JsonArray();
            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object ||
                    !element.TryGetProperty("id", out var id) ||
                    !element.TryGetProperty("function", out var function) ||
                    function.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                calls.Add(new JsonObject
                {
                    ["id"] = id.GetString() ?? string.Empty,
                    ["type"] = "function",
                    ["function"] = new JsonObject
                    {
                        ["name"] = function.TryGetProperty("name", out var name) ? name.GetString() ?? string.Empty : string.Empty,
                        ["arguments"] = function.TryGetProperty("arguments", out var arguments) ? arguments.GetString() ?? "{}" : "{}"
                    }
                });
            }

            return calls;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static JsonObject MapTool(AiToolDefinition tool) =>
        new()
        {
            ["type"] = "function",
            ["function"] = new JsonObject
            {
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                ["parameters"] = JsonNode.Parse(tool.ParametersJsonSchema) ?? new JsonObject()
            }
        };

    private static IReadOnlyCollection<AiToolCall> MapToolCalls(ToolCall[]? toolCalls) =>
        toolCalls?
            .Where(toolCall => toolCall.Type is null || string.Equals(toolCall.Type, "function", StringComparison.OrdinalIgnoreCase))
            .Select(toolCall => new AiToolCall(
                toolCall.Id ?? string.Empty,
                toolCall.Function?.Name ?? string.Empty,
                string.IsNullOrWhiteSpace(toolCall.Function?.Arguments) ? "{}" : toolCall.Function.Arguments))
            .ToArray() ?? [];

    private async Task<AiModelProviderException> ReadFailureAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        ErrorResponse? body = null;
        try
        {
            body = await response.Content.ReadFromJsonAsync<ErrorResponse>(cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            // Preserve the HTTP status when the upstream response is not JSON.
        }
        catch (NotSupportedException)
        {
            // Not JSON content at all (e.g. text/html from a proxy).
        }

        var upstreamCode = body?.Error?.Code ?? body?.Error?.Type;
        var code = response.StatusCode switch
        {
            HttpStatusCode.TooManyRequests => "hosted_provider_rate_limited",
            HttpStatusCode.Unauthorized => "hosted_provider_authentication_failed",
            // ArvanCloud answers 403 "Account is debtor" when the balance is used up.
            HttpStatusCode.PaymentRequired or HttpStatusCode.Forbidden => "hosted_provider_quota_exceeded",
            _ => "hosted_provider_unavailable"
        };
        var detail = string.IsNullOrWhiteSpace(body?.Error?.Message) ? null : $" {body.Error.Message}";
        return new AiModelProviderException(
            AiExecutionStatus.RuntimeUnavailable,
            code,
            $"{ProviderKey} chat completion API returned HTTP {(int)response.StatusCode}.{detail}",
            httpStatusCode: (int)response.StatusCode,
            providerErrorCode: Sanitize(upstreamCode),
            requestHost: RequestHost(response));
    }

    private string? RequestHost(HttpResponseMessage response) =>
        response.RequestMessage?.RequestUri?.Host ?? httpClient.BaseAddress?.Host;

    private static string? Sanitize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var sanitized = new string(value.Where(character => !char.IsControl(character)).Take(128).ToArray());
        return string.IsNullOrWhiteSpace(sanitized) ? null : sanitized;
    }

    private static TimeSpan GetRetryDelay(HttpResponseMessage response, int attempt) =>
        response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMilliseconds(250 * Math.Pow(2, attempt - 1));

    private static AiModelProviderException Failure(string message) =>
        new(AiExecutionStatus.RuntimeUnavailable, "hosted_provider_unavailable", message);

    private sealed record ChatCompletionResponse(string? Id, Choice[]? Choices, Usage? Usage);
    private sealed record Choice(
        int Index,
        ChatMessage? Message,
        [property: JsonPropertyName("finish_reason")] string? FinishReason);
    private sealed record ChatMessage(
        string? Content,
        [property: JsonPropertyName("tool_calls")] ToolCall[]? ToolCalls);
    private sealed record ToolCall(string? Id, string? Type, FunctionCall? Function);
    private sealed record FunctionCall(string? Name, string? Arguments);
    private sealed record Usage(
        [property: JsonPropertyName("prompt_tokens")] int? PromptTokens,
        [property: JsonPropertyName("completion_tokens")] int? CompletionTokens,
        [property: JsonPropertyName("prompt_tokens_details")] PromptTokensDetails? PromptTokensDetails);
    private sealed record PromptTokensDetails([property: JsonPropertyName("cached_tokens")] int? CachedTokens);
    private sealed record ErrorResponse(ErrorDetail? Error);
    private sealed record ErrorDetail(string? Message, string? Type, string? Code);
}
