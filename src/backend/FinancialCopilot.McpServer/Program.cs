using System.Globalization;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Text.Unicode;
using System.Threading.RateLimiting;
using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Infrastructure.DataTools;
using FinancialCopilot.Infrastructure.DataTools.Persistence;
using FinancialCopilot.McpServer;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

var builder = WebApplication.CreateBuilder(args);
SapioMcpHost.Configure(builder);
var app = builder.Build();
SapioMcpHost.Map(app);
await app.RunAsync();

/// <summary>Feature 204 MCP host wiring, shared by <c>Program</c> and the tests.</summary>
public static class SapioMcpHost
{
    public const string McpPath = "/mcp";
    public const string FilterLanguageResourceUri = "sapio://filter-language";

    public static void Configure(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        // No appsettings.json in this project: a referencing test project would copy it over the API's. Defaults here;
        // Logging__LogLevel__* environment keys still override them.
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
        var services = builder.Services;
        services.AddOptions<McpHostOptions>()
            .BindConfiguration(McpHostOptions.SectionName)
            .Validate(options => options.GlobalMaxConcurrent is > 0 and <= 256 && options.ToolTimeoutSeconds is > 0 and <= 60 &&
                options.ScreenTimeoutSeconds is > 0 and <= 120 && options.CodalTimeoutSeconds is > 0 and <= 120 &&
                options.AuditRetentionDays is > 0 and <= 3650 &&
                options.MaxRequestBodyBytes is > 1024 and <= 1_048_576, "DataTools:Mcp options out of range.")
            .ValidateOnStart();
        var host = builder.Configuration.GetSection(McpHostOptions.SectionName).Get<McpHostOptions>() ?? new McpHostOptions();
        var main = DataToolsServiceCollectionExtensions.MainConnectionString(builder.Configuration)
            ?? throw new InvalidOperationException("Connection string 'FinancialCopilot' is required.");
        var read = string.IsNullOrWhiteSpace(host.ReadConnectionString) ? main : host.ReadConnectionString;

        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = host.MaxRequestBodyBytes);
        services.AddSapioDataToolsDatabases(read, main);
        services.AddSapioDataTools();
        services.AddHttpContextAccessor();
        services.AddAuthentication(McpClaims.Scheme)
            .AddScheme<AuthenticationSchemeOptions, McpTokenAuthenticationHandler>(McpClaims.Scheme, _ => { });
        services.AddAuthorization();
        services.AddSingleton<ToolCallGuard>();
        services.AddRateLimiter(options => ConfigureLimits(options, host));
        if (host.Enabled)
            services.AddHostedService<McpAuditRetentionService>();

        var serializer = CreateToolSerializer();
        // Registered as factories so the SDK knows which parameters are services (it collects every McpServerTool/Resource).
        services.AddSapioCodalReaders(read, builder.Configuration);
        foreach (var descriptor in DataToolCatalog.All)
            services.AddSingleton(provider => SapioMcpTools.Create(descriptor, serializer, provider));
        services.AddSingleton(provider => FilterLanguageResource(serializer, provider));
        services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation
                {
                    Name = "sapio",
                    Title = "Sapio market data (private pilot)",
                    Version = typeof(SapioMcpHost).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0"
                };
                options.ServerInstructions =
                    "Sapio's Tehran market data tools. Money is in rials. Every market answer states its as-of trading day " +
                    "and why; repeat that date to the user. Use describe_filter_language before writing a screen_market " +
                    "expression; use close_pct (closing price) unless the user asks for the last price (last_pct). " +
                    "Codal/Noavaran tools (shareholders, fund portfolios) return the same figures as Sapio's chat; mind each " +
                    "answer's moneyUnit (IRR rials or IRT tomans). Private pilot: do not share the data outside the pilot.";
            })
            .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
            .WithRequestFilters(filters =>
            {
                filters.AddCallToolFilter(next => (context, cancellationToken) =>
                    context.Services!.GetRequiredService<ToolCallGuard>().Wrap(next)(context, cancellationToken));
                // A client sees only the tools of the data classes its profile allows (design §9).
                filters.AddListToolsFilter(next => async (context, cancellationToken) =>
                {
                    var result = await next(context, cancellationToken);
                    var profile = context.User?.FindFirst(McpClaims.Profile)?.Value;
                    result.Tools = result.Tools
                        .Where(tool => DataToolCatalog.Find(tool.Name) is { } descriptor && McpProfiles.Allows(profile, descriptor.DataSource))
                        .ToList();
                    return result;
                });
            });
    }

    public static void Map(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var host = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<McpHostOptions>>().Value;
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();

        app.MapGet("/health/live", () => Results.Ok(new { status = "live" }));
        app.MapGet("/health/ready", async (DataToolsDbContext db, CancellationToken cancellationToken) =>
            await db.Database.CanConnectAsync(cancellationToken)
                ? Results.Ok(new { status = "ready", mcpEnabled = host.Enabled })
                : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

        if (!host.Enabled)
        {
            app.Logger.LogWarning("Sapio MCP is switched off (DataTools:Mcp:Enabled=false); {Path} answers 503.", McpPath);
            app.Map(McpPath, () => Results.Json(new { error = "Sapio MCP is switched off." }, statusCode: StatusCodes.Status503ServiceUnavailable));
            return;
        }

        app.MapMcp(McpPath).RequireAuthorization(policy => policy
            .AddAuthenticationSchemes(McpClaims.Scheme)
            .RequireAuthenticatedUser()
            .RequireClaim(McpClaims.Profile, McpProfiles.All));
    }

    /// <summary>
    /// JSON options for every tool answer. A resolver is required once the options are frozen by the first
    /// serialization. Persian text is written as UTF-8 letters, not \uXXXX escapes: an escaped letter is six
    /// characters and costs the client model several tokens instead of about one. HTML-sensitive characters
    /// (&lt; &gt; &amp; ' ") are still escaped.
    /// </summary>
    internal static JsonSerializerOptions CreateToolSerializer() =>
        new(JsonSerializerDefaults.Web)
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            Converters = { new PersianLettersStringConverter() }
        };

    private static McpServerResource FilterLanguageResource(JsonSerializerOptions serializer, IServiceProvider services) =>
        McpServerResource.Create(
            (DescribeFilterLanguageTool tool) => JsonSerializer.Serialize(tool.Execute(), serializer),
            new McpServerResourceCreateOptions
            {
                UriTemplate = FilterLanguageResourceUri,
                Name = "filter-language",
                Title = "Market Filter Expression reference",
                Description = "Fields, functions, limits, units and examples of screen_market expressions.",
                MimeType = "application/json",
                Services = services
            });

    /// <summary>
    /// Global concurrency, then per client a one-minute window and a concurrency cap (OQ-518); 429 with Retry-After.
    /// Only <c>/mcp</c> is limited.
    /// </summary>
    private static void ConfigureLimits(RateLimiterOptions options, McpHostOptions host)
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = (context, _) =>
        {
            var seconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
                : 5;
            context.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            return ValueTask.CompletedTask;
        };
        options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
            PartitionedRateLimiter.Create<HttpContext, string>(context => IsMcp(context)
                ? RateLimitPartition.GetConcurrencyLimiter("global", _ => new ConcurrencyLimiterOptions
                {
                    PermitLimit = host.GlobalMaxConcurrent,
                    QueueLimit = 0
                })
                : RateLimitPartition.GetNoLimiter("other")),
            PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                var clientId = McpClaims.ClientIdOf(context.User);
                if (!IsMcp(context) || clientId is null)
                    return RateLimitPartition.GetNoLimiter("anonymous");
                var perMinute = McpClaims.IntOf(context.User, McpClaims.RequestsPerMinute, 30);
                return RateLimitPartition.GetFixedWindowLimiter($"{clientId}:minute:{perMinute}", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = perMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
            }),
            PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                var clientId = McpClaims.ClientIdOf(context.User);
                if (!IsMcp(context) || clientId is null)
                    return RateLimitPartition.GetNoLimiter("anonymous");
                var concurrent = McpClaims.IntOf(context.User, McpClaims.MaxConcurrent, 2);
                return RateLimitPartition.GetConcurrencyLimiter($"{clientId}:concurrent:{concurrent}", _ => new ConcurrencyLimiterOptions
                {
                    PermitLimit = concurrent,
                    QueueLimit = 0
                });
            }));
    }

    private static bool IsMcp(HttpContext context) => context.Request.Path.StartsWithSegments(McpPath, StringComparison.OrdinalIgnoreCase);
}
