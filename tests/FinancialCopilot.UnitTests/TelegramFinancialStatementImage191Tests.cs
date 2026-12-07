using System.Buffers.Binary;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Infrastructure.Authentication;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 191: statement answers go to Telegram as the web download picture, or as readable text.</summary>
public sealed class TelegramFinancialStatementImage191Tests
{
    private const string QuarterlyMarkdown =
        "### جدول گزارش فصلی فولاد مبارکه اصفهان (فولاد)\n" +
        "واحد مبالغ: میلیون ریال\n\n" +
        "| شرح | فصل دوم<br>منتهی به<br>۳۱ شهریور ۱۴۰۵ | فصل اول<br>منتهی به<br>۳۱ خرداد ۱۴۰۵ | تغییر فصل‌به‌فصل |\n" +
        "| --- | ---: | ---: | ---: |\n" +
        "| فروش | 879,330,176 | 1,180,795,832 | ٪100,83 |\n" +
        "| سود (زیان) ناخالص | 334,603,661 | 232,658,542 | ٪122,29 |\n";

    [Fact]
    public void Selection_follows_the_web_card_rules()
    {
        Assert.Equal(FinancialStatementImageKind.Quarterly,
            FinancialStatementImageSelection.Select(Table(quarterly: CompanyDataPack162Tests.LargeQuarterly(4))));
        Assert.Equal(FinancialStatementImageKind.BalanceSheet,
            FinancialStatementImageSelection.Select(Table(balance: ReportDiscussion162Tests.Balance())));
        Assert.Equal(FinancialStatementImageKind.CashFlow,
            FinancialStatementImageSelection.Select(Table(cashFlow: CompanyDataPack162Tests.CashFlow())));
        Assert.Null(FinancialStatementImageSelection.Select(Table(cashFlow: CompanyDataPack162Tests.CashFlow(outcome: "no_data"))));
        Assert.Null(FinancialStatementImageSelection.Select(Table(quarterly: CompanyDataPack162Tests.LargeQuarterly(4) with
        {
            TemplateId = "ClassificationUnavailable"
        })));
        Assert.Null(FinancialStatementImageSelection.Select(Table(quarterly: CompanyDataPack162Tests.LargeQuarterly(4) with
        {
            Status = "Unavailable"
        })));
        Assert.Null(FinancialStatementImageSelection.Select(null));
    }

    [Fact]
    public void Quarterly_answer_is_one_photo_with_a_short_caption()
    {
        var images = new FakeImages();
        var response = Response(Table(quarterly: CompanyDataPack162Tests.LargeQuarterly(4)));

        var messages = Renderer(images).Render(response, "fa-IR");

        var message = Assert.Single(messages);
        Assert.NotNull(message.Media);
        Assert.Equal(FinancialStatementImageKind.Quarterly, images.Kind);
        Assert.Contains("گزارش فصلی سیمان فارس", message.Text);
        Assert.Contains("آخرین دوره: فصل دوم سال مالی ۱۴۰۵", message.Text);
        Assert.Contains("واحد مبالغ: میلیون ریال", message.Text);
        Assert.DoesNotContain("<br>", message.Text);
        Assert.DoesNotContain("| ", message.Text);
        Assert.DoesNotContain("879", message.Text);
        Assert.True(message.Text.Length <= 1024);
    }

    [Fact]
    public void Balance_sheet_and_cash_flow_answers_are_photos()
    {
        var images = new FakeImages();
        var balance = Assert.Single(Renderer(images).Render(Response(Table(balance: ReportDiscussion162Tests.Balance())), "fa-IR"));
        Assert.Equal(FinancialStatementImageKind.BalanceSheet, images.Kind);
        Assert.NotNull(balance.Media);
        Assert.Contains("ترازنامه \\(صورت وضعیت مالی\\)", balance.Text);

        var cashFlow = Assert.Single(Renderer(images).Render(Response(Table(cashFlow: CompanyDataPack162Tests.CashFlow())), "fa-IR"));
        Assert.Equal(FinancialStatementImageKind.CashFlow, images.Kind);
        Assert.NotNull(cashFlow.Media);
        Assert.Contains("صورت جریان وجوه نقد", cashFlow.Text);
        Assert.Contains("۱۴۰۴/۰۶/۳۱", cashFlow.Text);
    }

    [Fact]
    public void Failed_picture_sends_text_without_tables_or_line_break_tags()
    {
        var response = Response(Table(quarterly: CompanyDataPack162Tests.LargeQuarterly(4)));

        var messages = Renderer(new FakeImages(fail: true)).Render(response, "fa-IR");
        var text = string.Join("\n", messages.Select(message => message.Text));

        Assert.All(messages, message => Assert.Null(message.Media));
        Assert.DoesNotContain("<br>", text);
        Assert.DoesNotContain("\\|", text);
        Assert.DoesNotContain("###", text);
        Assert.Contains("• فروش: 879,330,176، 1,180,795,832، ٪100,83", text.Replace("\\", string.Empty));
        Assert.Contains("ستون‌ها: فصل دوم منتهی به ۳۱ شهریور ۱۴۰۵", text);
    }

    [Fact]
    public void Without_an_image_renderer_the_text_fallback_is_used()
    {
        var renderer = new TelegramAssistantResponseRenderer(new TelegramMonthlyTrendChartRenderer(),
            NullLogger<TelegramAssistantResponseRenderer>.Instance);

        var messages = renderer.Render(Response(Table(quarterly: CompanyDataPack162Tests.LargeQuarterly(4))), "fa-IR");

        Assert.All(messages, message => Assert.Null(message.Media));
        Assert.DoesNotContain("<br>", string.Join("\n", messages.Select(message => message.Text)));
    }

    [Theory]
    [InlineData(2400, 3064, 1_000_000, true, "photo")]
    [InlineData(2400, 7700, 1_000_000, true, "document")]
    [InlineData(400, 9000, 1_000_000, true, "document")]
    [InlineData(2400, 3000, 11 * 1024 * 1024, true, "document")]
    public void Large_pictures_go_out_as_files(int width, int height, int size, bool filesOn, string expectedKind)
    {
        var media = TelegramFinancialStatementImageRenderer.ToAttachment(
            Png(width, height, size), FinancialStatementImageKind.BalanceSheet, "فاذر", filesOn);

        Assert.Equal(expectedKind, media.Kind);
        Assert.Equal("image/png", media.ContentType);
        Assert.Equal("فاذر-balance-sheet.png", media.FileName);
        Assert.Equal("statement-image-v1-balance-sheet", media.RenderVersion);
    }

    [Fact]
    public void Large_picture_is_refused_while_file_delivery_is_off()
    {
        Assert.Throws<InvalidOperationException>(() => TelegramFinancialStatementImageRenderer.ToAttachment(
            Png(2400, 7700, 1000), FinancialStatementImageKind.CashFlow, "اخابر", documentDeliveryEnabled: false));
    }

    [Fact]
    public void Page_result_is_read_from_the_dumped_dom()
    {
        var png = Png(10, 20, 64);
        var ok = $"<html><body><pre id=\"result\">ok:data:image/png;base64,{Convert.ToBase64String(png)}</pre></body></html>";
        Assert.Equal(png, TelegramFinancialStatementImageRenderer.ReadResult(ok));

        var failed = Assert.Throws<InvalidOperationException>(() => TelegramFinancialStatementImageRenderer.ReadResult(
            "<pre id=\"result\">error:NotRenderable:Balance sheet is unavailable.</pre>"));
        Assert.Contains("NotRenderable", failed.Message);
        Assert.Throws<InvalidOperationException>(() => TelegramFinancialStatementImageRenderer.ReadResult("<pre id=\"result\"></pre>"));
        Assert.Throws<InvalidOperationException>(() => TelegramFinancialStatementImageRenderer.ReadResult("<html></html>"));
    }

    [Fact]
    public void Page_keeps_the_request_inside_its_script_and_blocks_the_network()
    {
        var html = TelegramFinancialStatementImageRenderer.BuildHtml(
            new TelegramFinancialStatementImageRenderer.Assets("window.x=1;", "AAAA"),
            System.Text.Json.JsonSerializer.Serialize(new { label = "</script><script>alert(1)</script>" }));

        Assert.Contains("default-src 'none'", html);
        Assert.Equal(2, CountOf(html, "<script>"));
        Assert.DoesNotContain("http://", html);
        Assert.DoesNotContain("https://", html);
    }

    /// <summary>
    /// Opt-in browser check: set TELEGRAM_STATEMENT_IMAGE_BUNDLE to the `npm run build:telegram-image` output and
    /// TELEGRAM_CHART_BROWSER to a Chromium. The C# results, serialized as the API serializes them, must draw with
    /// the web's code. TELEGRAM_STATEMENT_IMAGE_OUTPUT keeps the PNGs for a visual review.
    /// </summary>
    [Fact]
    public void Real_bundle_draws_the_three_statements_when_configured()
    {
        var bundle = Environment.GetEnvironmentVariable("TELEGRAM_STATEMENT_IMAGE_BUNDLE");
        if (string.IsNullOrWhiteSpace(bundle)) return;
        var renderer = new TelegramFinancialStatementImageRenderer(Microsoft.Extensions.Options.Options.Create(
            new TelegramStatementImageOptions { BundleDirectory = bundle, DocumentDeliveryEnabled = true }));
        var output = Environment.GetEnvironmentVariable("TELEGRAM_STATEMENT_IMAGE_OUTPUT");

        foreach (var (kind, table) in new[]
                 {
                     (FinancialStatementImageKind.Quarterly, Table(quarterly: CompanyDataPack162Tests.LargeQuarterly(5))),
                     (FinancialStatementImageKind.BalanceSheet, Table(balance: ReportDiscussion162Tests.Balance())),
                     (FinancialStatementImageKind.CashFlow, Table(cashFlow: CompanyDataPack162Tests.CashFlow()))
                 })
        {
            var media = renderer.Render(table, kind);
            var bytes = Convert.FromBase64String(media.ContentBase64);
            Assert.Equal("photo", media.Kind);
            Assert.True(bytes.Length > 20_000, $"{kind} picture is too small to hold the report ({bytes.Length} bytes).");
            Assert.True(BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4)) >= 800, $"{kind} picture is not drawn at 2x.");
            if (!string.IsNullOrWhiteSpace(output))
                File.WriteAllBytes(Path.Combine(output, media.FileName), bytes);
        }
    }

    private static int CountOf(string text, string value) =>
        (text.Length - text.Replace(value, string.Empty, StringComparison.Ordinal).Length) / value.Length;

    private static byte[] Png(int width, int height, int size)
    {
        var bytes = new byte[Math.Max(size, 24)];
        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82 }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);
        return bytes;
    }

    private static FinancialStatementTableResult Table(
        QuarterlyFinancialReportTableResult? quarterly = null,
        FinancialCopilot.Application.FinancialData.BalanceSheetReport.BalanceSheetReportResult? balance = null,
        FinancialCopilot.Application.FinancialData.CashFlowReport.CashFlowReportResult? cashFlow = null) =>
        new(null, [], [], [], QuarterlyMarkdown, DateTimeOffset.UtcNow, quarterly, balance, cashFlow);

    private static AiQueryResponse Response(FinancialStatementTableResult table) =>
        new(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.FinancialStatementTableLookup,
            ScannerPlan: null,
            ScannerTable: null,
            SymbolLookupTable: null,
            ExplainableAnswer: null,
            ConfidenceScore: null,
            TextAnswer: QuarterlyMarkdown,
            ClarificationRequired: false,
            ClarificationMessage: null,
            Usage: null,
            FinancialStatementTableResult: table);

    private static TelegramAssistantResponseRenderer Renderer(FakeImages images) =>
        new(new TelegramMonthlyTrendChartRenderer(), NullLogger<TelegramAssistantResponseRenderer>.Instance,
            statementImageRenderer: images);

    private sealed class FakeImages(bool fail = false) : ITelegramFinancialStatementImageRenderer
    {
        public FinancialStatementImageKind? Kind { get; private set; }

        public TelegramAssistantMediaAttachment Render(FinancialStatementTableResult result, FinancialStatementImageKind kind)
        {
            Kind = kind;
            if (fail) throw new TimeoutException("Statement image browser renderer is busy.");
            return new TelegramAssistantMediaAttachment("photo", "image/png", "x.png", "AA==", "hash", "v");
        }
    }
}
