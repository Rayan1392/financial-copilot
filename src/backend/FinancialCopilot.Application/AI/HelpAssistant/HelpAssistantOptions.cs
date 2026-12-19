namespace FinancialCopilot.Application.AI.HelpAssistant;

/// <summary>
/// Feature 194 settings («دستیار راهنمای ساپیو»). The help assistant has its own model settings and never reads the
/// chat's <c>AiProvider</c> / <c>AiModelProviders</c> sections (Gate A D1). Off by default; off means no model call,
/// no UI and no change anywhere else.
/// </summary>
public sealed class HelpAssistantOptions
{
    public const string SectionName = "HelpAssistant";

    public bool Enabled { get; set; }

    /// <summary>The model the helper asks first.</summary>
    public HelpAssistantModelOptions Primary { get; set; } = new()
    {
        Provider = HelpAssistantProviders.OpenAI,
        Model = "gpt-6-luna",
        ReasoningEffort = "low"
    };

    /// <summary>Optional second model, asked once when the first times out, is rate limited or fails on its side.</summary>
    public HelpAssistantModelOptions Fallback { get; set; } = new();

    public int MaxOutputTokens { get; set; } = 1500;

    /// <summary>
    /// Total time for one question's model work, retries included (BUG-171: 20 → 45 s, so a slow but working path through
    /// the AI egress tunnel still answers).
    /// </summary>
    public int TimeoutSeconds { get; set; } = 45;

    /// <summary>BUG-171: a streamed call with no event within this time is treated as a stuck path and asked once more.</summary>
    public int FirstByteTimeoutSeconds { get; set; } = 15;

    /// <summary>BUG-171: the longest silence between two events of a streamed answer.</summary>
    public int IdleTimeoutSeconds { get; set; } = 15;

    /// <summary>BUG-171: repeats of the same model after a first-byte timeout, while the total budget allows one full wait.</summary>
    public int SilentRetries { get; set; } = 1;

    /// <summary>Repeats of the same model after a quick refusal such as OpenAI's region 403 (BUG-136); 0 = none.</summary>
    public int QuickRefusalRetries { get; set; } = 4;
    public int DailyLimitPerUser { get; set; } = 30;
    public int BurstPerMinute { get; set; } = 5;
    public int GlobalDailyLimit { get; set; } = 3000;
    public int MaxQuestionLength { get; set; } = 500;
    public int MaxHistoryMessages { get; set; } = 6;
    public int MaxHistoryChars { get; set; } = 3000;
    public int RetentionDays { get; set; } = 90;

    /// <summary>Salt of the stored user key hash; empty is allowed (the hash then only hides the raw id from casual reads).</summary>
    public string UserKeySalt { get; set; } = string.Empty;

    /// <summary>Feature 197: the official Telegram support account (Business bot); its own switch, same model settings.</summary>
    public HelpAssistantTelegramSupportOptions TelegramSupport { get; set; } = new();

    public bool HasFallback => Fallback.IsConfigured;

    /// <summary>BUG-171: the limits one <see cref="HelpModelCalls"/> run keeps to.</summary>
    public HelpCallLimits CallLimits => new(
        TimeSpan.FromSeconds(TimeoutSeconds), TimeSpan.FromSeconds(FirstByteTimeoutSeconds), QuickRefusalRetries, SilentRetries);

    /// <summary>Feature 197 FR-3: web and mobile follow <see cref="Enabled"/>; Telegram support follows its own switch only.</summary>
    public bool IsChannelEnabled(string channel) =>
        channel == HelpChannels.TelegramSupport ? TelegramSupport.Enabled : Enabled;

    /// <summary>Free answers per asker and Tehran day on the channel.</summary>
    public int DailyLimitFor(string channel) =>
        channel == HelpChannels.TelegramSupport ? TelegramSupport.DailyLimitPerChat : DailyLimitPerUser;

    /// <summary>Fails start-up on a wrong value, but only while the helper is on, so an unused section never blocks a deploy.</summary>
    public void Validate()
    {
        if (TelegramSupport.Enabled)
            TelegramSupport.Validate();
        if (!Enabled && !TelegramSupport.Enabled)
            return;
        Primary.Validate("HelpAssistant:Primary", required: true);
        Fallback.Validate("HelpAssistant:Fallback", required: false);
        Range(MaxOutputTokens, 100, 4000, nameof(MaxOutputTokens));
        Range(TimeoutSeconds, 5, 90, nameof(TimeoutSeconds));
        Range(FirstByteTimeoutSeconds, 2, 60, nameof(FirstByteTimeoutSeconds));
        Range(IdleTimeoutSeconds, 2, 60, nameof(IdleTimeoutSeconds));
        Range(SilentRetries, 0, 2, nameof(SilentRetries));
        if (FirstByteTimeoutSeconds > TimeoutSeconds)
            throw new InvalidOperationException("HelpAssistant:FirstByteTimeoutSeconds must not be more than TimeoutSeconds.");
        Range(QuickRefusalRetries, 0, 6, nameof(QuickRefusalRetries));
        Range(DailyLimitPerUser, 0, 1000, nameof(DailyLimitPerUser));
        Range(BurstPerMinute, 1, 120, nameof(BurstPerMinute));
        Range(GlobalDailyLimit, 0, 1_000_000, nameof(GlobalDailyLimit));
        Range(MaxQuestionLength, 20, 2000, nameof(MaxQuestionLength));
        Range(MaxHistoryMessages, 0, 20, nameof(MaxHistoryMessages));
        Range(MaxHistoryChars, 0, 20000, nameof(MaxHistoryChars));
        Range(RetentionDays, 1, 3650, nameof(RetentionDays));
    }

    private static void Range(int value, int min, int max, string name)
    {
        if (value < min || value > max)
            throw new InvalidOperationException($"HelpAssistant:{name} must be between {min} and {max}.");
    }
}

/// <summary>Feature 197 settings of the Telegram support channel («پشتیبان هوشمند تلگرام»). Off by default.</summary>
public sealed class HelpAssistantTelegramSupportOptions
{
    public bool Enabled { get; set; }

    /// <summary>AI answers per Telegram chat and Tehran day (Gate A Q5).</summary>
    public int DailyLimitPerChat { get; set; } = 20;

    /// <summary>AI answers per chat per minute, a guard against loops and floods.</summary>
    public int BurstPerMinute { get; set; } = 5;

    /// <summary>A human agent's message in the chat pauses AI there for this long, renewed per message (Gate A Q2).</summary>
    public int HumanReplyPauseHours { get; set; } = 12;

    /// <summary>Earlier exchanges older than this are not context any more (Gate A Q8).</summary>
    public int HistoryMinutes { get; set; } = 60;

    /// <summary>Address that the answer's /paths link to.</summary>
    public string PublicSiteUrl { get; set; } = "https://sapioai.ir";

    public TimeSpan HumanReplyPause => TimeSpan.FromHours(HumanReplyPauseHours);
    public TimeSpan HistoryWindow => TimeSpan.FromMinutes(HistoryMinutes);

    internal void Validate()
    {
        Check(DailyLimitPerChat, 0, 1000, nameof(DailyLimitPerChat));
        Check(BurstPerMinute, 1, 60, nameof(BurstPerMinute));
        Check(HumanReplyPauseHours, 1, 24 * 30, nameof(HumanReplyPauseHours));
        Check(HistoryMinutes, 1, 24 * 60, nameof(HistoryMinutes));
        if (!Uri.TryCreate(PublicSiteUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.AbsolutePath != "/")
            throw new InvalidOperationException("HelpAssistant:TelegramSupport:PublicSiteUrl must be an absolute https site root.");
    }

    private static void Check(int value, int min, int max, string name)
    {
        if (value < min || value > max)
            throw new InvalidOperationException($"HelpAssistant:TelegramSupport:{name} must be between {min} and {max}.");
    }
}

/// <summary>One model of the helper: provider family, address, key and model name. All of it is configuration.</summary>
public sealed class HelpAssistantModelOptions
{
    /// <summary><see cref="HelpAssistantProviders"/>: OpenAI, Gemini, OpenAICompatible (any Chat Completions service) or Arvan.</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Empty = the provider's public address (<see cref="HelpAssistantProviders.DefaultBaseUrl"/>).</summary>
    public string BaseUrl { get; set; } = string.Empty;

    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;

    /// <summary>Optional: low/medium/high for reasoning models; empty = not sent.</summary>
    public string ReasoningEffort { get; set; } = string.Empty;

    /// <summary>Optional; null = not sent.</summary>
    public double? Temperature { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Provider) && !string.IsNullOrWhiteSpace(Model);

    public string ResolvedBaseUrl =>
        string.IsNullOrWhiteSpace(BaseUrl) ? HelpAssistantProviders.DefaultBaseUrl(Provider) ?? string.Empty : EnsureSlash(BaseUrl.Trim());

    internal void Validate(string section, bool required)
    {
        if (!required && !IsConfigured && string.IsNullOrWhiteSpace(ApiKey) && string.IsNullOrWhiteSpace(BaseUrl))
            return;
        if (!HelpAssistantProviders.IsKnown(Provider))
            throw new InvalidOperationException($"{section}:Provider must be one of {string.Join(", ", HelpAssistantProviders.All)}.");
        if (string.IsNullOrWhiteSpace(Model))
            throw new InvalidOperationException($"{section}:Model is required.");
        if (string.IsNullOrWhiteSpace(ApiKey))
            throw new InvalidOperationException($"{section}:ApiKey is required while HelpAssistant:Enabled is true.");
        if (!Uri.TryCreate(ResolvedBaseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException($"{section}:BaseUrl must be an absolute https address (required for OpenAICompatible).");
        if (Temperature is < 0 or > 2)
            throw new InvalidOperationException($"{section}:Temperature must be between 0 and 2.");
        if (!string.IsNullOrWhiteSpace(ReasoningEffort) && ReasoningEffort is not ("minimal" or "low" or "medium" or "high" or "none"))
            throw new InvalidOperationException($"{section}:ReasoningEffort must be empty, none, minimal, low, medium or high.");
    }

    private static string EnsureSlash(string value) => value.EndsWith('/') ? value : value + "/";
}

public static class HelpAssistantProviders
{
    public const string OpenAI = "OpenAI";
    public const string Gemini = "Gemini";
    public const string OpenAICompatible = "OpenAICompatible";

    /// <summary>Feature 195: ArvanCloud AI gateway (Responses API, <c>Authorization: apikey</c>).</summary>
    public const string Arvan = "Arvan";

    public static IReadOnlyList<string> All { get; } = [OpenAI, Gemini, OpenAICompatible, Arvan];

    /// <summary>
    /// Providers asked through the Responses API (<c>/responses</c>) rather than Chat Completions. Change
    /// «claude-chat-fallback»: ArvanCloud's Claude models answer only Chat Completions.
    /// </summary>
    public static bool UsesResponsesApi(string? provider, string? model = null) =>
        provider is OpenAI ||
        (provider is Arvan && !(model ?? string.Empty).Trim().StartsWith("claude-", StringComparison.OrdinalIgnoreCase));

    /// <summary>The Authorization scheme of the provider: ArvanCloud wants <c>apikey</c>, the rest <c>Bearer</c>.</summary>
    public static string AuthScheme(string? provider) => provider == Arvan ? "apikey" : "Bearer";

    /// <summary>
    /// Feature 195 (FR-2, FR-9): ArvanCloud spells the OpenAI models its own way; the configured logical name is
    /// translated so HELP_ASSISTANT_MODEL=gpt-6-luna works on both providers. Other names are sent unchanged.
    /// </summary>
    public static string ProviderModelName(string? provider, string model) =>
        provider == Arvan
            ? model.Trim().ToLowerInvariant() switch
            {
                "gpt-6-luna" => "GPT-6-Luna",
                "gpt-6.2-sol" => "GPT-6.2-Sol",
                _ => model.Trim()
            }
            : model.Trim();

    public static bool IsKnown(string? provider) => provider is not null && All.Contains(provider, StringComparer.Ordinal);

    /// <summary>Public Chat Completions addresses; Gemini's is its OpenAI-compatible endpoint.</summary>
    public static string? DefaultBaseUrl(string? provider) => provider switch
    {
        OpenAI => "https://api.openai.com/v1/",
        Gemini => "https://generativelanguage.googleapis.com/v1beta/openai/",
        Arvan => "https://api.arvancloudai.ir/v1/",
        _ => null
    };
}
