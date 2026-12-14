using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 205 Slice A: producer codes, names, the producer aggregate and the row rules.</summary>
public sealed class Ime205DomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("MSC-SLAB-00", "MSC")]
    [InlineData(" shpc-meafg-00", "SHPC")]
    [InlineData("IMID-OAIOL-620", "IMID")]
    public void Producer_code_is_the_symbol_prefix(string symbol, string expected) =>
        Assert.Equal(expected, ImeProducerCode.FromSymbol(symbol)!.Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-SLAB")]
    [InlineData("فولاد-00")]
    [InlineData("ABCDEFGHIJKLMNOPQ-00")]
    public void Invalid_symbol_has_no_producer_code(string? symbol) => Assert.Null(ImeProducerCode.FromSymbol(symbol));

    [Fact]
    public void Normalizer_folds_arabic_letters_spaces_and_case()
    {
        Assert.Equal(ImeNameNormalizer.Normalize("پتروشیمی  شازند"), ImeNameNormalizer.Normalize("پتروشيمي‌شازند"));
        Assert.Equal(ImeNameNormalizer.Normalize("Kaveh Steel"), ImeNameNormalizer.Normalize(" kaveh  STEEL "));
    }

    [Fact]
    public void Suggestion_keys_cover_names_inside_and_outside_parentheses_without_legal_words()
    {
        var keys = ImeNameNormalizer.SuggestionKeys("شرکت صنعتی و معدنی توسعه فراگیر سناباد (صنعتی و معدنی توسعه ملی)");
        Assert.Contains(ImeNameNormalizer.Normalize("صنعتی و معدنی توسعه ملی"), keys);
        Assert.Contains(ImeNameNormalizer.Normalize("صنعتی و معدنی توسعه فراگیر سناباد"), keys);
        Assert.DoesNotContain(keys, key => key.StartsWith("شرکت", StringComparison.Ordinal));
    }

    private static ImeProducer NewProducer() =>
        ImeProducer.Discover(Guid.NewGuid(), ImeProducerCode.Parse("MSC")!, "فولاد مبارکه اصفهان", "MSC-SLAB-00", Now);

    [Fact]
    public void First_name_is_accepted_and_the_producer_starts_unmapped()
    {
        var producer = NewProducer();
        Assert.Equal(ImeProducerStatus.Unmapped, producer.Status);
        Assert.Null(producer.ResolvedCompanyId);
        Assert.False(producer.Observe("فولاد مبارکه  اصفهان", "MSC-SLAB-00", Now.AddDays(1)));
        Assert.Single(producer.Names);
    }

    [Fact]
    public void Mapped_producer_resolves_its_company_until_a_new_name_raises_a_conflict()
    {
        var producer = NewProducer();
        var company = Guid.NewGuid();
        producer.MapTo(company, Guid.NewGuid(), "admin", Now);
        Assert.Equal(company, producer.ResolvedCompanyId);

        Assert.True(producer.Observe("شرکت دیگر", "MSC-BLOOM-00", Now.AddDays(2)));
        Assert.Equal(ImeProducerStatus.Conflict, producer.Status);
        Assert.Null(producer.ResolvedCompanyId);
        Assert.Throws<InvalidOperationException>(() => producer.MapTo(Guid.NewGuid(), Guid.NewGuid(), "admin", Now));
    }

    [Fact]
    public void Same_producer_review_accepts_the_name_and_keeps_the_mapping()
    {
        var producer = NewProducer();
        var company = Guid.NewGuid();
        producer.MapTo(company, Guid.NewGuid(), "admin", Now);
        producer.Observe("فولاد مبارکه", null, Now.AddDays(1));

        producer.ReviewConflict(ImeConflictDecision.SameProducer, "admin", null, Now.AddDays(1));
        Assert.Equal(ImeProducerStatus.Mapped, producer.Status);
        Assert.Equal(company, producer.ResolvedCompanyId);
        Assert.Single(producer.NewReviews);
    }

    [Fact]
    public void Different_producer_review_needs_a_note_and_disables_the_mapping()
    {
        var producer = NewProducer();
        producer.MapTo(Guid.NewGuid(), Guid.NewGuid(), "admin", Now);
        producer.Observe("شرکت دیگر", null, Now.AddDays(1));

        Assert.Throws<ArgumentException>(() => producer.ReviewConflict(ImeConflictDecision.DifferentProducer, "admin", " ", Now));
        producer.ReviewConflict(ImeConflictDecision.DifferentProducer, "admin", "code reused", Now.AddDays(1));
        Assert.Equal(ImeProducerStatus.Unmapped, producer.Status);
        Assert.Equal("شرکت دیگر", producer.DisplayName);
        Assert.Single(producer.Mappings);
        Assert.False(producer.Mappings[0].IsActive);
    }

    [Fact]
    public void Remapping_keeps_the_old_mapping_as_history()
    {
        var producer = NewProducer();
        producer.MapTo(Guid.NewGuid(), Guid.NewGuid(), "admin", Now);
        var second = Guid.NewGuid();
        producer.MapTo(second, Guid.NewGuid(), "admin", Now.AddHours(1));
        Assert.Equal(2, producer.Mappings.Count);
        Assert.Equal(second, producer.ActiveMapping!.CompanyId);
        Assert.True(producer.DisableMapping("admin", Now.AddHours(2)));
        Assert.False(producer.DisableMapping("admin", Now.AddHours(3)));
    }

    [Theory]
    [InlineData("سلف", ImeContractGroup.Forward, false)]
    [InlineData("سلف (مچینگ)", ImeContractGroup.Forward, true)]
    [InlineData("نقدی", ImeContractGroup.Spot, false)]
    [InlineData("نقدی (مچینگ)", ImeContractGroup.Spot, true)]
    [InlineData("نسیه", ImeContractGroup.Spot, false)]
    [InlineData("پریمیوم", ImeContractGroup.Other, false)]
    public void Contract_types_are_grouped(string type, ImeContractGroup group, bool matching)
    {
        Assert.Equal(group, ImeContractTypes.GroupOf(type));
        Assert.Equal(matching, ImeContractTypes.IsMatching(type));
    }

    private static ImeTradeObservation Row(string date = "1405/09/22", decimal? price = 100, decimal? quantity = 10, decimal? total = 1000) =>
        new() { Symbol = "MSC-SLAB-00", ProducerName = "فولاد مبارکه اصفهان", ContractType = "نقدی", Date = date, Price = price, Quantity = quantity, TotalPrice = total };

    private static readonly ImeDateRange Day = new(new DateOnly(2026, 12, 13), new DateOnly(2026, 12, 13));

    [Fact]
    public void Shamsi_dates_round_trip()
    {
        Assert.True(ImeShamsiDate.TryParse("1405/09/22", out var date));
        Assert.Equal(new DateOnly(2026, 12, 13), date);
        Assert.Equal("1405/09/22", ImeShamsiDate.Format(date));
        Assert.False(ImeShamsiDate.TryParse("1405/13/01", out _));
        Assert.Equal(140509, ImeShamsiDate.YearMonthOf(date));
        Assert.Equal(140412, ImeShamsiDate.PreviousMonth(140501));
        Assert.Equal(30, ImeShamsiDate.MonthRange(140508).Days);
    }

    [Fact]
    public void Row_rules_reject_bad_rows_and_flag_price_total_mismatch()
    {
        Assert.Equal(ImeRowRejection.None, ImeTradeRules.Validate(Row(), Day, out var tradeDate));
        Assert.Equal(new DateOnly(2026, 12, 13), tradeDate);
        Assert.Equal(ImeRowRejection.MissingSymbol, ImeTradeRules.Validate(Row() with { Symbol = " " }, Day, out _));
        Assert.Equal(ImeRowRejection.BadTradeDate, ImeTradeRules.Validate(Row("1405/99/01"), Day, out _));
        Assert.Equal(ImeRowRejection.OutsideRequestedRange, ImeTradeRules.Validate(Row("1405/09/21"), Day, out _));
        Assert.Equal(ImeRowRejection.NegativeValue, ImeTradeRules.Validate(Row(total: -1), Day, out _));

        Assert.False(ImeTradeRules.HasPriceTotalMismatch(Row()));
        Assert.False(ImeTradeRules.HasPriceTotalMismatch(Row(price: null, quantity: 0, total: 0)));
        Assert.True(ImeTradeRules.HasPriceTotalMismatch(Row(total: 2000)));
    }

    [Fact]
    public void Fingerprints_are_stable_and_keep_identical_rows_apart()
    {
        var rows = new[] { Row(), Row(), Row(total: 1001) };
        var first = ImeTradeRules.Fingerprints(rows);
        var second = ImeTradeRules.Fingerprints(rows.Select(row => row with { }).ToList());
        Assert.Equal(first, second);
        Assert.Equal(3, first.Distinct().Count());
        Assert.Equal(ImeTradeRules.Fingerprint(Row(price: 100m), 0), ImeTradeRules.Fingerprint(Row(price: 100.000m), 0));
    }

    [Fact]
    public void Schedule_runs_a_slot_once_and_retries_failures_with_a_limit()
    {
        var slot = new TimeOnly(15, 0);
        var sunday1530 = new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero); // 15:30 Tehran, Sunday
        var retry = TimeSpan.FromMinutes(15);
        Assert.True(ImeSchedule.IsDue(sunday1530, slot, [], retry, 4));
        Assert.False(ImeSchedule.IsDue(sunday1530.AddHours(-1), slot, [], retry, 4));
        Assert.False(ImeSchedule.IsDue(sunday1530, slot, [(ImeImportStatus.Succeeded, sunday1530.AddMinutes(-20))], retry, 4));
        Assert.False(ImeSchedule.IsDue(sunday1530, slot, [(ImeImportStatus.Failed, sunday1530.AddMinutes(-5))], retry, 4));
        Assert.True(ImeSchedule.IsDue(sunday1530, slot, [(ImeImportStatus.Failed, sunday1530.AddMinutes(-20))], retry, 4));
        Assert.False(ImeSchedule.IsDue(sunday1530, slot, [(ImeImportStatus.Running, sunday1530.AddMinutes(-10))], retry, 4));
        Assert.True(ImeSchedule.IsDue(sunday1530, slot, [(ImeImportStatus.Running, sunday1530.AddMinutes(-40))], retry, 4));
        Assert.False(ImeSchedule.IsDue(sunday1530, slot, Enumerable.Repeat((ImeImportStatus.Failed, sunday1530.AddHours(-1)), 4).ToList(), retry, 4));
        var thursday = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        Assert.False(ImeSchedule.IsDue(thursday, slot, [], retry, 4));
    }
}
