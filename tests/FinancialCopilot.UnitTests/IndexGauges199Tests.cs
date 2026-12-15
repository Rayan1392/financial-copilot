using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.MarketPrices;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 change "index gauges": index bars, the index name rule, the lookup and keeping indices out of screens.</summary>
public sealed class IndexGauges199Tests : IAsyncLifetime
{
    private const long Tedpix = 32097828799138957;
    private const long EqualWeight = 67130298613737946;
    private const long Car = 46342955726788357;
    private const long Metals = 71704845530629737;
    private const long TestIndex = 11;
    private const long CarShare = 2001;
    private static readonly DateOnly Start = new(2026, 10, 3);
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 0, 0, TimeSpan.Zero);

    private readonly Dictionary<long, Guid> _ids = [];
    private SqliteConnection _connection = null!;
    private FinancialIngestionDbContext _db = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        _db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync();
        Instrument(Tedpix, "شاخص كل6", "IRX6XTPI0006", "ID");
        Instrument(EqualWeight, "شاخص كل (هم وزن)6", "IRX6XTPI0026", "ID");
        Instrument(Car, "34-خودرو6", "IRX6X34T0006", "ID");
        Instrument(Metals, "27-فلزات اساسي6", "IRX6X27T0006", "ID");
        Instrument(TestIndex, "تست066", "IRXZXTST0006", "ID");
        Instrument(CarShare, "خودرو", "IRO1IKCO0001", "N1");
        await _db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private void Instrument(long code, string symbol, string isin, string market)
    {
        var id = Guid.NewGuid();
        _ids[code] = id;
        _db.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = id, ExternalInstrumentId = Guid.NewGuid(), ProviderName = "TsetmcWebService", InstrumentCode = code, InstrumentIsin = isin,
            Symbol = symbol, Name = "شركت شاخص", MarketCode = market, IsActive = true, LastSynchronizedAt = Now
        });
    }

    private void IndexValue(long code, int day, decimal value, decimal? high = null, decimal? low = null, string provider = "TsetmcWebService",
        int observedMinutes = 0) =>
        _db.DailyIndexSnapshots.Add(new DailyIndexSnapshotRow
        {
            Id = Guid.NewGuid(), ProviderName = provider, TradingInstrumentId = _ids[code], TradingDate = Start.AddDays(day), Value = value,
            High = high ?? value + 10, Low = low ?? value - 10, SourceKind = "test", ObservedAt = Now.AddMinutes(observedMinutes)
        });

    [Fact]
    public async Task Index_bars_come_from_stored_values_with_the_previous_value_as_open_and_no_volume()
    {
        IndexValue(Tedpix, 0, 1000);
        IndexValue(Tedpix, 1, 1010);
        IndexValue(Tedpix, 1, 999, provider: "StockMarketDb", observedMinutes: 5); // the direct row wins
        IndexValue(Tedpix, 2, 1030, high: 1040, low: 1005);
        await _db.SaveChangesAsync();
        var inputs = new EfCoreAdjustedBarInputs(_db, new EfCorePriceAdjustmentEventStore(_db));

        var input = await inputs.LoadAsync(Tedpix, Start.AddDays(10), CancellationToken.None);

        Assert.Equal(AdjustedBarInputs.IndexValuesSource, input.Source);
        Assert.Equal([1000m, 1010m, 1030m], input.Bars.Select(bar => bar.Close));
        Assert.Null(input.Bars[0].Open);
        Assert.Equal((1010m, 1040m, 1005m, 0m), (input.Bars[2].Open!.Value, input.Bars[2].High!.Value, input.Bars[2].Low!.Value, input.Bars[2].Volume));
        Assert.True(input.Bars[2].HasOhlc);
        Assert.Contains(Tedpix, await inputs.ListInstrumentCodesAsync(3, CancellationToken.None));
        Assert.DoesNotContain(EqualWeight, await inputs.ListInstrumentCodesAsync(3, CancellationToken.None));

        // The source is part of the data version, so index bars never share a version with trade bars of the same shape.
        var built = AdjustedBarRefresher.Build(input, Start.AddDays(10), AdjustedBarSettings.Default);
        Assert.NotEqual(AdjustedBarRefresher.DataVersion(built), AdjustedBarRefresher.DataVersion(built, source: input.Source));
    }

    [Theory]
    [InlineData("تحلیل تکنیکال شاخص کل", "شاخص کل")]
    [InlineData("وضعیت تکنیکال شاخص كل بورس؟", "شاخص کل")]
    [InlineData("تکنیکال شاخص", "شاخص کل")]
    [InlineData("تحلیل تکنیکال شاخص هم‌وزن", "شاخص کل هم وزن")]
    [InlineData("تکنیکال شاخص کل هم وزن", "شاخص کل هم وزن")]
    [InlineData("پیوت شاخص فرابورس", "شاخص فرابورس")]
    [InlineData("تحلیل تکنیکال شاخص قیمت", "شاخص قیمت")]
    [InlineData("تحلیل تکنیکال شاخص خودرو", "شاخص خودرو")]
    [InlineData("وضعیت تکنیکال شاخص فلزات اساسی چطوره", "شاخص فلزات اساسی")]
    public void Index_rule_reads_the_index_name(string message, string expected) =>
        Assert.Equal(expected, TechnicalIndexIntentRules.Match(message)?.Text);

    [Theory]
    [InlineData("تحلیل تکنیکال خودرو")]
    [InlineData("تحلیل تکنیکال فولاد")]
    [InlineData("تحلیل تکنیکال خودرو شاخص")]
    [InlineData("مقایسه شاخص کل و شاخص هم وزن")]
    [InlineData("سهم‌های بالای شاخص کل")]
    [InlineData("تکنیکال شاخص 30 شرکت بزرگ")]
    [InlineData("شاخص کل فرابورس قیمت")]
    public void Index_rule_leaves_other_questions_alone(string message) =>
        Assert.Null(TechnicalIndexIntentRules.Match(message));

    [Fact]
    public async Task Lookup_finds_total_and_industry_indices_but_never_a_share_or_a_test_index()
    {
        var lookup = new EfCoreTechnicalInstrumentLookup(_db);

        var total = Assert.Single(await lookup.FindIndexAsync(TechnicalIndexName.Total, CancellationToken.None));
        Assert.Equal((Tedpix, "شاخص کل", true), (total.InsCode, total.Symbol, total.IsIndex));
        Assert.Equal(EqualWeight, Assert.Single(await lookup.FindIndexAsync(TechnicalIndexName.TotalEqualWeight, CancellationToken.None)).InsCode);
        var car = Assert.Single(await lookup.FindIndexAsync(TechnicalIndexName.Industry("خودرو"), CancellationToken.None));
        Assert.Equal((Car, "شاخص خودرو"), (car.InsCode, car.Symbol));
        Assert.Equal(Metals, Assert.Single(await lookup.FindIndexAsync(TechnicalIndexName.Industry("فلزات اساسی"), CancellationToken.None)).InsCode);
        Assert.Equal(Metals, Assert.Single(await lookup.FindIndexAsync(TechnicalIndexName.Industry("فلزات"), CancellationToken.None)).InsCode);
        Assert.Empty(await lookup.FindIndexAsync(TechnicalIndexName.Industry("تست"), CancellationToken.None));
        Assert.Empty(await lookup.FindIndexAsync(TechnicalIndexName.Farabourse, CancellationToken.None));
    }

    [Fact]
    public async Task Screen_reader_keeps_index_snapshots_out_and_reads_the_total_index_for_the_radar()
    {
        var payload = Payload(Start).ToJson();
        foreach (var code in new[] { Tedpix, CarShare })
        {
            _db.TechnicalDailySnapshots.Add(new() { Id = Guid.NewGuid(), InsCode = code, TradingDate = Start, Timeframe = "Daily", Basis = "Close",
                AlgorithmVersion = "199.1.0", DataVersion = "v", Generation = 1, Eligible = true, PayloadJson = payload, CreatedAt = Now });
            _db.TechnicalSignals.Add(new() { Id = Guid.NewGuid(), InsCode = code, Timeframe = "Daily", Basis = "Close",
                SignalType = MaCrossCondition.GoldenCross, Direction = "Up", OccurredOn = Start, AlgorithmVersion = "199.1.0", CreatedAt = Now });
        }

        await _db.SaveChangesAsync();
        var reader = new EfCoreTechnicalScreenReader(_db);

        Assert.Equal(CarShare, Assert.Single(await reader.ListSnapshotsAsync(TechnicalTimeframe.Daily, [Start], CancellationToken.None)).InsCode);
        Assert.Equal(CarShare, Assert.Single(await reader.ListSignalsAsync([MaCrossCondition.GoldenCross], Start, CancellationToken.None)).InsCode);
        Assert.Equal(Tedpix, (await reader.TotalIndexSnapshotAsync(CancellationToken.None))!.InsCode);

        var off = await new TechnicalMarketRadarQuery(reader).GetAsync(CancellationToken.None);
        var on = await new TechnicalMarketRadarQuery(reader, new TechnicalIndexOverviewSettings(true)).GetAsync(CancellationToken.None);
        Assert.Null(off!.TotalIndex);
        Assert.Equal(1, on!.Eligible);
        Assert.Equal(("شاخص کل", "StrongPositive", "تحلیل تکنیکال شاخص کل"), (on.TotalIndex!.NameFa, on.TotalIndex.Summary, on.TotalIndex.QuestionFa));
        Assert.Contains("• شاخص کل: خلاصه مثبت قوی، میانگین‌ها مثبت قوی، نوسان‌نماها مثبت قوی", TechnicalRadarTextComposer.Compose(on));
    }

    [Fact]
    public void Index_card_switch_needs_the_overview_switch_too()
    {
        var sources = ChatCapabilitySourceMap.Empty;
        Assert.False(new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin).TechnicalIndexOverviewEnabled);
        Assert.False(new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin, sources, technicalIndexOverviewEnabled: true)
            .TechnicalIndexOverviewEnabled);
        Assert.True(new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin, sources, technicalOverviewEnabled: true,
            technicalIndexOverviewEnabled: true).TechnicalIndexOverviewEnabled);
    }

    private static TechnicalSnapshotPayload Payload(DateOnly date)
    {
        var group = new GroupRating(0.7, RatingLabel.StrongPositive, 20, 26, 2, 4, 14, true);
        var rating = new TechnicalRating(date, TechnicalTimeframe.Daily, PriceBasis.Close, group, group, group, []);
        return new TechnicalSnapshotPayload(rating, null!, [], new Dictionary<string, double?>(), []);
    }
}
