using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.DataTools.Ime;
using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 214 Slice A: the company products card (calculator, wordings, window, billing, switch, text).</summary>
public sealed class Ime214CompanyProductsTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);
    private static readonly DateOnly Day1 = new(2026, 12, 13);
    private static readonly DateOnly Day2 = new(2026, 12, 15);
    private static readonly Guid CompanyId = Guid.NewGuid();

    // Values in thousand rial: 1e7 thousand rial = 1 billion toman.
    private static IReadOnlyList<ImePriceTrade> Trades() =>
    [
        // پلی اتیلن (two grades): cash 2 rows, forward 1 row, one unsold cash offer.
        Trade(Day1, "پلی اتیلن سنگین CRP100B", ImePriceBucket.Cash, 1000, 600_000_000m, price: 60_000, basePrice: 50_000, offered: 1000, demand: 2000),
        Trade(Day2, "پلی اتیلن سنگین BL3", ImePriceBucket.Cash, 500, 300_000_000m, price: 60_000, basePrice: 60_000, offered: 1000, demand: 500),
        Trade(Day2, "پلی اتیلن سنگین CRP100B", ImePriceBucket.Forward, 200, 100_000_000m, price: 50_000, basePrice: 50_000, offered: 200, demand: 200),
        Trade(Day2, "پلی اتیلن سنگین BL3", ImePriceBucket.Cash, 0, 0m, price: null, basePrice: 60_000, offered: 300, demand: 0),
        // منواتانول آمین sold by the kilogram, exported in dollars.
        Trade(Day2, "منواتانول آمین", ImePriceBucket.Export, 100_000, 100_000_000m, price: 800, basePrice: 700, offered: 100_000, demand: 150_000, unit: "کیلوگرم", currency: "دلار", sourceTotal: 80_000m),
        // پروپیلن گلایکول: offered, never sold.
        Trade(Day1, "پروپیلن گلایکول", ImePriceBucket.Cash, 0, 0m, price: null, basePrice: 90_000, offered: 100, demand: 0),
        Trade(Day2, "پروپیلن گلایکول", ImePriceBucket.Cash, 0, 0m, price: null, basePrice: 90_000, offered: 100, demand: 0)
    ];

    private static ImePriceTrade Trade(
        DateOnly date, string goods, ImePriceBucket bucket, decimal quantity, decimal value, decimal? price, decimal? basePrice,
        decimal offered, decimal demand, string unit = "تن", string? currency = null, decimal? sourceTotal = null) =>
        new(date, goods, unit, bucket, quantity, value, sourceTotal ?? value, currency, price, basePrice, price, price, offered, demand);

    private static ImeCompanyProductsView View(decimal previous = 800_000_000m)
    {
        var trades = Trades();
        var goods = trades.GroupBy(trade => (trade.GoodsName, trade.Unit))
            .Select(group => new ImeGoodsSummary(group.Key.GoodsName, group.Key.Unit, group.Sum(t => t.Quantity),
                group.Where(t => t.Quantity > 0).Sum(t => t.ValueThousandRial),
                group.Where(t => t.Quantity > 0).Select(t => (DateOnly?)t.TradeDate).Max()))
            .ToList();
        return ImeCompanyProductsCalculator.Build(Day1, Day2, trades, GetImeProductPriceTrendUseCase.Groups(goods), previous, ImeShamsiDate.YearMonthOf);
    }

    [Fact]
    public void Polyethylene_and_polypropylene_are_two_products_labelled_by_their_shared_words()
    {
        var groups = FinancialCopilot.Domain.Financial.Ime.ImeGoodsNameRules.Groups(
            ["پلی اتیلن سنگین CRP100B", "پلی‌اتیلن سنگین BL3", "پلی پروپیلن نساجی", "شمش فولادی 5SP", "شمش فولادی 3SP"]);

        Assert.Equivalent(new[] { "پلی اتیلن سنگین", "پلی پروپیلن نساجی", "شمش فولادی" }, groups.Select(group => group.Label).ToArray());
        Assert.Equal(2, groups.Single(group => group.Key == "پلی اتیلن").Names.Count);
    }

    [Fact]
    public void AC1_totals_sum_every_market_and_compare_with_the_previous_window()
    {
        var view = View();

        // 600 + 300 + 100 + 100 million thousand rial = 1.1e9 → 110 billion toman.
        Assert.Equal(1_100_000_000m, view.AllTotals.ValueThousandRial);
        Assert.Equal(110m, view.AllTotals.ValueBillionToman);
        Assert.Equal(37.5m, view.ChangePercent);
        Assert.Equal(9.1m, view.ExportSharePercent);
        Assert.Equal(9.1m, view.ForwardSharePercent);
        Assert.Equal(3, view.Days);
    }

    [Fact]
    public void AC2_every_product_is_listed_by_value_with_offer_only_products_last()
    {
        var view = View();

        Assert.Equal(3, view.Products.Count);
        Assert.Equal("پلی اتیلن سنگین", view.Products[0].Label);
        Assert.Equal(2, view.Products[0].Grades.Count);
        Assert.Equal("پروپیلن گلایکول", view.Products[2].Label);
        Assert.Equal(0m, view.Products[2].All.ValueThousandRial);
        Assert.Equal(2, view.Products[2].All.UnsoldOffers);
    }

    [Fact]
    public void AC3_row_figures_use_the_cash_line_for_price_and_competition()
    {
        var polyethylene = View().Products[0];
        var all = polyethylene.All;

        Assert.Equal(1_000_000_000m, all.ValueThousandRial);
        Assert.Equal(90.9m, all.SharePercent);
        Assert.Equal(1700m, all.SoldQuantity);
        Assert.Equal("تن", all.QuantityUnit);
        // Cash only: (20% × 1000 + 0% × 500) ÷ 1500.
        Assert.Equal(13.3m, all.CompetitionPercent);
        // Last cash day: 300,000,000 thousand rial ÷ 500 t × 100 → 60,000,000 toman per ton.
        Assert.Equal(60_000_000m, all.LastPrice);
        Assert.Equal("تومان بر تن", all.PriceUnit);
        Assert.Equal([ImeCompanyProductsSegment.All, ImeCompanyProductsSegment.Cash, ImeCompanyProductsSegment.Forward],
            polyethylene.Segments.Select(segment => segment.Segment));
        // Demand ÷ supply over every row of the product, unsold offers included: 2700 ÷ 2500.
        Assert.Equal(1.08m, all.DemandToSupply);
    }

    [Fact]
    public void AC4_sold_of_offered_counts_ton_and_kilogram_rows_only()
    {
        var totals = View().AllTotals;

        // Sold 1000 + 500 + 200 + 100 (kg → t) = 1800; offered 1000 + 1000 + 200 + 300 + 100 + 100 + 100 = 2800.
        Assert.Equal(64.3m, totals.SoldOfOfferedPercent);
    }

    [Fact]
    public void AC5_segments_carry_their_own_totals_and_shares()
    {
        var view = View();
        var export = view.Totals.Single(total => total.Segment == ImeCompanyProductsSegment.Export);
        var amine = view.Products.Single(row => row.Label == "منواتانول آمین");
        var exportFigures = amine.Segments.Single(segment => segment.Segment == ImeCompanyProductsSegment.Export);

        Assert.Equal(1, export.Products);
        Assert.Equal(100m, exportFigures.SharePercent);
        Assert.Equal("دلار بر تن", exportFigures.PriceUnit);
        Assert.Equal(100m, exportFigures.SoldQuantity);
    }

    [Theory]
    [InlineData("محصولات شاراک در بورس کالا", null, null)]
    [InlineData("محصولات شاراک در بورس کالا ۳۰ روز اخیر", null, 30)]
    [InlineData("محصولات شاراک در بورس کالا در ۹۰ روز گذشته", null, 90)]
    [InlineData("محصولات شاراک در بورس کالا ۱۲ ماه اخیر", 12, null)]
    [InlineData("لیست محصولات شاراک در بورس کالا", null, null)]
    [InlineData("فهرست همه محصولات شاراک در بورس کالا", null, null)]
    public void AC6_list_wordings_carry_the_window(string message, int? months, int? days)
    {
        var request = ImeProductPriceIntentRules.TryMatch(message);

        Assert.NotNull(request);
        Assert.True(request.ListOnly);
        Assert.Equal(["شاراک"], request.Words);
        Assert.Equal(months, request.Months);
        Assert.Equal(days, request.Days);
    }

    [Theory]
    [InlineData("فهرست بیشترین قیمت در بورس کالا")]
    [InlineData("لیست قیمت گندله کگهر در بورس کالا")]
    [InlineData("محصولات شاراک در بورس کالا ۰ روز اخیر")]
    public void Other_list_wordings_keep_their_routes(string message) =>
        Assert.Null(ImeProductPriceIntentRules.TryMatch(message));

    [Theory]
    [InlineData(null, null, 30)]
    [InlineData(0, "گندله", null)]
    [InlineData(6, "شمش 5SP", 90)]
    public void The_days_travel_in_the_slot_beside_months_and_product(int? months, string? product, int? days)
    {
        var request = new ImeProductPriceQuestion([], "شاراک", product, months, ListOnly: product is null, Days: days);

        Assert.Equal((months is 0 ? null : months, product), ImeProductPriceQuestion.ParseSlot(request.SlotValue));
        Assert.Equal(days, ImeProductPriceQuestion.ParseDays(request.SlotValue));
    }

    [Fact]
    public void An_old_slot_without_days_still_parses() =>
        Assert.Equal(((int?)12, (string?)"گندله"), ImeProductPriceQuestion.ParseSlot("ime-price=12|گندله"));

    [Fact]
    public void AC8_the_products_card_settles_at_one_credit_and_the_old_list_stays_free()
    {
        var card = ImeCompanyProductsCardBuilder.Card("شاراک", "پتروشیمی شازند", View(), null);
        var list = ImeProductPriceCardBuilder.ProductList("شاراک", "پتروشیمی شازند", Day1, Day2, [], null) with
        {
            Products = [new ImeProductPriceListItem("k", "پلی اتیلن", [], 1m, Day2, null, null, null)]
        };

        Assert.Equal(ImeCompanyProductsBillingPolicy.AnsweredStatus, SemanticBillingCompletionStatus.For(Executed(card)));
        Assert.Equal(1m, ImeCompanyProductsBillingPolicy.FixedCredits(ImeCompanyProductsBillingPolicy.AnsweredStatus));
        Assert.Null(ImeCompanyProductsBillingPolicy.FixedCredits("Completed"));
        Assert.Equal(SemanticBillingCompletionStatus.InformationalReply, SemanticBillingCompletionStatus.For(Executed(list)));
    }

    [Fact]
    public async Task AC15_the_switch_chooses_between_the_products_card_and_the_old_list()
    {
        var reader = new FakeReader(Trades());
        var companies = new FakeCompanies();
        var time = new FixedTime(new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero));
        var trend = new GetImeProductPriceTrendUseCase(reader, companies, time);
        var products = new GetImeCompanyProductsUseCase(reader, companies, time);

        var on = await new GetImeProductPriceCardUseCase(trend, reader, time, null, new ImeCompanyProductsSettings(true), products)
            .ExecuteAsync("شاراک", null, null, CancellationToken.None, 30);
        var onRangeDays = reader.LastRangeDays;
        var off = await new GetImeProductPriceCardUseCase(trend, reader, time, null, new ImeCompanyProductsSettings(false), products)
            .ExecuteAsync("شاراک", null, null, CancellationToken.None);

        Assert.Equal(ImeProductPriceCardMode.CompanyProducts, on.Card!.Mode);
        Assert.Equal(30, on.Card.CompanyProducts!.Days);
        Assert.Equal(30, onRangeDays);
        Assert.Equal(ImeProductPriceCardMode.ProductList, off.Card!.Mode);
    }

    [Fact]
    public async Task A_short_window_without_rows_widens_to_twelve_months_once()
    {
        var reader = new FakeReader(Trades()) { EmptyUnderDays = 60 };
        var time = new FixedTime(new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero));

        var result = await new GetImeCompanyProductsUseCase(reader, new FakeCompanies(), time)
            .ExecuteAsync(new ImeCompanyProductsRequest(null, "شاراک", 30), CancellationToken.None);

        Assert.Equal(ImeCompanyProductsStatus.Ok, result.Status);
        Assert.Equal(30, result.WidenedFromDays);
        Assert.Equal(365, result.View!.Days);
        var card = ImeCompanyProductsCardBuilder.Card("شاراک", "پتروشیمی شازند", result.View, result.WidenedFromDays);
        Assert.Contains("۱۲ ماه اخیر", card.NoteFa);
    }

    [Fact]
    public async Task An_unmapped_share_has_no_card()
    {
        var time = new FixedTime(new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero));
        var result = await new GetImeCompanyProductsUseCase(new FakeReader([]), new FakeCompanies(found: false), time)
            .ExecuteAsync(new ImeCompanyProductsRequest(null, "شاراک"), CancellationToken.None);

        Assert.Equal(ImeCompanyProductsStatus.CompanyNotFound, result.Status);
    }

    [Fact]
    public void AC9_the_text_lists_totals_rows_and_offer_only_products()
    {
        var text = ImeProductPriceTextComposer.Compose(ImeCompanyProductsCardBuilder.Card("شاراک", "پتروشیمی شازند", View(), null));

        Assert.Contains("محصولات شاراک در بورس کالا", text);
        Assert.Contains("• ارزش فروش: ۱۱۰ میلیارد تومان", text);
        Assert.Contains("۱. پلی اتیلن سنگین", text);
        Assert.Contains("پروپیلن گلایکول: فروش نرفت (۲ عرضهٔ بی‌خریدار)", text);
        Assert.Contains("«روند قیمت پلی اتیلن سنگین شاراک در بورس کالا»", text);
        Assert.NotNull(ImeProductPriceIntentRules.TryMatch("روند قیمت پلی اتیلن سنگین شاراک در بورس کالا"));
    }

    [Fact]
    public async Task AC10_the_tool_returns_the_view_and_refuses_bad_days()
    {
        var time = new FixedTime(new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero));
        var useCase = new GetImeCompanyProductsUseCase(new FakeReader(Trades()), new FakeCompanies(), time);
        var tool = new GetImeCompanyProductsTool(useCase, null!);

        var ok = await tool.ExecuteAsync(new ImeCompanyProductsToolRequest("شاراک", 90), CancellationToken.None);
        var bad = await tool.ExecuteAsync(new ImeCompanyProductsToolRequest("شاراک", 0), CancellationToken.None);

        Assert.Null(ok.Error);
        Assert.Equal(3, ok.Data!.Products.Count);
        Assert.Equal("bad_days", bad.Error!.Code);
    }

    private static CapabilityExecutionResult Executed(ImeProductPriceCard card) =>
        new(ImeProductPriceCapability.Code, 1, CapabilityExecutionStatus.Executed, "ok", card);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeReader(IReadOnlyList<ImePriceTrade> trades) : IImeProductPriceReader
    {
        public int? LastRangeDays { get; private set; }

        /// <summary>Windows shorter than this many days read nothing.</summary>
        public int EmptyUnderDays { get; init; }

        public Task<IReadOnlyList<ImeGoodsSummary>> GoodsAsync(Guid companyId, ImeDateRange range, CancellationToken cancellationToken)
        {
            if (range.To < Today) return Task.FromResult<IReadOnlyList<ImeGoodsSummary>>([new ImeGoodsSummary("x", "تن", 1, 800_000_000m, range.To)]);
            LastRangeDays = range.To.DayNumber - range.From.DayNumber + 1;
            if (LastRangeDays < EmptyUnderDays) return Task.FromResult<IReadOnlyList<ImeGoodsSummary>>([]);
            IReadOnlyList<ImeGoodsSummary> goods = trades.GroupBy(trade => (trade.GoodsName, trade.Unit))
                .Select(group => new ImeGoodsSummary(group.Key.GoodsName, group.Key.Unit, group.Sum(t => t.Quantity),
                    group.Where(t => t.Quantity > 0).Sum(t => t.ValueThousandRial),
                    group.Where(t => t.Quantity > 0).Select(t => (DateOnly?)t.TradeDate).Max()))
                .ToList();
            return Task.FromResult(goods);
        }

        public Task<IReadOnlyList<ImePriceTrade>> TradesAsync(
            Guid companyId, IReadOnlyCollection<string> goodsNames, ImeDateRange range, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ImePriceTrade>>(trades.Where(trade => goodsNames.Contains(trade.GoodsName)).ToList());
    }

    private sealed class FakeCompanies(bool found = true) : IImeSalesPreviewReader
    {
        public Task<Guid?> FindCompanyAsync(string symbol, CancellationToken cancellationToken) =>
            Task.FromResult<Guid?>(found ? CompanyId : null);

        public Task<IReadOnlyDictionary<Guid, ImeMappedCompanyView>> CompaniesAsync(IReadOnlyCollection<Guid> companyIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, ImeMappedCompanyView>>(new Dictionary<Guid, ImeMappedCompanyView>
            {
                [CompanyId] = new(CompanyId, "پتروشیمی شازند", "شاراک", "NoavaranCurrentApi", "118")
            });

        public Task<IReadOnlyList<ImeCompanyMonth>> MonthsAsync(IReadOnlyCollection<Guid>? companyIds, int fromYearMonth, int toYearMonth, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<DateOnly>> MarketDaysAsync(ImeDateRange range, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ImeDailyValue>> CompanyDailyAsync(Guid companyId, ImeDateRange range, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<int, decimal>>> CodalSalesAsync(
            IReadOnlyCollection<Guid> companyIds, int fromYearMonth, int toYearMonth, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
