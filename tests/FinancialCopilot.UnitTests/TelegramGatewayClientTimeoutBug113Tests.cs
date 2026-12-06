using System.Diagnostics;
using FinancialCopilot.Infrastructure.Authentication;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>BUG-113: <see cref="TelegramGatewayOptions.RequestTimeoutSeconds"/> bounds every API→gateway call.</summary>
public sealed class TelegramGatewayClientTimeoutBug113Tests
{
    [Fact]
    public async Task Stalled_gateway_returns_timeout_within_configured_seconds()
    {
        var client = new TelegramGatewayClient(
            new HttpClient(new NeverAnswers()) { Timeout = Timeout.InfiniteTimeSpan },
            Options.Create(new TelegramGatewayOptions
            {
                Enabled = true,
                BaseUrl = "https://gateway.example/",
                ServiceId = "api",
                ServiceSecret = "secret",
                RequestTimeoutSeconds = 1
            }),
            NullLogger<TelegramGatewayClient>.Instance);

        var watch = Stopwatch.StartNew();
        var result = await client.GetChatMemberAsync(1, "@channel", "corr", CancellationToken.None);
        watch.Stop();

        Assert.False(result.Succeeded);
        Assert.Equal("Timeout", result.ErrorCode);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"Took {watch.Elapsed}.");
    }

    [Fact]
    public async Task Caller_cancellation_is_not_reported_as_timeout()
    {
        var client = new TelegramGatewayClient(
            new HttpClient(new NeverAnswers()) { Timeout = Timeout.InfiniteTimeSpan },
            Options.Create(new TelegramGatewayOptions
            {
                Enabled = true,
                BaseUrl = "https://gateway.example/",
                ServiceId = "api",
                ServiceSecret = "secret",
                RequestTimeoutSeconds = 30
            }),
            NullLogger<TelegramGatewayClient>.Instance);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.GetChatMemberAsync(1, "@channel", "corr", cancellation.Token));
    }

    private sealed class NeverAnswers : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("unreachable");
        }
    }
}
