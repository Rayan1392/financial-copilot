using FinancialCopilot.TelegramGateway;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
// Bot API request URLs carry the bot token (Telegram and Bale, Feature 202): never log HttpClient requests for them.
builder.Logging.AddFilter("System.Net.Http.HttpClient.TelegramGateway.Telegram", LogLevel.Warning);
builder.Logging.AddFilter("System.Net.Http.HttpClient.TelegramGateway.Bale", LogLevel.Warning);
builder.Services.AddHttpClient();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("telegram-gateway", context => RateLimitPartition.GetFixedWindowLimiter(
        $"{(context.Request.Headers.TryGetValue("X-Gateway-Id", out var gatewayId) ? gatewayId.ToString() : "anonymous")}:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, context.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<TelegramGatewaySettings>>().Value.RateLimitPermitLimit),
            Window = TimeSpan.FromSeconds(Math.Max(1, context.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<TelegramGatewaySettings>>().Value.RateLimitWindowSeconds)),
            QueueLimit = Math.Max(0, context.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<TelegramGatewaySettings>>().Value.RateLimitQueueLimit),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        }));
});
builder.Services.AddOptions<TelegramGatewaySettings>()
    .BindConfiguration(TelegramGatewaySettings.SectionName)
    .Validate(settings => settings.IsValidForStartup(),
        "Enabled polling requires a bot token, HTTPS primary API URL, API key, valid polling/timeouts, and absolute durable state paths. Inbound service identity and secret must be configured together.")
    .ValidateOnStart();
builder.Services.AddSingleton<GatewayRequestAuthenticator>();
builder.Services.AddSingleton<GatewayReplayNonceStore>();
builder.Services.AddSingleton<GatewayIdempotencyStore>();
builder.Services.AddSingleton<TelegramApiClient>();
builder.Services.AddSingleton<PrimaryApiClient>();
builder.Services.AddHealthChecks()
    .AddCheck<PrimaryApiClient>("primary-api-authentication");
builder.Services.AddHostedService<TelegramGatewayPollingWorker>();

// Feature 197: the support bot (@SapioAIBot) for @SapioAI_Support; its own token, offset and idempotency files.
builder.Services.AddOptions<TelegramSupportSettings>()
    .BindConfiguration(TelegramSupportSettings.SectionName)
    .Validate<Microsoft.Extensions.Options.IOptions<TelegramGatewaySettings>>(
        (support, gateway) => support.IsValidForStartup(gateway.Value),
        "Enabled support bot requires its own bot token, the support account's numeric owner id, the gateway's HTTPS primary API URL and key, and absolute state paths different from the main bot's.")
    .ValidateOnStart();
builder.Services.AddSingleton(provider => provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TelegramSupportSettings>>().Value);
builder.Services.AddSingleton<ISupportBotTelegram>(provider =>
{
    var gateway = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TelegramGatewaySettings>>().Value;
    var support = provider.GetRequiredService<TelegramSupportSettings>();
    return new SupportBotTelegram(new TelegramApiClient(provider.GetRequiredService<IHttpClientFactory>(), gateway, support.BotToken));
});
builder.Services.AddSingleton<ISupportBotPrimaryApi>(provider => new SupportBotPrimaryApi(provider.GetRequiredService<PrimaryApiClient>()));
// Polling and the API's resume send share one support idempotency store and one connection rule (answer-on-resume).
builder.Services.AddKeyedSingleton(SupportReplySender.IdempotencyKey, (provider, _) =>
{
    var support = provider.GetRequiredService<TelegramSupportSettings>();
    return new GatewayIdempotencyStore(support.IdempotencyFilePath, provider.GetRequiredService<ILogger<GatewayIdempotencyStore>>(),
        support.IdempotencyMaxEntries);
});
builder.Services.AddSingleton(provider => new SupportConnectionGuard(
    provider.GetRequiredService<ISupportBotTelegram>(), provider.GetRequiredService<TelegramSupportSettings>(), TimeProvider.System));
builder.Services.AddSingleton(provider => new SupportReplySender(
    provider.GetRequiredService<ISupportBotTelegram>(),
    provider.GetRequiredService<TelegramSupportSettings>(),
    provider.GetRequiredService<SupportConnectionGuard>(),
    provider.GetRequiredKeyedService<GatewayIdempotencyStore>(SupportReplySender.IdempotencyKey),
    provider.GetRequiredService<ILogger<SupportReplySender>>()));
builder.Services.AddHostedService(provider => new SupportBotPollingWorker(
    provider.GetRequiredService<ISupportBotTelegram>(),
    provider.GetRequiredService<ISupportBotPrimaryApi>(),
    provider.GetRequiredService<TelegramSupportSettings>(),
    provider.GetRequiredKeyedService<GatewayIdempotencyStore>(SupportReplySender.IdempotencyKey),
    TimeProvider.System,
    provider.GetRequiredService<ILogger<SupportBotPollingWorker>>(),
    provider.GetRequiredService<SupportConnectionGuard>()));

var app = builder.Build();
var gatewaySettings = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<TelegramGatewaySettings>>().Value;
app.Use(async (context, next) =>
{
    if (gatewaySettings.RequireHttps && context.Request.Path.StartsWithSegments("/v1", StringComparison.OrdinalIgnoreCase) && !context.Request.IsHttps)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsync("HTTPS is required.");
        return;
    }
    await next();
});
app.Use(async (context, next) =>
{
    // BUG-113: the signature covers the raw body, which the controller re-reads after model binding.
    if (context.Request.Path.StartsWithSegments("/v1", StringComparison.OrdinalIgnoreCase))
        context.Request.EnableBuffering();
    await next();
});
app.UseRateLimiter();
app.MapHealthChecks("/health");
if (gatewaySettings.HasInboundApiCredentials)
{
    app.MapControllers().RequireRateLimiting("telegram-gateway");
}
app.Run();
