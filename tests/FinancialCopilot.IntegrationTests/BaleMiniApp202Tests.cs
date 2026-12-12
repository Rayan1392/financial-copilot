using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Infrastructure.Authentication;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature 202: the Bale Mini App endpoints (api/auth/v1/bale-mini-app) beside Telegram's.</summary>
public sealed class BaleMiniApp202Tests : IClassFixture<BaleMiniAppApiFactory>, IClassFixture<TelegramMiniAppApiFactory>
{
    private const string Password = "StrongPassword!123";
    private readonly BaleMiniAppApiFactory _factory;
    private readonly TelegramMiniAppApiFactory _baleOff;

    public BaleMiniApp202Tests(BaleMiniAppApiFactory factory, TelegramMiniAppApiFactory baleOff)
    {
        _factory = factory;
        _baleOff = baleOff;
    }

    [Fact]
    public async Task Bale_routes_answer_404_while_bale_is_off()
    {
        using var client = _baleOff.CreateClient();
        using var status = await client.GetAsync("/api/auth/v1/bale-mini-app/status");
        using var json = await ReadJsonAsync(status);
        Assert.False(json.RootElement.GetProperty("enabled").GetBoolean());

        using var session = await client.PostAsJsonAsync(
            "/api/auth/v1/bale-mini-app/session",
            new { initData = BaleInitDataTestSigner.Build(DateTimeOffset.UtcNow, 202001) });
        Assert.Equal(HttpStatusCode.NotFound, session.StatusCode);

        using var other = await client.GetAsync("/api/auth/v1/whatsapp-mini-app/status");
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }

    [Fact]
    public async Task Bale_user_links_from_the_mini_app_then_signs_in_without_admin_roles()
    {
        using var web = _factory.CreateClient();
        var userId = await SignUpAsync(web);
        await MakeAdminAsync(userId);
        using (var link = await web.PostAsJsonAsync(
            "/api/auth/v1/bale-mini-app/link",
            new { initData = BaleInitDataTestSigner.Build(DateTimeOffset.UtcNow, 202101) }))
        {
            Assert.True(link.StatusCode == HttpStatusCode.OK, await link.Content.ReadAsStringAsync());
        }

        using var anonymous = _factory.CreateClient();
        using var signIn = await anonymous.PostAsJsonAsync(
            "/api/auth/v1/bale-mini-app/session",
            new { initData = BaleInitDataTestSigner.Build(DateTimeOffset.UtcNow, 202101, "chat") });
        using var session = await ReadJsonAsync(signIn);
        Assert.True(signIn.StatusCode == HttpStatusCode.OK, session.RootElement.ToString());
        Assert.Equal(userId, session.RootElement.GetProperty("user").GetProperty("userId").GetGuid());
        Assert.Equal("chat", session.RootElement.GetProperty("startParameter").GetString());
        Assert.DoesNotContain("SuperAdmin", Roles(session.RootElement));
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(session.RootElement.GetProperty("accessToken").GetString());
        Assert.Equal("bale-mini-app", jwt.Claims.Single(claim => claim.Type == "amr").Value);

        var cookie = signIn.Headers.GetValues("Set-Cookie").First().Split(';')[0];
        using var refreshRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/v1/refresh");
        refreshRequest.Headers.Add("Cookie", cookie);
        using var refresh = await anonymous.SendAsync(refreshRequest);
        using var refreshed = await ReadJsonAsync(refresh);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        Assert.DoesNotContain("SuperAdmin", Roles(refreshed.RootElement));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var row = await db.TelegramAccountLinks.SingleAsync(item => item.TelegramUserId == 202101 && item.RevokedAtUtc == null);
        Assert.Equal("Bale", row.Platform);
    }

    [Fact]
    public async Task A_bale_link_does_not_sign_in_the_same_numeric_id_on_telegram_and_vice_versa()
    {
        using var web = _factory.CreateClient();
        await SignUpAsync(web);
        using (var link = await web.PostAsJsonAsync(
            "/api/auth/v1/bale-mini-app/link",
            new { initData = BaleInitDataTestSigner.Build(DateTimeOffset.UtcNow, 202201) }))
        {
            Assert.Equal(HttpStatusCode.OK, link.StatusCode);
        }

        using var anonymous = _factory.CreateClient();
        using var telegram = await anonymous.PostAsJsonAsync(
            "/api/auth/v1/telegram-mini-app/session",
            new { initData = TelegramInitDataTestSigner.Build(DateTimeOffset.UtcNow, 202201) });
        Assert.Equal(HttpStatusCode.NotFound, telegram.StatusCode);

        using var unlinked = await anonymous.PostAsJsonAsync(
            "/api/auth/v1/bale-mini-app/session",
            new { initData = BaleInitDataTestSigner.Build(DateTimeOffset.UtcNow, 202299) });
        using var problem = await ReadJsonAsync(unlinked);
        Assert.Equal(HttpStatusCode.NotFound, unlinked.StatusCode);
        Assert.EndsWith("bale-not-linked", problem.RootElement.GetProperty("type").GetString(), StringComparison.Ordinal);

        // Telegram-signed data is not valid Bale data (different signature scheme and key).
        using var crossed = await anonymous.PostAsJsonAsync(
            "/api/auth/v1/bale-mini-app/session",
            new { initData = TelegramInitDataTestSigner.Build(DateTimeOffset.UtcNow, 202201) });
        Assert.Equal(HttpStatusCode.Unauthorized, crossed.StatusCode);
    }

    private static string?[] Roles(JsonElement root) =>
        root.GetProperty("user").GetProperty("roles").EnumerateArray().Select(role => role.GetString()).ToArray();

    private async Task MakeAdminAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FinancialCopilotUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<FinancialCopilotRole>>();
        if (!await roles.RoleExistsAsync("SuperAdmin"))
        {
            await roles.CreateAsync(new FinancialCopilotRole { Id = Guid.NewGuid(), Name = "SuperAdmin" });
        }
        await users.AddToRoleAsync((await users.FindByIdAsync(userId.ToString()))!, "SuperAdmin");
    }

    private async Task<Guid> SignUpAsync(HttpClient client)
    {
        var email = $"bale-mini-app-{Guid.NewGuid():N}@example.test";
        using var register = await client.PostAsJsonAsync("/api/auth/v1/register", new { email, password = Password });
        register.EnsureSuccessStatusCode();
        Guid userId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
            var user = await db.Users.SingleAsync(row => row.Email == email);
            user.EmailVerificationRequired = false;
            userId = user.Id;
            await db.SaveChangesAsync();
        }
        using var login = await client.PostAsJsonAsync("/api/auth/v1/login", new { email, password = Password });
        using var session = await ReadJsonAsync(login);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            session.RootElement.GetProperty("accessToken").GetString());
        return userId;
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonDocument.ParseAsync(stream);
    }
}

public sealed class BaleMiniAppApiFactory : OwnedIdentityApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Bale:Enabled"] = "true",
                ["Authentication:BaleMiniApp:Enabled"] = "true",
                ["Authentication:BaleMiniApp:BotToken"] = BaleInitDataTestSigner.BotToken,
                ["Authentication:TelegramMiniApp:Enabled"] = "true",
                ["Authentication:TelegramMiniApp:BotId"] = TelegramInitDataTestSigner.BotId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Authentication:TelegramMiniApp:PublicKeyHex"] = TelegramInitDataTestSigner.PublicKeyHex
            }));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<AuthDbContext>();
            services.RemoveAll<DbContextOptions<AuthDbContext>>();
            services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<AuthDbContext>>();
            services.AddDbContext<AuthDbContext>(options => options.UseInMemoryDatabase("bale-mini-app-auth"));
        });
    }
}
