using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace FinancialCopilot.IntegrationTests;

public sealed class AuthenticationEndpointTests : IClassFixture<BillingApiFactory>
{
    private readonly BillingApiFactory _factory;

    public AuthenticationEndpointTests(BillingApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AiQuery_WithoutCredentials_ReturnsUnauthorized()
    {
        using var client = _factory.CreateClient();

        using var response = await client.PostAsync("/api/ai/v1/query", null, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/ai/v1/conversations")]
    [InlineData("/api/ai/v1/conversations/6fcebf13-c238-4798-90aa-57d01f778ef0")]
    [InlineData("/api/ai/v1/conversations/6fcebf13-c238-4798-90aa-57d01f778ef0/messages")]
    public async Task ConversationEndpoints_WithoutCredentials_ReturnUnauthorized(string path)
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(path, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AiQuery_WithValidWebAppJwt_CanReachAiFacadeEndpoints()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _factory.CreateWebAppToken(includeTenant: true));

        // Authenticated WebApp JWT reaches the conversations endpoint (returns empty list, not 401/403).
        using var response = await client.GetAsync("/api/ai/v1/conversations", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AiQuery_WithJwtMissingTenantContext_ReturnsForbidden()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _factory.CreateWebAppToken(includeTenant: false));

        using var response = await client.PostAsync("/api/ai/v1/query", null, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AiQuery_WithValidApiKey_CanReachAiFacadeEndpoints()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        // Authenticated API-key client reaches the conversations endpoint (returns empty list, not 401/403).
        using var response = await client.GetAsync("/api/ai/v1/conversations", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ConversationHistory_WithValidApiKey_ReturnsEmptyCollection()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.GetAsync("/api/ai/v1/conversations", CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(document.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task AiQuery_WithInvalidApiKey_ReturnsUnauthorized()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", "invalid-key");

        using var response = await client.PostAsync("/api/ai/v1/query", null, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ApiClientUsage_WithWebAppJwt_ReturnsForbidden()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _factory.CreateWebAppToken(includeTenant: true));

        using var response = await client.GetAsync(
            $"/api/v1/usage/api-client/{AuthenticationApiFactory.ClientId}",
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ApiClientUsage_WithMatchingApiKeyActor_ReturnsScopedUsage()
    {
        await _factory.ResetBillingDataAsync();
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.GetAsync(
            $"/api/v1/usage/api-client/{AuthenticationApiFactory.ClientId}",
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ApiClientUsage_WithDifferentApiClientId_ReturnsForbidden()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.GetAsync(
            $"/api/v1/usage/api-client/{Guid.NewGuid()}",
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        return await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
    }
}

public sealed class RateLimitEndpointTests : IClassFixture<RateLimitedAuthenticationApiFactory>
{
    private readonly RateLimitedAuthenticationApiFactory _factory;

    public RateLimitEndpointTests(RateLimitedAuthenticationApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AiQuery_RateLimitIsPartitionedByAuthenticatedActor()
    {
        using var apiClient = _factory.CreateClient();
        apiClient.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        using var userClient = _factory.CreateClient();
        userClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _factory.CreateWebAppToken(includeTenant: true));

        using var firstClientResponse = await apiClient.PostAsync("/api/ai/v1/query", null, CancellationToken.None);
        using var secondClientResponse = await apiClient.PostAsync("/api/ai/v1/query", null, CancellationToken.None);
        using var userResponse = await userClient.PostAsync("/api/ai/v1/query", null, CancellationToken.None);

        Assert.NotEqual(HttpStatusCode.TooManyRequests, firstClientResponse.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, secondClientResponse.StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, userResponse.StatusCode);
    }
}

public class AuthenticationApiFactory : WebApplicationFactory<Program>
{
    public const string ApiKey = "integration-client-secret";
    public static readonly Guid TenantId = Guid.Parse("39fd0553-95fb-4882-ae72-d96e67320611");
    public static readonly Guid ClientId = Guid.Parse("eb93553e-504c-4131-9145-6258b968f1c5");
    public static readonly Guid UserId = Guid.Parse("fc3b4b7b-61cf-4295-aa53-5273e4c0d5a0");
    private const string Issuer = "FinancialCopilot.Tests";
    private const string Audience = "FinancialCopilot.Tests.Web";
    private const string SigningKey = "integration-test-signing-key-with-more-than-32-characters";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Feature 159: tests never inherit the local Development capability source map
        // (appsettings.Development.json maps comprehensive_analysis for local runs); a test host that
        // needs the map sets it after calling this base.
        builder.UseSetting("FinancialData:CapabilitySources:comprehensive_analysis", string.Empty);
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            var keyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ApiKey)));
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:JwtBearer:Issuer"] = Issuer,
                ["Authentication:JwtBearer:Audience"] = Audience,
                ["Authentication:JwtBearer:SigningKey"] = SigningKey,
                ["Authentication:JwtBearer:RequireHttpsMetadata"] = "false",
                // Feature 178: tests add companies while the host is running; the symbol catalog is read without
                // caching here so a company is resolvable as soon as it is saved. The cache has its own unit tests.
                ["CanonicalEntityResolution:CatalogRefreshMinutes"] = "0",
                // Feature 178 slice 2: the question rewrite is an extra model call per not-understood question. Existing
                // tests count model calls and expect their own refusal/clarification text, so it is off here; the slice 2
                // tests turn it on in their own host (later configuration wins).
                ["QuestionUnderstanding:SecondAttemptEnabled"] = "false",
                // appsettings.json enables TahlilApp against the real api.tahlilapp.com. No test may reach it: a host
                // that tests TahlilApp sets its own fake BaseUrl (later configuration wins).
                ["Authentication:TahlilApp:BaseUrl"] = "https://tahlilapp.invalid/api/",
                // Legacy auth fixtures exercise account flows with explicitly open test registration.
                ["Authentication:OwnedIdentity:PublicRegistrationEnabled"] = "true",
                // Keep the production-configured client intact and append a test-only,
                // unrestricted client. Overwriting index 0 leaves its production path
                // prefixes bound and causes valid test requests to authenticate then fail.
                ["Authentication:ApiKeys:Clients:1:ClientId"] = ClientId.ToString(),
                ["Authentication:ApiKeys:Clients:1:TenantId"] = TenantId.ToString(),
                ["Authentication:ApiKeys:Clients:1:Name"] = "Integration Client",
                ["Authentication:ApiKeys:Clients:1:KeySha256"] = keyHash,
                ["Authentication:ApiKeys:Clients:1:IsActive"] = "true",
                ["Database:ApplyMigrationsOnStartup"] = "false"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            // API integration fixtures inherit this factory and often substitute stores.
            // Keep production database workers out of these HTTP test hosts so they cannot
            // start against default PostgreSQL registrations and stop TestServer. This
            // override affects test hosts only; production worker registrations are intact.
            services.RemoveAll<Microsoft.Extensions.Hosting.IHostedService>();
        });
    }

    public string CreateWebAppToken(
        bool includeTenant,
        bool billingAdmin = false,
        bool dataAdmin = false,
        IReadOnlyCollection<string>? permissions = null)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, UserId.ToString())
        };

        if (includeTenant)
        {
            claims.Add(new Claim(FinancialCopilotClaimTypes.TenantId, TenantId.ToString()));
        }

        if (billingAdmin)
        {
            claims.Add(new Claim("role", "BillingAdmin"));
        }

        if (dataAdmin)
        {
            claims.Add(new Claim("role", "DataAdmin"));
        }
        if (permissions is not null)
        {
            claims.AddRange(permissions.Select(permission =>
                new Claim(FinancialCopilotClaimTypes.Permission, permission)));
        }

        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
                SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

public sealed class RateLimitedAuthenticationApiFactory : AuthenticationApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:AuthenticatedActor:PermitLimit"] = "1",
                ["RateLimiting:AuthenticatedActor:WindowSeconds"] = "60"
            });
        });
    }
}
