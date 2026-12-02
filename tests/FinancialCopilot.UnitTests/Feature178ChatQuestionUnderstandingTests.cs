using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Authentication;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 178 slice 1: free wording and mistyped symbols. The catalog used here is the local export of real
/// trading symbols (<c>Fixtures/Feature178/symbol-catalog.tsv</c>), so the correction rule is checked against the
/// symbols it will meet.
/// </summary>
public sealed class Feature178ChatQuestionUnderstandingTests
{
    private static readonly CanonicalEntityResolutionOptions Options = new();
    private static readonly Lazy<SymbolCatalogSnapshot> Catalog = new(LoadFixtureCatalog);

    // ---- Similarity -------------------------------------------------------------------------------------

    [Theory]
    [InlineData('ر', 'ز')]
    [InlineData('ز', 'ژ')]
    [InlineData('ب', 'پ')]
    [InlineData('ت', 'ث')]
    [InlineData('ک', 'گ')]
    [InlineData('س', 'ش')]
    [InlineData('ح', 'خ')]
    [InlineData('ع', 'غ')]
    [InlineData('ف', 'ق')]
    [InlineData('م', 'ک')] // keyboard neighbours
    public void ConfusableLetters_AreConfusableInBothDirections(char left, char right)
    {
        Assert.True(SymbolSimilarity.AreConfusable(left, right));
        Assert.True(SymbolSimilarity.AreConfusable(right, left));
    }

    [Fact]
    public void Similarity_CountsATranspositionAsOneEditAndAConfusableLetterAsHalf()
    {
        Assert.Equal(1m, SymbolSimilarity.Score("فولاد", "فولاد"));
        Assert.Equal(1, SymbolSimilarity.EditDistance("خودور", "خودرو"));
        Assert.Equal(1, SymbolSimilarity.EditDistance("فولادد", "فولاد"));
        Assert.Equal(2, SymbolSimilarity.EditDistance("فولاد", "فملی") - 1);
        // «ر» for «ز»: half an edit over six letters.
        Assert.Equal(1m - 0.5m / 6m, SymbolSimilarity.Score("ثبهسار", "ثبهساز"));
        Assert.Equal(SymbolSimilarity.Score("ثبهسار", "ثبهساز"), SymbolSimilarity.Score("ثبهساز", "ثبهسار"));
        Assert.False(SymbolSimilarity.AreConfusable('ا', 'ا'));
    }

    [Theory]
    [InlineData("ثبهسار", "ثبهساز", true)]  // confusable substitution
    [InlineData("خودور", "خودرو", true)]    // adjacent transposition
    [InlineData("فولادد", "فولاد", false)]   // insertion
    [InlineData("فولا", "فولاد", false)]     // deletion
    [InlineData("فولاد", "فولاد", false)]    // equal
    [InlineData("فولام", "فولاد", false)]    // substitution of letters that are not confusable
    public void SingleConfusableEdit_IsOneSubstitutionOrOneSwapOfTheSameLength(string typed, string symbol, bool expected) =>
        Assert.Equal(expected, SymbolSimilarity.IsSingleConfusableEdit(typed, symbol));

    // ---- Request words ----------------------------------------------------------------------------------

    [Fact]
    public void NoRequestWord_IsATradingSymbolOrCompanyKey()
    {
        var clashes = PersianRequestWords.All.Where(word => Catalog.Value.FindExact(word).Count > 0).ToArray();
        Assert.Empty(clashes);
    }

    // ---- Correction rule on the real symbols (requirement 10, AC-04 to AC-07) ---------------------------

    [Theory]
    [InlineData("ثبهسار", "ثبهساز")]
    [InlineData("فغدبر", "فغدیر")]
    [InlineData("فملب", "فملی")]
    [InlineData("شپنل", "شپنا")]
    [InlineData("وبملن", "وبملت")]
    [InlineData("خودور", "خودرو")]
    public void OneTypingSlipFromExactlyOneSymbol_IsAccepted(string typed, string expected)
    {
        var result = SymbolCorrectionPolicy.Evaluate(Catalog.Value, typed, autoCorrectEnabled: true);

        Assert.Equal(SymbolCorrectionDecision.Accept, result.Decision);
        Assert.Equal(expected, result.AcceptedSymbol);
    }

    [Theory]
    [InlineData("فولاذ")]   // «فولاد», «فولاژ» and «فولای» are all one edit away
    [InlineData("کگهز")]    // «کگهر» and «کگاز»
    [InlineData("ثبهسا")]   // a deletion
    [InlineData("ثبهسازز")] // an insertion
    public void ATypoThatIsNotOneClearSlip_IsAskedAndNeverAccepted(string typed)
    {
        var result = SymbolCorrectionPolicy.Evaluate(Catalog.Value, typed, autoCorrectEnabled: true);

        Assert.Equal(SymbolCorrectionDecision.Ask, result.Decision);
        Assert.Null(result.AcceptedSymbol);
    }

    [Fact]
    public void WithAutoCorrectOff_AClearSlipIsAsked()
    {
        var result = SymbolCorrectionPolicy.Evaluate(Catalog.Value, "ثبهسار", autoCorrectEnabled: false);

        Assert.Equal(SymbolCorrectionDecision.Ask, result.Decision);
    }

    [Fact]
    public void CommonWords_AreNeverCorrectedToASymbol()
    {
        var words = ("فروش سود رشد خرید تولید قیمت درآمد زیان بازار سهام سهم شرکت نماد گزارش تحلیل بررسی وضعیت روند " +
                     "نمودار چارت جدول ماهانه فصلی سالانه امسال پارسال مقایسه صنعت گروه محصول محصولات ترازنامه بدهی " +
                     "دارایی سرمایه حاشیه نسبت ارزش ارزنده بنیادی تکنیکال حجم معاملات صادرات داخلی تومان ریال میلیارد " +
                     "میلیون درصد افزایش کاهش بهترین بدترین چقدر چطور کدام کدوم امروز دیروز هفته اخیر گذشته آینده " +
                     "برآورد تعادلی فولادی پتروشیمی بانک بیمه غذایی پالایش نفت گاز برق طلا سکه دلار ارز تورم بهره " +
                     "نرخ مبلغ مقدار تناژ تعداد مجموع میانگین متوسط حداقل حداکثر بیشتر کمتر بالا پایین خوب قوی ضعیف " +
                     "میخوام میخواهم بگو لازم دارم ببینم ممنون چجوری")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.True(words.Length >= 100);

        var corrected = words
            .Where(word => SymbolCorrectionPolicy.Evaluate(Catalog.Value, word, autoCorrectEnabled: true).Decision
                == SymbolCorrectionDecision.Accept)
            .ToArray();

        Assert.Empty(corrected);
    }

    // ---- Grounding (requirements 4 and 5) ---------------------------------------------------------------

    [Fact]
    public void Grounding_FindsTheCompanyWhereverItStands()
    {
        var grounding = SymbolMentionGrounder.Ground("روند فروش فغدیر رو میخوام", Catalog.Value, Options, tiered: true);

        var mention = Assert.Single(grounding.Mentions);
        Assert.Equal("فغدیر", mention.Text);
        Assert.True(mention.Exact);
        Assert.Equal(["فغدیر"], grounding.CompanyPhrases);
    }

    [Fact]
    public void Grounding_TakesAMistypedSymbolAsTheProbableCompany_OnlyWhenNoCompanyIsKnown()
    {
        var typo = SymbolMentionGrounder.Ground("روند فروش فغدبر رو میخوام", Catalog.Value, Options, tiered: true);
        var mention = Assert.Single(typo.Mentions);
        Assert.Equal("فغدبر", mention.Text);
        Assert.False(mention.Exact);

        var known = SymbolMentionGrounder.Ground("مقایسه فولاد و فملب", Catalog.Value, Options, tiered: true);
        Assert.Equal(["فولاد"], known.Mentions.Select(item => item.Text));
    }

    [Fact]
    public void Grounding_ReadsACompanyNameOfSeveralWordsAsOneMention()
    {
        var snapshot = Snapshot(Company("فخوز", "فولاد خوزستان"), Company("فولاد", "فولاد مبارکه اصفهان"));

        var grounding = SymbolMentionGrounder.Ground("روند فروش شمش فولاد خوزستان", snapshot, Options, tiered: false);

        Assert.Equal(["فولاد خوزستان"], grounding.CompanyPhrases);
    }

    // ---- Interpretation (AC-01 to AC-03) ----------------------------------------------------------------

    public static TheoryData<string, string> ColloquialWordings => new()
    {
        { "روند فروش فغدیر رو میخوام", "monthly_activity_trend" },
        { "روند فروش فغدیر رو می‌خوام", "monthly_activity_trend" },
        { "روند فروش فغدیر را میخواهم", "monthly_activity_trend" },
        { "روند فروش فغدیر رو بده", "monthly_activity_trend" },
        { "روند فروش فغدیر رو بگو", "monthly_activity_trend" },
        { "روند فروش فغدیر رو لازم دارم", "monthly_activity_trend" },
        { "میشه روند فروش فغدیر رو بگی", "monthly_activity_trend" },
        { "روند فروش فغدیر رو برام بفرست", "monthly_activity_trend" },
        { "روند فروش فغدیر رو ببینم", "monthly_activity_trend" },
        { "ممنون میشم روند فروش فغدیر رو بدید", "monthly_activity_trend" },
        { "تحلیل فغدیر رو میخوام", "comprehensive_analysis" },
        { "میشه فغدیر رو بررسی کنی", "comprehensive_analysis" },
        { "P/E فغدیر رو میخوام", "symbol_metric_lookup" },
        { "P/E فغدیر رو بگو", "symbol_metric_lookup" }
    };

    [Theory]
    [MemberData(nameof(ColloquialWordings))]
    public async Task ColloquialWording_KeepsTheRouteAndTheCompanyOfTheBareWording(string message, string expectedCapability)
    {
        var registry = Registry();
        var interpreter = new DeterministicCapabilityInterpreter(registry);
        var grounding = SymbolMentionGrounder.Ground(message, Catalog.Value, Options, tiered: true);

        var interpretation = interpreter.Interpret(message, grounding);

        Assert.Equal(expectedCapability, interpretation.CapabilityCandidates.First().CapabilityCode);
        Assert.DoesNotContain(interpretation.EntityMentions, mention => mention.EntityType == "product");
        var resolved = Assert.IsType<EntityResolutionResult.Resolved>(
            await FixtureResolver().ResolveFromInterpretationAsync(interpretation));
        Assert.Equal("فغدیر", resolved.Entity.DisplaySymbol);
        Assert.True(EntityResolutionMatchKinds.IsExact(resolved.Evidence.MatchKind));
    }

    [Fact]
    public void ReportedWording_IsNoLongerAProductTrendEvenWithoutTheCatalog()
    {
        // The request-word list alone keeps «میخوام» out of the company slot (requirement 7).
        Assert.False(MonthlyProductTrendIntentRules.LooksLikeMonthlyProductTrendQuery("روند فروش فغدیر رو میخوام"));
        Assert.True(MonthlyProductTrendIntentRules.LooksLikeMonthlyProductTrendQuery("روند فروش محصولات گرم فولاد"));
    }

    [Theory]
    [InlineData("روند فروش فغدیر چطور بوده تو این مدت")]
    [InlineData("روند فروش فغدیر تو شش ماه اخیر عالی بوده")]
    public void AKnownCompany_IsTheCompanyWhateverWordsFollowIt(string message)
    {
        var grounding = SymbolMentionGrounder.Ground(message, Catalog.Value, Options, tiered: true);

        Assert.False(MonthlyProductTrendIntentRules.LooksLikeMonthlyProductTrendQuery(message, grounding.CompanyPhrases));
    }

    [Fact]
    public void ProductTrend_StillRoutesToTheProductCapability_WithARequestEnding()
    {
        const string message = "روند فروش محصولات گرم فولاد رو میخوام";
        var grounding = SymbolMentionGrounder.Ground(message, Catalog.Value, Options, tiered: true);

        var interpretation = new DeterministicCapabilityInterpreter(Registry()).Interpret(message, grounding);
        var query = MonthlyProductTrendIntentRules.BuildQuery(message, grounding.CompanyPhrases);

        Assert.Equal("product_sales_trend", interpretation.CapabilityCandidates.First().CapabilityCode);
        Assert.Equal("فولاد", query.CompanyText);
        Assert.Equal("گرم", query.ProductText);
        Assert.Contains(interpretation.EntityMentions, mention => mention.EntityType == "product");
    }

    // ---- Model proposal against catalog facts (requirement 8, AC-01) ------------------------------------

    [Fact]
    public async Task ModelProposalThatTookTheCompanyForAProduct_IsNotUsed()
    {
        const string message = "روند فروش فغدیر رو میخوام";
        var registry = Registry();
        var proposal = new QueryInterpretationProposal(
            ["product_sales_trend"], [], null, 0.93m, ["trend"],
            Entities: [new SemanticEntityProposal("فغدیر", "product", "product", 0.9m)]);
        var hybrid = new HybridCapabilityInterpreter(
            new DeterministicCapabilityInterpreter(registry), registry, new QueryInterpretationValidator(registry),
            new StubProposalProvider(proposal));
        var grounding = SymbolMentionGrounder.Ground(message, Catalog.Value, Options, tiered: true);

        var result = await hybrid.InterpretAsync(message, Guid.NewGuid(), "c-178", CancellationToken.None, grounding);

        Assert.False(result.ModelProposalUsed);
        Assert.Equal(SymbolGroundingArbitration.VetoStatus, result.SemanticStatus);
        Assert.Equal("monthly_activity_trend", result.Interpretation.CapabilityCandidates.First().CapabilityCode);
        Assert.Contains(result.Interpretation.Evidence, item => item.Category == SymbolGroundingArbitration.VetoEvidenceCategory);
        var resolved = Assert.IsType<EntityResolutionResult.Resolved>(
            await FixtureResolver().ResolveFromInterpretationAsync(result.Interpretation));
        Assert.Equal("فغدیر", resolved.Entity.DisplaySymbol);
    }

    [Fact]
    public async Task ModelSpanThatSwallowedARequestWord_StillResolvesTheCatalogCompany()
    {
        const string message = "روند فروش فغدیر رو میخوام";
        var registry = Registry();
        var proposal = new QueryInterpretationProposal(
            ["monthly_activity_trend"], [], null, 0.93m, ["trend"],
            Entities: [new SemanticEntityProposal("فغدیر رو", "company", null, 0.9m)]);
        var hybrid = new HybridCapabilityInterpreter(
            new DeterministicCapabilityInterpreter(registry), registry, new QueryInterpretationValidator(registry),
            new StubProposalProvider(proposal));
        var grounding = SymbolMentionGrounder.Ground(message, Catalog.Value, Options, tiered: true);

        var result = await hybrid.InterpretAsync(message, Guid.NewGuid(), "c-178", CancellationToken.None, grounding);

        Assert.True(result.ModelProposalUsed);
        var resolved = Assert.IsType<EntityResolutionResult.Resolved>(
            await FixtureResolver().ResolveFromInterpretationAsync(result.Interpretation));
        Assert.Equal("فغدیر", resolved.Entity.DisplaySymbol);
    }

    [Fact]
    public async Task ModelProposalWithARealProduct_IsKept()
    {
        const string message = "روند فروش محصولات گرم فولاد";
        var registry = Registry();
        var proposal = new QueryInterpretationProposal(
            ["product_sales_trend"], [], null, 0.93m, ["trend"],
            Entities:
            [
                new SemanticEntityProposal("فولاد", "company", null, 0.9m),
                new SemanticEntityProposal("محصولات گرم", "product", "product", 0.9m)
            ]);
        var hybrid = new HybridCapabilityInterpreter(
            new DeterministicCapabilityInterpreter(registry), registry, new QueryInterpretationValidator(registry),
            new StubProposalProvider(proposal));
        var grounding = SymbolMentionGrounder.Ground(message, Catalog.Value, Options, tiered: true);

        var result = await hybrid.InterpretAsync(message, Guid.NewGuid(), "c-178", CancellationToken.None, grounding);

        Assert.True(result.ModelProposalUsed);
        Assert.Equal("product_sales_trend", result.Interpretation.CapabilityCandidates.First().CapabilityCode);
    }

    [Fact]
    public async Task ModelProposalThatNamesNoProduct_IsKept()
    {
        // The model typed no span as the product, so nothing was taken for a company; the missing product is
        // left to the usual follow-up (Feature 148 Q10 in CyclicalWaves mode).
        const string message = "تولید گندله فولاد چقدر بوده؟";
        var registry = Registry();
        var proposal = new QueryInterpretationProposal(
            ["product_sales_value"], [], null, 0.93m, ["production"],
            Entities: [new SemanticEntityProposal("فولاد", "company", null, 0.95m)]);
        var hybrid = new HybridCapabilityInterpreter(
            new DeterministicCapabilityInterpreter(registry), registry, new QueryInterpretationValidator(registry),
            new StubProposalProvider(proposal));
        var grounding = SymbolMentionGrounder.Ground(message, Catalog.Value, Options, tiered: true);

        var result = await hybrid.InterpretAsync(message, Guid.NewGuid(), "c-178", CancellationToken.None, grounding);

        Assert.True(result.ModelProposalUsed);
        Assert.NotEqual(SymbolGroundingArbitration.VetoStatus, result.SemanticStatus);
        Assert.Equal("product_sales_value", result.Interpretation.CapabilityCandidates.First().CapabilityCode);
    }

    // ---- Resolver (AC-04 to AC-08)----------------------------------------------------------------------

    [Fact]
    public async Task MistypedSymbol_ResolvesWithTheTypedWordRecorded()
    {
        var interpretation = new DeterministicCapabilityInterpreter(Registry()).Interpret("روند فروش ثبهسار");

        var resolved = Assert.IsType<EntityResolutionResult.Resolved>(
            await FixtureResolver().ResolveFromInterpretationAsync(interpretation));

        Assert.Equal("ثبهساز", resolved.Entity.DisplaySymbol);
        Assert.Equal(EntityResolutionMatchKinds.TypoCorrected, resolved.Evidence.MatchKind);
        Assert.Equal("ثبهسار", resolved.Evidence.TypedMention);
        Assert.True(resolved.Evidence.Confidence < 1m);
        Assert.False(EntityResolutionMatchKinds.IsExact(resolved.Evidence.MatchKind));
    }

    [Fact]
    public async Task MistypedSymbol_WithAutoCorrectOff_IsOfferedAsCandidates()
    {
        var interpretation = new DeterministicCapabilityInterpreter(Registry()).Interpret("روند فروش ثبهسار");
        var resolver = FixtureResolver(new CanonicalEntityResolutionOptions { AutoCorrectEnabled = false });

        var ambiguous = Assert.IsType<EntityResolutionResult.Ambiguous>(
            await resolver.ResolveFromInterpretationAsync(interpretation));

        Assert.True(ambiguous.IsTypoCandidates);
        Assert.Equal("ثبهسار", ambiguous.TypedMention);
        Assert.InRange(ambiguous.Candidates.Count, 1, 3);
        Assert.Equal("ثبهساز", ambiguous.Candidates[0].Entity.DisplaySymbol);
    }

    [Fact]
    public async Task UnclearTypo_IsOfferedAsAtMostThreeCandidatesClosestFirst()
    {
        var interpretation = new DeterministicCapabilityInterpreter(Registry()).Interpret("روند فروش فولاذ");

        var ambiguous = Assert.IsType<EntityResolutionResult.Ambiguous>(
            await FixtureResolver().ResolveFromInterpretationAsync(interpretation));

        Assert.True(ambiguous.IsTypoCandidates);
        Assert.Equal("فولاذ", ambiguous.TypedMention);
        Assert.InRange(ambiguous.Candidates.Count, 1, 3);
        Assert.Equal("فولاد", ambiguous.Candidates[0].Entity.DisplaySymbol);
        Assert.True(ambiguous.Candidates.Zip(ambiguous.Candidates.Skip(1), (left, right) => left.Confidence >= right.Confidence).All(ok => ok));
    }

    [Fact]
    public async Task AKnownCompanyNextToAnUnknownWord_ResolvesTheKnownCompanyWithoutCorrection()
    {
        var interpretation = new DeterministicCapabilityInterpreter(Registry()).Interpret("تحلیل فولاد ثبهسار");

        var resolved = Assert.IsType<EntityResolutionResult.Resolved>(
            await FixtureResolver().ResolveFromInterpretationAsync(interpretation));

        Assert.Equal("فولاد", resolved.Entity.DisplaySymbol);
        Assert.Null(resolved.Evidence.TypedMention);
    }

    [Fact]
    public async Task SingleMentionLookup_NeverCorrectsOnItsOwn()
    {
        var result = await FixtureResolver().ResolveMentionAsync("ثبهسار");

        var ambiguous = Assert.IsType<EntityResolutionResult.Ambiguous>(result);
        Assert.True(ambiguous.IsTypoCandidates);
    }

    [Fact]
    public async Task Resolver_ReadsTheCatalogAndNotTheTable_WhenACatalogIsSupplied()
    {
        await using var db = new FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var resolver = new CanonicalQueryEntityResolver(db, Microsoft.Extensions.Options.Options.Create(Options), null, new FixedCatalog(Catalog.Value));

        // The table is empty: the company can only have come from the catalog.
        var resolved = Assert.IsType<EntityResolutionResult.Resolved>(await resolver.ResolveMentionAsync("فغدیر"));

        Assert.Equal("فغدیر", resolved.Entity.DisplaySymbol);
    }

    // ---- Catalog cache (requirement 3, AC-10) -----------------------------------------------------------

    [Fact]
    public async Task Catalog_SharesOneLoadBetweenConcurrentFirstCallers()
    {
        var loader = new CountingLoader([Company("فولاد", "فولاد مبارکه اصفهان")]) { Delay = TimeSpan.FromMilliseconds(50) };
        var catalog = CreateCatalog(loader, new AdjustableClock());

        var snapshots = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => catalog.GetSnapshotAsync(CancellationToken.None).AsTask()));

        Assert.Equal(1, loader.Calls);
        Assert.All(snapshots, snapshot => Assert.Same(snapshots[0], snapshot));
    }

    [Fact]
    public async Task Catalog_ReloadsOnlyAfterTheRefreshInterval()
    {
        var loader = new CountingLoader([Company("فولاد", "فولاد مبارکه اصفهان")]);
        var clock = new AdjustableClock();
        var catalog = CreateCatalog(loader, clock);

        var first = await catalog.GetSnapshotAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(14));
        Assert.Same(first, await catalog.GetSnapshotAsync(CancellationToken.None));
        clock.Advance(TimeSpan.FromMinutes(2));
        var second = await catalog.GetSnapshotAsync(CancellationToken.None);

        Assert.NotSame(first, second);
        Assert.Equal(2, loader.Calls);
    }

    [Fact]
    public async Task Catalog_KeepsTheLastGoodSnapshot_WhenAReloadFailsOrReturnsNothing()
    {
        var loader = new CountingLoader([Company("فولاد", "فولاد مبارکه اصفهان")]);
        var clock = new AdjustableClock();
        var catalog = CreateCatalog(loader, clock);
        var first = await catalog.GetSnapshotAsync(CancellationToken.None);

        clock.Advance(TimeSpan.FromMinutes(16));
        loader.Failure = new InvalidOperationException("database is down");
        Assert.Same(first, await catalog.GetSnapshotAsync(CancellationToken.None));
        // Within the back-off the loader is not asked again.
        var callsAfterFailure = loader.Calls;
        Assert.Same(first, await catalog.GetSnapshotAsync(CancellationToken.None));
        Assert.Equal(callsAfterFailure, loader.Calls);

        clock.Advance(TimeSpan.FromMinutes(1));
        loader.Failure = null;
        loader.Companies = [];
        Assert.Same(first, await catalog.GetSnapshotAsync(CancellationToken.None));

        clock.Advance(TimeSpan.FromMinutes(1));
        loader.Companies = [Company("فملی", "ملی صنایع مس ایران")];
        var recovered = await catalog.GetSnapshotAsync(CancellationToken.None);
        Assert.Equal("فملی", Assert.Single(recovered.Entries).DisplaySymbol);
    }

    [Fact]
    public async Task Catalog_WithARefreshIntervalOfZero_ReloadsOnEveryCall()
    {
        var loader = new CountingLoader([Company("فولاد", "فولاد مبارکه اصفهان")]);
        var catalog = new CachedSymbolCatalog(
            loader,
            Microsoft.Extensions.Options.Options.Create(new CanonicalEntityResolutionOptions { CatalogRefreshMinutes = 0 }),
            new AdjustableClock(),
            NullLogger<CachedSymbolCatalog>.Instance);

        await catalog.GetSnapshotAsync(CancellationToken.None);
        loader.Companies = [Company("فولاد", "فولاد مبارکه اصفهان"), Company("فملی", "ملی صنایع مس ایران")];
        var second = await catalog.GetSnapshotAsync(CancellationToken.None);

        Assert.Equal(2, loader.Calls);
        Assert.Equal(2, second.Entries.Count);
    }

    [Fact]
    public async Task UnknownCompany_IsReportedByItsOwnWordAndNotByTheProduct()
    {
        var registry = Registry();
        var interpretation = new DeterministicCapabilityInterpreter(registry).Interpret("ترکیب فروش زرقالو") with
        {
            EntityMentions =
            [
                new EntityMention("گندله", 0, 5, QueryValueProvenance.UserExplicit, "product", "product"),
                new EntityMention("زرقالو", 6, 6)
            ]
        };

        var notFound = Assert.IsType<EntityResolutionResult.NotFound>(
            await FixtureResolver().ResolveFromInterpretationAsync(interpretation));

        Assert.Equal("زرقالو", notFound.NormalizedMention);
    }

    [Fact]
    public async Task Catalog_StopsServingASnapshotPastTheStaleLimit()
    {
        var loader = new CountingLoader([Company("فولاد", "فولاد مبارکه اصفهان")]);
        var clock = new AdjustableClock();
        var catalog = CreateCatalog(loader, clock);
        await catalog.GetSnapshotAsync(CancellationToken.None);

        clock.Advance(TimeSpan.FromMinutes(361));
        loader.Failure = new InvalidOperationException("database is down");

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await catalog.GetSnapshotAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Catalog_FailsTheFirstLoadAsTheDatabaseFailureItIs()
    {
        var loader = new CountingLoader([]) { Failure = new TimeoutException("database is down") };
        var catalog = CreateCatalog(loader, new AdjustableClock());

        await Assert.ThrowsAsync<TimeoutException>(async () => await catalog.GetSnapshotAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData(0, 0.72, 3, 15, 360, false)]
    [InlineData(5, 0.4, 3, 15, 360, false)]
    [InlineData(5, 0.72, 0, 15, 360, false)]
    [InlineData(5, 0.72, 3, -1, 360, false)]
    [InlineData(5, 0.72, 3, 0, 360, true)]
    [InlineData(5, 0.72, 3, 15, 10, false)]
    [InlineData(5, 0.72, 3, 15, 360, true)]
    public void Options_AreValidatedBeforeUse(int maxCandidates, double threshold, int maxTypo, int refresh, int stale, bool valid)
    {
        var options = new CanonicalEntityResolutionOptions(false, maxCandidates, (decimal)threshold)
        {
            MaxTypoCandidates = maxTypo, CatalogRefreshMinutes = refresh, CatalogMaxStaleMinutes = stale
        };

        Assert.Equal(valid, options.IsValid(out var error));
        Assert.Equal(valid, error is null);
    }

    // ---- Reply and guidance (requirements 12 to 15, AC-05, AC-09) ---------------------------------------

    [Fact]
    public void DidYouMeanButton_ShowsSymbolAndCompany_AndSendsTheQuestionWithTheSymbolInPlace()
    {
        var service = new CapabilityGuidanceService(Registry());
        var candidates = new[]
        {
            new EntityResolutionCandidate(new(Guid.NewGuid(), "فولاد", "فولاد مبارکه اصفهان", "Company", "fuzzy_candidate"), 0.9m, "fuzzy_candidate", "فولاد"),
            new EntityResolutionCandidate(new(Guid.NewGuid(), "فولاژ", "فولاد آلیاژی ایران", "Company", "fuzzy_candidate"), 0.8m, "fuzzy_candidate", "فولاژ")
        };

        var actions = service.Suggest(new(
            "روند فروش فولاذ رو میخوام", "fa", DialogueOutcome.DisambiguationNeeded, DialogueOutcomeReasonCodes.EntityAmbiguous,
            EntityCandidates: candidates, TypedEntityMention: "فولاذ"));

        Assert.Equal(2, actions.Count);
        Assert.All(actions, action => Assert.Equal(SuggestedActionKind.ChooseEntity, action.Kind));
        Assert.Equal("فولاد — فولاد مبارکه اصفهان", actions[0].LocalizedLabel);
        Assert.Equal("روند فروش فولاد رو میخوام", actions[0].Message);
        Assert.Equal("روند فروش فولاژ رو میخوام", actions[1].Message);
    }

    [Fact]
    public void UnresolvedSymbolReply_NamesTheTypedWord()
    {
        var registry = Registry();
        var interpretation = new DeterministicCapabilityInterpreter(registry).Interpret("روند فروش فولاذ");
        var candidate = new EntityResolutionCandidate(new(Guid.NewGuid(), "فولاد", "فولاد مبارکه اصفهان", "Company", "fuzzy_candidate"), 0.9m, "fuzzy_candidate");
        var withCandidates = new ValidatedQueryFrame("monthly_activity_trend", registry.Version, [], interpretation,
            EntityCandidates: [candidate], TypedEntityMention: "فولاذ");
        var withoutCandidates = withCandidates with { EntityCandidates = null, TypedEntityMention = "زرقالو" };

        Assert.Equal("نماد «فولاذ» را پیدا نکردم. منظورتان یکی از این نمادهاست؟",
            AiDialogueOutcomePolicy.ComposeUnresolvedSymbol(withCandidates, "fa"));
        Assert.Equal("نماد «زرقالو» را در فهرست نمادها پیدا نکردم.",
            AiDialogueOutcomePolicy.ComposeUnresolvedSymbol(withoutCandidates, "fa"));
        Assert.Null(AiDialogueOutcomePolicy.ComposeUnresolvedSymbol(withCandidates with { TypedEntityMention = null }, "fa"));
    }

    [Fact]
    public void FrameFacts_ReportACorrectionOnlyWhileTheCompanySlotStillHoldsIt()
    {
        var entity = new CanonicalQueryEntity(Guid.NewGuid(), "ثبهساز", "بهساز کاشانه تهران", "Company", "typo_corrected");
        var resolved = new EntityResolutionResult.Resolved(entity,
            new EntityResolutionEvidence(EntityResolutionMatchKinds.TypoCorrected, 0.9m, TypedMention: "ثبهسار"));
        var held = new Dictionary<QuerySlotType, ResolvedQuerySlot>
        {
            [QuerySlotType.CompanyOrSymbol] = new(QuerySlotType.CompanyOrSymbol, "ثبهساز", QueryValueProvenance.UserExplicit, 0.9m,
                QuerySlotValidationState.Valid, CanonicalEntity: entity)
        };
        var replaced = new Dictionary<QuerySlotType, ResolvedQuerySlot>
        {
            [QuerySlotType.CompanyOrSymbol] = new(QuerySlotType.CompanyOrSymbol, "فولاد", QueryValueProvenance.ConversationInferred, 1m,
                QuerySlotValidationState.Valid, CanonicalEntity: entity with { CanonicalId = Guid.NewGuid() })
        };

        Assert.Equal(new EntityCorrection("ثبهسار", "ثبهساز", "بهساز کاشانه تهران"), EntityFrameFacts.Correction(resolved, held));
        Assert.Null(EntityFrameFacts.Correction(resolved, replaced));
        Assert.Null(EntityFrameFacts.Candidates(resolved, held));
    }

    [Fact]
    public void EveryPersianExample_IsPersian()
    {
        var allowedLatin = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "P", "E", "S", "PE", "PS", "EPS", "ROE", "ROA", "YTD" };
        var offenders = Registry().GetEnabled()
            .SelectMany(definition => definition.Examples.Where(example => example.Language == "fa")
                .Select(example => (definition.Code, example.Text)))
            .Where(item => !item.Text.Any(character => character is >= '؀' and <= 'ۿ') ||
                           System.Text.RegularExpressions.Regex.Matches(item.Text, "[A-Za-z]+")
                               .Any(word => !allowedLatin.Contains(word.Value)))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Telegram_SaysWhatTheMistypedSymbolWasReadAs_BeforeTheAnswer()
    {
        var response = new AiQueryResponse(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.Unknown,
            null, null, null, null, null, "پاسخ آزمایشی", false, null, null,
            Outcome: DialogueOutcome.Answered, ReplyLanguage: "fa",
            EntityCorrection: new EntityCorrection("ثبهسار", "ثبهساز", "بهساز کاشانه تهران"));
        var renderer = new TelegramAssistantResponseRenderer(new UnusedChartRenderer(), NullLogger<TelegramAssistantResponseRenderer>.Instance);

        var text = renderer.Render(response, "fa-IR")[0].Text;
        var plain = renderer.Render(response with { EntityCorrection = null }, "fa-IR")[0].Text;

        Assert.StartsWith("«ثبهسار» را «ثبهساز» در نظر گرفتم", text);
        Assert.EndsWith(plain, text);
        Assert.DoesNotContain("در نظر گرفتم", plain);
    }

    // ---- Support ----------------------------------------------------------------------------------------

    private static ConversationalCapabilityRegistry Registry() => new(InitialConversationalCapabilityCatalog.Create());

    private static SymbolCatalogCompany Company(string symbol, string name, int tier = 0) =>
        new(Guid.NewGuid(), symbol, name, tier, IsCanonicalProvider: true, TseSymbol: symbol, CompanySymbol: symbol);

    private static SymbolCatalogSnapshot Snapshot(params SymbolCatalogCompany[] companies) => new(companies, DateTimeOffset.UtcNow);

    private static SymbolCatalogSnapshot LoadFixtureCatalog()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Feature178", "symbol-catalog.tsv");
        var companies = File.ReadLines(path, Encoding.UTF8)
            .Select(line => line.Split('\t'))
            .Where(parts => parts.Length == 3 && parts[0].Length > 0)
            .Select(parts => Company(parts[0], parts[1], parts[2] == "1" ? 0 : 1))
            .ToArray();
        return new SymbolCatalogSnapshot(companies, DateTimeOffset.UtcNow);
    }

    private static CanonicalQueryEntityResolver FixtureResolver(CanonicalEntityResolutionOptions? options = null) =>
        new(new FinancialIngestionDbContext(
                new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options),
            Microsoft.Extensions.Options.Options.Create(options ?? Options),
            null,
            new FixedCatalog(Catalog.Value));

    private static CachedSymbolCatalog CreateCatalog(ISymbolCatalogLoader loader, TimeProvider clock) =>
        new(loader, Microsoft.Extensions.Options.Options.Create(Options), clock, NullLogger<CachedSymbolCatalog>.Instance);

    private sealed class FixedCatalog(SymbolCatalogSnapshot snapshot) : ISymbolCatalog
    {
        public ValueTask<SymbolCatalogSnapshot> GetSnapshotAsync(CancellationToken cancellationToken) => ValueTask.FromResult(snapshot);
    }

    private sealed class CountingLoader(IReadOnlyList<SymbolCatalogCompany> companies) : ISymbolCatalogLoader
    {
        private int _calls;
        public IReadOnlyList<SymbolCatalogCompany> Companies { get; set; } = companies;
        public Exception? Failure { get; set; }
        public TimeSpan Delay { get; init; }
        public int Calls => _calls;

        public async Task<IReadOnlyList<SymbolCatalogCompany>> LoadAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, cancellationToken);
            if (Failure is not null) throw Failure;
            return Companies;
        }
    }

    private sealed class AdjustableClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class StubProposalProvider(QueryInterpretationProposal proposal) : IQueryInterpretationProposalProvider
    {
        public Task<QueryInterpretationProposal?> ProposeAsync(string originalText, Guid tenantId, string correlationId, CancellationToken cancellationToken) =>
            Task.FromResult<QueryInterpretationProposal?>(proposal);
    }

    private sealed class UnusedChartRenderer : ITelegramMonthlyTrendChartRenderer
    {
        public TelegramAssistantMediaAttachment Render(MonthlyActivityTrendResponse trend) =>
            throw new InvalidOperationException("must not be called");
    }
}
