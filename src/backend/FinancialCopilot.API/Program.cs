using FinancialCopilot.API.Middleware;
using FinancialCopilot.API.Security;
using FinancialCopilot.API;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Infrastructure;
using FinancialCopilot.Infrastructure.Authentication.TahlilApp;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.OpenApi;
using Scalar.AspNetCore;
using Serilog;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

//var apiKey = "dev-telegram-worker-key";

//var hash = Convert.ToHexString(
//    System.Security.Cryptography.SHA256.HashData(
//        System.Text.Encoding.UTF8.GetBytes(apiKey)
//        )
//  );

//Environment.SetEnvironmentVariable(
//     "Authentication__ApiKeys__Clients__0__ClientId",
//    "22222222-2222-2222-2222-222222222222", EnvironmentVariableTarget.User
//);

//Environment.SetEnvironmentVariable(
//    "Authentication__ApiKeys__Clients__0__TenantId",
//    "11111111-1111-1111-1111-111111111111",
//    EnvironmentVariableTarget.User
//);

//Environment.SetEnvironmentVariable(
//     "Authentication__ApiKeys__Clients__0__Name",
//    "Telegram Dev Poller",
//    EnvironmentVariableTarget.User
//);

//Environment.SetEnvironmentVariable(
//    "Authentication__ApiKeys__Clients__0__KeySha256",
//    hash,
//    EnvironmentVariableTarget.User
//);

//Environment.SetEnvironmentVariable(
//  "Authentication__ApiKeys__Clients__0__IsActive",
//    "true",
//    EnvironmentVariableTarget.User
//);



var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsDevelopment())
{
    // Preserve the tracked appsettings.Development.json while allowing local secrets.
    // Insert before environment variables and command line so standard ASP.NET Core
    // precedence remains: local JSON < environment variables < command line.
    var environmentVariablesIndex = builder.Configuration.Sources
        .ToList()
        .FindIndex(source =>
            source is Microsoft.Extensions.Configuration.EnvironmentVariables.EnvironmentVariablesConfigurationSource environmentSource &&
            string.IsNullOrEmpty(environmentSource.Prefix));
    builder.Configuration.Sources.Insert(
        environmentVariablesIndex >= 0 ? environmentVariablesIndex : builder.Configuration.Sources.Count,
        new Microsoft.Extensions.Configuration.Json.JsonConfigurationSource
        {
            FileProvider = builder.Environment.ContentRootFileProvider,
            Path = "appsettings.Development.Local.json",
            Optional = true,
            ReloadOnChange = true
        });

    // Keep the configured development key ring at the API content root even when
    // the process is launched from a different working directory.
    var keyRingPath = builder.Configuration["DataProtection:KeyRingPath"];
    if (!string.IsNullOrWhiteSpace(keyRingPath) && !Path.IsPathRooted(keyRingPath))
    {
        builder.Configuration["DataProtection:KeyRingPath"] =
            Path.GetFullPath(keyRingPath, builder.Environment.ContentRootPath);
    }
}

builder.Host.UseSerilog((ctx, lc) => lc.ReadFrom.Configuration(ctx.Configuration));

builder.Services.AddControllers();
builder.Services.AddHealthChecks()
    .AddCheck<FinancialCopilot.API.Health.AiEgressHealthCheck>(
        FinancialCopilot.API.Health.AiEgressHealthCheck.Name,
        tags: [FinancialCopilot.API.Health.AiEgressHealthCheck.Tag]);
FinancialCopilot.Infrastructure.AI.Egress.AiEgressServiceCollectionExtensions.AddAiEgressMonitor(builder.Services);
builder.Services.AddCors(options =>
{
    var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
        ?? ["http://localhost:5173"];
    if (builder.Environment.IsDevelopment())
    {
        // Vite moves the app to 5174 when another project already occupies 5173.
        allowedOrigins = allowedOrigins
            .Append("http://localhost:5174")
            .Append("http://127.0.0.1:5174")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    options.AddPolicy("Frontend", policy =>
        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials());
});
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        var publicServerUrl = builder.Configuration["OpenApi:ServerUrl"];
        if (!string.IsNullOrWhiteSpace(publicServerUrl))
        {
            document.Servers = [new OpenApiServer { Url = publicServerUrl }];
        }

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Enter your JWT (without the 'Bearer ' prefix)"
        };
        return Task.CompletedTask;
    });
    options.AddOperationTransformer((operation, context, _) =>
    {
        var hasAuthorize = context.Description.ActionDescriptor.EndpointMetadata
            .OfType<Microsoft.AspNetCore.Authorization.IAuthorizeData>().Any();
        if (!hasAuthorize) return Task.CompletedTask;
        var requirement = new OpenApiSecurityRequirement();
        requirement[new OpenApiSecuritySchemeReference("Bearer", context.Document)] = [];
        operation.Security = [requirement];
        return Task.CompletedTask;
    });
});
builder.Services.AddFinancialCopilotSecurity(builder.Configuration);
var bankingIndustryGroupId = builder.Configuration.GetValue<Guid>(BankingFinancialReportsConfiguration.ConfigurationKey);
if (bankingIndustryGroupId == Guid.Empty)
{
    throw new InvalidOperationException($"{BankingFinancialReportsConfiguration.ConfigurationKey} must be configured with a non-empty GUID.");
}
builder.Services.AddSingleton(new BankingFinancialReportsConfiguration(bankingIndustryGroupId));
builder.Services.AddFinancialCopilotInfrastructure(builder.Configuration);
builder.Services.AddHostedService<TelegramFinancialStatementReconciliationWorker>();
// Feature 194: deletes help assistant exchanges past HelpAssistant:RetentionDays.
builder.Services.AddHostedService<FinancialCopilot.Infrastructure.AI.HelpAssistant.HelpAssistantRetentionService>();
// Feature 196: deletes option selection snapshots past their expiry (OptionSelection:SnapshotRetentionDays).
builder.Services.AddHostedService<FinancialCopilot.Infrastructure.FinancialData.Options.OptionSelectionSnapshotRetentionService>();
builder.Services.AddTahlilAppIdentity(builder.Configuration);
builder.Services
    .AddOptions<ForwardedHeadersSecurityOptions>()
    .BindConfiguration(ForwardedHeadersSecurityOptions.SectionName)
    .Validate(options => options.IsValid(out _), "Forwarded header trust configuration is invalid.")
    .ValidateOnStart();
var forwardedHeadersSecurity = builder.Configuration
    .GetSection(ForwardedHeadersSecurityOptions.SectionName)
    .Get<ForwardedHeadersSecurityOptions>() ?? new ForwardedHeadersSecurityOptions();
if (!forwardedHeadersSecurity.IsValid(out var forwardedHeadersError))
{
    throw new InvalidOperationException(forwardedHeadersError);
}
builder.Services.Configure<ForwardedHeadersOptions>(forwardedHeadersSecurity.ApplyTo);
builder.Services
    .AddOptions<PublicAuthenticationRateLimitOptions>()
    .BindConfiguration(PublicAuthenticationRateLimitOptions.SectionName)
    .Validate(options => options.PermitLimit is > 0 and <= 1000 && options.WindowSeconds is > 0 and <= 3600,
        "Public authentication rate limits must be positive and bounded.")
    .ValidateOnStart();
builder.Services
    .AddOptions<TahlilAppCreditBalanceRateLimitOptions>()
    .BindConfiguration(TahlilAppCreditBalanceRateLimitOptions.SectionName)
    .Validate(options => options.PermitLimit is > 0 and <= 1000 && options.WindowSeconds is > 0 and <= 3600,
        "TahlilApp credit-balance rate limits must be positive and bounded.")
    .ValidateOnStart();
builder.Services
    .AddOptions<AuthenticatedActorRateLimitOptions>()
    .BindConfiguration(AuthenticatedActorRateLimitOptions.SectionName)
    .Validate(
        options => options.PermitLimit > 0 && options.WindowSeconds > 0,
        "Authenticated actor rate limit settings must be positive.")
    .ValidateOnStart();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(RateLimitPolicies.InAppMessageWrite, RateLimitPolicies.MessageWrite);
    options.AddPolicy(RateLimitPolicies.OptionPracticeWrite, RateLimitPolicies.MessageWrite);
    options.AddPolicy(
        RateLimitPolicies.HelpAssistant,
        context => RateLimitPolicies.HelpAssistantBurst(
            context,
            context.RequestServices.GetRequiredService<FinancialCopilot.Application.AI.HelpAssistant.HelpAssistantOptions>().BurstPerMinute));
    options.AddPolicy(
        RateLimitPolicies.OptionSelectionRecalculate,
        context => RateLimitPolicies.OptionSelectionRecalculations(
            context,
            context.RequestServices.GetRequiredService<FinancialCopilot.Application.FinancialData.Options.Selection.OptionSelectionOptions>().RecalculationsPerMinute));
    options.AddPolicy(
        RateLimitPolicies.AuthenticatedActor,
        context => RateLimitPolicies.Partition(
            context,
            context.RequestServices.GetRequiredService<IOptionsSnapshot<AuthenticatedActorRateLimitOptions>>().Value));
    options.AddPolicy(
        RateLimitPolicies.PublicAuthentication,
        context => RateLimitPolicies.PublicIp(
            context,
            context.RequestServices.GetRequiredService<IOptionsSnapshot<PublicAuthenticationRateLimitOptions>>().Value));
    options.AddPolicy(
        RateLimitPolicies.TahlilAppTopUpPartner,
        context => RateLimitPolicies.PublicIp(
            context,
            new PublicAuthenticationRateLimitOptions { PermitLimit = 60, WindowSeconds = 60 }));
    options.AddPolicy(
        RateLimitPolicies.TahlilAppCreditBalance,
        context =>
        {
            var limits = context.RequestServices.GetRequiredService<IOptionsSnapshot<TahlilAppCreditBalanceRateLimitOptions>>().Value;
            return RateLimitPolicies.PublicIp(context, limits.PermitLimit, limits.WindowSeconds);
        });
});

var app = builder.Build();

var activeAiProvider = app.Services
    .GetRequiredService<IAiModelProviderDiagnostics>()
    .GetActiveProvider(Guid.Empty);
app.Logger.LogInformation(
    "AI model provider initialized. ConfiguredProvider: {ConfiguredProvider}; ActiveProvider: {ActiveProvider}; Model: {Model}; Available: {Available}",
    activeAiProvider.ConfiguredProviderKey ?? "auto",
    activeAiProvider.ProviderKey ?? "none",
    activeAiProvider.ModelKey ?? "none",
    activeAiProvider.Available);
var fundFairUse = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<FinancialCopilot.Infrastructure.Billing.FundFairUseOptions>>().Value;
app.Logger.LogInformation(
    "Fund fair-use limit (Feature 185). Mode: {Mode}; Multiplier: {Multiplier}",
    fundFairUse.Mode,
    fundFairUse.Multiplier);

if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await app.ApplyPendingDatabaseMigrationsAsync();
}

if (forwardedHeadersSecurity.Enabled)
{
    app.UseForwardedHeaders();
}
app.UseSerilogRequestLogging();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<GlobalExceptionMiddleware>();

if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled"))
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseAuthentication();
app.UseCors("Frontend");
app.UseRateLimiter();
app.UseAuthorization();

// Feature 201: /health stays the deploy gate (must be exactly "Healthy"); the AI tunnel has its own endpoint.
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => !check.Tags.Contains(FinancialCopilot.API.Health.AiEgressHealthCheck.Tag)
});
app.MapHealthChecks("/health/ai-egress", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Tags.Contains(FinancialCopilot.API.Health.AiEgressHealthCheck.Tag)
});
app.MapGet("/api/ui/v1/config", (IConfiguration configuration) =>
    Results.Ok(new
    {
        quarterlyFinancialTable = new
        {
            showChart = configuration.GetValue("QuarterlyFinancialTable:ShowChart", true)
        }
    }));
app.MapControllers();

app.Run();

public partial class Program;
