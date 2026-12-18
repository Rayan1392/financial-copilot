using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Technical.Chart;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;
using FinancialCopilot.Infrastructure.Authentication;

using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Domain.Financial.ValueObjects;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests;

public sealed class Structure215ConsumerTests
{
    [Theory]
    [InlineData("نمودار فولاد را نشان بده", TechnicalTimeframe.Daily)]
    [InlineData("چارت هفتگی فولاد", TechnicalTimeframe.Weekly)]
    [InlineData("نمودار قیمت فولاد ماهانه رو نشون بده", TechnicalTimeframe.Monthly)]
    public void ChartPhrases(string message, TechnicalTimeframe frame) =>
        Assert.Equal(new BaseChartIntent("فولاد", frame), BaseChartIntent.Parse(message));

    [Theory]
    [InlineData("نمودار فروش ماهانه فولاد")]
    [InlineData("نمودار فولاد و فملی")]
    [InlineData("تحلیل تکنیکال فولاد")]
    [InlineData("نمودار قیمت")]
    public void OtherRequestsStayOut(string text) => Assert.Null(BaseChartIntent.Parse(text));

    [Theory]
    [InlineData("کدام سهم‌ها نزدیک حمایت هستند", false, null)]
    [InlineData("نمادهایی که مقاومت را شکستند", true, EventKind.BreakUp)]
    [InlineData("سهم هایی که به مقاومت پولبک زدند", true, EventKind.Retest)]
    public void ScreenPhrases(string text, bool resistance, EventKind? kind)
    {
        var ask = Assert.IsType<TechnicalScreenAsk>(TechnicalScreenIntentRules.TryMatch(text));
        var zone = Assert.IsType<ZoneCondition>(Assert.Single(ask.Conditions));
        Assert.Equal(resistance, zone.Resistance);
        Assert.Equal(kind, zone.Event);
    }

    [Fact]
    public void UsesPublishedDistanceAndTradingDayWindow()
    {
        var day = new DateOnly(2026, 12, 12);
        var prior = day.AddDays(-3);
        var calendar = new TechnicalScreenCalendar(new Dictionary<TechnicalTimeframe, IReadOnlyList<DateOnly>>
            { [TechnicalTimeframe.Daily] = [day, prior] });
        var shape = new Shape(ShapeKind.Zone, true, 0, 100, 102, 0, prior, [], [new(prior, EventKind.BreakUp)]);
        var instrument = new TechnicalScreenInstrument(1, [], [], calendar, [new(1, shape, false, 1.5)]);
        Assert.NotNull(new ZoneCondition(false, null).Evaluate(instrument, calendar));
        Assert.Null(new ZoneCondition(true, null).Evaluate(instrument, calendar));
        Assert.Null(new ZoneCondition(false, null, Percent: 1).Evaluate(instrument, calendar));
        Assert.Null(new ZoneCondition(true, EventKind.BreakUp).Evaluate(instrument, calendar));
        Assert.Equal(1, new ZoneCondition(true, EventKind.BreakUp, 2).Evaluate(instrument, calendar)?.AgeMarketDays);
    }

    [Fact]
    public async Task ScreenReadsOnlyMatchingChartRevision()
    {
        await using var db = new FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var date = new DateOnly(2026, 12, 12);
        var snapshot = new TechnicalDailySnapshotRow
        {
            Id = Guid.NewGuid(), InsCode = 215, TradingDate = date, Timeframe = "Daily", Basis = "Close",
            AlgorithmVersion = "snapshot", DataVersion = "first", Eligible = true, CreatedAt = DateTimeOffset.UtcNow
        };
        db.Add(snapshot);
        await db.SaveChangesAsync();
        var key = new StructureRevision(215, date, StructureEngine.Version, "first");
        var shape = new Shape(ShapeKind.Zone, true, 0, 100, 102, 0, date.AddDays(-1), [], [new(date, EventKind.BreakUp)]);
        await new EfCoreTechnicalStructureStore(db).SaveAsync(key,
            new(TrendState.Rising, [], [shape]), [], DateTimeOffset.UtcNow, CancellationToken.None);
        var reader = new EfCoreTechnicalScreenReader(db);
        var chart = await new EfCoreChartStructureReader(db).ReadAsync(key, CancellationToken.None);
        var zone = Assert.Single((await reader.ZonesAsync(date, CancellationToken.None))[215]);
        Assert.Equal(Assert.Single(chart!.Layers).Geometry.Events, zone.Shape.Events);
        Assert.Equal(100, zone.Shape.Lower);
        snapshot.DataVersion = "corrected";
        await db.SaveChangesAsync();
        Assert.Empty(await reader.ZonesAsync(date, CancellationToken.None));
    }

    [Fact]
    public void FlatPriceWithNoVolumeRendersPng()
    {
        var bar = new ChartBar(new DateOnly(2026, 12, 12), "1405/09/21", 100, 100, 100, 100, null, []);
        var answer = new BaseChartAnswer(new(new(1, "فولاد", "فولاد", false), TechnicalTimeframe.Daily,
            ChartPriceBasis.Adjusted, [bar], false, bar.Date, "v1", null));
        var response = new AiQueryResponse(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.TechnicalOverview,
            null, null, null, null, null, answer.Caption, false, null, null, BaseChartAnswer: answer);
        var renderer = new TelegramAssistantResponseRenderer(null!, NullLogger<TelegramAssistantResponseRenderer>.Instance);
        var media = Assert.Single(renderer.Render(response, "fa-IR")).Media!;
        Assert.NotNull(media);
        Assert.Equal("image/png", media.ContentType);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, Convert.FromBase64String(media.ContentBase64)[..8]);
    }
}
