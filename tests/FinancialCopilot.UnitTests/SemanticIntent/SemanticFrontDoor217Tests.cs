using System.Text.Json;
using System.Text.Json.Nodes;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.ReportDiscussion;
using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Application.AI.SemanticIntent.FrontDoor;
using FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation;
using FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;
using FinancialCopilot.Application.DataTools;

namespace FinancialCopilot.UnitTests.SemanticIntent;

/// <summary>
/// Feature 217 phase 0: intent catalog coverage (AC-1), prompt and schema (AC-2), parameter validators and number
/// semantics (AC-3, S4), the reader with repair, budget accounting and its own circuit (AC-4, S5), the scorer, leakage
/// (AC-10, S1), evidence and dependencies (AC-11, S2, S3). No real model is ever called.
/// </summary>
public sealed class SemanticFrontDoor217Tests
{
    private static readonly DateOnly Today = new(2026, 12, 18);
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");

    // ---------- AC-1 catalog coverage ----------

    [Fact]
    public void Catalog_CoversEveryEnabledCapability_AndNamesNoUnknownOne()
    {
        var registry = Registry(SemanticIntentMode.Canary);
        Assert.Empty(FrontDoorIntentCatalog.Default.UncoveredCapabilities(registry));
        Assert.Empty(FrontDoorIntentCatalog.Default.UnknownCapabilities(registry));
        Assert.Empty(FrontDoorIntentCatalog.Default.UncoveredConversationRoutes());
    }

    [Fact]
    public void Catalog_OffersReportDiscussion_OnlyWhileItsSwitchIsOn()
    {
        var registry = Registry(SemanticIntentMode.Canary);
        var route = ReportDiscussionExecutionRoute.Code;

        Assert.Contains(route, FrontDoorIntentCatalog.ConversationRoutes);
        Assert.DoesNotContain(FrontDoorIntentCatalog.Default.Offered(registry), intent => intent.Definition.Code == "report.discuss");

        var offered = Assert.Single(
            FrontDoorIntentCatalog.Default.Offered(registry, new HashSet<string>(StringComparer.Ordinal) { route }),
            intent => intent.Definition.Code == "report.discuss");
        Assert.True(offered.Executable);
    }

    [Fact]
    public void Catalog_OffersPlannedIntentsAsNotExecutable_AndDropsExecutableIntentsWhoseCapabilitiesAreAllDisabled()
    {
        var all = InitialConversationalCapabilityCatalog.Create();
        var disabled = all.Select(definition => definition.Code == FrontDoorIntentCatalog.Default.Find("funds.holders")!.CapabilityCodes[0]
            ? definition with { Enabled = false }
            : definition).ToArray();
        var offered = FrontDoorIntentCatalog.Default.Offered(new ConversationalCapabilityRegistry(disabled));

        Assert.DoesNotContain(offered, intent => intent.Definition.Code == "funds.holders");
        var planned = Assert.Single(offered, intent => intent.Definition.Code == "market.value");
        Assert.False(planned.Executable);
        var notPlanned = Assert.Single(offered, intent => intent.Definition.Code == "advice.personal");
        Assert.False(notPlanned.Executable);
        Assert.All(offered.Where(intent => intent.Definition.Executability != IntentExecutability.Executable), intent => Assert.False(intent.Executable));
    }

    [Fact]
    public void Catalog_RejectsBadDefinitions()
    {
        var good = FrontDoorIntentCatalog.Default.Intents[0];
        Assert.Throws<InvalidOperationException>(() => FrontDoorIntentCatalog.Validate([good with { Code = "Market Screen" }]));
        Assert.Throws<InvalidOperationException>(() => FrontDoorIntentCatalog.Validate([good, good]));
        Assert.Throws<InvalidOperationException>(() => FrontDoorIntentCatalog.Validate([good with { Examples = ["one"] }]));
        Assert.Throws<InvalidOperationException>(() => FrontDoorIntentCatalog.Validate([good with { CapabilityCodes = [] }]));
    }

    // ---------- AC-2 prompt and schema ----------

    [Fact]
    public void Prompt_FitsTheBudget_AndItsHashIsStable()
    {
        var first = Prompt();
        var second = Prompt();
        Assert.True(first.SystemPrompt.Length <= FrontDoorPrompt.SystemPromptCharacterBudget,
            $"System prompt is {first.SystemPrompt.Length} characters.");
        Assert.Equal(first.Hash, second.Hash);
        Assert.Matches("^[0-9a-f]{64}$", first.Hash);

        var fewer = FrontDoorPrompt.Build(first.Intents.Skip(1).ToArray(), FrontDoorMetricCatalog.Default, FilterLanguage());
        Assert.NotEqual(first.Hash, fewer.Hash);
    }

    [Fact]
    public void Schema_IsStrict_EveryObjectRequiresAllItsProperties_AndOffersOnlyOfferedIntents()
    {
        var prompt = Prompt();
        var schema = JsonNode.Parse(prompt.SchemaJson)!;
        foreach (var node in Objects(schema))
        {
            Assert.False(node["additionalProperties"]!.GetValue<bool>());
            var properties = node["properties"]!.AsObject().Select(pair => pair.Key).Order().ToArray();
            var required = node["required"]!.AsArray().Select(item => item!.GetValue<string>()).Order().ToArray();
            Assert.Equal(properties, required);
        }

        var types = schema["properties"]!["intents"]!["items"]!["properties"]!["type"]!["enum"]!.AsArray().Select(item => item!.GetValue<string>()).ToArray();
        Assert.Equal(prompt.Intents.Select(intent => intent.Definition.Code), types);
        Assert.Equal(FrontDoorEnvelope.MaxIntents, schema["properties"]!["intents"]!["maxItems"]!.GetValue<int>());
    }

    [Fact]
    public void UserMessage_CarriesTodayInBothCalendars_EarlierTurns_AndTheQuestionLast()
    {
        var snapshot = new ConversationStateSnapshot(Today, [new EarlierTurn("P/E فولاد چنده؟", "symbol_metric_lookup", "P/E فولاد ۵٫۲ است.")],
            PendingClarification: "کدام نماد؟");
        var message = FrontDoorPrompt.UserMessage("برای فملی چی؟", snapshot);
        Assert.Contains("2026-12-18", message, StringComparison.Ordinal);
        Assert.Contains("1405/09/27", message, StringComparison.Ordinal);
        Assert.Contains("P/E فولاد چنده؟", message, StringComparison.Ordinal);
        Assert.EndsWith("برای فملی چی؟", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Snapshot_IsBounded()
    {
        var turns = Enumerable.Range(1, 8).Select(index => new EarlierTurn(new string('a', 900) + index, null, new string('b', 900))).ToArray();
        var bounded = new ConversationStateSnapshot(Today, turns).Bounded();
        Assert.Equal(ConversationStateSnapshot.MaxEarlierTurns, bounded.EarlierTurns.Count);
        Assert.EndsWith("8", turns[^1].Question, StringComparison.Ordinal);
        Assert.All(bounded.EarlierTurns, turn =>
        {
            Assert.True(turn.Question.Length <= ConversationStateSnapshot.MaxQuestionCharacters);
            Assert.True(turn.AnswerSummary!.Length <= ConversationStateSnapshot.MaxAnswerCharacters);
        });
    }

    // ---------- AC-3 validators, numbers, «همت» ----------

    [Fact]
    public async Task Symbol_ResolvesExactly_OffersTypoCandidates_OrIsNotFound()
    {
        var lookup = new SymbolCatalogEntityLookup(new FixedCatalog(Catalog("فولاد", "فملی", "اخابر", "شپنا")));
        var exact = await lookup.CheckSymbolAsync("فولاد", CancellationToken.None);
        Assert.Equal(EntityResolution.Resolved, exact.Resolution);
        Assert.Equal("فولاد", exact.ResolvedValue);

        var typo = await lookup.CheckSymbolAsync("اخابرر", CancellationToken.None);
        Assert.Equal(EntityResolution.Mistyped, typo.Resolution);
        Assert.Contains("اخابر", typo.Candidates);

        Assert.Equal(EntityResolution.NotFound, (await lookup.CheckSymbolAsync("زززز", CancellationToken.None)).Resolution);
    }

    [Theory]
    [InlineData("symbols", "فولاد", null, "فولاد", null)]
    [InlineData("symbols", "فولاد", null, "پالایش", "evidence_not_found")]
    [InlineData("symbols", "زززز", null, "زززز", "symbol_not_found")]
    public async Task SymbolField_IsCheckedForEvidenceAndExistence(string name, string text, string? value, string evidence, string? error)
    {
        var check = await ValidateOne("P/E فولاد چند است؟ زززز", "symbol.metric",
            Field(name, text: text, value: value, evidence: evidence), Field("metrics", value: PeCode, evidence: "P/E"));
        Assert.Equal(error, check.Parameters[0].Error);
    }

    [Fact]
    public async Task Metric_Enum_Period_Expression_AreValidatedAgainstTheirCatalogs()
    {
        var metricOk = await ValidateOne("P/E فولاد", "symbol.metric", Field("symbols", text: "فولاد", evidence: "فولاد"), Field("metrics", value: PeCode, evidence: "P/E"));
        Assert.True(metricOk.Valid);
        var metricBad = await ValidateOne("P/E فولاد", "symbol.metric", Field("symbols", text: "فولاد", evidence: "فولاد"), Field("metrics", value: "PE_RATIO_X", evidence: "P/E"));
        Assert.Equal("unknown_metric", metricBad.Parameters[1].Error);

        var enumBad = await ValidateOne("کدام صندوق‌ها فولاد دارند", "funds.holders", Field("symbol", text: "فولاد", evidence: "فولاد"), Field("change", value: "bought"));
        Assert.Equal("enum_invalid", enumBad.Parameters[1].Error);

        var periodOk = await ValidateOne("فروش آذر ۱۴۰۵ فولاد", "symbol.metric", Field("symbols", text: "فولاد", evidence: "فولاد"),
            Field("metrics", value: PeCode, evidence: "فروش"), Field("period", value: "1405-09", evidence: "آذر ۱۴۰۵"));
        Assert.Null(periodOk.Parameters[2].Error);
        var periodBad = await ValidateOne("فروش آذر ۱۴۰۵ فولاد", "symbol.metric", Field("symbols", text: "فولاد", evidence: "فولاد"),
            Field("metrics", value: PeCode, evidence: "فروش"), Field("period", value: "December", evidence: "آذر ۱۴۰۵"));
        Assert.Equal("period_invalid", periodBad.Parameters[2].Error);

        var expressionOk = await ValidateOne("میانگین حجم معاملات 30 روز اخیر اخابر", "market.value", Field("symbols", text: "اخابر", evidence: "اخابر"),
            Field("expression", value: "avg(volume, 30)", evidence: "میانگین حجم معاملات 30 روز"));
        Assert.True(expressionOk.Valid, string.Join(", ", expressionOk.Parameters.Select(parameter => parameter.Error)));
        Assert.False(expressionOk.Executable);
        var expressionBad = await ValidateOne("میانگین حجم معاملات 30 روز اخیر اخابر", "market.value", Field("symbols", text: "اخابر", evidence: "اخابر"),
            Field("expression", value: "avg(turnover_xyz, 30)", evidence: "میانگین حجم معاملات 30 روز"));
        Assert.Equal("expression_invalid", expressionBad.Parameters[1].Error);
    }

    [Theory]
    [InlineData("۱۰ میلیارد تومان", "amount", "100000000000", null)]
    [InlineData("۱۰ میلیارد تومان", "amount", "10000000000", "number_mismatch")]
    [InlineData("۲ همت", "amount", "20000000000000", null)]
    [InlineData("۵۰ درصد", "percent", "50", null)]
    [InlineData("۵۰ درصد", "percent", "0.5", "number_mismatch")]
    [InlineData("دو برابر", "multiplier", "2", null)]
    [InlineData("رشد خوب", "multiplier", "2", "number_not_in_evidence")]
    public void Number_IsReReadFromItsEvidence(string evidence, string kind, string value, string? error)
    {
        var number = new FrontDoorNumber(Enum.Parse<NumberKind>(kind, ignoreCase: true), decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), null, null);
        Assert.Equal(error, FrontDoorNumbers.Check(number, evidence));
    }

    [Fact]
    public void Hemmat_IsTomanTrillion_AndExistingParsesAreUnchanged()
    {
        var hemmat = IntentValueParsers.Amount("۳ همت");
        Assert.True(hemmat.Ok);
        Assert.Equal(IntentMoneyUnit.Toman, hemmat.Value!.Unit);
        Assert.Equal(3_000_000_000_000m, hemmat.Value.Value);
        Assert.Empty(IntentValueParsers.NumberPhrases(IntentValueParsers.Tokens("همت بلند")));

        // S4: what Feature 196 and the options pack read before stays the same.
        Assert.Equal(10_000_000_000m, IntentValueParsers.Amount("۱۰ میلیارد تومان").Value!.Value);
        Assert.Equal(IntentMoneyUnit.Toman, IntentValueParsers.Amount("۱۰ میلیارد تومان").Value!.Unit);
        Assert.Equal(IntentMoneyUnit.Rial, IntentValueParsers.Amount("۵۰۰ میلیون ریال").Value!.Unit);
        Assert.Equal(500_000_000m, IntentValueParsers.Amount("۵۰۰ میلیون ریال").Value!.Value);
        Assert.Equal(1_900_000m, IntentValueParsers.NumberPhrases(IntentValueParsers.Tokens("۱ میلیون و ۹۰۰ هزار"))[0].Value);
        Assert.Equal(50m, IntentValueParsers.Percent("۵۰ درصد").Value!.Magnitude);
    }

    [Fact]
    public void Numbers_ScorerEquivalence_MultiplierAndPercentGrowth()
    {
        Assert.True(FrontDoorNumbers.Equivalent(NumberKind.Multiplier, 2m, NumberKind.Percent, 100m));
        Assert.True(FrontDoorNumbers.Equivalent(NumberKind.Percent, 200m, NumberKind.Multiplier, 3m));
        Assert.False(FrontDoorNumbers.Equivalent(NumberKind.Multiplier, 2m, NumberKind.Percent, 200m));
        Assert.False(FrontDoorNumbers.Equivalent(NumberKind.Amount, 2m, NumberKind.Percent, 2m));
    }

    [Fact]
    public async Task Period_RelativeWindowsPass_AndYearsAreCheckedAgainstAsOf()
    {
        async Task<string?> Period(string value) => (await ValidateOne("فروش ۳۰ روز اخیر فولاد", "symbol.metric",
            Field("symbols", text: "فولاد", evidence: "فولاد"), Field("metrics", value: PeCode, evidence: "فروش"),
            Field("period", value: value, evidence: "۳۰ روز اخیر"))).Parameters[2].Error;

        Assert.Null(await Period("last_n_days:30"));
        Assert.Null(await Period("1405-Q2"));
        Assert.Null(await Period("1406"));
        Assert.Equal("period_invalid", await Period("1408"));
        Assert.Equal("period_invalid", await Period("last_n_days:0"));
    }

    [Fact]
    public async Task Validators_ReadOnlyTheirOwnField_NeverTheMessage()
    {
        // The message names P/E, but the field carries no metric value: the validator does not look for one in the message.
        var check = await ValidateOne("P/E فولاد", "symbol.metric", Field("symbols", text: "فولاد", evidence: "فولاد"), Field("metrics", evidence: "P/E"));
        Assert.Equal("unknown_metric", check.Parameters[1].Error);
        var number = await ValidateOne("رشد دو برابری فروش نسبت به ماه قبل", "market.sales_growth_screen", Field("growth", evidence: "دو برابری"));
        Assert.Equal("number_missing", number.Parameters[0].Error);
    }

    // ---------- AC-11 evidence and dependencies ----------

    [Fact]
    public async Task Evidence_MayComeFromEarlierTurns_ButNeverFromNowhere()
    {
        var snapshot = new ConversationStateSnapshot(Today, [new EarlierTurn("P/E فولاد چنده؟", null, null)]);
        var inherited = await ValidateOne("برای P/E چی؟", "symbol.metric", snapshot,
            Field("symbols", status: "inherited", text: "فولاد", evidence: "فولاد"), Field("metrics", value: PeCode, evidence: "P/E"));
        Assert.True(inherited.Valid);

        var invented = await ValidateOne("برای P/E چی؟", "symbol.metric", ConversationStateSnapshot.Empty(Today),
            Field("symbols", text: "فولاد", evidence: "فولاد"), Field("metrics", value: PeCode, evidence: "P/E"));
        Assert.Equal("evidence_not_found", invented.Parameters[0].Error);

        var missing = await ValidateOne("P/E فولاد", "symbol.metric", ConversationStateSnapshot.Empty(Today),
            Field("symbols", text: "فولاد", evidence: null), Field("metrics", value: PeCode, evidence: "P/E"));
        Assert.Equal("evidence_missing", missing.Parameters[0].Error);
    }

    [Fact]
    public async Task Dependencies_UnknownSelfAndCircular_AreErrors_AValidReferenceIsAccepted()
    {
        const string question = "کدام صندوق‌ها فولاد دارند و بعد سهامداران عمدهٔ آن صندوق‌ها";
        var envelope = Envelope(
            Intent("i1", "funds.holders", [Field("symbol", text: "فولاد", evidence: "فولاد")], dependsOn: ["i3"]),
            Intent("i2", "shareholders.major", [Field("symbol", reference: "i1.result")], dependsOn: ["i1"]),
            Intent("i3", "symbol.snapshot", [Field("symbol", text: "فولاد", evidence: "فولاد")], dependsOn: ["i3", "i9"]));
        var checks = await Validator().ValidateAsync(Read(envelope), Prompt().Intents, question, ConversationStateSnapshot.Empty(Today), CancellationToken.None);

        Assert.Contains("dependency_cycle", checks[2].IntentErrors);
        Assert.Contains("dependency_self", checks[2].IntentErrors);
        Assert.Contains("dependency_unknown", checks[2].IntentErrors);
        Assert.Null(checks[1].Parameters[0].Error);
        Assert.Empty(checks[1].IntentErrors);

        var badReference = Envelope(Intent("i1", "shareholders.major", [Field("symbol", reference: "i2.result")]));
        var badChecks = await Validator().ValidateAsync(Read(badReference), Prompt().Intents, question, ConversationStateSnapshot.Empty(Today), CancellationToken.None);
        Assert.Equal("reference_invalid", badChecks[0].Parameters[0].Error);
    }

    [Fact]
    public async Task UnknownIntentType_IsNotRecognized()
    {
        var checks = await Validator().ValidateAsync(Read(Envelope(Intent("i1", "market.fly_to_moon", []))), Prompt().Intents, "x",
            ConversationStateSnapshot.Empty(Today), CancellationToken.None);
        Assert.False(checks[0].Known);
        Assert.Contains("unknown_intent", checks[0].IntentErrors);
    }

    // ---------- AC-4 reader, repair, budget, circuit ----------

    [Fact]
    public async Task Reader_ValidFirstReading_MakesOneCall_AndIsExecutable()
    {
        var extractor = new FrontDoorScriptedExtractor(Envelope(Intent("i1", "symbol.metric",
            [Field("symbols", text: "فولاد", evidence: "فولاد"), Field("metrics", value: PeCode, evidence: "P/E")])));
        var reading = await Reader(extractor).ReadAsync(Input("P/E فولاد چند است؟"), CancellationToken.None);

        Assert.True(reading.Recognized);
        Assert.True(reading.Validated);
        Assert.True(reading.Executable);
        Assert.False(reading.RepairUsed);
        Assert.Single(extractor.Requests);
        Assert.Equal(1, reading.ProviderCalls);
        Assert.Equal("front_door", extractor.Requests[0].PackCode);
    }

    [Fact]
    public async Task Reader_RepairsOnce_WithTheErrorText()
    {
        var wrong = Envelope(Intent("i1", "symbol.metric", [Field("symbols", text: "فولاد", evidence: "فولاد"), Field("metrics", value: "NOPE", evidence: "P/E")]));
        var right = Envelope(Intent("i1", "symbol.metric", [Field("symbols", text: "فولاد", evidence: "فولاد"), Field("metrics", value: PeCode, evidence: "P/E")]));
        var extractor = new FrontDoorScriptedExtractor(wrong, right);
        var reading = await Reader(extractor).ReadAsync(Input("P/E فولاد چند است؟"), CancellationToken.None);

        Assert.True(reading.RepairUsed);
        Assert.True(reading.Validated);
        Assert.Equal(2, extractor.Requests.Count);
        Assert.Contains("unknown_metric", extractor.Requests[1].UserMessage, StringComparison.Ordinal);
        Assert.Equal(2, reading.ProviderCalls);
    }

    [Fact]
    public async Task Reader_NeverRepairsMoreThanOnce()
    {
        var wrong = Envelope(Intent("i1", "symbol.metric", [Field("symbols", text: "فولاد", evidence: "فولاد"), Field("metrics", value: "NOPE", evidence: "P/E")]));
        var extractor = new FrontDoorScriptedExtractor(wrong, wrong, wrong);
        var reading = await Reader(extractor).ReadAsync(Input("P/E فولاد چند است؟"), CancellationToken.None);
        Assert.Equal(2, extractor.Requests.Count);
        Assert.False(reading.Validated);
        Assert.True(reading.Recognized);
    }

    [Fact]
    public async Task Reader_CountsEveryProviderCall_IncludingFallbackAndFailedCalls()
    {
        var fallback = new FrontDoorScriptedExtractor(new ScriptedAnswer(Envelope(), AttemptNumber: 2));
        var answered = await Reader(fallback).ReadAsync(Input("سلام"), CancellationToken.None);
        Assert.Equal(2, answered.ProviderCalls);

        var failing = new FrontDoorScriptedExtractor(new IntentExtractionException("ProviderUnavailable", null));
        var failed = await Reader(failing).ReadAsync(Input("سلام"), CancellationToken.None);
        Assert.Equal(AiProviderFallback.MaxProviderAttempts, failed.ProviderCalls);
        Assert.Equal("provider:ProviderUnavailable", failed.FailureCode);
        Assert.Null(failed.Envelope);
    }

    [Fact]
    public async Task Reader_UsesProviderCostWhenReported_ElseConfiguredPrices()
    {
        var reported = new FrontDoorScriptedExtractor(new ScriptedAnswer(Envelope(), Cost: 0.004m));
        Assert.Equal(0.004m, (await Reader(reported).ReadAsync(Input("سلام"), CancellationToken.None)).CostUsd);

        var estimated = new FrontDoorScriptedExtractor(Envelope());
        var options = new SemanticFrontDoorOptions { InputUsdPerMillionTokens = 1m, CachedInputUsdPerMillionTokens = 0m, OutputUsdPerMillionTokens = 10m };
        var reading = await Reader(estimated, options).ReadAsync(Input("سلام"), CancellationToken.None);
        // 1500 input of which 1200 cached, 200 output: 300 × 1 + 200 × 10 per million.
        Assert.Equal(0.0023m, reading.CostUsd);
    }

    [Fact]
    public async Task Reader_HasItsOwnCircuit_ThatOpensAfterRepeatedFailures()
    {
        var options = new SemanticFrontDoorOptions { CircuitFailureThreshold = 2, MaxRepairs = 0 };
        var extractor = new FrontDoorScriptedExtractor(new IntentExtractionException("ProviderUnavailable", null));
        var reader = Reader(extractor, options);
        await reader.ReadAsync(Input("a"), CancellationToken.None);
        await reader.ReadAsync(Input("b"), CancellationToken.None);
        var third = await reader.ReadAsync(Input("c"), CancellationToken.None);
        Assert.Equal("circuit_open", third.FailureCode);
        Assert.Equal(2, extractor.Requests.Count);
    }

    [Fact]
    public async Task Reader_ReportsClarification_AndUnsupportedOnly()
    {
        var clarify = new FrontDoorScriptedExtractor(EnvelopeWith(new[] { Intent("i1", "symbol.metric", [Field("metrics", value: PeCode, evidence: "P/E")], missing: ["symbols"]) },
            clarification: ("symbols", "P/E کدام نماد؟")));
        var reading = await Reader(clarify).ReadAsync(Input("P/E چنده؟"), CancellationToken.None);
        Assert.True(reading.AsksClarification);
        Assert.Equal("symbols", reading.Envelope!.Clarification!.Item);

        var unsupported = new FrontDoorScriptedExtractor(EnvelopeWith([], unsupported: [("هوا فردا چطور است؟", "not_supported")]));
        var outside = await Reader(unsupported).ReadAsync(Input("هوا فردا چطور است؟"), CancellationToken.None);
        Assert.True(outside.UnsupportedOnly);
        Assert.False(outside.Recognized);
    }

    [Fact]
    public async Task Reader_SurvivesAnAdapterFault_AndCountsItAsAFailedCall()
    {
        var extractor = new FrontDoorScriptedExtractor(new InvalidOperationException("boom"));
        var reading = await Reader(extractor).ReadAsync(Input("فولاد"), CancellationToken.None);
        Assert.Equal("provider:unexpected", reading.FailureCode);
        Assert.Equal(AiProviderFallback.MaxProviderAttempts, reading.ProviderCalls);
    }

    [Fact]
    public async Task Reader_TimesOutASlowCall()
    {
        var extractor = new FrontDoorScriptedExtractor(TimeSpan.FromSeconds(10));
        var options = new SemanticFrontDoorOptions { CallTimeoutMilliseconds = 1000, ReadingTimeoutMilliseconds = 1500, MaxRepairs = 0 };
        var reading = await Reader(extractor, options).ReadAsync(Input("فولاد"), CancellationToken.None);
        Assert.Equal("timeout", reading.FailureCode);
        Assert.Equal(1, reading.ProviderCalls);
    }

    [Fact]
    public async Task Reader_KeepsDependentIntentsAndOverLimitParts()
    {
        const string question = "کدام صندوق‌ها فولاد دارند و سهامداران عمدهٔ فولاد";
        var extractor = new FrontDoorScriptedExtractor(EnvelopeWith(
            [Intent("i1", "funds.holders", [Field("symbol", text: "فولاد", evidence: "فولاد")]),
             Intent("i2", "shareholders.major", [Field("symbol", text: "فولاد", evidence: "فولاد")], dependsOn: ["i1"])],
            unsupported: [("و هفت پرسش دیگر", "limit")]));
        var reading = await Reader(extractor).ReadAsync(Input(question), CancellationToken.None);
        Assert.Equal(2, reading.Envelope!.Intents.Count);
        Assert.Equal(["i1"], reading.Envelope.Intents[1].DependsOn);
        Assert.Equal("limit", Assert.Single(reading.Envelope.UnsupportedParts).Reason);
        Assert.True(reading.Validated);
    }

    [Fact]
    public async Task Reader_RefusesOverlongQuestions_WithoutACall()
    {
        var extractor = new FrontDoorScriptedExtractor(Envelope());
        var reading = await Reader(extractor, new SemanticFrontDoorOptions { MaxQuestionCharacters = 100 }).ReadAsync(Input(new string('x', 101)), CancellationToken.None);
        Assert.Equal("question_too_long", reading.FailureCode);
        Assert.Empty(extractor.Requests);
    }

    [Fact]
    public void Options_AreValidByDefault_AndRejectOutOfRangeValues()
    {
        Assert.True(new SemanticFrontDoorOptions().IsValid(out _));
        Assert.False(new SemanticFrontDoorOptions().EvalEnabled);
        Assert.False(new SemanticFrontDoorOptions { MaxRepairs = 2 }.IsValid(out _));
        Assert.False(new SemanticFrontDoorOptions { MaxCostUsdPerRun = 0 }.IsValid(out _));
        Assert.False(new SemanticFrontDoorOptions { ReadingTimeoutMilliseconds = 1000, CallTimeoutMilliseconds = 8000 }.IsValid(out _));
    }

    // ---------- Scorer ----------

    [Fact]
    public void Wilson_MatchesKnownValues_AndFlagsSmallSamples()
    {
        var rate = FrontDoorRate.Of(8, 10);
        Assert.Equal(0.8m, rate.Value);
        Assert.Equal(0.4902m, rate.Low);
        Assert.Equal(0.9433m, rate.High);
        Assert.True(rate.Insufficient);
        Assert.False(FrontDoorRate.Of(30, 30).Insufficient);
        Assert.Null(FrontDoorRate.Of(0, 0).Value);
    }

    [Fact]
    public async Task Scorer_ScoresIntentsParametersAndRegression()
    {
        var reading = await Reader(new FrontDoorScriptedExtractor(Envelope(Intent("i1", "market.sales_growth_screen",
            [Field("growth", evidence: "دو برابری", kind: "multiplier", number: 2m), Field("compared_with", value: "previous_month")]))))
            .ReadAsync(Input("نمادهایی که رشد فروش دو برابری نسبت به ماه قبل داشتند"), CancellationToken.None);
        var item = Item("q1", "نمادهایی که رشد فروش دو برابری نسبت به ماه قبل داشتند",
            Gold("market", new FrontDoorGoldIntent("market.sales_growth_screen",
                [new FrontDoorGoldParameter("growth", "percent:100"), new FrontDoorGoldParameter("compared_with", "previous_month")]),
                legacy: "generic_clarification"));
        var result = Scorer().Score(item, [reading]);

        Assert.True(result.IntentCorrect);
        Assert.Equal(2, result.CriticalChecked);
        Assert.Equal(2, result.CriticalCorrect);
        Assert.True(result.SemanticCorrect);
        Assert.False(result.LegacyCorrect);
        Assert.False(result.Regression);

        var wrongReading = await Reader(new FrontDoorScriptedExtractor(Envelope(Intent("i1", "market.screen", []))))
            .ReadAsync(Input("فولاد"), CancellationToken.None);
        var legacyRight = Item("q2", "فولاد", Gold("symbol", new FrontDoorGoldIntent("symbol.snapshot", [new FrontDoorGoldParameter("symbol", "فولاد")]), legacy: "correct"));
        var regression = Scorer().Score(legacyRight, [wrongReading]);
        Assert.False(regression.IntentCorrect);
        Assert.True(regression.Regression);

        var metrics = Scorer().Aggregate([result, regression], [item, legacyRight]);
        Assert.Equal(1, metrics.Regression.Numerator);
        Assert.Equal(1, metrics.Regression.Denominator);
        Assert.Equal(0.5m, metrics.SemanticReach.Value);
        Assert.Equal(0.5m, metrics.LegacyReach.Value);
    }

    [Fact]
    public async Task Scorer_AcceptsAnyAcceptableReading_AndChecksConsistencyOfRepeats()
    {
        var first = await Reader(new FrontDoorScriptedExtractor(Envelope(Intent("i1", "symbol.compare",
            [Field("symbols", text: "فولاد", evidence: "فولاد"), Field("symbols", text: "فملی", evidence: "فملی")])))).ReadAsync(Input("فولاد یا فملی"), CancellationToken.None);
        var second = await Reader(new FrontDoorScriptedExtractor(Envelope(Intent("i1", "symbol.snapshot",
            [Field("symbol", text: "فولاد", evidence: "فولاد")])))).ReadAsync(Input("فولاد یا فملی"), CancellationToken.None);
        var gold = new FrontDoorGold(FrontDoorEvalOutcomes.Intents, "symbol",
        [
            new FrontDoorGoldReading([new FrontDoorGoldIntent("symbol.snapshot", [new FrontDoorGoldParameter("symbol", "فولاد")])]),
            new FrontDoorGoldReading([new FrontDoorGoldIntent("symbol.compare", [new FrontDoorGoldParameter("symbols", "فولاد"), new FrontDoorGoldParameter("symbols", "فملی")])])
        ]);
        var item = new FrontDoorEvalItem("q3", "فولاد یا فملی", new FrontDoorEvalSnapshot(Today), gold, Repeat: 2);
        var result = Scorer().Score(item, [first, second]);

        Assert.True(result.SemanticCorrect);
        Assert.Equal(2, result.CriticalCorrect);
        Assert.False(result.Consistent);
    }

    // ---------- AC-10 leakage (S1) and the eval run ----------

    [Fact]
    public void ReaderInput_HasNoFieldForGoldLegacyOrOutcome()
    {
        var names = typeof(FrontDoorReaderInput).GetProperties().Select(property => property.Name).ToArray();
        Assert.Equal(["Question", "Snapshot", "TenantId", "CorrelationId"], names);
        var snapshot = typeof(ConversationStateSnapshot).GetProperties().Select(property => property.Name).ToArray();
        Assert.DoesNotContain(snapshot, name => name.Contains("Gold", StringComparison.Ordinal) || name.Contains("Legacy", StringComparison.Ordinal) ||
                                                name.Contains("Outcome", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EvalRun_NeverSendsGoldLegacyOrOutcomeToTheModel()
    {
        const string marker = "GOLDMARKER";
        var extractor = new FrontDoorScriptedExtractor(Envelope());
        var item = new FrontDoorEvalItem("q1", "فولاد", new FrontDoorEvalSnapshot(Today, [new FrontDoorEvalTurn("P/E شپنا؟", "symbol_metric_lookup", "۶٫۱")]),
            new FrontDoorGold(FrontDoorEvalOutcomes.Intents, "symbol." + marker,
                [new FrontDoorGoldReading([new FrontDoorGoldIntent("symbol.snapshot", [new FrontDoorGoldParameter("symbol", marker)])])],
                ClarificationItem: marker,
                Legacy: new FrontDoorLegacyOutcome("correct", "route_" + marker, ["intent_" + marker], "outcome_" + marker, "cause_" + marker)));
        await Evaluation(extractor).RunAsync("run-1", new FrontDoorEvalRequest("dev", Items: [item]), Tenant, _ => { }, CancellationToken.None);

        Assert.Single(extractor.Requests);
        var request = extractor.Requests[0];
        Assert.DoesNotContain(marker, request.SystemPrompt + request.UserMessage + request.SchemaJson, StringComparison.Ordinal);
        Assert.Contains("P/E شپنا؟", request.UserMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EvalRun_StopsAtTheCallCap_AndReportsTheHeader()
    {
        var options = new SemanticFrontDoorOptions { MaxProviderCallsPerRun = 5, DelayBetweenItemsMilliseconds = 0 };
        var extractor = new FrontDoorScriptedExtractor(Envelope());
        var items = Enumerable.Range(1, 5).Select(index => Item("q" + index, "سلام", new FrontDoorGold(FrontDoorEvalOutcomes.Unsupported, "other"))).ToArray();
        var report = await Evaluation(extractor, options).RunAsync("run-2", new FrontDoorEvalRequest("smoke", "dh", "gh", items), Tenant, _ => { }, CancellationToken.None);

        // An item starts only if its worst case, (1 + 1 repair) × 2 provider attempts = 4, still fits: after two items
        // (1 call each) a third would reach 6 > 5.
        Assert.Equal(FrontDoorEvalStates.StoppedCallCap, report.Header.State);
        Assert.Equal(2, report.Header.Done);
        Assert.Equal(2, report.Header.ProviderCalls);
        Assert.Equal(Prompt().Hash, report.Header.PromptHash);
        Assert.Equal("dh", report.Header.DatasetHash);
        Assert.Equal(FrontDoorIntentCatalog.Version, report.Header.CatalogVersion);
    }

    [Fact]
    public async Task EvalRun_StopsAtTheCostCap()
    {
        var options = new SemanticFrontDoorOptions { MaxCostUsdPerRun = 0.005m, DelayBetweenItemsMilliseconds = 0 };
        var extractor = new FrontDoorScriptedExtractor(new ScriptedAnswer(Envelope(), Cost: 0.003m));
        var items = Enumerable.Range(1, 4).Select(index => Item("q" + index, "سلام", new FrontDoorGold(FrontDoorEvalOutcomes.Unsupported, "other"))).ToArray();
        var report = await Evaluation(extractor, options).RunAsync("run-3", new FrontDoorEvalRequest("smoke", Items: items), Tenant, _ => { }, CancellationToken.None);
        Assert.Equal(FrontDoorEvalStates.StoppedCostCap, report.Header.State);
        Assert.Equal(2, report.Header.Done);
    }

    [Fact]
    public async Task EvalRun_Cancellation_KeepsThePartialReport()
    {
        using var cancellation = new CancellationTokenSource();
        var extractor = new FrontDoorScriptedExtractor(Envelope());
        var items = Enumerable.Range(1, 3).Select(index => Item("q" + index, "سلام", new FrontDoorGold(FrontDoorEvalOutcomes.Unsupported, "other"))).ToArray();
        var published = 0;
        var report = await Evaluation(extractor, new SemanticFrontDoorOptions { DelayBetweenItemsMilliseconds = 0 })
            .RunAsync("run-4", new FrontDoorEvalRequest("smoke", Items: items), Tenant, _ => { if (++published == 1) cancellation.Cancel(); }, cancellation.Token);
        Assert.Equal(FrontDoorEvalStates.Cancelled, report.Header.State);
        Assert.Equal(1, report.Header.Done);
    }

    [Theory]
    [InlineData(null, "dataset must be")]
    [InlineData("dev", null)]
    public void Request_IsValidated(string? dataset, string? error)
    {
        var request = new FrontDoorEvalRequest(dataset, Items: [Item("q1", "سلام", new FrontDoorGold(FrontDoorEvalOutcomes.Unsupported, "other"))]);
        var result = FrontDoorEvalRequestRules.Validate(request, 600);
        if (error is null) Assert.Null(result);
        else Assert.StartsWith(error, result, StringComparison.Ordinal);

        Assert.NotNull(FrontDoorEvalRequestRules.Validate(new FrontDoorEvalRequest("dev", Items: []), 600));
        Assert.NotNull(FrontDoorEvalRequestRules.Validate(request with { Items = [request.Items![0], request.Items[0]] }, 600));
        Assert.NotNull(FrontDoorEvalRequestRules.Validate(request, 0));
        Assert.NotNull(FrontDoorEvalRequestRules.Validate(request with
        {
            Items = [Item("q1", "سلام", new FrontDoorGold(FrontDoorEvalOutcomes.Intents, "other"))]
        }, 600));
    }

    // ---------- helpers ----------

    private static string PeCode => FrontDoorMetricCatalog.Default.Metrics
        .First(metric => metric.Code.Contains("PE", StringComparison.Ordinal) && metric.Kind != NumberKind.Amount).Code;

    private static IConversationalCapabilityRegistry Registry(SemanticIntentMode mode = SemanticIntentMode.Off) =>
        new ConversationalCapabilityRegistry(OptionsDomainHandover.WithHandover(InitialConversationalCapabilityCatalog.Create(), mode));

    private static FilterLanguageReference FilterLanguage() => new DescribeFilterLanguageTool(new DataToolsOptions()).Execute();

    private static FrontDoorPromptSet Prompt() =>
        FrontDoorPrompt.Build(FrontDoorIntentCatalog.Default.Offered(Registry(), FrontDoorIntentCatalog.ConversationRoutes), FrontDoorMetricCatalog.Default, FilterLanguage());

    private static FrontDoorValidator Validator() =>
        new(new SymbolCatalogEntityLookup(new FixedCatalog(Catalog("فولاد", "فملی", "اخابر", "شپنا", "شستا"))), FrontDoorMetricCatalog.Default);

    private static FrontDoorReader Reader(IIntentExtractor extractor, SemanticFrontDoorOptions? options = null) =>
        new(options ?? new SemanticFrontDoorOptions(), extractor, Validator(), new FrontDoorPromptSource(Prompt), TimeProvider.System);

    private static FrontDoorScorer Scorer() => new(FrontDoorIntentCatalog.Default);

    private static FrontDoorEvaluation Evaluation(IIntentExtractor extractor, SemanticFrontDoorOptions? options = null)
    {
        options ??= new SemanticFrontDoorOptions { DelayBetweenItemsMilliseconds = 0 };
        return new FrontDoorEvaluation(Reader(extractor, options), Scorer(), new FrontDoorPromptSource(Prompt), options,
            new TimeProviderPacer(TimeProvider.System), TimeProvider.System);
    }

    private static FrontDoorReaderInput Input(string question, ConversationStateSnapshot? snapshot = null) =>
        new(question, snapshot ?? ConversationStateSnapshot.Empty(Today), Tenant, "corr-217");

    private static FrontDoorEvalItem Item(string id, string question, FrontDoorGold gold) => new(id, question, new FrontDoorEvalSnapshot(Today), gold);

    private static FrontDoorGold Gold(string domain, FrontDoorGoldIntent intent, string? legacy = null) =>
        new(FrontDoorEvalOutcomes.Intents, domain, [new FrontDoorGoldReading([intent])],
            Legacy: legacy is null ? null : new FrontDoorLegacyOutcome(legacy));

    private static Task<FrontDoorIntentCheck> ValidateOne(string question, string type, params object[] fields) =>
        ValidateOne(question, type, ConversationStateSnapshot.Empty(Today), fields);

    private static async Task<FrontDoorIntentCheck> ValidateOne(string question, string type, ConversationStateSnapshot snapshot, params object[] fields)
    {
        var checks = await Validator().ValidateAsync(Read(Envelope(Intent("i1", type, fields))), Prompt().Intents, question, snapshot, CancellationToken.None);
        return Assert.Single(checks);
    }

    private static FrontDoorEnvelope Read(string json) =>
        FrontDoorEnvelopeReader.TryRead(json, out var error) ?? throw new InvalidOperationException("Bad test envelope: " + error);

    private static object Field(string name, string status = "stated", string? text = null, string? value = null, string? evidence = null,
        string? kind = null, decimal? number = null, string? reference = null) =>
        new Dictionary<string, object?>
        {
            ["name"] = name, ["status"] = status, ["text"] = text, ["value"] = value, ["evidence"] = evidence,
            ["number_kind"] = kind, ["number_value"] = number, ["unit"] = null, ["scale"] = null, ["ref"] = reference
        };

    private static object Intent(string id, string type, object[] parameters, string[]? dependsOn = null, string[]? missing = null) =>
        new Dictionary<string, object?> { ["id"] = id, ["type"] = type, ["params"] = parameters, ["depends_on"] = dependsOn ?? [], ["missing"] = missing ?? [] };

    private static string Envelope(params object[] intents) => EnvelopeWith(intents);

    private static string EnvelopeWith(object[] intents, (string Item, string Question)? clarification = null, (string Text, string Reason)[]? unsupported = null) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["schema_version"] = FrontDoorEnvelope.CurrentSchemaVersion,
            ["intents"] = intents,
            ["subjects"] = Array.Empty<string>(),
            ["follow_up"] = new Dictionary<string, object> { ["is_follow_up"] = false, ["changes"] = Array.Empty<string>() },
            ["unsupported_parts"] = (unsupported ?? []).Select(part => new Dictionary<string, string> { ["text"] = part.Text, ["reason"] = part.Reason }).ToArray(),
            ["clarification"] = new Dictionary<string, string?> { ["item"] = clarification?.Item, ["question"] = clarification?.Question },
            ["language"] = "fa"
        });

    private static IEnumerable<JsonObject> Objects(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            if (obj["type"] is JsonValue type && type.TryGetValue<string>(out var text) && text == "object")
                yield return obj;
            foreach (var child in obj.Select(pair => pair.Value).Where(value => value is not null))
                foreach (var nested in Objects(child!))
                    yield return nested;
        }
        else if (node is JsonArray array)
        {
            foreach (var child in array.Where(value => value is not null))
                foreach (var nested in Objects(child!))
                    yield return nested;
        }
    }

    private static SymbolCatalogSnapshot Catalog(params string[] symbols) =>
        new(symbols.Select(symbol => new SymbolCatalogCompany(Guid.NewGuid(), symbol, symbol, 0, IsCanonicalProvider: true, TseSymbol: symbol, CompanySymbol: symbol))
            .ToArray(), DateTimeOffset.UtcNow);

    private sealed class FixedCatalog(SymbolCatalogSnapshot snapshot) : ISymbolCatalog
    {
        public ValueTask<SymbolCatalogSnapshot> GetSnapshotAsync(CancellationToken cancellationToken) => ValueTask.FromResult(snapshot);
    }
}

internal sealed record ScriptedAnswer(string Json, int? AttemptNumber = null, decimal? Cost = null);

/// <summary>Returns the scripted steps in order (the last repeats): a JSON text, a <see cref="ScriptedAnswer"/> or an exception.</summary>
internal sealed class FrontDoorScriptedExtractor(params object[] script) : IIntentExtractor
{
    private int _next;

    public List<IntentExtractionRequest> Requests { get; } = [];

    public Task<IntentExtractionResult> ExtractAsync(IntentExtractionRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        var step = script[Math.Min(_next++, script.Length - 1)];
        return step switch
        {
            TimeSpan delay => Task.Delay(delay, cancellationToken).ContinueWith<IntentExtractionResult>(
                task => task.IsCanceled ? throw new OperationCanceledException(cancellationToken) : new IntentExtractionResult("{}", Usage(null, null)),
                CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default),
            Exception exception => Task.FromException<IntentExtractionResult>(exception),
            ScriptedAnswer answer => Task.FromResult(new IntentExtractionResult(answer.Json, Usage(answer.AttemptNumber, answer.Cost))),
            string json => Task.FromResult(new IntentExtractionResult(json, Usage(null, null))),
            _ => throw new InvalidOperationException("Unknown script step.")
        };
    }

    private static IntentCallUsage Usage(int? attempt, decimal? cost) =>
        new("OpenAI", "test-model", 1500, 200, 1200, TimeSpan.FromMilliseconds(300),
            cost, cost is null ? null : "USD", AttemptNumber: attempt);
}
