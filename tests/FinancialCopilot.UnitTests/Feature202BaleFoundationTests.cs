using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Domain.Identity.Telegram;
using FinancialCopilot.TelegramGateway;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 202 slice 1: messenger platform, Bale gateway settings and Bot API calls, Bale Markdown.</summary>
public sealed class Feature202BaleFoundationTests
{
    [Theory]
    [InlineData(null, MessengerPlatform.Telegram)]
    [InlineData("", MessengerPlatform.Telegram)]
    [InlineData("Telegram", MessengerPlatform.Telegram)]
    [InlineData("bale", MessengerPlatform.Bale)]
    [InlineData(" BALE ", MessengerPlatform.Bale)]
    public void Platform_parses_storage_values_and_defaults_to_telegram(string? value, MessengerPlatform expected)
    {
        Assert.True(MessengerPlatforms.TryParse(value, out var platform));
        Assert.Equal(expected, platform);
    }

    [Fact]
    public void Platform_rejects_unknown_values_and_names_both_messengers()
    {
        Assert.False(MessengerPlatforms.TryParse("whatsapp", out _));
        Assert.Equal("Bale", MessengerPlatform.Bale.ToStorage());
        Assert.Equal("bale", MessengerPlatform.Bale.Key());
        Assert.Equal("telegram", MessengerPlatform.Telegram.Key());
        Assert.Equal("بله", MessengerPlatform.Bale.PersianName());
    }

    [Fact]
    public void Gateway_settings_accept_bale_with_internal_http_api_and_reject_bad_platform_or_host()
    {
        var bale = Settings(platform: "Bale", primaryApi: "http://api:8080/", requireHttps: false);
        Assert.True(bale.IsValidForStartup());
        Assert.True(bale.IsBale);

        Assert.False(Settings(platform: "Bale", primaryApi: "http://api:8080/", requireHttps: true).IsValidForStartup());
        Assert.False(Settings(platform: "Bale", primaryApi: "http://api.example.com/", requireHttps: false).IsValidForStartup());
        Assert.False(Settings(platform: "Viber").IsValidForStartup());
        Assert.False(Settings(botApi: "http://tapi.bale.ai/").IsValidForStartup());
        Assert.False(Settings(botApi: "https://tapi.bale.ai").IsValidForStartup());
        Assert.True(Settings().IsValidForStartup());
        Assert.False(Settings().IsBale);
    }

    [Fact]
    public async Task Bale_client_uses_tapi_host_without_parse_mode_preview_or_update_filter()
    {
        var calls = new List<(string Client, string Path, string? Body)>();
        var client = new TelegramApiClient(Factory(calls), Options.Create(Settings(platform: "Bale")));

        await client.SendMessageAsync(5, "*سلام*", "MarkdownV2", null, CancellationToken.None);
        await client.GetUpdatesAsync(3, CancellationToken.None);
        await client.SetMyCommandsAsync(TelegramBotCommandMenu.Commands, CancellationToken.None);
        await client.DeleteWebhookAsync(CancellationToken.None);

        Assert.All(calls, call => Assert.Equal("TelegramGateway.Bale", call.Client));
        Assert.All(calls, call => Assert.StartsWith("/bottest-bot-token/", call.Path, StringComparison.Ordinal));
        var send = calls[0].Body!;
        Assert.DoesNotContain("parse_mode", send, StringComparison.Ordinal);
        Assert.DoesNotContain("disable_web_page_preview", send, StringComparison.Ordinal);
        Assert.Single(calls, call => call.Path.Contains("sendMessage", StringComparison.Ordinal));
        Assert.DoesNotContain("allowed_updates", calls[1].Path, StringComparison.Ordinal);
        Assert.DoesNotContain("scope", calls[2].Body!, StringComparison.Ordinal);
        Assert.EndsWith("/setWebhook", calls[3].Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Telegram_client_keeps_its_host_parse_mode_and_scope()
    {
        var calls = new List<(string Client, string Path, string? Body)>();
        var client = new TelegramApiClient(Factory(calls), Options.Create(Settings()));

        await client.SendMessageAsync(5, "x", "MarkdownV2", null, CancellationToken.None);
        await client.SetMyCommandsAsync(TelegramBotCommandMenu.Commands, CancellationToken.None);
        await client.DeleteWebhookAsync(CancellationToken.None);

        Assert.All(calls, call => Assert.Equal("TelegramGateway.Telegram", call.Client));
        Assert.Contains("\"parse_mode\":\"MarkdownV2\"", calls[0].Body!, StringComparison.Ordinal);
        Assert.Contains("all_private_chats", calls[1].Body!, StringComparison.Ordinal);
        Assert.EndsWith("/deleteWebhook", calls[2].Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bale_gateway_posts_to_the_bale_api_route_and_ignores_channel_posts()
    {
        var calls = new List<(string Client, string Path, string? Body)>();
        var settings = Settings(platform: "Bale");
        var options = Options.Create(settings);
        var factory = Factory(calls, primary: new TelegramAssistantResult(
            TelegramAssistantResultStatus.Accepted, null, null, null, [new TelegramAssistantRenderedMessage(1, 1, "پاسخ", "")], "bale:1"));
        var worker = new TelegramGatewayPollingWorker(
            new TelegramApiClient(factory, options),
            new PrimaryApiClient(factory, options),
            new GatewayIdempotencyStore(options, NullLogger<GatewayIdempotencyStore>.Instance),
            options,
            NullLogger<TelegramGatewayPollingWorker>.Instance);

        await worker.ProcessUpdatesAsync(
        [
            new TelegramGatewayUpdate(10, ChannelPost: new TelegramGatewayMessage(1, null, null, new TelegramGatewayChat(-100, "channel"), 1_700_000_000, "گزارش ماهانه")),
            new TelegramGatewayUpdate(11, new TelegramGatewayMessage(2, null, new TelegramGatewayUser(77, null, null), new TelegramGatewayChat(77, "private"), 1_700_000_000, "قیمت فولاد"))
        ], CancellationToken.None);

        var primaryCall = Assert.Single(calls, call => call.Client == "TelegramGateway.PrimaryApi");
        Assert.Equal("/api/v1/bale/assistant/updates", primaryCall.Path);
        Assert.Contains("\"correlationId\":\"bale:11\"", primaryCall.Body!, StringComparison.Ordinal);
    }

    [Fact]
    public void BaleMarkdown_keeps_bold_with_required_spaces_and_drops_other_markers()
    {
        var text = "*قیمت فولاد*: ۱۲\\.۵۰۰ ریال\n_توضیح_ ~خط~ `کد` ||پنهان||";

        var bale = BaleMarkdown.FromMarkdownV2(text);

        Assert.Equal("*قیمت فولاد* : ۱۲.۵۰۰ ریال\nتوضیح خط کد پنهان", bale);
    }

    [Fact]
    public void BaleMarkdown_opens_bold_after_a_space_and_keeps_links_with_unescaped_url()
    {
        var bale = BaleMarkdown.FromMarkdownV2("نماد*فولاد* را ببینید: [راهنما](https://sapioai.ir/guide\\#bale)");

        Assert.Equal("نماد *فولاد* را ببینید: [راهنما](https://sapioai.ir/guide#bale)", bale);
    }

    [Fact]
    public void BaleMarkdown_neutralises_data_characters_that_would_format()
    {
        // Escaped stars and a word-initial underscore from data must never start bold/italic in Bale.
        var bale = BaleMarkdown.FromMarkdownV2("رشد \\*۲ برابر\\* و \\_ETF و t\\.me/SapioAI\\_Support و \\`x\\`");

        Assert.DoesNotContain('*', bale);
        Assert.DoesNotContain('`', bale);
        Assert.Contains("و ＿ETF", bale, StringComparison.Ordinal);
        Assert.Contains("t.me/SapioAI_Support", bale, StringComparison.Ordinal);
    }

    [Fact]
    public void BaleMarkdown_drops_code_fences_and_quote_markers_but_keeps_text()
    {
        var bale = BaleMarkdown.FromMarkdownV2("```text\nسطر ۱\n```\n> نقل قول");

        Assert.Equal("سطر ۱\n\nنقل قول", bale);
    }

    [Fact]
    public void BaleMarkdown_plain_text_only_replaces_formatting_starters()
    {
        Assert.Equal("۵ ∗ ۳ و snake_case و ＿x", BaleMarkdown.FromPlain("۵ * ۳ و snake_case و _x"));
        Assert.Equal(BaleMarkdown.FromPlain("a *b*"), BaleMarkdown.FromTelegram("a *b*", null));
        Assert.Equal("*b*", BaleMarkdown.FromTelegram("*b*", "MarkdownV2"));
        Assert.Equal(string.Empty, BaleMarkdown.FromMarkdownV2(null));
    }

    private static TelegramGatewaySettings Settings(
        string platform = "Telegram",
        string? botApi = null,
        string primaryApi = "https://api.example.test",
        bool requireHttps = true)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"financial-copilot-202-{Guid.NewGuid():N}");
        return new TelegramGatewaySettings
        {
            Enabled = true,
            Platform = platform,
            BotApiBaseUrl = botApi ?? (platform == "Bale" ? "https://tapi.bale.ai/" : "https://api.telegram.org/"),
            BotToken = "test-bot-token",
            PrimaryApiBaseUrl = primaryApi,
            PrimaryApiKey = "test-primary-key",
            RequireHttps = requireHttps,
            OffsetFilePath = Path.Combine(directory, "offset.txt"),
            IdempotencyFilePath = Path.Combine(directory, "idempotency.json")
        };
    }

    private static IHttpClientFactory Factory(List<(string Client, string Path, string? Body)> calls, TelegramAssistantResult? primary = null) =>
        new RecordingFactory(async (name, request) =>
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync();
            calls.Add((name, request.RequestUri!.AbsolutePath + request.RequestUri.Query, body));
            if (name == "TelegramGateway.PrimaryApi")
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(primary) };
            var result = request.RequestUri!.AbsolutePath.EndsWith("getUpdates", StringComparison.Ordinal)
                ? (object)Array.Empty<object>()
                : new { message_id = 1L };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { ok = true, result }) };
        });

    private sealed class RecordingFactory(Func<string, HttpRequestMessage, Task<HttpResponseMessage>> responder) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Handler(request => responder(name, request)), disposeHandler: true);
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            responder(request);
    }
}
