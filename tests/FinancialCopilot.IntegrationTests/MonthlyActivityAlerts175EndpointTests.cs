using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 175 at HTTP level: <c>GET</c> and <c>PUT api/v1/monthly-activity-alerts/me</c> through the real
/// pipeline (authentication, policies, model binding, status codes). The Telegram link is a stand-in.
/// </summary>
public sealed class MonthlyActivityAlerts175EndpointTests(MonthlyActivityAlertsApiFactory factory)
    : IClassFixture<MonthlyActivityAlertsApiFactory>
{
    private const string Path = "/api/v1/monthly-activity-alerts/me";

    [Fact]
    public async Task WithoutCredentials_BothEndpointsReturnUnauthorized()
    {
        using var client = factory.CreateClient();

        using var get = await client.GetAsync(Path, CancellationToken.None);
        using var put = await client.PutAsJsonAsync(Path, Change(true, "AllCompanies", "BigMoves", null, 0), CancellationToken.None);

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized), (get.StatusCode, put.StatusCode));
    }

    [Fact]
    public async Task WhileTheFeatureIsOff_BothEndpointsReturnNotFound()
    {
        await using var off = factory.WithWebHostBuilder(
            builder => builder.UseSetting("MonthlyActivityAlerts:Enabled", "false"));
        using var client = Authorized(off.CreateClient());

        using var get = await client.GetAsync(Path, CancellationToken.None);
        using var put = await client.PutAsJsonAsync(Path, Change(true, "AllCompanies", "BigMoves", null, 0), CancellationToken.None);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (get.StatusCode, put.StatusCode));
    }

    [Theory]
    [InlineData("Everything", "BigMoves")]
    [InlineData("AllCompanies", "OnlySevere")]
    [InlineData("7", "BigMoves")]
    public async Task AnUnknownScopeOrMode_IsRejected_AndNothingIsSaved(string scope, string mode)
    {
        using var client = Authorized(factory.CreateClient());
        var before = await ReadAsync(client);

        using var put = await client.PutAsJsonAsync(
            Path, Change(true, scope, mode, null, before.GetProperty("version").GetInt32()), CancellationToken.None);

        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
        var after = await ReadAsync(client);
        Assert.Equal(before.GetProperty("version").GetInt32(), after.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task TheSetting_IsReadSavedAndProtectedByItsVersion()
    {
        factory.FollowThreeCompanies();
        using var client = Authorized(factory.CreateClient());

        // Before any save: off, followed symbols, big moves, the default cap of that scope.
        var initial = await ReadAsync(client);
        var version = initial.GetProperty("version").GetInt32();
        Assert.False(initial.GetProperty("enabled").GetBoolean());
        Assert.Equal("FollowedSymbols", initial.GetProperty("scope").GetString());
        Assert.Equal("BigMoves", initial.GetProperty("mode").GetString());
        Assert.Equal(30, initial.GetProperty("monthlyCreditCap").GetInt32());
        Assert.Equal(3, initial.GetProperty("followedCompanies").GetInt32());
        Assert.Equal(1, initial.GetProperty("creditsPerMessage").GetInt32());
        Assert.True(initial.GetProperty("telegramLinked").GetBoolean());
        Assert.Equal(2, initial.GetProperty("estimates").GetArrayLength());

        // A wider scope without a cap takes that scope's default cap and its price.
        using var saved = await client.PutAsJsonAsync(
            Path, Change(true, "AllCompanies", "AllImportantChanges", null, version), CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var savedDocument = await JsonAsync(saved);
        var body = savedDocument.RootElement;
        Assert.True(body.GetProperty("enabled").GetBoolean());
        Assert.Equal("AllCompanies", body.GetProperty("scope").GetString());
        Assert.Equal("AllImportantChanges", body.GetProperty("mode").GetString());
        Assert.Equal(150, body.GetProperty("monthlyCreditCap").GetInt32());
        Assert.Equal(5, body.GetProperty("creditsPerMessage").GetInt32());
        Assert.Equal(version + 1, body.GetProperty("version").GetInt32());

        // The version that was just replaced is refused, and so is a cap out of range.
        using var stale = await client.PutAsJsonAsync(
            Path, Change(false, "AllCompanies", "BigMoves", null, version), CancellationToken.None);
        using var badCap = await client.PutAsJsonAsync(
            Path, Change(true, "AllCompanies", "BigMoves", 6000, version + 1), CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badCap.StatusCode);

        var after = await ReadAsync(client);
        Assert.True(after.GetProperty("enabled").GetBoolean());
        Assert.Equal("AllImportantChanges", after.GetProperty("mode").GetString());
        Assert.Equal(version + 1, after.GetProperty("version").GetInt32());

        // The answer is the caller's own and must not be cached.
        using var get = await client.GetAsync(Path, CancellationToken.None);
        Assert.True(get.Headers.CacheControl?.NoStore);
    }

    private static object Change(bool enabled, string scope, string mode, int? cap, int version) =>
        new { enabled, scope, mode, monthlyCreditCap = cap, version };

    private HttpClient Authorized(HttpClient client)
    {
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", factory.CreateWebAppToken(includeTenant: true));
        return client;
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client)
    {
        using var response = await client.GetAsync(Path, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = await JsonAsync(response);
        return document.RootElement.Clone();
    }

    private static async Task<JsonDocument> JsonAsync(HttpResponseMessage response)
    {
        await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        return await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
    }
}

public sealed class MonthlyActivityAlertsApiFactory : AiFacadeApiFactory
{
    private readonly string _databaseName = $"monthly-activity-alerts-{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("MonthlyActivityAlerts:Enabled", "true");
        builder.ConfigureTestServices(services =>
        {
            ReplaceIngestionDbContext(services, _databaseName);
            services.RemoveAll<ITelegramIdentityLinkReader>();
            services.AddScoped<ITelegramIdentityLinkReader, LinkedTelegram>();
            services.RemoveAll<FinancialCopilot.Application.Notifications.INotificationRecipientResolver>();
            services.AddScoped<FinancialCopilot.Application.Notifications.INotificationRecipientResolver, LinkedTelegram>();
        });
    }

    public void FollowThreeCompanies()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
        db.Database.EnsureCreated();
        if (db.FollowedSymbols.Any(row => row.ActorId == UserId)) return;
        foreach (var company in new[] { "101", "102", "103" })
        {
            db.FollowedSymbols.Add(new FollowedSymbolRow
            {
                Id = Guid.NewGuid(), TenantId = TenantId, ActorId = UserId, ActorType = "User",
                ExternalCompanyId = company, Symbol = company, CompanyName = company,
                FollowedAtUtc = DateTimeOffset.UtcNow, UpdatedAtUtc = DateTimeOffset.UtcNow
            });
        }

        db.SaveChanges();
    }

    private sealed class LinkedTelegram : ITelegramIdentityLinkReader, FinancialCopilot.Application.Notifications.INotificationRecipientResolver
    {
        public Task<IReadOnlyList<FinancialCopilot.Application.Notifications.MessengerNotificationRecipient>> ResolveAsync(
            FinancialCopilot.Application.Notifications.NotificationActor actor, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FinancialCopilot.Application.Notifications.MessengerNotificationRecipient>>(
                [new(FinancialCopilot.Domain.Identity.Telegram.MessengerPlatform.Telegram, 1)]);

        public Task<TelegramLinkView?> GetCurrentAsync(CurrentActor actor, CancellationToken cancellationToken) =>
            Task.FromResult<TelegramLinkView?>(new TelegramLinkView(1, 1, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));

        public Task<CurrentActor?> ResolveActorAsync(long telegramUserId, CancellationToken cancellationToken) =>
            Task.FromResult<CurrentActor?>(null);
    }
}
