using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Change unresolved-backfill (2026-12-05): the cleanup of report names, the matching rules shared by the import and the
/// backfill, and the backfill use case over fake stores.
/// </summary>
public sealed class FundSymbolBackfillTests
{
    private static readonly Guid FoladCompany = Guid.NewGuid();
    private static readonly Guid GoltashCompany = Guid.NewGuid();
    private static readonly Guid KavianCompany = Guid.NewGuid();
    private static readonly Guid AlborzA = Guid.NewGuid();
    private static readonly Guid AlborzB = Guid.NewGuid();
    private static readonly Guid MojInstrument = Guid.NewGuid();

    private static FundCatalogEntry Row(string symbol, string name, string isin, string? company = null, Guid? companyId = null, bool active = true, Guid? id = null) =>
        new(new FundInstrumentRef(id ?? Guid.NewGuid(), symbol, name, isin), company, "NO", active, companyId);

    /// <summary>Catalog rows written with Arabic «ي/ك» like TSETMC names.</summary>
    private static readonly FundCatalogEntry[] Catalog =
    [
        Row("فولاد", "فولاد مباركه اصفهان", "IRO1FOLD0001", "فولاد مبارکه اصفهان", FoladCompany),
        Row("فولادح", "ح . فولاد مباركه اصفهان", "IRR1FOLD0101", "ح. فولاد مبارکه اصفهان", Guid.NewGuid()),
        Row("شگل", "گلتاش", "IRO1GLTS0001", "گلتاش", GoltashCompany),
        Row("شگلح", "ح . گلتاش", "IRR1GLTS0101", "ح. گلتاش", Guid.NewGuid()),
        Row("فوکا", "فولاد كاويان", "IRO1FKAV0001", "فولاد کاویان", KavianCompany),
        Row("والبر", "سرمايه گذاري البرز", "IRO1ALBZ0001", "سرمایه گذاری البرز", AlborzA),
        Row("البرز", "سرمايه گذاري البرز", "IRO1ALBR0001", "سرمایه گذاری البرز", AlborzB),
        Row("موج", "صندوق س. اهرمي موج-س", "IRTKMOJ00001", id: MojInstrument),
        Row("اطلس", "صندوق س. اطلس مفيد-س", "IRTKATLS0001"),
        Row("اراد120", "مرابحه عام دولت120-ش.خ041118", "IRB5MF120001"),
        Row("اراد121", "مرابحه عام دولت121-ش.خ041118", "IRB5MF121001"),
        Row("اخزا301", "اسناد خزانه-م1بودجه02-050218", "IRB5KH301001")
    ];

    private static readonly FundIdentity[] Funds =
    [
        new(Guid.NewGuid(), "صندوق سرمایه گذاری اهرمی موج", null, "موج", MojInstrument, ["موج"]),
        new(Guid.NewGuid(), "صندوق آزمون بی‌نماد", null, "آزمو", null, [])
    ];

    private static FundSecurityResolver Resolver(IEnumerable<FundCatalogEntry>? catalog = null) =>
        new(new FundSecurityMatchIndex(catalog ?? Catalog), Funds);

    private static FundSecurityResolution Resolve(string reportName, FundEquitySecurityType? kind = null) =>
        Resolver().Resolve(FundSecurityName.Normalize(reportName), kind);

    // ---- Cleanup (Domain) ----

    [Theory]
    [InlineData("صندوق اهرمی موج-واحدهای عادی", "صندوق اهرمی موج", false)]
    [InlineData("صندوق اهرمی موج - واحد‌های ممتاز", "صندوق اهرمی موج", false)]
    [InlineData("صندوق اطلس (واحد عادی)", "صندوق اطلس", false)]
    [InlineData("فولاد مبارکه اصفهان (خروج)", "فولاد مبارکه اصفهان", false)]
    [InlineData("فولاد مبارکه اصفهان(ورود)", "فولاد مبارکه اصفهان", false)]
    [InlineData("ح. فولاد مبارکه اصفهان", "فولاد مبارکه اصفهان", true)]
    [InlineData("ح . فولاد مبارکه اصفهان", "فولاد مبارکه اصفهان", true)]
    [InlineData("گلتاش (تقدم)", "گلتاش", true)]
    [InlineData("حق تقدم گلتاش", "گلتاش", true)]
    [InlineData("فولاد کاویان (فوکا)", "فولاد کاویان (فوکا)", false)]
    public void Clean_RemovesTheReportsDecorations(string name, string expected, bool rights)
    {
        var clean = FundSecurityNameRules.Clean(name);
        Assert.Equal(expected, clean.Name);
        Assert.Equal(rights, clean.IsRights);
        Assert.False(clean.IsRetiredSymbol);
    }

    [Fact]
    public void Clean_MarksARetiredSymbol()
    {
        var clean = FundSecurityNameRules.Clean("بيمه زندگي كاريزما(نمادقدیمی حذف شده)");
        Assert.True(clean.IsRetiredSymbol);
        Assert.Equal("بیمه زندگی کاریزما", clean.Name);
    }

    [Theory]
    [InlineData("مرابحه عام دولت ۱۲۰-ش.خ ۰۴۱۱۱۸", new[] { "120", "41118" })]
    [InlineData("مرابحه عام دولت 120 سررسید 1404/11/18", new[] { "120", "41118" })]
    [InlineData("مرابحه عام دولت 120 سررسید 14041118", new[] { "120", "41118" })]
    [InlineData("اجاره تابان", new string[0])]
    public void Numbers_ReadTheSeriesAndTheMaturityTheCatalogsWay(string name, string[] expected) =>
        Assert.Equal(expected, FundSecurityNameRules.Numbers(name));

    // ---- One test per rule ----

    [Fact]
    public void FundUnit_IsMatchedToTheRegisteredFundsInstrument()
    {
        var result = Resolve("صندوق اهرمی موج-واحدهای عادی");
        Assert.Equal((FundSecurityRule.FundUnit, MojInstrument), (result.Rule, result.Instrument?.TradingInstrumentId));
    }

    [Fact]
    public void FundUnit_OfAnUnregisteredFund_IsMatchedByItsCatalogSymbolWord()
    {
        var result = Resolve("صندوق سرمایه گذاری اطلس-واحدهای عادی");
        Assert.Equal((FundSecurityRule.FundUnit, "اطلس"), (result.Rule, result.Instrument?.Symbol));
    }

    [Fact]
    public void FundUnit_OfARegisteredFundWithoutInstrument_NeedsReview()
    {
        var result = Resolve("صندوق آزمو-واحدهای عادی");
        Assert.Null(result.Instrument);
        Assert.Equal(FundSecurityReviewReasons.FundWithoutInstrument, result.Reason);
    }

    [Theory]
    [InlineData("فولاد مباركه اصفهان")]
    [InlineData("فولاد مبارکه‌اصفهان")]
    public void ArabicLettersAndZwnj_MatchTheSameShare(string name)
    {
        var result = Resolve(name);
        Assert.Equal((FundSecurityRule.ExactName, "فولاد"), (result.Rule, result.Instrument?.Symbol));
    }

    [Fact]
    public void ExitMarker_IsIgnored()
    {
        var result = Resolve("فولاد مبارکه اصفهان (خروج)");
        Assert.Equal((FundSecurityRule.ExactName, "فولاد"), (result.Rule, result.Instrument?.Symbol));
    }

    [Fact]
    public void SymbolInParentheses_IsUsed()
    {
        var result = Resolve("فولاد کاویان (فوکا)");
        Assert.Equal((FundSecurityRule.ParenthesizedSymbol, "فوکا"), (result.Rule, result.Instrument?.Symbol));
    }

    [Theory]
    [InlineData("ح. فولاد مبارکه اصفهان", "فولادح")]
    [InlineData("گلتاش (تقدم)", "شگلح")]
    [InlineData("حق تقدم گلتاش", "شگلح")]
    public void Rights_AreTheShareSymbolWithح_NeverTheShare(string name, string symbol)
    {
        var result = Resolve(name);
        Assert.Equal(symbol, result.Instrument?.Symbol);
    }

    [Fact]
    public void Rights_WithoutARightsRow_NeedReview()
    {
        var catalog = Catalog.Where(row => row.Instrument.Symbol != "شگلح").ToArray();
        var result = Resolver(catalog).Resolve(FundSecurityName.Normalize("گلتاش (تقدم)"));
        Assert.Null(result.Instrument);
        Assert.Equal(FundSecurityReviewReasons.RightsRowMissing, result.Reason);
        Assert.Equal(["شگلح"], result.Candidates);
    }

    [Fact]
    public void RetiredSymbol_IsNeverMatched()
    {
        var result = Resolve("فولاد کاویان (نماد قدیمی حذف شده)");
        Assert.Null(result.Instrument);
        Assert.Equal(FundSecurityReviewReasons.RetiredSymbol, result.Reason);
    }

    [Theory]
    [InlineData("مرابحه عام دولت ۱۲۰ سررسید ۰۴۱۱۱۸", "اراد120")]
    [InlineData("مرابحه عام دولت 121 سررسید 1404/11/18", "اراد121")]
    [InlineData("اسناد خزانه اسلامی 301 سررسید 1405/02/18", "اخزا301")]
    public void Bond_WithEveryNumber_IsMatched(string name, string symbol)
    {
        var result = Resolve(name);
        Assert.Equal((FundSecurityRule.BondNumbers, symbol), (result.Rule, result.Instrument?.Symbol));
    }

    [Fact]
    public void Bond_WithANumberNoBondHas_NeedsReview()
    {
        var result = Resolve("مرابحه عام دولت ۱۲۲-ش.خ ۰۴۱۱۱۸");
        Assert.Null(result.Instrument);
        Assert.Equal(FundSecurityReviewReasons.NoCandidate, result.Reason);
    }

    [Fact]
    public void Bond_WhoseNumbersFitTwoBonds_NeedsReview()
    {
        var result = Resolve("مرابحه عام دولت ش.خ ۰۴۱۱۱۸");
        Assert.Null(result.Instrument);
        Assert.Equal(FundSecurityReviewReasons.SeveralCandidates, result.Reason);
        Assert.Equal(["اراد120", "اراد121"], result.Candidates.Order().ToArray());
    }

    [Fact]
    public void TwoCandidates_ChangeNothing()
    {
        var result = Resolve("سرمایه گذاری البرز");
        Assert.Null(result.Instrument);
        Assert.Equal(FundSecurityReviewReasons.SeveralCandidates, result.Reason);
        Assert.Equal(["البرز", "والبر"], result.Candidates.Order().ToArray());
    }

    // ---- Board variants and rights rows are never candidates (owner, 2026-12-05) ----

    [Fact]
    public void RightsName_IgnoresTheNumberedBoardsOfTheRightsRow()
    {
        var goltash = Guid.NewGuid();
        FundCatalogEntry[] catalog =
        [
            Row("شگل", "گلتاش", "IRO1GLTS0001", "گلتاش", goltash),
            Row("شگلح", "ح . گلتاش", "", "گلتاش", goltash),
            Row("شگلح2", "ح . گلتاش", "", "گلتاش", goltash),
            Row("شگلح3", "ح . گلتاش", "", "گلتاش", goltash),
            Row("شگلح4", "ح . گلتاش", "", "گلتاش", goltash)
        ];

        var rights = Resolver(catalog).Resolve(FundSecurityName.Normalize("ح.گلتاش"));
        var share = Resolver(catalog).Resolve(FundSecurityName.Normalize("گلتاش"));

        Assert.Equal("شگلح", rights.Instrument?.Symbol);
        Assert.Equal("شگل", share.Instrument?.Symbol);
    }

    [Fact]
    public void FundUnit_OnSeveralBoards_IsTheMainBoardSymbol()
    {
        const string name = "صندوق س.انارنماد ارزش-درسهام";
        FundCatalogEntry[] catalog =
        [
            Row("انار", name, "IRTKANAR0001"), Row("انار2", name, "IRT3ANAR0001"),
            Row("انار3", name, "IRT3ANAR0002"), Row("انار4", name, "IRT3ANAR0003")
        ];

        Assert.Equal("انار", Resolver(catalog).Resolve(FundSecurityName.Normalize(name)).Instrument?.Symbol);
    }

    [Fact]
    public void Bond_OnSeveralBoards_IsTheMainBoardSymbol()
    {
        FundCatalogEntry[] catalog =
        [
            Row("فاران06", "مرابحه داروسازي فاران14060510", "IRB3FRN60001"),
            Row("فاران062", "مرابحه داروسازي فاران14060510", "IRB3FRN60002"),
            Row("فاران064", "مرابحه داروسازي فاران14060510", "IRB3FRN60004")
        ];

        Assert.Equal("فاران06", Resolver(catalog).Resolve(FundSecurityName.Normalize("مرابحه داروسازی فاران14060510")).Instrument?.Symbol);
    }

    [Fact]
    public void NumberedSymbol_OfAnotherIssuer_IsStillACandidate()
    {
        FundCatalogEntry[] catalog =
        [
            Row("اراد19", "مرابحه عام دولت-ش.خ0512", "IRB5MF190001"),
            Row("اراد193", "مرابحه عام دولت-ش.خ0512", "IRB5MK930001")
        ];

        var result = Resolver(catalog).Resolve(FundSecurityName.Normalize("مرابحه عام دولت-ش.خ0512"));

        Assert.Null(result.Instrument);
        Assert.Equal(["اراد19", "اراد193"], result.Candidates.Order().ToArray());
    }

    [Fact]
    public void DuplicateRowsOfOneSymbolAndName_AreOneSecurity()
    {
        FundCatalogEntry[] catalog =
        [
            Row("پترول", "تكميلي پتروشيمي خليج فارس", "IRO1PTRL0001", "تکمیلی پتروشیمی خلیج فارس", Guid.NewGuid()),
            Row("پترول", "تكميلي پتروشيمي خليج فارس", "IRO1PTRO0001", "تکمیلی پتروشیمی خلیج فارس", Guid.NewGuid(), active: false)
        ];

        Assert.Equal("IRO1PTRL0001", Resolver(catalog).Resolve(FundSecurityName.Normalize("تکمیلی پتروشیمی خلیج فارس (پترول)")).Instrument?.Isin);
    }

    [Theory]
    [InlineData("جمع", FundDisclosureRowKind.Total)]
    [InlineData("\u200Fجمع کل", FundDisclosureRowKind.Total)]
    [InlineData("نقل به صفحه بعد", FundDisclosureRowKind.CarryOut)]
    [InlineData("نقل از صفحه قبل", FundDisclosureRowKind.CarryIn)]
    [InlineData("\u202Bجمع نقل به صفحه بعد", FundDisclosureRowKind.CarryOut)]
    [InlineData("جمع نقل از صفحه قبل", FundDisclosureRowKind.CarryIn)]
    [InlineData("جمع نهایی", FundDisclosureRowKind.Total)]
    [InlineData("ندارد", FundDisclosureRowKind.Placeholder)]
    [InlineData("واحدهای صندوق", FundDisclosureRowKind.Placeholder)]
    [InlineData("صندوق س.انارنماد ارزش-درسهام", FundDisclosureRowKind.Item)]
    [InlineData("فولاد مبارکه اصفهان", FundDisclosureRowKind.Item)]
    public void DisclosureRowLabels_AreClassified(string name, FundDisclosureRowKind expected) =>
        Assert.Equal(expected, FundDisclosureRowLabel.Classify(name));

    [Fact]
    public void GamBankCertificate_IsReadAsABond()
    {
        FundCatalogEntry[] catalog =
        [
            Row("اگ060259", "گام بانک سينا0602", "IRB3GS060259"),
            Row("اگ060312", "گام بانک ملت0603", "IRB3GM060312")
        ];

        var result = Resolver(catalog).Resolve(FundSecurityName.Normalize("گواهی گام بانک سینا سررسید 0602"));

        Assert.Equal(("اگ060259", FundSecurityRule.BondNumbers), (result.Instrument?.Symbol, result.Rule));
    }

    [Fact]
    public void SeveralCandidates_CarryTheirNameAndIsin()
    {
        var result = Resolve("سرمایه گذاری البرز");

        Assert.Equal(
            ["البرز · سرمايه گذاري البرز · IRO1ALBR0001", "والبر · سرمايه گذاري البرز · IRO1ALBZ0001"],
            result.Details.Order().ToArray());
    }

    // ---- The use case ----

    [Fact]
    public async Task DryRun_ReportsEveryRule_AndWritesNothing()
    {
        var (useCase, backfill, notifier) = UseCase();

        var result = await useCase.ExecuteAsync(apply: false, [], "admin", "corr", CancellationToken.None);

        var report = Assert.IsType<FundSymbolBackfillReport>(result.Report);
        Assert.False(report.Applied);
        Assert.Empty(backfill.Applied);
        Assert.Equal(0, notifier.Calls);
        Assert.Equal(1, report.RuleCounts["saved-mapping"]);
        Assert.Equal(1, report.RuleCounts["linked-name"]);
        Assert.Equal(1, report.RuleCounts["fund-unit"]);
        Assert.Equal(1, report.RuleCounts["rights"]);
        Assert.Equal(1, report.RuleCounts["needs-review"]);
        Assert.Equal(1, report.SkippedNoListedSymbol);
        var review = Assert.Single(report.NeedsReview);
        Assert.Equal(("سرمایه گذاری البرز", FundSecurityReviewReasons.SeveralCandidates), (review.Name, review.Reason));
        var moj = Assert.Single(report.Matched, item => item.Rule == "fund-unit");
        Assert.Equal(("موج", 3, 6), (moj.Symbol, moj.Lines, moj.SnapshotRows));
    }

    [Fact]
    public async Task Apply_WritesTheMatchesOnly_SavesNewMappings_AndTellsTheCaches()
    {
        var (useCase, backfill, notifier) = UseCase();

        var result = await useCase.ExecuteAsync(apply: true, [], "admin", "corr", CancellationToken.None);

        Assert.True(result.Report!.Applied);
        Assert.Equal(1, notifier.Calls);
        var writes = backfill.Applied.ToDictionary(write => write.NormalizedName);
        Assert.Equal(4, writes.Count);
        Assert.False(writes["سهم نگاشت شده"].SaveMapping);
        Assert.True(writes[FundSecurityName.Normalize("صندوق اهرمی موج-واحدهای عادی")].SaveMapping);
        var linked = writes[FundSecurityName.Normalize("فولاد مبارکه اصفهان 50% تادیه")];
        Assert.Equal(("فولاد مبارکه اصفهان", "فولاد"), (linked.LinkedName, linked.Symbol));
        Assert.DoesNotContain("شمش طلا", writes.Keys);
        Assert.DoesNotContain("سرمایه گذاری البرز", writes.Keys);
    }

    [Fact]
    public async Task ApplyWhileAnotherRuns_IsBusy_AndTellsNoCache()
    {
        var (useCase, backfill, notifier) = UseCase();
        backfill.Busy = true;

        var result = await useCase.ExecuteAsync(apply: true, [], "admin", "corr", CancellationToken.None);

        Assert.True(result.Busy);
        Assert.Null(result.Report);
        Assert.Equal(0, notifier.Calls);
    }

    [Fact]
    public async Task Apply_LeavesOutTheNamesTheAdminUnticked()
    {
        var (useCase, backfill, _) = UseCase();
        var moj = FundSecurityName.Normalize("صندوق اهرمی موج-واحدهای عادی");

        var report = (await useCase.ExecuteAsync(apply: true, [moj], "admin", "corr", CancellationToken.None)).Report!;

        Assert.DoesNotContain(backfill.Applied, write => write.NormalizedName == moj);
        Assert.Equal(3, backfill.Applied.Count);
        Assert.Equal([moj], report.Excluded);
        Assert.DoesNotContain(report.Matched, item => item.Name == moj);
    }

    [Fact]
    public async Task ARightsNameSavedToItsShare_NeedsReview()
    {
        // 2026-12-05 production dry run: «آریا دانا (تقدم)» had a saved mapping to ولانا, the share.
        var name = FundSecurityName.Normalize("آریا دانا (تقدم)");
        var backfill = new FakeBackfillStore([new(name, FundEquitySecurityType.PreemptiveRight, 1, 2)], []);
        var import = new FakeImportStore(Funds, new Dictionary<string, FundSecurityMapping>(StringComparer.Ordinal)
        {
            [name] = new(name, Guid.NewGuid(), "ولانا", null)
        });
        var useCase = new BackfillFundSecuritySymbolsUseCase(backfill, import, new FakeCatalog(), new CountingNotifier(), TimeProvider.System);

        var report = (await useCase.ExecuteAsync(apply: true, [], "admin", "corr", CancellationToken.None)).Report!;

        Assert.Empty(backfill.Applied);
        var review = Assert.Single(report.NeedsReview);
        Assert.Equal((FundSecurityReviewReasons.MappingPointsToShare, "ولانا"), (review.Reason, review.Candidates.Single()));
    }

    [Fact]
    public async Task ARightsNameWithoutCandidates_TakesTheRightsOfItsBaseNamesSavedShare()
    {
        // 2026-12-05: «آریا دانا (تقدم)» had no candidate; «آریا دانا» is saved to the share, so its rights row is share + «ح».
        var name = FundSecurityName.Normalize("آریا دانا (تقدم)");
        var shareName = FundSecurityName.Normalize("آریا دانا");
        var backfill = new FakeBackfillStore([new(name, FundEquitySecurityType.PreemptiveRight, 1, 2)], []);
        var import = new FakeImportStore(Funds, new Dictionary<string, FundSecurityMapping>(StringComparer.Ordinal)
        {
            [shareName] = new(shareName, Catalog[0].Instrument.TradingInstrumentId, "فولاد", null)
        });
        var useCase = new BackfillFundSecuritySymbolsUseCase(backfill, import, new FakeCatalog(), new CountingNotifier(), TimeProvider.System);

        var report = (await useCase.ExecuteAsync(apply: false, [], "admin", "corr", CancellationToken.None)).Report!;

        var matched = Assert.Single(report.Matched);
        Assert.Equal((name, "rights", "فولادح"), (matched.Name, matched.Rule, matched.Symbol));
        Assert.Empty(report.NeedsReview);
    }

    [Fact]
    public async Task ARightsNameWhoseBaseNameIsNotSaved_StillNeedsReview()
    {
        var name = FundSecurityName.Normalize("آریا دانا (تقدم)");
        var backfill = new FakeBackfillStore([new(name, FundEquitySecurityType.PreemptiveRight, 1, 2)], []);
        var import = new FakeImportStore(Funds, new Dictionary<string, FundSecurityMapping>(StringComparer.Ordinal));
        var useCase = new BackfillFundSecuritySymbolsUseCase(backfill, import, new FakeCatalog(), new CountingNotifier(), TimeProvider.System);

        var report = (await useCase.ExecuteAsync(apply: false, [], "admin", "corr", CancellationToken.None)).Report!;

        Assert.Empty(report.Matched);
        Assert.Equal(FundSecurityReviewReasons.NoCandidate, Assert.Single(report.NeedsReview).Reason);
    }

    // ---- Manual choices (change manual-choices) ----

    private static (ApplyFundSymbolChoicesUseCase UseCase, FakeBackfillStore Backfill, CountingNotifier Notifier) Choices(
        IReadOnlyList<FundBackfillName>? names = null, IReadOnlyDictionary<string, FundSecurityMapping>? mappings = null)
    {
        var backfill = new FakeBackfillStore(names ?? [], []);
        var notifier = new CountingNotifier();
        var import = new FakeImportStore(Funds, mappings ?? new Dictionary<string, FundSecurityMapping>(StringComparer.Ordinal));
        return (new ApplyFundSymbolChoicesUseCase(backfill, import, new FakeCatalog(), notifier, TimeProvider.System), backfill, notifier);
    }

    [Fact]
    public async Task ManualChoice_WritesTheSymbol_AndSavesNoListedSymbol_AsTheAdmin()
    {
        var (useCase, backfill, notifier) = Choices();
        var foolad = Catalog[0].Instrument;

        var result = await useCase.ExecuteAsync(
        [
            new("تکمیلی پتروشیمی خلیج فارس (پترول)", foolad.TradingInstrumentId, false),
            new("گواهی سپرده پیوسته شمش نقره", null, true)
        ], "admin-1", "corr", CancellationToken.None);

        var applied = Assert.Single(result.Applied);
        Assert.Equal(("فولاد", "manual", 1, 2), (applied.Symbol, applied.Rule, applied.Lines, applied.SnapshotRows));
        Assert.Equal(["گواهی سپرده پیوسته شمش نقره"], backfill.NoListed);
        Assert.Equal("admin-1", backfill.ChoicesActor);
        Assert.True(Assert.Single(backfill.Applied).SaveMapping);
        Assert.Empty(result.Rejected);
        Assert.Equal(1, notifier.Calls);
    }

    [Fact]
    public async Task ManualChoice_IsRefused_ForASavedName_AnUnknownInstrument_RightsToShare_OrAnInvalidChoice()
    {
        var rights = FundSecurityName.Normalize("گلتاش (تقدم)");
        var (useCase, backfill, notifier) = Choices(
            [new(rights, FundEquitySecurityType.PreemptiveRight, 1, 2)],
            new Dictionary<string, FundSecurityMapping>(StringComparer.Ordinal) { ["سهم نگاشت شده"] = new("سهم نگاشت شده", Guid.NewGuid(), "نگاشت", null) });

        var result = await useCase.ExecuteAsync(
        [
            new("سهم نگاشت شده", Catalog[0].Instrument.TradingInstrumentId, false),
            new("سهم ناشناخته", Guid.NewGuid(), false),
            new(rights, Catalog[2].Instrument.TradingInstrumentId, false),
            new("هر دو", Catalog[0].Instrument.TradingInstrumentId, true),
            new("هیچ کدام", null, false)
        ], "admin-1", "corr", CancellationToken.None);

        Assert.Empty(result.Applied);
        Assert.Empty(backfill.Applied);
        Assert.Equal(0, notifier.Calls);
        Assert.Equal(
        [
            FundSymbolChoiceRejections.Invalid, FundSymbolChoiceRejections.Invalid, FundSymbolChoiceRejections.AlreadyMapped,
            FundSymbolChoiceRejections.UnknownInstrument, FundSymbolChoiceRejections.RightsToShare
        ], result.Rejected.Select(item => item.Reason).ToArray());
    }

    [Fact]
    public async Task ManualChoice_ARightsSymbolForARightsName_IsWritten()
    {
        var rights = FundSecurityName.Normalize("گلتاش (تقدم)");
        var (useCase, backfill, _) = Choices([new(rights, FundEquitySecurityType.PreemptiveRight, 1, 2)]);

        var result = await useCase.ExecuteAsync([new(rights, Catalog[3].Instrument.TradingInstrumentId, false)], "admin-1", "corr", CancellationToken.None);

        Assert.Equal("شگلح", Assert.Single(result.Applied).Symbol);
        Assert.Single(backfill.Applied);
    }

    [Fact]
    public async Task ManualChoice_WhileAnApplyRuns_IsBusy()
    {
        var (useCase, backfill, notifier) = Choices();
        backfill.Busy = true;

        var result = await useCase.ExecuteAsync([new("نام", null, true)], "admin-1", "corr", CancellationToken.None);

        Assert.True(result.Busy);
        Assert.Equal(0, notifier.Calls);
    }

    [Fact]
    public void SeveralCandidates_CarryTheCatalogRows_ForTheAdminToPick()
    {
        var result = Resolve("سرمایه گذاری البرز");

        Assert.Equal(["البرز", "والبر"], result.Instruments.Select(instrument => instrument.Symbol).Order().ToArray());
    }

    private static (BackfillFundSecuritySymbolsUseCase UseCase, FakeBackfillStore Backfill, CountingNotifier Notifier) UseCase()
    {
        var mapped = Guid.NewGuid();
        var backfill = new FakeBackfillStore(
        [
            new("سهم نگاشت شده", FundEquitySecurityType.OrdinaryEquity, 2, 4),
            new(FundSecurityName.Normalize("صندوق اهرمی موج-واحدهای عادی"), FundEquitySecurityType.InvestmentFundUnit, 3, 6),
            new(FundSecurityName.Normalize("گلتاش (تقدم)"), FundEquitySecurityType.PreemptiveRight, 1, 2),
            new("شمش طلا", FundEquitySecurityType.CommodityCertificate, 5, 10),
            new("سرمایه گذاری البرز", FundEquitySecurityType.OrdinaryEquity, 1, 2)
        ], [FundSecurityName.Normalize("فولاد مبارکه اصفهان 50% تادیه"), "شمش طلا"]);
        var import = new FakeImportStore(Funds, new Dictionary<string, FundSecurityMapping>(StringComparer.Ordinal)
        {
            ["سهم نگاشت شده"] = new("سهم نگاشت شده", mapped, "نگاشت", null),
            ["شمش طلا"] = new("شمش طلا", null, null, null, NoListedSymbol: true),
            [FundSecurityName.Normalize("فولاد مبارکه اصفهان 50% تادیه")] =
                new(FundSecurityName.Normalize("فولاد مبارکه اصفهان 50% تادیه"), null, null, "فولاد مبارکه اصفهان")
        });
        var notifier = new CountingNotifier();
        return (new BackfillFundSecuritySymbolsUseCase(backfill, import, new FakeCatalog(), notifier, TimeProvider.System), backfill, notifier);
    }

    private sealed class FakeCatalog : IFundSecurityCatalog
    {
        public Task<FundSecurityResolver> GetResolverAsync(IReadOnlyList<FundIdentity> funds, CancellationToken cancellationToken) =>
            Task.FromResult(new FundSecurityResolver(new FundSecurityMatchIndex(Catalog), funds));

        public Task<IReadOnlyList<FundInstrumentRef>> SearchAsync(string query, FundInstrumentSearchKind kind, int limit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, FundInstrumentRef>> GetManyAsync(IReadOnlyCollection<Guid> tradingInstrumentIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, FundInstrumentRef>>(Catalog.Select(entry => entry.Instrument)
                .Where(instrument => tradingInstrumentIds.Contains(instrument.TradingInstrumentId))
                .ToDictionary(instrument => instrument.TradingInstrumentId));
    }

    private sealed class FakeBackfillStore(IReadOnlyList<FundBackfillName> names, IReadOnlyList<string> mappingNames) : IFundSymbolBackfillStore
    {
        public List<FundBackfillWrite> Applied { get; } = [];
        public bool Busy { get; set; }

        public Task<IReadOnlyList<FundBackfillName>> GetUnresolvedNamesAsync(CancellationToken cancellationToken) => Task.FromResult(names);

        public Task<IReadOnlyList<string>> GetMappingNamesWithoutInstrumentAsync(CancellationToken cancellationToken) => Task.FromResult(mappingNames);

        public Task<FundBackfillApplyOutcome> ApplyAsync(IReadOnlyList<FundBackfillWrite> writes, string actorId, string correlationId, string auditSummary,
            DateTimeOffset nowUtc, CancellationToken cancellationToken)
        {
            if (Busy) throw new FundSymbolBackfillBusyException("busy");
            Applied.AddRange(writes);
            return Task.FromResult(new FundBackfillApplyOutcome(
                writes.ToDictionary(write => write.NormalizedName, _ => new FundBackfillWritten(1, 2), StringComparer.Ordinal), 0));
        }

        public List<string> NoListed { get; } = [];
        public string? ChoicesActor { get; private set; }

        public Task<FundBackfillApplyOutcome> ApplyChoicesAsync(IReadOnlyList<FundBackfillWrite> writes, IReadOnlyList<string> noListedSymbolNames,
            string actorId, string correlationId, string auditSummary, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        {
            ChoicesActor = actorId;
            NoListed.AddRange(noListedSymbolNames);
            return ApplyAsync(writes, actorId, correlationId, auditSummary, nowUtc, cancellationToken);
        }
    }

    /// <summary>Only the two reads the backfill uses; every other member is not part of this test.</summary>
    private sealed class FakeImportStore(IReadOnlyList<FundIdentity> funds, IReadOnlyDictionary<string, FundSecurityMapping> mappings) : IFundPortfolioImportStore
    {
        public Task<IReadOnlyDictionary<string, FundSecurityMapping>> GetMappingsAsync(IReadOnlyCollection<string> normalizedNames, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, FundSecurityMapping>>(normalizedNames.Where(mappings.ContainsKey)
                .ToDictionary(name => name, name => mappings[name], StringComparer.Ordinal));

        public Task<IReadOnlyList<FundIdentity>> GetFundsAsync(CancellationToken cancellationToken) => Task.FromResult(funds);

        public Task SaveWorkbookFileAsync(string fileSha256, byte[] content, string originalFileName, string contentType, DateTimeOffset nowUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<byte[]?> GetWorkbookFileAsync(string fileSha256, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task CreatePreviewAsync(FundPortfolioImportPreviewRecord preview, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FundPortfolioImportPreviewRecord?> GetPreviewAsync(Guid previewId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task MarkPreviewConfirmedAsync(Guid previewId, Guid reportId, string outcome, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> DeleteExpiredPreviewsAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FundIdentity?> GetFundAsync(Guid fundId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task UpdateFundIdentityAsync(FundIdentity identity, DateTimeOffset nowUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StoredFundReportRef?> FindReportByFileAsync(string fileSha256, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StoredFundReportRef?> GetActiveReportAsync(Guid fundId, DateOnly periodEndDate, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> GetLatestRevisionAsync(Guid fundId, DateOnly periodEndDate, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<(StoredFundReportRef Report, IReadOnlyList<FundStoredPosition> Positions)?> GetPreviousMonthAsync(Guid fundId, DateOnly periodEndDate, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task CommitImportAsync(FundPortfolioImportCommit commit, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<FundAdminSummary>> ListFundSummariesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<FundAdminReport>> ListReportsAsync(Guid fundId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FundDeletedReport?> DeleteReportAsync(Guid fundId, Guid reportId, string actorId, string correlationId, DateTimeOffset nowUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class CountingNotifier : IFundPortfolioChangeNotifier
    {
        public int Calls { get; private set; }
        public void FundsChanged() => Calls++;
    }
}
