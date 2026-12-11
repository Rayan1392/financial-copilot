using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature 201 AC-05: a dead AI tunnel never changes /health (the deploy gate).</summary>
public sealed class Feature201AiEgressHealthTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public Feature201AiEgressHealthTests(WebApplicationFactory<Program> factory)
    {
        var deadPort = FreePort();
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Database:ApplyMigrationsOnStartup"] = "false",
                    ["Authentication:JwtBearer:SigningKey"] = "integration-test-signing-key-with-more-than-32-characters",
                    ["AiEgress:ProxyUrl"] = $"socks5://127.0.0.1:{deadPort}"
                }));
        });
    }

    [Fact]
    public async Task Health_stays_healthy_and_ai_egress_reports_degraded_when_tunnel_is_down()
    {
        using var client = _factory.CreateClient();

        var health = await client.GetStringAsync("/health");
        Assert.Equal("Healthy", health);

        string egress = "";
        for (var attempt = 0; attempt < 20; attempt++)
        {
            egress = await client.GetStringAsync("/health/ai-egress");
            if (egress == "Degraded")
                break;
            await Task.Delay(250);
        }

        Assert.Equal("Degraded", egress);
        Assert.Equal("Healthy", await client.GetStringAsync("/health"));
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }
}
