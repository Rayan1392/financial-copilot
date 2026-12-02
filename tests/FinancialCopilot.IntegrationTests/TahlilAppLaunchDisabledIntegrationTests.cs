using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature flag off: the launch endpoint is absent and no exchange can occur.</summary>
public sealed class TahlilAppLaunchDisabledIntegrationTests(TahlilAppLaunchDisabledApiFactory factory)
    : IClassFixture<TahlilAppLaunchDisabledApiFactory>
{
    [Fact]
    public async Task WhenFeatureIsDisabled_LaunchReturnsNotFound()
    {
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/v1/tahlilapp/launch", new { code = "AbCdEfGhIjKlMnOpQrStUvWx" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

/// <summary>
/// Turns the flag off explicitly. The shipped appsettings.json enables TahlilApp (since 4a58803a), so relying on
/// the default would send the exchange to the real TahlilApp host.
/// </summary>
public sealed class TahlilAppLaunchDisabledApiFactory : OwnedIdentityApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:TahlilApp:Enabled"] = "false"
            }));
    }
}
