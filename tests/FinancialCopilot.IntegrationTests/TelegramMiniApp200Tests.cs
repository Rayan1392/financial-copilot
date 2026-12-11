using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Infrastructure.Authentication;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.TestHost;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature 200: Telegram Mini App sign-in and link endpoints (AC-1 … AC-6).</summary>
public sealed class TelegramMiniApp200Tests : IClassFixture<TelegramMiniAppApiFactory>
{
    private const string Password = "StrongPassword!123";
    private readonly TelegramMiniAppApiFactory _factory;

    public TelegramMiniApp200Tests(TelegramMiniAppApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Linked_telegram_user_signs_in_and_unlinked_user_does_not()
    {
        using var web = _factory.CreateClient();
        var (userId, _) = await SignUpAsync(web);
        await LinkAsync(web, 200101);

        using var anonymous = _factory.CreateClient();
        using var signIn = await anonymous.PostAsJsonAsync(
            "/api/auth/v1/telegram-mini-app/session",
            new { initData = TelegramInitDataTestSigner.Build(DateTimeOffset.UtcNow, 200101, "chat") });
        using var session = await ReadJsonAsync(signIn);
        Assert.True(signIn.StatusCode == HttpStatusCode.OK, session.RootElement.ToString());
        Assert.Equal(userId, session.RootElement.GetProperty("user").GetProperty("userId").GetGuid());
        Assert.Equal("chat", session.RootElement.GetProperty("startParameter").GetString());
        Assert.Contains(signIn.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("financial_copilot_refresh=", StringComparison.Ordinal));
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(session.RootElement.GetProperty("accessToken").GetString());
        Assert.Equal("telegram-mini-app", jwt.Claims.Single(claim => claim.Type == "amr").Value);

        using var unlinked = await anonymous.PostAsJsonAsync(
            "/api/auth/v1/telegram-mini-app/session",
            new { initData = TelegramInitDataTestSigner.Build(DateTimeOffset.UtcNow, 200199) });
        using var problem = await ReadJsonAsync(unlinked);
        Assert.Equal(HttpStatusCode.NotFound, unlinked.StatusCode);
        Assert.EndsWith("telegram-not-linked", problem.RootElement.GetProperty("type").GetString(), StringComparison.Ordinal);
        Assert.False(problem.RootElement.TryGetProperty("user", out _));
    }

    [Fact]
    public async Task Status_reports_the_switch()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync("/api/auth/v1/telegram-mini-app/status");
        using var json = await ReadJsonAsync(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(json.RootElement.GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task Invalid_or_expired_init_data_gets_no_session()
    {
        using var client = _factory.CreateClient();
        foreach (var initData in new[]
        {
            TelegramInitDataTestSigner.Build(DateTimeOffset.UtcNow.AddHours(-2), 200201),
            TelegramInitDataTestSigner.Build(DateTimeOffset.UtcNow, 200201, tamperAfterSigning: fields => fields["chat_type"] = "group"),
            "auth_date=1&signature=x"
        })
        {
            using var response = await client.PostAsJsonAsync("/api/auth/v1/telegram-mini-app/session", new { initData });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }
    }

    [Fact]
    public async Task Admin_signed_in_from_telegram_gets_no_admin_roles()
    {
        using var web = _factory.CreateClient();
        var (userId, _) = await SignUpAsync(web);
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FinancialCopilotUser>>();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<FinancialCopilotRole>>();
            if (!await roles.RoleExistsAsync("SuperAdmin"))
            {
                await roles.CreateAsync(new FinancialCopilotRole { Id = Guid.NewGuid(), Name = "SuperAdmin" });
            }
            await users.AddToRoleAsync((await users.FindByIdAsync(userId.ToString()))!, "SuperAdmin");
        }
        await LinkAsync(web, 200301);

        using var anonymous = _factory.CreateClient();
        using var signIn = await anonymous.PostAsJsonAsync(
            "/api/auth/v1/telegram-mini-app/session",
            new { initData = TelegramInitDataTestSigner.Build(DateTimeOffset.UtcNow, 200301) });
        using var session = await ReadJsonAsync(signIn);
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        var roleNames = session.RootElement.GetProperty("user").GetProperty("roles").EnumerateArray().Select(role => role.GetString()).ToArray();
        Assert.DoesNotContain("SuperAdmin", roleNames);

        var cookie = signIn.Headers.GetValues("Set-Cookie").First().Split(';')[0];
        using var refreshRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/v1/refresh");
        refreshRequest.Headers.Add("Cookie", cookie);
        using var refresh = await anonymous.SendAsync(refreshRequest);
        using var refreshed = await ReadJsonAsync(refresh);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        Assert.DoesNotContain(
            "SuperAdmin",
            refreshed.RootElement.GetProperty("user").GetProperty("roles").EnumerateArray().Select(role => role.GetString()));
    }

    [Fact]
    public async Task Link_is_idempotent_and_refuses_conflicts()
    {
        using var first = _factory.CreateClient();
        await SignUpAsync(first);
        using var linked = await PostLinkAsync(first, 200401);
        using var repeat = await PostLinkAsync(first, 200401);
        using var otherTelegram = await PostLinkAsync(first, 200402);
        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        Assert.True((await ReadJsonAsync(repeat)).RootElement.GetProperty("alreadyLinked").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, otherTelegram.StatusCode);

        using var second = _factory.CreateClient();
        await SignUpAsync(second);
        using var takenTelegram = await PostLinkAsync(second, 200401);
        Assert.Equal(HttpStatusCode.Conflict, takenTelegram.StatusCode);

        using var anonymous = _factory.CreateClient();
        using var unauthenticated = await anonymous.PostAsJsonAsync(
            "/api/auth/v1/telegram-mini-app/link",
            new { initData = TelegramInitDataTestSigner.Build(DateTimeOffset.UtcNow, 200403) });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        Assert.Equal(1, await db.TelegramAccountLinks.CountAsync(row => row.TelegramUserId == 200401 && row.RevokedAtUtc == null));
        Assert.True(await db.TelegramLinkAudits.AnyAsync(row => row.TelegramUserId == 200401 && row.Reason == "mini-app"));
    }

    private Task<HttpResponseMessage> PostLinkAsync(HttpClient client, long telegramUserId) =>
        client.PostAsJsonAsync(
            "/api/auth/v1/telegram-mini-app/link",
            new { initData = TelegramInitDataTestSigner.Build(DateTimeOffset.UtcNow, telegramUserId) });

    private async Task LinkAsync(HttpClient client, long telegramUserId)
    {
        using var response = await PostLinkAsync(client, telegramUserId);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private async Task<(Guid UserId, string Email)> SignUpAsync(HttpClient client)
    {
        var email = $"mini-app-{Guid.NewGuid():N}@example.test";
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
        return (userId, email);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonDocument.ParseAsync(stream);
    }
}

public sealed class TelegramMiniAppApiFactory : OwnedIdentityApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:TelegramMiniApp:Enabled"] = "true",
                ["Authentication:TelegramMiniApp:BotId"] = TelegramInitDataTestSigner.BotId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Authentication:TelegramMiniApp:PublicKeyHex"] = TelegramInitDataTestSigner.PublicKeyHex
            }));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<AuthDbContext>();
            services.RemoveAll<DbContextOptions<AuthDbContext>>();
            services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<AuthDbContext>>();
            services.AddDbContext<AuthDbContext>(options => options.UseInMemoryDatabase("telegram-mini-app-auth"));
        });
    }
}
