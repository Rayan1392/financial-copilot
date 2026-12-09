using FinancialCopilot.TelegramGateway;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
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

// Feature 197: the support bot (@SapioSupportAIBot) for @SapioAI_Support; its own token, offset and idempotency files.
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
builder.Services.AddHostedService(provider =>
{
    var support = provider.GetRequiredService<TelegramSupportSettings>();
    return new SupportBotPollingWorker(
        provider.GetRequiredService<ISupportBotTelegram>(),
        provider.GetRequiredService<ISupportBotPrimaryApi>(),
        support,
        new GatewayIdempotencyStore(support.IdempotencyFilePath, provider.GetRequiredService<ILogger<GatewayIdempotencyStore>>(),
            support.IdempotencyMaxEntries),
        TimeProvider.System,
        provider.GetRequiredService<ILogger<SupportBotPollingWorker>>());
});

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
