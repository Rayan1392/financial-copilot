using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinancialCopilot.Application.AI.HelpAssistant;

namespace FinancialCopilot.Infrastructure.AI.HelpAssistant;

/// <summary>
/// Feature 194: the help assistant's own model adapter. OpenAI gets one streamed Responses API request
/// (<c>/v1/responses</c>, as the main chat uses; a key may allow only that endpoint; streamed since BUG-171). Gemini (its OpenAI-compatible endpoint) and any compatible
/// gateway get one Chat Completions request; provider, address, key and model come only from
/// <see cref="HelpAssistantOptions"/>, never from the chat's provider registry. No tools, no retry here: <see cref="HelpModelCalls"/>
/// and the use case decide about repeats and the fallback (Release It: one owner of retries).
/// </summary>
public sealed class OpenAiCompatibleHelpAssistantModel(IHttpClientFactory httpClients, HelpAssistantOptions options) : IHelpAssistantModel
{
    public const string PrimaryClient = "HelpAssistant.Primary";
    public const string FallbackClient = "HelpAssistant.Fallback";
    internal const string RegionRefusalCode = "unsupported_country_region_territory";

    public async Task<HelpModelReply> CompleteAsync(
        HelpModelTarget target, IReadOnlyList<HelpPromptMessage> messages, CancellationToken cancellationToken)
    {
        var settings = target == HelpModelTarget.Primary ? options.Primary : options.Fallback;
        if (!settings.IsConfigured)
            throw new HelpModelException("not_configured", retryable: false);

        var http = httpClients.CreateClient(target == HelpModelTarget.Primary ? PrimaryClient : FallbackClient);
        return UsesResponsesApi(settings)
            ? await StreamResponsesAsync(http, settings, messages, cancellationToken)
            : await CompleteChatAsync(http, settings, messages, cancellationToken);
    }

    /// <summary>
    /// BUG-171: the Responses call is streamed so a slow but working path finishes while a stuck one fails fast. Three
    /// clocks: first event (<see cref="HelpAssistantOptions.FirstByteTimeoutSeconds"/>, headers included), silence
    /// between events (<see cref="HelpAssistantOptions.IdleTimeoutSeconds"/>) and the whole call
    /// (<see cref="HelpAssistantOptions.TimeoutSeconds"/>).
    /// </summary>
    private async Task<HelpModelReply> StreamResponsesAsync(
        HttpClient http, HelpAssistantModelOptions settings, IReadOnlyList<HelpPromptMessage> messages, CancellationToken cancellationToken)
    {
        var body = BuildResponsesBody(settings, messages, options.MaxOutputTokens);
        body["stream"] = true;
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(settings.ResolvedBaseUrl), "responses"))
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            HelpAssistantProviders.AuthScheme(settings.Provider), settings.ApiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var total = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        total.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        using var watchdog = CancellationTokenSource.CreateLinkedTokenSource(total.Token);
        watchdog.CancelAfter(TimeSpan.FromSeconds(options.FirstByteTimeoutSeconds));
        var started = false;
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, watchdog.Token);
            if (!response.IsSuccessStatusCode)
                throw Refusal(response.StatusCode, await response.Content.ReadAsStringAsync(watchdog.Token));

            // A gateway that ignores "stream" answers with one JSON document: read it as before.
            if (response.Content.Headers.ContentType?.MediaType is { } mediaType &&
                !mediaType.Equals("text/event-stream", StringComparison.OrdinalIgnoreCase))
                return ReadResponses(await response.Content.ReadAsStringAsync(watchdog.Token), settings);

            await using var stream = await response.Content.ReadAsStreamAsync(watchdog.Token);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var answer = new ResponsesStream(settings);
            while (await reader.ReadLineAsync(watchdog.Token) is { } line)
            {
                if (line.Length == 0)
                    continue;
                started = true;
                watchdog.CancelAfter(TimeSpan.FromSeconds(options.IdleTimeoutSeconds));
                if (!line.StartsWith("data:", StringComparison.Ordinal))
                    continue;
                var data = line[5..].Trim();
                if (data == "[DONE]")
                    break;
                if (answer.Add(data) is { } reply)
                    return reply;
            }

            return answer.Finish();
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            var reason = total.IsCancellationRequested ? HelpTimeoutReasons.Total
                : started ? HelpTimeoutReasons.Idle
                : HelpTimeoutReasons.FirstByte;
            throw new HelpModelException(reason, retryable: true, exception);
        }
        catch (HttpRequestException exception)
        {
            throw new HelpModelException("network", retryable: true, exception);
        }
        catch (IOException exception)
        {
            throw new HelpModelException("network", retryable: true, exception);
        }
    }

    private async Task<HelpModelReply> CompleteChatAsync(
        HttpClient http, HelpAssistantModelOptions settings, IReadOnlyList<HelpPromptMessage> messages, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(settings.ResolvedBaseUrl), "chat/completions"))
        {
            Content = JsonContent.Create(BuildBody(settings, messages, options.MaxOutputTokens))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            HelpAssistantProviders.AuthScheme(settings.Provider), settings.ApiKey);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        HttpResponseMessage response;
        string body;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeout.Token);
            body = await response.Content.ReadAsStringAsync(timeout.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HelpModelException(HelpTimeoutReasons.Total, retryable: true, exception);
        }
        catch (HttpRequestException exception)
        {
            throw new HelpModelException("network", retryable: true, exception);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw Refusal(response.StatusCode, body);
            return Read(body, settings);
        }
    }

    /// <summary>A non-2xx answer: 429 and 5xx may go to the fallback; OpenAI's region 403 is repeated first (BUG-136).</summary>
    private static HelpModelException Refusal(HttpStatusCode statusCode, string body)
    {
        var status = (int)statusCode;
        var retryable = statusCode == HttpStatusCode.TooManyRequests || status >= 500;
        var code = ErrorCode(body);
        // BUG-136: OpenAI refuses some calls from the production IP by region and accepts the same call a moment
        // later, so that refusal is repeated (bounded) and may also go to the fallback.
        var regionRefusal = statusCode == HttpStatusCode.Forbidden && code == RegionRefusalCode;
        return new HelpModelException(code is null ? $"http_{status}" : $"http_{status}:{code}",
            retryable || regionRefusal, quickRefusal: regionRefusal);
    }

    /// <summary>
    /// BUG-171: the events of a streamed Responses answer. The final <c>response.completed</c> /
    /// <c>response.incomplete</c> carries the whole response object, read like a non-streamed answer; the text deltas
    /// are kept in case that object comes without its output.
    /// </summary>
    internal sealed class ResponsesStream(HelpAssistantModelOptions settings)
    {
        private readonly StringBuilder _deltas = new();

        /// <summary>The reply once the stream is finished; null while it goes on. Throws for a failed answer.</summary>
        public HelpModelReply? Add(string data)
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(data);
            }
            catch (JsonException exception)
            {
                throw new HelpModelException("invalid_response", retryable: false, exception);
            }

            using (document)
            {
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var typeElement))
                    return null;
                switch (typeElement.GetString())
                {
                    case "response.output_text.delta":
                        if (root.TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.String)
                            _deltas.Append(delta.GetString());
                        return null;
                    case "response.completed":
                    case "response.incomplete":
                        if (!root.TryGetProperty("response", out var response) || response.ValueKind != JsonValueKind.Object)
                            throw new HelpModelException("invalid_response", retryable: false);
                        return ReadFinal(response.GetRawText());
                    case "response.failed":
                        throw StreamError(root.TryGetProperty("response", out var failed) && failed.ValueKind == JsonValueKind.Object &&
                                          failed.TryGetProperty("error", out var failure) ? failure : default);
                    case "error":
                        throw StreamError(root.TryGetProperty("error", out var nested) && nested.ValueKind == JsonValueKind.Object ? nested : root);
                    default:
                        return null;
                }
            }
        }

        /// <summary>The stream ended without its final event.</summary>
        public HelpModelReply Finish() => throw new HelpModelException("stream_ended", retryable: true);

        private HelpModelReply ReadFinal(string response)
        {
            try
            {
                return ReadResponses(response, settings);
            }
            catch (HelpModelException exception) when (exception.Reason == "empty_output" && _deltas.Length > 0)
            {
                return new HelpModelReply(settings.Provider, settings.Model, _deltas.ToString(), new HelpModelUsage(0, 0, 0));
            }
        }

        private static HelpModelException StreamError(JsonElement error)
        {
            string? code = null;
            if (error.ValueKind == JsonValueKind.Object)
            {
                foreach (var name in new[] { "code", "type" })
                {
                    if (error.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
                        value.GetString() is { Length: > 0 and <= 60 } text && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'))
                    {
                        code = text;
                        break;
                    }
                }
            }

            var regionRefusal = code == RegionRefusalCode;
            var retryable = regionRefusal || code is "server_error" or "rate_limit_exceeded" or "server_is_overloaded";
            return new HelpModelException(code is null ? "stream_error" : $"stream_error:{code}", retryable, quickRefusal: regionRefusal);
        }
    }

    internal static bool UsesResponsesApi(HelpAssistantModelOptions settings) =>
        HelpAssistantProviders.UsesResponsesApi(settings.Provider, settings.Model);

    internal static JsonObject BuildResponsesBody(HelpAssistantModelOptions settings, IReadOnlyList<HelpPromptMessage> messages, int maxOutputTokens)
    {
        var input = new JsonArray();
        foreach (var message in messages)
        {
            input.Add(new JsonObject
            {
                ["role"] = message.Role switch { null => "system", HelpRole.User => "user", _ => "assistant" },
                ["content"] = message.Text
            });
        }

        var body = new JsonObject
        {
            ["model"] = HelpAssistantProviders.ProviderModelName(settings.Provider, settings.Model),
            ["input"] = input,
            ["text"] = new JsonObject { ["format"] = new JsonObject { ["type"] = "json_object" } },
            // Includes reasoning tokens, as max_completion_tokens does.
            ["max_output_tokens"] = maxOutputTokens,
            ["store"] = false
        };
        if (!string.IsNullOrWhiteSpace(settings.ReasoningEffort))
            body["reasoning"] = new JsonObject { ["effort"] = settings.ReasoningEffort };
        if (settings.Temperature is { } temperature)
            body["temperature"] = temperature;
        return body;
    }

    internal static HelpModelReply ReadResponses(string body, HelpAssistantModelOptions settings)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new HelpModelException("invalid_response", retryable: false);
            if (root.TryGetProperty("incomplete_details", out var incomplete) && incomplete.ValueKind == JsonValueKind.Object &&
                incomplete.TryGetProperty("reason", out var why) && why.ValueKind == JsonValueKind.String && why.GetString() == "max_output_tokens")
                throw new HelpModelException("output_truncated", retryable: false);

            var content = new System.Text.StringBuilder();
            if (root.TryGetProperty("output", out var output) && output.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in output.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("type", out var type) || type.GetString() != "message" ||
                        !item.TryGetProperty("content", out var parts) || parts.ValueKind != JsonValueKind.Array)
                        continue;
                    foreach (var part in parts.EnumerateArray())
                    {
                        if (part.ValueKind == JsonValueKind.Object && part.TryGetProperty("type", out var partType) &&
                            partType.GetString() == "output_text" && part.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
                            content.Append(text.GetString());
                    }
                }
            }

            if (content.Length == 0)
                throw new HelpModelException("empty_output", retryable: false);

            var usage = new HelpModelUsage(0, 0, 0);
            if (root.TryGetProperty("usage", out var used) && used.ValueKind == JsonValueKind.Object)
            {
                var cached = used.TryGetProperty("input_tokens_details", out var details) && details.ValueKind == JsonValueKind.Object
                    ? Int(details, "cached_tokens")
                    : 0;
                usage = new HelpModelUsage(Int(used, "input_tokens"), cached, Int(used, "output_tokens"));
            }

            var modelName = root.TryGetProperty("model", out var model) && model.ValueKind == JsonValueKind.String
                ? model.GetString() ?? settings.Model
                : settings.Model;
            return new HelpModelReply(settings.Provider, modelName, content.ToString(), usage);
        }
        catch (JsonException exception)
        {
            throw new HelpModelException("invalid_response", retryable: false, exception);
        }
    }

    internal static JsonObject BuildBody(HelpAssistantModelOptions settings, IReadOnlyList<HelpPromptMessage> messages, int maxOutputTokens)
    {
        var array = new JsonArray();
        foreach (var message in messages)
        {
            array.Add(new JsonObject
            {
                ["role"] = message.Role switch { null => "system", HelpRole.User => "user", _ => "assistant" },
                ["content"] = message.Text
            });
        }

        var body = new JsonObject
        {
            ["model"] = HelpAssistantProviders.ProviderModelName(settings.Provider, settings.Model),
            ["messages"] = array,
            ["response_format"] = new JsonObject { ["type"] = "json_object" }
        };
        // OpenAI's reasoning models take max_completion_tokens; Gemini and most gateways read max_tokens.
        body[settings.Provider == HelpAssistantProviders.OpenAI ? "max_completion_tokens" : "max_tokens"] = maxOutputTokens;
        if (!string.IsNullOrWhiteSpace(settings.ReasoningEffort))
            body["reasoning_effort"] = settings.ReasoningEffort;
        if (settings.Temperature is { } temperature)
            body["temperature"] = temperature;
        return body;
    }

    internal static HelpModelReply Read(string body, HelpAssistantModelOptions settings)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var choice = root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0
                ? choices[0]
                : throw new HelpModelException("no_choice", retryable: false);
            if (choice.TryGetProperty("finish_reason", out var finish) && finish.ValueKind == JsonValueKind.String && finish.GetString() == "length")
                throw new HelpModelException("output_truncated", retryable: false);
            var content = choice.TryGetProperty("message", out var message) &&
                          message.TryGetProperty("content", out var text) && text.ValueKind == JsonValueKind.String
                ? text.GetString() ?? string.Empty
                : string.Empty;
            if (content.Length == 0)
                throw new HelpModelException("empty_output", retryable: false);

            var usage = new HelpModelUsage(0, 0, 0);
            if (root.TryGetProperty("usage", out var used) && used.ValueKind == JsonValueKind.Object)
            {
                var cached = used.TryGetProperty("prompt_tokens_details", out var details) && details.ValueKind == JsonValueKind.Object
                    ? Int(details, "cached_tokens")
                    : 0;
                usage = new HelpModelUsage(Int(used, "prompt_tokens"), cached, Int(used, "completion_tokens"));
            }

            var modelName = root.TryGetProperty("model", out var model) && model.ValueKind == JsonValueKind.String
                ? model.GetString() ?? settings.Model
                : settings.Model;
            return new HelpModelReply(settings.Provider, modelName, content, usage);
        }
        catch (JsonException exception)
        {
            throw new HelpModelException("invalid_response", retryable: false, exception);
        }
    }

    /// <summary>
    /// The provider's error code (<c>error.code</c>, else <c>error.type</c>; OpenAI and Gemini both send one) so the
    /// log says why a call was refused. Only a short word-like token is kept: never the message text or any key.
    /// </summary>
    internal static string? ErrorCode(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement.ValueKind == JsonValueKind.Array && document.RootElement.GetArrayLength() > 0
                ? document.RootElement[0]
                : document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object)
                return null;
            foreach (var name in new[] { "code", "type", "status" })
            {
                if (error.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
                    value.GetString() is { Length: > 0 and <= 60 } text && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'))
                    return text;
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static int Int(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;
}
