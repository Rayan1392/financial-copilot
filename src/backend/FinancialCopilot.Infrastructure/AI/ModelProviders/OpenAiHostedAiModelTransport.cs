using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using FinancialCopilot.Application.AI.ModelProviders;

namespace FinancialCopilot.Infrastructure.AI.ModelProviders;

/// <summary>
/// The OpenAI Responses API transport. Feature 195: the same transport serves any Responses-compatible gateway
/// (ArvanCloud); <paramref name="providerKey"/> names the provider in errors and usage.
/// </summary>
public sealed class OpenAiHostedAiModelTransport(HttpClient httpClient, string providerKey = "OpenAI") : IHostedAiModelTransport
{
    private const int MaxRateLimitAttempts = 3;

    public async Task<HostedAiCompletionResponse> CompleteAsync(
        string modelKey,
        AiModelRequest request,
        CancellationToken cancellationToken)
    {
        EnsureCredential();

        // Responses API supports stateful continuation via previous_response_id.
        // When set, the server already has the full conversation context — only send
        // the new input items (tool outputs) and skip replaying prior history.
        var payload = new JsonObject
        {
            ["model"] = modelKey,
            ["input"] = new JsonArray(request.Messages.SelectMany(MapToResponsesApiInputItems).ToArray())
        };
        if (request.PreviousResponseId is not null)
            payload["previous_response_id"] = request.PreviousResponseId;
        if (request.Tools is { Count: > 0 })
        {
            payload["tools"] = new JsonArray(request.Tools.Select(tool => (JsonNode)new JsonObject
            {
                ["type"] = "function",
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                ["parameters"] = JsonNode.Parse(tool.ParametersJsonSchema) ?? new JsonObject()
            }).ToArray());
        }
            if (request.StructuredOutput is { } structuredOutput)
            {
                payload["text"] = new JsonObject
                {
                    ["format"] = structuredOutput.JsonSchema is null
                        ? new JsonObject { ["type"] = "json_object" }
                        : new JsonObject
                        {
                            ["type"] = "json_schema",
                            ["name"] = structuredOutput.SchemaName,
                            ["strict"] = true,
                            ["schema"] = JsonNode.Parse(structuredOutput.JsonSchema)
                                ?? throw Failure($"Structured output schema '{structuredOutput.SchemaName}' is invalid.")
                        }
                };
            }
        if (request.MaxOutputTokens is > 0)
            payload["max_output_tokens"] = request.MaxOutputTokens.Value;
        // Change «sol-deep-analysis-web-search» (FR-5): optional fields only, so a request without them serialises as before.
        if (!string.IsNullOrWhiteSpace(request.ReasoningEffort))
            payload["reasoning"] = new JsonObject { ["effort"] = request.ReasoningEffort.Trim() };
        if (request.WebSearch is { } webSearch)
            AddWebSearch(payload, webSearch);

        for (var attempt = 1; attempt <= MaxRateLimitAttempts; attempt++)
        {
            using var response = await httpClient.PostAsJsonAsync("responses", payload, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                OpenAiResponse? body;
                try
                {
                    body = await response.Content.ReadFromJsonAsync<OpenAiResponse>(
                        cancellationToken: cancellationToken);
                }
                catch (JsonException exception)
                {
                    throw new AiModelProviderException(
                        AiExecutionStatus.Failed,
                        "hosted_response_deserialization_failed",
                        "The successful provider response could not be deserialized.",
                        exception,
                        httpStatusCode: (int)response.StatusCode,
                        requestHost: response.RequestMessage?.RequestUri?.Host ?? httpClient.BaseAddress?.Host);
                }

                if (body is null)
                {
                    throw new AiModelProviderException(
                        AiExecutionStatus.Failed,
                        "hosted_response_deserialization_failed",
                        "The successful provider response body was empty.",
                        httpStatusCode: (int)response.StatusCode,
                        requestHost: response.RequestMessage?.RequestUri?.Host ?? httpClient.BaseAddress?.Host);
                }

                var outputText = GetOutputText(body.Output);
                var toolCalls = MapToolCalls(body.Output);
                if (request.StructuredOutput is not null)
                {
                    if (string.Equals(body.IncompleteDetails?.Reason, "max_output_tokens", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new AiModelProviderException(
                            AiExecutionStatus.InvalidStructuredOutput,
                            "ModelOutputTruncated",
                            $"{providerKey} truncated the structured response at the output-token limit.",
                            httpStatusCode: (int)response.StatusCode,
                            requestHost: response.RequestMessage?.RequestUri?.Host ?? httpClient.BaseAddress?.Host,
                            providerResponseId: body.Id,
                            providerReportedInputTokens: body.Usage?.InputTokens,
                            providerReportedOutputTokens: body.Usage?.OutputTokens,
                            providerCompletionReason: body.IncompleteDetails?.Reason);
                    }

                    if (HasRefusal(body.Output))
                    {
                        throw new AiModelProviderException(
                            AiExecutionStatus.InvalidStructuredOutput,
                            "structured_output_refused",
                            $"{providerKey} refused to produce the requested structured response.");
                    }

                    if (toolCalls.Count > 0 && string.IsNullOrWhiteSpace(outputText))
                    {
                        throw new AiModelProviderException(
                            AiExecutionStatus.InvalidStructuredOutput,
                            "structured_output_tool_call",
                            $"{providerKey} returned a tool-call item instead of the requested structured response.");
                    }

                    if (string.IsNullOrWhiteSpace(outputText))
                    {
                        throw new AiModelProviderException(
                            AiExecutionStatus.InvalidStructuredOutput,
                            "structured_output_missing",
                            $"{providerKey} returned no structured response content.");
                    }
                }

                return new HostedAiCompletionResponse(
                    outputText,
                    request.StructuredOutput is null ? null : outputText,
                    toolCalls,
                    body.Usage?.InputTokens,
                    body.Usage?.OutputTokens,
                    ResponseId: body.Id,
                    CachedInputTokens: body.Usage?.InputTokensDetails?.CachedTokens,
                    CacheWriteInputTokens: body.Usage?.InputTokensDetails?.CacheWriteTokens,
                    CacheWrite30mInputTokens: body.Usage?.InputTokensDetails?.CacheWriteTokensDetails?.Ttl30mTokens,
                    CacheWrite12hInputTokens: body.Usage?.InputTokensDetails?.CacheWriteTokensDetails?.Ttl12hTokens,
                    ReasoningTokens: body.Usage?.OutputTokensDetails?.ReasoningTokens,
                    WebSearchCalls: request.WebSearch is null ? null : CountWebSearchCalls(body.Output),
                    ConsultedSources: request.WebSearch is null ? null : ConsultedSources(body.Output));
            }

            var failure = await ReadFailureAsync(response, cancellationToken);
            if (failure.Code != "hosted_provider_rate_limited" || attempt == MaxRateLimitAttempts)
            {
                throw failure;
            }

            await Task.Delay(GetRetryDelay(response, attempt), cancellationToken);
        }

        throw Failure($"{providerKey} response API request failed after bounded retries.");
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
                providerKey,
                modelKey,
                AiExecutionStatus.Completed,
                TimeSpan.Zero,
                AttemptNumber: 0,
                response.InputTokens,
                response.OutputTokens,
                UsedTools: response.ToolCalls.Count > 0,
                CachedInputTokens: response.CachedInputTokens,
                CacheWriteInputTokens: response.CacheWriteInputTokens,
                CacheWrite30mInputTokens: response.CacheWrite30mInputTokens,
                CacheWrite12hInputTokens: response.CacheWrite12hInputTokens,
                Workload: request.Workload));
    }

    public Task<HostedAiEmbeddingResponse> CreateEmbeddingsAsync(
        string modelKey,
        AiEmbeddingRequest request,
        CancellationToken cancellationToken) =>
        throw new AiModelProviderException(
            AiExecutionStatus.CapabilityUnavailable,
            "capability_unavailable",
            $"The configured {providerKey} response model does not expose embeddings.");

    public async Task<bool> CheckAvailabilityAsync(string modelKey, CancellationToken cancellationToken)
    {
        if (httpClient.DefaultRequestHeaders.Authorization is null)
        {
            return false;
        }

        try
        {
            using var response = await httpClient.GetAsync(
            $"models/{Uri.EscapeDataString(modelKey)}",
                cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    private void EnsureCredential()
    {
        if (httpClient.DefaultRequestHeaders.Authorization is null)
        {
            throw new AiModelProviderException(
                AiExecutionStatus.RuntimeUnavailable,
                "hosted_provider_credentials_missing",
                $"The {providerKey} API credential secret is not configured.");
        }
    }

    private static IEnumerable<JsonNode> MapToResponsesApiInputItems(AiConversationMessage message)
    {
        // Tool results → function_call_output (Responses API format)
        if (message.Role == AiMessageRole.Tool)
        {
            yield return new JsonObject
            {
                ["type"] = "function_call_output",
                ["call_id"] = message.ToolCallId ?? string.Empty,
                ["output"] = message.Content
            };
            yield break;
        }

        // Assistant messages that serialized function calls → function_call items
        if (message.Role == AiMessageRole.Assistant)
        {
            var functionCallItems = TryParseFunctionCallItems(message.Content);
            if (functionCallItems is { Count: > 0 })
            {
                foreach (var item in functionCallItems) yield return item;
                yield break;
            }
        }

        var role = message.Role switch
        {
            AiMessageRole.System => "system",
            AiMessageRole.Assistant => "assistant",
            _ => "user"
        };
        yield return new JsonObject { ["role"] = role, ["content"] = message.Content };
    }

    private static List<JsonObject>? TryParseFunctionCallItems(string content)
    {
        try
        {
            using var doc = JsonDocument.Parse(content);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;

            var result = new List<JsonObject>();
            foreach (var element in doc.RootElement.EnumerateArray())
            {
                if (!element.TryGetProperty("id", out var idEl) ||
                    !element.TryGetProperty("function", out var fnEl))
                    return null;

                var callId = idEl.GetString() ?? string.Empty;
                var itemId = element.TryGetProperty("item_id", out var itemIdEl) ? itemIdEl.GetString() : null;
                var name = fnEl.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? string.Empty : string.Empty;
                var args = fnEl.TryGetProperty("arguments", out var argsEl) ? argsEl.GetString() ?? "{}" : "{}";

                result.Add(new JsonObject
                {
                    ["type"] = "function_call",
                    ["id"] = itemId ?? callId,
                    ["call_id"] = callId,
                    ["name"] = name,
                    ["arguments"] = args
                });
            }
            return result.Count > 0 ? result : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// The hosted web search tool (FR-5): <c>tool_choice</c> stays at its default (auto), so the model may search but
    /// need not; <c>max_tool_calls</c> is the hard per-response cap; the consulted sources are requested for the
    /// external evidence check (FR-10).
    /// </summary>
    private static void AddWebSearch(JsonObject payload, AiWebSearchOptions webSearch)
    {
        var tool = new JsonObject
        {
            ["type"] = "web_search",
            ["search_context_size"] = string.IsNullOrWhiteSpace(webSearch.SearchContextSize) ? "low" : webSearch.SearchContextSize.Trim()
        };
        if (!string.IsNullOrWhiteSpace(webSearch.UserLocationCountry))
            tool["user_location"] = new JsonObject { ["type"] = "approximate", ["country"] = webSearch.UserLocationCountry.Trim() };
        if (webSearch.AllowedDomains is { Count: > 0 } domains)
        {
            tool["filters"] = new JsonObject
            {
                ["allowed_domains"] = new JsonArray(domains.Select(domain => (JsonNode)JsonValue.Create(domain.Trim())).ToArray())
            };
        }

        var tools = payload["tools"] as JsonArray ?? [];
        tools.Add(tool);
        payload["tools"] = tools;
        payload["max_tool_calls"] = webSearch.MaxToolCalls;
        payload["include"] = new JsonArray("web_search_call.action.sources");
    }

    /// <summary>Every web_search_call item counts, including open_page and find_in_page actions (T00).</summary>
    private static int CountWebSearchCalls(OpenAiOutputItem[]? output) =>
        output?.Count(item => string.Equals(item.Type, "web_search_call", StringComparison.Ordinal)) ?? 0;

    /// <summary>Search sources, opened pages and URL citations of the response: the URLs the model could have read.</summary>
    private static IReadOnlyCollection<string> ConsultedSources(OpenAiOutputItem[]? output)
    {
        var urls = new List<string>();
        foreach (var item in output ?? [])
        {
            if (!string.Equals(item.Type, "web_search_call", StringComparison.Ordinal)) continue;
            if (item.Action?.Url is { Length: > 0 } pageUrl) urls.Add(pageUrl);
            foreach (var source in item.Action?.Sources ?? [])
            {
                if (source.Url is { Length: > 0 } url) urls.Add(url);
            }
        }

        foreach (var annotation in (output ?? [])
                     .Where(item => string.Equals(item.Type, "message", StringComparison.Ordinal))
                     .SelectMany(item => item.Content ?? [])
                     .SelectMany(content => content.Annotations ?? []))
        {
            if (string.Equals(annotation.Type, "url_citation", StringComparison.Ordinal) && annotation.Url is { Length: > 0 } url)
                urls.Add(url);
        }

        return urls.Distinct(StringComparer.Ordinal).ToArray();
    }

    private static string? GetOutputText(OpenAiOutputItem[]? output) =>
        output?
            .Where(item => string.Equals(item.Type, "message", StringComparison.Ordinal))
            .SelectMany(item => item.Content ?? [])
            .FirstOrDefault(item => string.Equals(item.Type, "output_text", StringComparison.Ordinal))
            ?.Text;

    private static bool HasRefusal(OpenAiOutputItem[]? output) =>
        output?.Any(item => string.Equals(item.Type, "message", StringComparison.Ordinal) &&
            item.Content?.Any(content => string.Equals(content.Type, "refusal", StringComparison.Ordinal)) == true) == true;

    private static IReadOnlyCollection<AiToolCall> MapToolCalls(OpenAiOutputItem[]? output) =>
        output?
            .Where(item => string.Equals(item.Type, "function_call", StringComparison.Ordinal))
            .Select(item => new AiToolCall(
                item.CallId ?? item.Id,
                item.Name ?? string.Empty,
                item.Arguments ?? "{}",
                ItemId: item.Id))
            .ToArray() ?? [];

    private static AiModelProviderException Failure(string message) =>
        new(AiExecutionStatus.RuntimeUnavailable, "hosted_provider_unavailable", message);

    private async Task<AiModelProviderException> ReadFailureAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        OpenAiErrorResponse? body = null;

        try
        {
            body = await response.Content.ReadFromJsonAsync<OpenAiErrorResponse>(
                cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            // Preserve an actionable HTTP status when the upstream response is not JSON.
        }

        var upstreamCode = body?.Error?.Code ?? body?.Error?.Type;
        var code = response.StatusCode switch
        {
            HttpStatusCode.TooManyRequests when string.Equals(
                body?.Error?.Type,
                "insufficient_quota",
                StringComparison.OrdinalIgnoreCase) || string.Equals(
                upstreamCode,
                "insufficient_quota",
                StringComparison.OrdinalIgnoreCase) || string.Equals(
                upstreamCode,
                "credit_balance_exhausted",
                StringComparison.OrdinalIgnoreCase) => "hosted_provider_quota_exceeded",
            HttpStatusCode.TooManyRequests => "hosted_provider_rate_limited",
            HttpStatusCode.Unauthorized => "hosted_provider_authentication_failed",
            // BUG-136 / Feature 195: OpenAI refuses the Iranian IP on some requests; the route may answer elsewhere.
            HttpStatusCode.Forbidden when string.Equals(
                upstreamCode,
                "unsupported_country_region_territory",
                StringComparison.OrdinalIgnoreCase) => "hosted_provider_region_refused",
            _ => "hosted_provider_unavailable"
        };
        var detail = string.IsNullOrWhiteSpace(body?.Error?.Message)
            ? null
            : $" {body.Error.Message}";
        var requestId = response.Headers.TryGetValues("x-request-id", out var requestIds)
            ? SanitizeHeaderValue(requestIds.FirstOrDefault(), 128)
            : null;
        var quotaHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var headerName in new[]
        {
            "x-ratelimit-limit-requests", "x-ratelimit-remaining-requests", "x-ratelimit-reset-requests",
            "x-ratelimit-limit-tokens", "x-ratelimit-remaining-tokens", "x-ratelimit-reset-tokens"
        })
        {
            if (response.Headers.TryGetValues(headerName, out var values) &&
                SanitizeHeaderValue(values.FirstOrDefault(), 64) is { Length: > 0 } value)
                quotaHeaders[headerName] = value;
        }
        if (response.Headers.RetryAfter?.ToString() is { Length: > 0 } retryAfter)
            quotaHeaders["Retry-After"] = SanitizeHeaderValue(retryAfter, 64) ?? string.Empty;

        return new AiModelProviderException(
            AiExecutionStatus.RuntimeUnavailable,
            code,
            $"{providerKey} response API returned HTTP {(int)response.StatusCode}.{detail}",
            httpStatusCode: (int)response.StatusCode,
            providerErrorCode: SanitizeHeaderValue(upstreamCode, 128),
            providerRequestId: requestId,
            requestHost: response.RequestMessage?.RequestUri?.Host ?? httpClient.BaseAddress?.Host,
            providerQuotaMetadata: quotaHeaders);
    }

    private static string? SanitizeHeaderValue(string? value, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var sanitized = new string(value.Where(character => !char.IsControl(character)).Take(maximumLength).ToArray());
        return string.IsNullOrWhiteSpace(sanitized) ? null : sanitized;
    }

    private static TimeSpan GetRetryDelay(HttpResponseMessage response, int attempt)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is not null)
        {
            return retryAfter.Delta.Value;
        }

        if (retryAfter?.Date is not null)
        {
            var delay = retryAfter.Date.Value - DateTimeOffset.UtcNow;
            return delay > TimeSpan.Zero ? delay : TimeSpan.Zero;
        }

        return TimeSpan.FromMilliseconds(250 * Math.Pow(2, attempt - 1));
    }

    private sealed record OpenAiResponse(
        string? Id,
        OpenAiOutputItem[]? Output,
        OpenAiUsage? Usage,
        [property: JsonPropertyName("incomplete_details")] OpenAiIncompleteDetails? IncompleteDetails);

    private sealed record OpenAiIncompleteDetails(string? Reason);

    private sealed record OpenAiOutputItem(
        string Id,
        string Type,
        OpenAiContentItem[]? Content,
        [property: JsonPropertyName("call_id")] string? CallId,
        string? Name,
        string? Arguments,
        OpenAiWebSearchAction? Action = null);

    private sealed record OpenAiContentItem(string Type, string? Text, OpenAiAnnotation[]? Annotations = null);

    private sealed record OpenAiAnnotation(string? Type, string? Url);

    // web_search_call.action: search (with sources when included), open_page (url) or find_in_page (url).
    private sealed record OpenAiWebSearchAction(string? Type, string? Url, OpenAiWebSearchSource[]? Sources);

    private sealed record OpenAiWebSearchSource(string? Type, string? Url);

    private sealed record OpenAiUsage(
        [property: JsonPropertyName("input_tokens")] int? InputTokens,
        [property: JsonPropertyName("output_tokens")] int? OutputTokens,
        [property: JsonPropertyName("input_tokens_details")] OpenAiInputTokensDetails? InputTokensDetails = null,
        [property: JsonPropertyName("output_tokens_details")] OpenAiOutputTokensDetails? OutputTokensDetails = null);

    private sealed record OpenAiOutputTokensDetails(
        [property: JsonPropertyName("reasoning_tokens")] int? ReasoningTokens);

    // cached_tokens is the part of input_tokens served from the prompt cache.
    private sealed record OpenAiInputTokensDetails(
        [property: JsonPropertyName("cached_tokens")] int? CachedTokens,
        [property: JsonPropertyName("cache_write_tokens")] int? CacheWriteTokens,
        [property: JsonPropertyName("cache_write_tokens_details")] OpenAiCacheWriteTokensDetails? CacheWriteTokensDetails);

    private sealed record OpenAiCacheWriteTokensDetails(
        [property: JsonPropertyName("ttl_30m_tokens")] int? Ttl30mTokens,
        [property: JsonPropertyName("ttl_12h_tokens")] int? Ttl12hTokens);

    private sealed record OpenAiErrorResponse(OpenAiError? Error);

    private sealed record OpenAiError(string? Message, string? Type, string? Code);
}
