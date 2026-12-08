using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinancialCopilot.Application.AI.HelpAssistant;

namespace FinancialCopilot.Infrastructure.AI.HelpAssistant;

/// <summary>
/// Feature 194: the help assistant's own model adapter. One OpenAI-style Chat Completions request serves OpenAI, Gemini
/// (its OpenAI-compatible endpoint) and any compatible gateway; provider, address, key and model come only from
/// <see cref="HelpAssistantOptions"/>, never from the chat's provider registry. No tools, no retry here: the use case
/// decides about the fallback (Release It: one owner of retries).
/// </summary>
public sealed class OpenAiCompatibleHelpAssistantModel(IHttpClientFactory httpClients, HelpAssistantOptions options) : IHelpAssistantModel
{
    public const string PrimaryClient = "HelpAssistant.Primary";
    public const string FallbackClient = "HelpAssistant.Fallback";

    public async Task<HelpModelReply> CompleteAsync(
        HelpModelTarget target, IReadOnlyList<HelpPromptMessage> messages, CancellationToken cancellationToken)
    {
        var settings = target == HelpModelTarget.Primary ? options.Primary : options.Fallback;
        if (!settings.IsConfigured)
            throw new HelpModelException("not_configured", retryable: false);

        var http = httpClients.CreateClient(target == HelpModelTarget.Primary ? PrimaryClient : FallbackClient);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(settings.ResolvedBaseUrl), "chat/completions"))
        {
            Content = JsonContent.Create(BuildBody(settings, messages, options.MaxOutputTokens))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);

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
                throw new HelpModelException($"http_{status}", retryable);
            }

            return Read(body, settings);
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
            ["model"] = settings.Model,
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

    private static int Int(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;
}
