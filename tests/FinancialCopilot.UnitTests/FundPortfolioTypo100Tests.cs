using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-100: a mistyped fund name in a Feature 179 question («پرتفوی صندوق اهرن») is corrected with Feature 178's notice
/// when one fund is a clear typing slip, or answered with up to three "did you mean" funds; with no close fund the
/// message keeps its route. No model and no provider is called; the "did you mean" turn is free.
/// </summary>
public sealed class FundPortfolioTypo100Tests
{
    private static readonly Guid AhromId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid AtlasId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid AzarinId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid SepehrId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid SepidId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid SepisId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid SepikId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());

    // Aliases arrive normalized with FundSecurityName.Normalize, as EfCoreFundAliasCatalog stores them.
    private static readonly IReadOnlyList<FundAliasEntry> Funds =
    [
        new(AhromId, "اهرم", "اهرم", ["اهرم", "اهرمی کاریزما"]),
        new(AtlasId, "اطلس", "اطلس", ["اطلس", "مفید اطلس"]),
        new(AzarinId, "آذرین", "آذرین", ["آذرین"])
    ];

    // «سپیر» is one plain (not easily-made) edit from each of these four names: no single fund is a clear slip.
    private static readonly IReadOnlyList<FundAliasEntry> CloseFunds =
    [
        .. Funds,
        new(SepehrId, "سپهر", "سپهر", ["سپهر"]),
        new(SepidId, "سپید", "سپید", ["سپید"]),
        new(SepisId, "سپیس", "سپیس", ["سپیس"]),
        new(SepikId, "سپیک", "سپیک", ["سپیک"])
    ];

    // ---- one clear slip: the card of that fund, with the Feature 178 notice ----

    [Theory]
    [InlineData("پرتفوی صندوق اهرن", "اهرن")]      // «ن» for «م»: neighbouring keys
    [InlineData("صندوق اهرن", "اهرن")]
    [InlineData("پرتفوی اهرن", "اهرن")]
    [InlineData("پرتفوي صندوق آدرين", "آدرین")]   // Arabic «ي» in the question and the name, «د» for «ذ»
    [InlineData("دارایی‌های صندوق اهرن", "اهرن")]   // ZWNJ in a framing word
    [InlineData("پرتفوی صندوق اهرمی‌کاریزمل", "اهرمی کاریزمل")] // ZWNJ inside a two-word name
    public async Task AOneLetterSlip_OpensTheFundCard_WithTheCorrectionNotice(string message, string typed)
    {
        var match = await Matcher(Funds).MatchAsync(Request(message), default);

        Assert.NotNull(match);
        Assert.False(match.IsChoice);
        Assert.Equal(typed, match.TypedName);
        var expectedFund = typed.StartsWith("آ", StringComparison.Ordinal) ? AzarinId : AhromId;
        Assert.Equal(expectedFund, match.FundId);
        Assert.Equal(expectedFund, FundPortfolioRequest.ParseSlot(match.SlotValue)!.Value.FundId);

        var frame = FundNameCorrection.ApplyTo(Frame(message, match), match);
        Assert.NotNull(frame.EntityCorrection);
        Assert.Equal(typed, frame.EntityCorrection.Typed);
        Assert.Equal(match.FundName, frame.EntityCorrection.Symbol);
        Assert.Null(frame.EntityCandidates);
        Assert.Equal($"«{typed}» را «{match.FundName}» در نظر گرفتم.",
            AiDialogueOutcomePolicy.ComposeEntityCorrectionNotice(frame.EntityCorrection, "fa"));
    }

    [Fact]
    public async Task ACorrectedName_KeepsTheAskedMonth()
    {
        var match = await Matcher(Funds).MatchAsync(Request("پرتفوی صندوق اهرن آبان ۱۴۰۵"), default);

        Assert.NotNull(match);
        Assert.Equal((AhromId, 8, 1405), (match.FundId, match.Month, match.Year));
        Assert.Equal("اهرن", match.TypedName);
    }

    // ---- several close funds: "did you mean" with at most three ----

    [Fact]
    public async Task SeveralCloseFunds_AreOffered_AtMostThree_AsDidYouMeanButtons()
    {
        const string message = "پرتفوی صندوق سپیر";
        var match = await Matcher(CloseFunds).MatchAsync(Request(message), default);

        Assert.NotNull(match);
        Assert.True(match.IsChoice);
        Assert.Equal("سپیر", match.TypedName);
        Assert.Equal(3, match.Choices!.Count);
        Assert.All(match.Choices, choice => Assert.Contains(choice.FundId, new[] { SepehrId, SepidId, SepisId, SepikId }));
        Assert.Null(FundPortfolioRequest.ParseSlot(match.SlotValue));
        Assert.Equal("سپیر", FundPortfolioRequest.ParseChoiceSlot(match.SlotValue));

        var frame = FundNameCorrection.ApplyTo(Frame(message, match), match);
        Assert.Equal("سپیر", frame.TypedEntityMention);
        Assert.Equal(3, frame.EntityCandidates!.Count);
        Assert.Null(frame.EntityCorrection);
        Assert.Equal("صندوق «سپیر» را پیدا نکردم. منظورتان یکی از این صندوق‌هاست؟",
            AiDialogueOutcomePolicy.ComposeUnresolvedSymbol(frame, "fa"));

        // Feature 178's buttons: each sends the user's question with the fund's catalog name in place of the typed word.
        var actions = Guidance(message, frame);
        Assert.Equal(3, actions.Count);
        Assert.All(actions, action => Assert.Equal(SuggestedActionKind.ChooseEntity, action.Kind));
        Assert.All(actions, action => Assert.Equal(FundPortfolioCapability.Code, action.CapabilityCode));
        foreach (var (action, choice) in actions.Zip(match.Choices))
        {
            Assert.Equal($"پرتفوی صندوق {choice.Alias}", action.Message);
            var chosen = await Matcher(CloseFunds).MatchAsync(Request(action.Message), default);
            Assert.Equal(choice.FundId, chosen!.FundId);
            Assert.Null(chosen.TypedName);
        }
    }

    [Fact]
    public async Task ACloseMultiWordName_ButtonReplacesAllItsWords()
    {
        // «ص» for «س» is a plain edit, so one close fund is asked about rather than corrected.
        const string message = "پرتفوی صندوق مفید اطلص چیه";
        var match = await Matcher(Funds).MatchAsync(Request(message), default);

        Assert.NotNull(match);
        Assert.True(match.IsChoice);
        Assert.Equal(AtlasId, Assert.Single(match.Choices!).FundId);

        var action = Assert.Single(Guidance(message, FundNameCorrection.ApplyTo(Frame(message, match), match)));
        Assert.Equal("پرتفوی صندوق مفید اطلس چیه", action.Message);
        Assert.Equal(AtlasId, (await Matcher(Funds).MatchAsync(Request(action.Message), default))!.FundId);
    }

    [Fact]
    public async Task WithAutoCorrectOff_AClearSlipIsAsked_NotCorrected()
    {
        var match = await new FundPortfolioMatcher(Availability(), new Aliases(Funds),
                new CanonicalEntityResolutionOptions { AutoCorrectEnabled = false })
            .MatchAsync(Request("پرتفوی صندوق اهرن"), default);

        Assert.NotNull(match);
        Assert.True(match.IsChoice);
        Assert.Equal(AhromId, Assert.Single(match.Choices!).FundId);
    }

    [Fact]
    public async Task TheDidYouMeanTurn_IsAFreeClarification_WithoutReadingAnyCard()
    {
        var match = (await Matcher(CloseFunds).MatchAsync(Request("پرتفوی صندوق سپیر"), default))!;
        var executor = new FundPortfolioCapabilityExecutor(new NoCardReads());

        var result = await executor.ExecuteAsync(Frame("پرتفوی صندوق سپیر", match), Context(), default);

        Assert.Equal(CapabilityExecutionStatus.ClarificationRequired, result.Status);
        Assert.Equal(DialogueOutcomeReasonCodes.EntityAmbiguous, result.ReasonCode);
        Assert.Equal("صندوق «سپیر» را پیدا نکردم. منظورتان یکی از این صندوق‌هاست؟", result.Payload);
        Assert.Equal("ClarificationRequired", SemanticBillingCompletionStatus.For(result));
        Assert.Null(FundPortfolioBillingPolicy.FixedCredits(SemanticBillingCompletionStatus.For(result)));
    }

    // ---- no close fund, other shapes and exact names: unchanged ----

    [Theory]
    [InlineData("پرتفوی صندوق کیمیاگر")]           // no fund close
    [InlineData("پرتفوی صندوق سپیر")]              // close only to funds that are not in this catalog
    [InlineData("اهرن")]                           // a bare word is Feature 178's symbol typo, not a fund
    [InlineData("قیمت اهرن")]
    [InlineData("چرا صندوق اهرن ریخت")]             // another word besides the name
    [InlineData("کدام صندوق‌ها فولاذ دارند؟")]      // a fund holders question
    [InlineData("پرتفوی من")]                       // too short to be a typo
    [InlineData("صندوق موج")]
    [InlineData("پرتفوی صندوق اهرن و اطلص")]        // more than one name
    [InlineData("پرتفوی اهرم و اطلس")]              // two exact funds stay a comparison
    [InlineData("پرتفوی صندوق اهرن آبان مهر")]
    public async Task OtherQuestions_KeepTheirRoute(string message) =>
        Assert.Null(await Matcher(Funds).MatchAsync(Request(message), default));

    [Theory]
    [InlineData("پرتفوی صندوق اهرم")]
    [InlineData("صندوق اهرم")]
    [InlineData("پرتفوی صندوق آذرين")]             // Arabic «ي»: still the exact name
    [InlineData("پرتفوی صندوق اهرمی‌کاریزما")]
    public async Task AnExactName_IsUnchanged(string message)
    {
        var match = await Matcher(Funds).MatchAsync(Request(message), default);

        Assert.NotNull(match);
        Assert.Null(match.TypedName);
        Assert.False(match.IsChoice);
        var frame = Frame(message, match);
        Assert.Same(frame, FundNameCorrection.ApplyTo(frame, match));
    }

    [Fact]
    public void TheSharedRule_StillDecidesSymbolsAsBefore()
    {
        // The symbol policy now runs on the same core; a confusable slip with no other close name is accepted.
        var decision = SymbolCorrectionPolicy.Decide("اهرن",
            [new CorrectionName<string>("اهرم", "اهرم", 0), new CorrectionName<string>("اطلس", "اطلس", 0)], autoCorrectEnabled: true);
        Assert.Equal((SymbolCorrectionDecision.Accept, "اهرم"), (decision.Decision, decision.Accepted));

        // Two names of one owner never block each other; two owners one edit away do.
        var sameOwner = SymbolCorrectionPolicy.Decide("اهرن",
            [new CorrectionName<int>(1, "اهرم", 0), new CorrectionName<int>(1, "اهرمن", 0)], autoCorrectEnabled: true);
        Assert.Equal(SymbolCorrectionDecision.Accept, sameOwner.Decision);
        var twoOwners = SymbolCorrectionPolicy.Decide("اهرن",
            [new CorrectionName<int>(1, "اهرم", 0), new CorrectionName<int>(2, "اهرمن", 0)], autoCorrectEnabled: true);
        Assert.Equal(SymbolCorrectionDecision.Ask, twoOwners.Decision);
    }

    // ---- helpers ----

    private static IReadOnlyList<SuggestedAction> Guidance(string message, ValidatedQueryFrame frame) =>
        new CapabilityGuidanceService(Registry).Suggest(new CapabilityGuidanceRequest(
            message, "fa", DialogueOutcome.ClarificationNeeded, DialogueOutcomeReasonCodes.EntityAmbiguous,
            frame.Interpretation,
            EntityCandidates: frame.EntityCandidates?.ToArray(),
            TypedEntityMention: frame.TypedEntityMention));

    private static ValidatedQueryFrame Frame(string message, FundPortfolioRequest request) =>
        new(FundPortfolioCapability.Code, Registry.Version,
            [new ResolvedQuerySlot(QuerySlotType.MetricSet, request.SlotValue, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, FundPortfolioCapability.Code)],
            FundPortfolioIntentRules.BuildInterpretation(message, request, Registry.Version));

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "099", "fa");

    private static AiQueryRequest Request(string message) => new(message, Guid.NewGuid(), Guid.NewGuid(), "099");

    private static FundPortfolioMatcher Matcher(IReadOnlyList<FundAliasEntry> funds) => new(Availability(), new Aliases(funds));

    private static ChatCapabilityAvailability Availability() =>
        new(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, fundPortfolioEnabled: true);

    private sealed class Aliases(IReadOnlyList<FundAliasEntry> funds) : IFundAliasCatalog
    {
        public Task<IReadOnlyList<FundAliasEntry>> GetAsync(CancellationToken cancellationToken) => Task.FromResult(funds);
    }

    /// <summary>The "did you mean" turn must not read a card.</summary>
    private sealed class NoCardReads : IGetFundPortfolioCardUseCase
    {
        public Task<FundPortfolioCardResult> ExecuteAsync(Guid fundId, DateOnly? periodEnd, FundPortfolioMonthQuery? month, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("No card is read for a mistyped fund name.");
    }
}
