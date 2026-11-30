using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.ProductionSales;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Infrastructure.Authentication;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace FinancialCopilot.UnitTests;

/// <summary>Change 077 «production-sales-quantity-chart», AC-09: private chat text and picture.</summary>
public sealed class ProductionSalesTrend077TelegramTests
{
    private static ProductionSalesTrendResult Result =>
        ProductionSalesQuantityPolicy.Compute(ProductionSalesFixtures.Bakabl()).Result!;

    [Fact]
    public void TheAnswer_IsAPictureWithTheComposedText()
    {
        var messages = Render(new Chart());

        Assert.Equal("photo", messages[0].Media?.Kind);
        Assert.All(messages.Skip(1), message => Assert.Null(message.Media));
        var text = string.Concat(messages.Select(message => message.Text));
        Assert.Contains("تولید و فروش ماهانهٔ بکابل", text);
        Assert.Contains("۱٬۱۰۶", text);
        Assert.All(messages.Where(message => message.Media is not null), message => Assert.True(message.Text.Length <= 1024));
    }

    [Fact]
    public void AFailedPicture_LeavesTheText()
    {
        var messages = Render(new Chart(fails: true));

        Assert.All(messages, message => Assert.Null(message.Media));
        Assert.Contains("تولید و فروش ماهانهٔ بکابل", messages[0].Text);
    }

    [Fact]
    public void ThePicture_HasTwoPanelsInTheYearColors_AndItsFigures()
    {
        var (background, height, content) = TelegramProductionSalesChartRenderer.Draw(Result);

        using var bitmap = SKBitmap.Decode(background);
        Assert.Equal((TelegramMonthlyTrendChartRenderer.Width, height), (bitmap.Width, bitmap.Height));
        foreach (var (top, bottom) in new[] { (262, 552), (634, 924) })
        {
            Assert.True(Contains(bitmap, top, bottom, SKColor.Parse(TelegramProductionSalesChartRenderer.CurrentColor)));
            Assert.True(Contains(bitmap, top, bottom, SKColor.Parse(TelegramProductionSalesChartRenderer.PreviousColor)));
        }

        Assert.Equal("واحد: تن", content.Unit);
        Assert.Equal(["۱۴۰۵", "۱۴۰۴"], content.Legend.Select(label => label.Text));
        Assert.Contains(content.Explanations, line => line.BeforeValue.Contains("۱٬۱۰۶", StringComparison.Ordinal) && line.ValueLabel is not null);
        Assert.All(content.Explanations, line => Assert.True((line.BeforeValue + line.ValueLabel + line.AfterValue).Length <= 140));
    }

    [Fact]
    public void NegativeAndMissingValues_AreDrawnWithoutAFailure()
    {
        var pairs = Result.Pairs.Select((pair, index) => pair with
        {
            Current = pair.Current with { Production = null, Sales = index == 0 ? -250m : null },
            Previous = pair.Previous with { Production = index == 1 ? 0.4m : null, Sales = null }
        }).ToArray();

        var (background, _, _) = TelegramProductionSalesChartRenderer.Draw(Result with { Pairs = pairs, LastMonths = 12 });

        Assert.NotEmpty(background);
    }

    private static bool Contains(SKBitmap bitmap, int top, int bottom, SKColor color)
    {
        for (var y = top; y < bottom; y += 3)
        for (var x = 250; x < bitmap.Width - 90; x += 3)
            if (bitmap.GetPixel(x, y) == color) return true;
        return false;
    }

    private static IReadOnlyList<TelegramAssistantRenderedMessage> Render(ITelegramMonthlyTrendChartRenderer chart) =>
        new TelegramAssistantResponseRenderer(chart, NullLogger<TelegramAssistantResponseRenderer>.Instance).Render(
            new AiQueryResponse(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.ProductionSalesTrend,
                null, null, null, null, null, null, false, null,
                new UsageAccountingResult("AiQuery.MonthlySalesTrend", "Completed", 2, 99, "v1", false),
                ProductionSalesTrendResult: Result),
            "fa-IR");

    private sealed class Chart(bool fails = false) : ITelegramMonthlyTrendChartRenderer
    {
        public TelegramAssistantMediaAttachment Render(MonthlyActivityTrendResponse trend) => throw new NotSupportedException();

        public TelegramAssistantMediaAttachment Render(ProductionSalesTrendResult result) =>
            fails
                ? throw new TimeoutException("browser")
                : new TelegramAssistantMediaAttachment("photo", "image/png", "x.png", "AA==", "hash", "v1");
    }
}
