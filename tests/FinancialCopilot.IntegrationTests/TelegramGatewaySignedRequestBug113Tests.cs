extern alias TelegramGateway;

using System.Net;
using System.Text;
using FinancialCopilot.Infrastructure.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using GatewayProgram = TelegramGateway::Program;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// BUG-113: the API's real <see cref="TelegramGatewayClient"/> must be accepted by the real gateway host
/// (signature over a non-empty JSON body), and a tampered signature must still be rejected.
/// </summary>
public sealed class TelegramGatewaySignedRequestBug113Tests
{
    private const string ServiceId = "bug113-api";
    private const string ServiceSecret = "bug113-secret-value";

    [Fact]
    public async Task Api_client_signed_get_chat_member_is_accepted_by_gateway()
    {
        await using var gateway = new GatewayFactory();
        var client = CreateApiClient(gateway, ServiceSecret);

        var result = await client.GetChatMemberAsync(42, "@sapioai_ir", "corr-113", CancellationToken.None);

        Assert.True(result.Succeeded, result.ErrorCode);
        Assert.Equal("administrator", result.Status);
        Assert.Equal(1, gateway.Telegram.GetChatMemberCalls);
    }

    [Fact]
    public async Task Api_client_signed_send_message_is_accepted_by_gateway()
    {
        await using var gateway = new GatewayFactory();
        var client = CreateApiClient(gateway, ServiceSecret);

        var result = await client.SendMessageAsync(42, "سلام", null, "bug113-send-1", null, CancellationToken.None);

        Assert.True(result.Succeeded, result.ErrorCode);
    }

    [Fact]
    public async Task Wrong_secret_is_rejected_and_telegram_is_not_called()
    {
        await using var gateway = new GatewayFactory();
        var client = CreateApiClient(gateway, "some-other-secret");

        var result = await client.GetChatMemberAsync(42, "@sapioai_ir", "corr-113", CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("Unauthorized", result.ErrorCode);
        Assert.Equal(0, gateway.Telegram.GetChatMemberCalls);
    }

    private static TelegramGatewayClient CreateApiClient(GatewayFactory gateway, string secret) =>
        new(gateway.CreateClient(),
            Options.Create(new TelegramGatewayOptions
            {
                Enabled = true,
                BaseUrl = "http://localhost/",
                ServiceId = ServiceId,
                ServiceSecret = secret,
                RequestTimeoutSeconds = 30
            }),
            NullLogger<TelegramGatewayClient>.Instance);

    private sealed class GatewayFactory : WebApplicationFactory<GatewayProgram>
    {
        private readonly string stateDirectory = Path.Combine(Path.GetTempPath(), $"bug113-gateway-{Guid.NewGuid():N}");

        public FakeTelegram Telegram { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("TelegramGateway:Enabled", "false");
            builder.UseSetting("TelegramGateway:ServiceId", ServiceId);
            builder.UseSetting("TelegramGateway:ServiceSecret", ServiceSecret);
            builder.UseSetting("TelegramGateway:RequireHttps", "false");
            builder.UseSetting("TelegramGateway:BotToken", "bug113-token");
            builder.UseSetting("TelegramGateway:OffsetFilePath", Path.Combine(stateDirectory, "offset.txt"));
            builder.UseSetting("TelegramGateway:IdempotencyFilePath", Path.Combine(stateDirectory, "idempotency.json"));
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IHttpClientFactory>(new FakeTelegramClientFactory(Telegram)));
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            if (Directory.Exists(stateDirectory)) Directory.Delete(stateDirectory, recursive: true);
        }
    }

    private sealed class FakeTelegramClientFactory(FakeTelegram telegram) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(telegram, disposeHandler: false);
    }

    private sealed class FakeTelegram : HttpMessageHandler
    {
        private int getChatMemberCalls;

        public int GetChatMemberCalls => Volatile.Read(ref getChatMemberCalls);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            var json = path.EndsWith("/getChatMember", StringComparison.Ordinal)
                ? CountAndReturn("""{"ok":true,"result":{"status":"administrator","user":{"id":42}}}""")
                : """{"ok":true,"result":{"message_id":7,"chat":{"id":42}}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }

        private string CountAndReturn(string json)
        {
            Interlocked.Increment(ref getChatMemberCalls);
            return json;
        }
    }
}
