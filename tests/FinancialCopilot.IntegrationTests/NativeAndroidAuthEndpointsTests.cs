using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.API.Controllers;
using FinancialCopilot.Infrastructure.Authentication;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using FinancialCopilot.Infrastructure.Billing.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class NativeAndroidAuthEndpointsTests(PostgreSqlIntegrationFixture postgres)
{
    private readonly string email = $"feature176-{Guid.NewGuid():N}@example.test";
    private const string Password = "StrongAndroidPassword!123";
    private const string Root = "/api/auth/mobile/v1";

    [Fact]
    public async Task Disabled_mobile_login_is_not_available()
    {
        using var factory = new AuthenticationApiFactory();
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync($"{Root}/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SkippableFact]
    public async Task Rotation_is_atomic_and_replay_revokes_only_the_native_family()
    {
        await using var database = await postgres.CreateBillingDatabaseAsync("feature176_auth");
        await using (var auth = database.CreateAuthContext())
        {
            await auth.Database.MigrateAsync();
        }
        using var factory = new NativeAndroidAuthApiFactory(database.ConnectionString);
        var (userId, tenantId) = await SeedAsync(factory);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var phone = await LoginAsync(client);
        var otherPhone = await LoginAsync(client);
        Assert.Equal(userId, phone.User.UserId);
        Assert.Equal(tenantId, phone.User.TenantId);

        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/auth/v1/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", phone.AccessToken);
        using var meResponse = await client.SendAsync(me);
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);

        using var webLogin = await client.PostAsJsonAsync("/api/auth/v1/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, webLogin.StatusCode);
        var webCookie = Assert.Single(webLogin.Headers.GetValues("Set-Cookie")).Split(';', 2)[0];
        var webToken = webCookie.Split('=', 2)[1];

        using var wrongWeb = await WebRefreshAsync(client, $"financial_copilot_refresh={phone.RefreshToken}");
        Assert.Equal(HttpStatusCode.Unauthorized, wrongWeb.StatusCode);
        using var wrongNative = await RefreshAsync(client, webToken);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongNative.StatusCode);

        var attempts = await Task.WhenAll(RefreshAsync(client, phone.RefreshToken), RefreshAsync(client, phone.RefreshToken));
        try
        {
            Assert.Single(attempts, result => result.StatusCode == HttpStatusCode.Unauthorized);
            var winner = Assert.Single(attempts, result => result.StatusCode == HttpStatusCode.OK);
            var replacement = Assert.IsType<NativeAndroidSessionResponse>(await winner.Content.ReadFromJsonAsync<NativeAndroidSessionResponse>());
            using var revoked = await RefreshAsync(client, replacement.RefreshToken);
            Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        }
        finally
        {
            foreach (var response in attempts)
            {
                response.Dispose();
            }
        }

        using var activeWeb = await WebRefreshAsync(client, webCookie);
        Assert.Equal(HttpStatusCode.OK, activeWeb.StatusCode);
        using var activeMobile = await RefreshAsync(client, otherPhone.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, activeMobile.StatusCode);
        var otherReplacement = Assert.IsType<NativeAndroidSessionResponse>(await activeMobile.Content.ReadFromJsonAsync<NativeAndroidSessionResponse>());

        await using (var auth = database.CreateAuthContext())
        {
            var legacyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(otherReplacement.RefreshToken)));
            Assert.False(await auth.RefreshTokens.AnyAsync(row => row.TokenHash == legacyHash));
            var familyCounts = await auth.RefreshTokens.Where(row => row.NativeFamilyId != null)
                .GroupBy(row => row.NativeFamilyId).Select(rows => new { Total = rows.Count(), Active = rows.Count(row => row.RevokedAt == null) })
                .ToArrayAsync();
            Assert.Equal(2, familyCounts.Length);
            Assert.All(familyCounts, counts => Assert.Equal(2, counts.Total));
            Assert.Equal(1, familyCounts.Sum(counts => counts.Active));
        }

        using var firstLogout = await client.PostAsJsonAsync($"{Root}/logout", new { otherReplacement.RefreshToken });
        using var secondLogout = await client.PostAsJsonAsync($"{Root}/logout", new { otherReplacement.RefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, firstLogout.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, secondLogout.StatusCode);
        using var loggedOut = await RefreshAsync(client, otherReplacement.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, loggedOut.StatusCode);
    }

    [SkippableFact]
    public async Task Changes_to_the_security_stamp_end_native_refresh()
    {
        await using var database = await postgres.CreateBillingDatabaseAsync("feature176_stamp");
        await using (var auth = database.CreateAuthContext())
        {
            await auth.Database.MigrateAsync();
        }
        using var factory = new NativeAndroidAuthApiFactory(database.ConnectionString);
        var (userId, _) = await SeedAsync(factory);
        using var client = factory.CreateClient();
        var session = await LoginAsync(client);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FinancialCopilotUser>>();
            var user = Assert.IsType<FinancialCopilotUser>(await users.FindByIdAsync(userId.ToString()));
            Assert.True((await users.UpdateSecurityStampAsync(user)).Succeeded);
        }

        using var response = await RefreshAsync(client, session.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task Session_migration_can_be_reapplied_without_losing_legacy_web_tokens()
    {
        await using var database = await postgres.CreateBillingDatabaseAsync("feature176_migration");
        await using var auth = database.CreateAuthContext();
        await auth.Database.MigrateAsync();

        using var factory = new NativeAndroidAuthApiFactory(database.ConnectionString);
        await SeedAsync(factory);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var webLogin = await client.PostAsJsonAsync("/api/auth/v1/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, webLogin.StatusCode);
        var webCookie = Assert.Single(webLogin.Headers.GetValues("Set-Cookie")).Split(';', 2)[0];

        var predecessor = auth.Database.GetMigrations().Single(id => id.EndsWith("_Feature165InAppMessages", StringComparison.Ordinal));
        await auth.Database.MigrateAsync(predecessor);
        await auth.Database.MigrateAsync();

        using var refresh = await WebRefreshAsync(client, webCookie);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        await LoginAsync(client);
    }

    private async Task<(Guid UserId, Guid TenantId)> SeedAsync(NativeAndroidAuthApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var auth = services.GetRequiredService<AuthDbContext>();
        Assert.True(factory.TestConnectionString == auth.Database.GetConnectionString(), "Auth must use the isolated test database.");
        await services.GetRequiredService<IOwnedIdentityService>().PrepareBaselineAsync(CancellationToken.None);
        var tenantId = await auth.Tenants.Select(tenant => tenant.Id).SingleAsync();
        var users = services.GetRequiredService<UserManager<FinancialCopilotUser>>();
        var user = new FinancialCopilotUser
        {
            Id = Guid.NewGuid(), UserName = email, Email = email, EmailConfirmed = true, IsEnabled = true
        };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, "User")).Succeeded);
        auth.UserTenants.Add(new UserTenantRow { UserId = user.Id, TenantId = tenantId, IsDefault = true });
        await auth.SaveChangesAsync();
        return (user.Id, tenantId);
    }

    private async Task<NativeAndroidSessionResponse> LoginAsync(HttpClient client)
    {
        using var login = await client.PostAsJsonAsync($"{Root}/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.False(login.Headers.Contains("Set-Cookie"));
        Assert.True(login.Headers.CacheControl?.NoStore);
        return Assert.IsType<NativeAndroidSessionResponse>(await login.Content.ReadFromJsonAsync<NativeAndroidSessionResponse>());
    }

    private static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string refreshToken) =>
        client.PostAsJsonAsync($"{Root}/refresh", new { refreshToken });

    private static async Task<HttpResponseMessage> WebRefreshAsync(HttpClient client, string cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/v1/refresh");
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request);
    }

    private sealed class NativeAndroidAuthApiFactory(string connectionString) : AuthenticationApiFactory
    {
        public string TestConnectionString => connectionString;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:NativeAndroid:Enabled"] = "true",
                ["Authentication:Email:Enabled"] = "false",
                ["Authentication:TahlilApp:Enabled"] = "false",
                ["Billing:TahlilAppTopUps:Enabled"] = "false",
                ["ConnectionStrings:FinancialCopilot"] = connectionString,
                ["RateLimiting:PublicAuthentication:PermitLimit"] = "100",
                ["Feature141:Enabled"] = "false"
            }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<AuthDbContext>();
                services.RemoveAll<DbContextOptions<AuthDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AuthDbContext>>();
                services.AddDbContext<AuthDbContext>(options => options.UseNpgsql(connectionString));

                services.RemoveAll<BillingDbContext>();
                services.RemoveAll<DbContextOptions<BillingDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<BillingDbContext>>();
                services.AddDbContext<BillingDbContext>(options => options.UseNpgsql(connectionString));
            });
        }
    }
}
