using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinancialCopilot.Application.AI.HelpAssistant;

namespace FinancialCopilot.Infrastructure.AI.HelpAssistant;

/// <summary>
/// Feature 194: the help assistant's own model adapter. OpenAI gets one Responses API request (<c>/v1/responses</c>, as
/// the main chat uses; a key may allow only that endpoint). Gemini (its OpenAI-compatible endpoint) and any compatible
/// gateway get one Chat Completions request; provider, address, key and model come only from
/// <see cref="HelpAssistantOptions"/>, never from the chat's provider registry. No tools, no retry here: the use case
/// decides about the fallback (Release It: one owner of retries).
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
        var responsesApi = UsesResponsesApi(settings);
        using var request = new HttpRequestMessage(HttpMethod.Post,
            new Uri(new Uri(settings.ResolvedBaseUrl), responsesApi ? "responses" : "chat/completions"))
        {
            Content = JsonContent.Create(responsesApi
                ? BuildResponsesBody(settings, messages, options.MaxOutputTokens)
                : BuildBody(settings, messages, options.MaxOutputTokens))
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
            throw new HelpModelException("timeout", retryable: true, exception);
        }
        catch (HttpRequestException exception)
        {
            throw new HelpModelException("network", retryable: true, exception);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                var retryable = response.StatusCode == HttpStatusCode.TooManyRequests || status >= 500;
                var code = ErrorCode(body);
                // BUG-136: OpenAI refuses some calls from the production IP by region and accepts the same call a moment
                // later, so that refusal is repeated (bounded) and may also go to the fallback.
                var regionRefusal = response.StatusCode == HttpStatusCode.Forbidden && code == RegionRefusalCode;
                throw new HelpModelException(code is null ? $"http_{status}" : $"http_{status}:{code}",
                    retryable || regionRefusal, quickRefusal: regionRefusal);
            }

            return responsesApi ? ReadResponses(body, settings) : Read(body, settings);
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
