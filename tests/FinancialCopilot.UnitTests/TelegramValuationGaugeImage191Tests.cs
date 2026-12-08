using System.Buffers.Binary;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.ValuationGauges;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Infrastructure.Authentication;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 191 change «valuation-gauge-images»: gauge answers go to Telegram as the web share picture.</summary>
public sealed class TelegramValuationGaugeImage191Tests
{
    [Fact]
    public async Task Gauge_answer_is_one_photo_with_title_and_data_date()
    {
        var images = new FakeGaugeImages();
        var result = await ValuationGaugeCardsTests.Answer();

        var message = Assert.Single(Renderer(images).Render(Response(result), "fa-IR"));

        Assert.Same(result, images.Result);
        Assert.NotNull(message.Media);
        var text = message.Text.Replace("\\", string.Empty);
        Assert.StartsWith("📊 گیج‌های ارزش‌گذاری شاراک", text);
        Assert.Contains("داده‌های تحلیل‌اپ · دریافت ۱۴۰۵/۰۹/۰۵", text);
        // The facts are in the picture, not in the caption.
        Assert.DoesNotContain("حد پایین", text);
        Assert.DoesNotContain("نسبت فعلی", text);
        Assert.True(message.Text.Length <= 1024);
    }

    [Fact]
    public async Task One_gauge_answer_caption_names_that_gauge()
    {
        var result = await ValuationGaugeCardsTests.Answer(ValuationGaugeKind.Pe);

        var caption = ValuationGaugeTextComposer.PictureCaption(result);

        Assert.StartsWith("📊 گیج P/E شاراک", caption);
    }

    [Fact]
    public async Task Picture_failure_sends_the_gauge_text()
    {
        var result = await ValuationGaugeCardsTests.Answer();

        var messages = Renderer(new FakeGaugeImages(fail: true)).Render(Response(result), "fa-IR");

        Assert.All(messages, message => Assert.Null(message.Media));
        var text = string.Concat(messages.Select(message => message.Text)).Replace("\\", string.Empty);
        Assert.Contains(ValuationGaugeTextComposer.Compose(result).Split('\n')[0], text);
        Assert.Contains("حد پایین", text);
    }

    [Fact]
    public async Task Answer_without_displayable_card_is_not_drawn()
    {
        var images = new FakeGaugeImages();
        var full = await ValuationGaugeCardsTests.Answer();
        var empty = full with
        {
            Cards = full.Cards.Select(card => card with { State = ValuationGaugeCardState.NoData }).ToArray()
        };

        var messages = Renderer(images).Render(Response(empty), "fa-IR");

        Assert.Null(images.Result);
        Assert.All(messages, message => Assert.Null(message.Media));
        Assert.Contains("دادهٔ قابل نمایش وجود ندارد", string.Concat(messages.Select(message => message.Text)));
    }

    [Fact]
    public void Gauge_page_inlines_script_style_and_fonts_and_loads_nothing()
    {
        var directory = Directory.CreateTempSubdirectory("gauge-page-");
        try
        {
            File.WriteAllBytes(Path.Combine(directory.FullName, TelegramFinancialStatementImageRenderer.FontFileName), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(directory.FullName, TelegramFinancialStatementImageRenderer.FaNumFontFileName), [4, 5, 6]);
            var style = TelegramFinancialStatementImageRenderer.InlineFonts(
                "@font-face{font-family:Dastkhat;src:url(/fonts/dastkhat-main.woff2) format(\"woff2\")}" +
                "@font-face{font-family:\"Dastkhat FaNum\";src:url(\"/fonts/dastkhat-fanum-variable.woff2\")}",
                directory.FullName);

            var html = TelegramFinancialStatementImageRenderer.BuildAnswerPictureHtml(
                new TelegramFinancialStatementImageRenderer.AnswerPictureAssets("void 0;", style),
                "{\"kind\":\"valuationGauges\"}");

            Assert.Contains("url(data:font/woff2;base64,AQID)", html);
            Assert.Contains("url(data:font/woff2;base64,BAUG)", html);
            Assert.DoesNotContain("/fonts/", html);
            Assert.Contains("default-src 'none'", html);
            Assert.Contains("class=\"light\"", html);
            Assert.Contains("<pre id=\"result\"></pre>", html);
            Assert.Contains("window.sapioAnswerPictureRequest={\"kind\":\"valuationGauges\"};", html);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Missing_bundle_fails_so_the_text_is_sent()
    {
        var renderer = new TelegramFinancialStatementImageRenderer(Microsoft.Extensions.Options.Options.Create(
            new TelegramStatementImageOptions { BundleDirectory = Path.Combine(Path.GetTempPath(), "no-such-bundle-" + Guid.NewGuid()) }));

        var result = await ValuationGaugeCardsTests.Answer();

        Assert.Throws<FileNotFoundException>(() => renderer.Render(Picture(result)));
    }

    /// <summary>
    /// Opt-in browser check: set TELEGRAM_STATEMENT_IMAGE_BUNDLE to the `npm run build:telegram-image` output and
    /// TELEGRAM_CHART_BROWSER to a Chromium. A C# gauge answer, serialized as the API serializes it, must draw with the
    /// web's React cards. TELEGRAM_STATEMENT_IMAGE_OUTPUT keeps the PNGs for a visual review.
    /// </summary>
    [Fact]
    public async Task Real_bundle_draws_the_gauge_cards_when_configured()
    {
        var bundle = Environment.GetEnvironmentVariable("TELEGRAM_STATEMENT_IMAGE_BUNDLE");
        if (string.IsNullOrWhiteSpace(bundle)) return;
        var renderer = new TelegramFinancialStatementImageRenderer(Microsoft.Extensions.Options.Options.Create(
            new TelegramStatementImageOptions { BundleDirectory = bundle }));
        var output = Environment.GetEnvironmentVariable("TELEGRAM_STATEMENT_IMAGE_OUTPUT");

        foreach (var (name, result, width) in new[]
                 {
                     ("all", await ValuationGaugeCardsTests.Answer(), 1600),
                     ("pe", await ValuationGaugeCardsTests.Answer(ValuationGaugeKind.Pe), 960)
                 })
        {
            var media = renderer.Render(Picture(result));
            var bytes = Convert.FromBase64String(media.ContentBase64);
            Assert.Equal("photo", media.Kind);
            Assert.Equal(width, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4)));
            Assert.True(bytes.Length > 20_000, $"{name} picture is too small to hold the cards ({bytes.Length} bytes).");
            if (!string.IsNullOrWhiteSpace(output))
                File.WriteAllBytes(Path.Combine(output, $"gauges-{name}.png"), bytes);
        }
    }

    private static AnswerPicture Picture(ValuationGaugeCardsResult result) =>
        new(AnswerPictureKind.ValuationGauges, result, result.Symbol);

    private static AiQueryResponse Response(ValuationGaugeCardsResult result) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.ValuationGauges,
            null, null, null, null, null, "unused text", false, null, null, ValuationGaugeCards: result);

    private static TelegramAssistantResponseRenderer Renderer(FakeGaugeImages images) =>
        new(new TelegramMonthlyTrendChartRenderer(), NullLogger<TelegramAssistantResponseRenderer>.Instance,
            answerPictureRenderer: images);

    private sealed class FakeGaugeImages(bool fail = false) : ITelegramAnswerPictureRenderer
    {
        public ValuationGaugeCardsResult? Result { get; private set; }

        public TelegramAssistantMediaAttachment Render(AnswerPicture picture)
        {
            Result = (ValuationGaugeCardsResult)picture.Card;
            if (fail) throw new TimeoutException("Answer picture browser renderer is busy.");
            return new TelegramAssistantMediaAttachment("photo", "image/png", "x.png", "AA==", "hash", "v");
        }
    }
}
