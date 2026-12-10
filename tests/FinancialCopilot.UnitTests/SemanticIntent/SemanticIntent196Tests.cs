using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Selection;
using static FinancialCopilot.UnitTests.SemanticIntent.SemanticIntentTestKit;

namespace FinancialCopilot.UnitTests.SemanticIntent;

/// <summary>Feature 196 slice 1 (task 4.2): parsers, envelope, evidence, validator, plan, coordinator, frame, fallback.</summary>
public sealed class SemanticIntent196Tests
{
    // ── 1.4 value parsers ───────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("یک میلیارد تومان", 1_000_000_000, IntentMoneyUnit.Toman)]
    [InlineData("۱ میلیون و ۹۰۰ هزار تومان", 1_900_000, IntentMoneyUnit.Toman)]
    [InlineData("دو و نیم میلیارد ریال", 2_500_000_000, IntentMoneyUnit.Rial)]
    [InlineData("۳۰۰,۰۰۰,۰۰۰ ریال", 300_000_000, IntentMoneyUnit.Rial)]
    [InlineData("۱.۵ میلیارد تومان", 1_500_000_000, IntentMoneyUnit.Toman)]
    [InlineData("صد و بیست میلیون تومان", 120_000_000, IntentMoneyUnit.Toman)]
    [InlineData("هزار و پانصد تومان", 1_500, IntentMoneyUnit.Toman)]
    [InlineData("۲ میلیارد و ۵۰۰ میلیون تومان", 2_500_000_000, IntentMoneyUnit.Toman)]
    [InlineData("۵۰۰میلیون تومن", 500_000_000, IntentMoneyUnit.Toman)]
    [InlineData("۵۰ میلیون", 50_000_000, IntentMoneyUnit.None)]
    [InlineData("1,000,000 rial", 1_000_000, IntentMoneyUnit.Rial)]
    public void Amount_ReadsNumbersAndUnits(string text, long expected, IntentMoneyUnit unit)
    {
        var parsed = IntentValueParsers.Amount(text);

        Assert.True(parsed.Ok, parsed.Problem.ToString());
        Assert.Equal(expected, parsed.Value!.Value);
        Assert.Equal(unit, parsed.Value.Unit);
    }

    [Theory]
    [InlineData("۱۰ ۲۰ میلیون تومان", IntentValueProblem.SeveralNumbers)]
    [InlineData("۱۰ میلیون تومان یا ریال", IntentValueProblem.ConflictingUnits)]
    [InlineData("تومان", IntentValueProblem.NoNumber)]
    public void Amount_NeverGuessesAnUnclearValue(string text, IntentValueProblem problem) =>
        Assert.Equal(problem, IntentValueParsers.Amount(text).Problem);

    [Fact]
    public void Amount_WithoutUnit_HasNoRialValue() => Assert.Null(IntentValueParsers.Amount("۵۰ میلیون").Value!.Rial);

    [Theory]
    [InlineData("۱۵ درصد رشد", 15, 1)]
    [InlineData("۱۰٪ افت", 10, -1)]
    [InlineData("منفی ۲۰ درصد", 20, -1)]
    [InlineData("۲۰ درصد", 20, 0)]
    [InlineData("پانزده درصد افزایش", 15, 1)]
    public void Percent_ReadsMagnitudeAndDirection(string text, decimal magnitude, int sign)
    {
        var parsed = IntentValueParsers.Percent(text);

        Assert.True(parsed.Ok);
        Assert.Equal(magnitude, parsed.Value!.Magnitude);
        Assert.Equal(sign == 0 ? null : sign, parsed.Value.Sign);
    }

    [Theory]
    [InlineData("۱۰ هزار سهم", 10_000)]
    [InlineData("پنج قرارداد", 5)]
    [InlineData("۱ میلیون و ۹۰۰ هزار سهم", 1_900_000)]
    [InlineData("صد هزار سهم", 100_000)]
    public void Count_ReadsWholeCounts(string text, long expected) => Assert.Equal(expected, IntentValueParsers.Count(text).Value!.Value);

    [Fact]
    public void Count_RejectsAFraction() => Assert.Equal(IntentValueProblem.NotWhole, IntentValueParsers.Count("2.5 سهم").Problem);

    [Fact]
    public void CompoundShares_AgreeWithTheHedgeRules()
    {
        // The hedge rules (BUG-131) stay the reference for compound numbers; the shared parser must read the same value.
        var hedge = OptionHedgeIntentRules.TryMatchFollowUp("۱ میلیون و ۹۰۰ هزار سهم");
        Assert.Equal(hedge!.Shares, IntentValueParsers.Count("۱ میلیون و ۹۰۰ هزار سهم").Value!.Value);
    }

    [Theory]
    [InlineData("برج ۹", new[] { 9 })]
    [InlineData("آذر و دی", new[] { 9, 10 })]
    [InlineData("ماه نه", new[] { 9 })]
    [InlineData("سررسید ۱۲", new[] { 12 })]
    [InlineData("۹", new[] { 9 })]
    [InlineData("اسفند", new[] { 12 })]
    public void JalaliMonths_AreRead(string text, int[] expected) => Assert.Equal(expected, IntentValueParsers.JalaliMonthsOf(text));

    [Theory]
    [InlineData("سررسید بعدی", IntentRelativeExpiry.Next)]
    [InlineData("نزدیک‌ترین سررسید", IntentRelativeExpiry.Nearest)]
    [InlineData("همان سررسید", IntentRelativeExpiry.SameAsBefore)]
    [InlineData("آذر", IntentRelativeExpiry.None)]
    public void RelativeExpiry_IsRead(string text, IntentRelativeExpiry expected) => Assert.Equal(expected, IntentValueParsers.RelativeExpiry(text));

    // ── evidence rule ───────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("یک‌میلیارد تومان", "با یک میلیارد تومان")]
    [InlineData("۱,۰۰۰,۰۰۰ تومان", "با 1000000 تومان")]
    [InlineData("اهرم", "اختیار خرید «اهرم»؟")]
    [InlineData("كدام", "کدام قرارداد")]
    public void Evidence_IsGroundedAfterNormalization(string span, string message) => Assert.True(IntentEvidence.IsGrounded(span, message));

    [Fact]
    public void Evidence_RejectsWordsNotInTheMessage() => Assert.False(IntentEvidence.IsGrounded("۲۰۰ میلیون تومان", "با یک میلیارد تومان"));

    // ── envelope and schema ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Reader_ReadsTheStrictShape_WithPerIntentParameters()
    {
        var json = Envelope(
        [
            Intent("contract_selection", "primary", [Field("underlying", text: "اهرم")], ["money"]),
            Intent("scenario_analysis", "secondary", [Field("underlying", text: "وبملت"), Field("expected_move", text: "۱۰ درصد رشد")])
        ], shared: [Field("money", text: "یک میلیارد تومان", role: "total_capital")]);

        var envelope = IntentEnvelopeReader.TryRead(json, out var error);

        Assert.Null(error);
        Assert.Equal(2, envelope!.Intents.Count);
        Assert.Equal("اهرم", envelope.Intents[0].First("underlying", envelope).Text);
        Assert.Equal("وبملت", envelope.Intents[1].First("underlying", envelope).Text);
        Assert.Equal("total_capital", envelope.Intents[0].First("money", envelope).Role);
        Assert.False(envelope.Intents[1].First("money", envelope).HasValue);
    }

    [Theory]
    [InlineData("not json", "invalid_json")]
    [InlineData("[]", "not_object")]
    [InlineData("{}", "intents_missing")]
    [InlineData("{\"intents\":[{\"type\":\"chain_view\",\"role\":\"primary\",\"params\":[]},{\"type\":\"hedge\",\"role\":\"primary\",\"params\":[]}]}", "several_primary")]
    [InlineData("{\"intents\":[{\"type\":\"chain_view\",\"params\":[{\"name\":\"underlying\",\"status\":\"guess\"}]}]}", "params_invalid")]
    public void Reader_RejectsInvalidShapes(string json, string expected)
    {
        Assert.Null(IntentEnvelopeReader.TryRead(json, out var error));
        Assert.Equal(expected, error);
    }

    [Fact]
    public void Schema_IsStrict_EveryObjectRequiresAllItsProperties()
    {
        var schema = JsonNode.Parse(IntentSchemaBuilder.Schema(new OptionsIntentPack(), 8))!;
        var objects = new List<JsonObject>();
        void Walk(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject obj:
                    if (obj["properties"] is JsonObject) objects.Add(obj);
                    foreach (var (_, child) in obj) Walk(child);
                    break;
                case JsonArray array:
                    foreach (var child in array) Walk(child);
                    break;
            }
        }

        Walk(schema);
        Assert.NotEmpty(objects);
        foreach (var obj in objects)
        {
            Assert.False(obj["additionalProperties"]!.GetValue<bool>());
            var required = obj["required"]!.AsArray().Select(item => item!.GetValue<string>()).Order();
            var properties = obj["properties"]!.AsObject().Select(pair => pair.Key).Order();
            Assert.Equal(properties, required);
        }

        var types = schema["properties"]!["intents"]!["items"]!["properties"]!["type"]!["enum"]!.AsArray().Select(item => item!.GetValue<string>());
        Assert.Equal(OptionIntentParameters.Types.Select(type => type.Type), types);
    }

    [Fact]
    public void SystemPrompt_IsStatic_TheQuestionGoesInTheUserMessage()
    {
        var pack = new OptionsIntentPack();
        Assert.Equal(IntentSchemaBuilder.SystemPrompt(pack, 8), IntentSchemaBuilder.SystemPrompt(pack, 8));
        var user = IntentSchemaBuilder.UserMessage("اختیار خرید اهرم", Today, "v1;underlying=اهرم", [], "1405/09/17");
        Assert.Contains("اختیار خرید اهرم", user, StringComparison.Ordinal);
        Assert.Contains("Previous frame: v1;underlying=اهرم", user, StringComparison.Ordinal);
        Assert.DoesNotContain("اهرم", IntentSchemaBuilder.SystemPrompt(pack, 8).Split("Options rules:")[0].Split("Intents:")[0], StringComparison.Ordinal);
    }

    // ── validator ───────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Validator_DropsHallucinatedWords_AndCountsThem()
    {
        var turn = Turn("با سرمایه یک میلیارد تومان کدام اختیار خرید اهرم مناسب است");
        var envelope = IntentEnvelopeReader.TryRead(Envelope(
        [
            Intent("contract_selection", parameters:
            [
                Field("underlying", text: "اهرم"),
                Field("money", text: "دو میلیارد تومان", role: "option_budget"),
                Field("expiry", text: "آذر")
            ])
        ]), out _)!;

        var result = IntentValidator.Validate(new OptionsIntentPack(), envelope, turn);

        Assert.Equal(2, result.HallucinatedFields);
        Assert.Contains(result.Dropped, item => item is { Parameter: "money", Reason: IntentValidator.NotInMessage });
        var reading = Assert.IsType<OptionsReading>(result.Reading);
        Assert.Empty(reading.Intents[0].Money);
        Assert.Empty(reading.Intents[0].ExpiryMonths);
        Assert.Equal("اهرم", reading.Intents[0].Underlying);
    }

    [Fact]
    public void Validator_DropsUnknownValues_AndParametersAnIntentDoesNotTake()
    {
        var turn = Turn("نوسان ضمنی اهرم");
        var envelope = IntentEnvelopeReader.TryRead(Envelope(
        [
            Intent("volatility", parameters: [Field("underlying", text: "اهرم"), Field("option_side", value: "call"), Field("risk_appetite", value: "extreme")])
        ]), out _)!;

        var result = IntentValidator.Validate(new OptionsIntentPack(), envelope, turn);

        Assert.Contains(result.Dropped, item => item is { Parameter: "option_side", Reason: IntentValidator.NotForIntent });
        Assert.Contains(result.Dropped, item => item is { Parameter: "risk_appetite", Reason: IntentValidator.NotForIntent });
    }

    [Fact]
    public void Validator_AcceptsInheritedWords_FromThePreviousFrame()
    {
        var frame = "v1;capability=option_comparison;underlying=اهرم;option_side=call;expiry_months=9";
        var turn = Turn("همین را برای سررسید بعدی انجام بده", OptionComparisonCapability.Code, frame);
        var envelope = IntentEnvelopeReader.TryRead(Envelope(
            [Intent("chain_view", parameters: [Field("underlying", "inherited", "اهرم"), Field("expiry", text: "سررسید بعدی", value: "next")])],
            followUp: true, changes: ["expiry"]), out _)!;

        var result = IntentValidator.Validate(new OptionsIntentPack(), envelope, turn);
        var reading = Assert.IsType<OptionsReading>(result.Reading).Intents[0];

        Assert.Equal(0, result.HallucinatedFields);
        Assert.Equal("اهرم", reading.Underlying);
        Assert.Equal("call", reading.OptionSide);
        Assert.Equal(IntentRelativeExpiry.Next, reading.RelativeExpiry);
        Assert.Empty(reading.ExpiryMonths);
    }

    // ── G3 money strictness ─────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("با یک میلیارد تومان کدام اختیار اهرم", "یک میلیارد تومان", "unknown", "stated", "role_unknown")]
    [InlineData("با بودجه ۵۰ میلیون کدام اختیار اهرم", "۵۰ میلیون", "option_budget", "stated", "unit_missing")]
    [InlineData("با ۵۰ یا ۶۰ میلیون تومان اختیار اهرم", "۵۰ یا ۶۰ میلیون تومان", "option_budget", "stated", "SeveralNumbers")]
    [InlineData("با یک میلیارد تومان اختیار اهرم", "یک میلیارد تومان", "option_budget", "ambiguous", "ambiguous")]
    public void Money_IsNeverFirm_WhenAnythingIsUnclear(string message, string text, string role, string status, string issue)
    {
        var envelope = IntentEnvelopeReader.TryRead(Envelope(
            [Intent("contract_selection", parameters: [Field("underlying", text: "اهرم"), Field("money", status, text, role: role)])]), out _)!;

        var reading = Assert.IsType<OptionsReading>(IntentValidator.Validate(new OptionsIntentPack(), envelope, Turn(message)).Reading);
        var money = Assert.Single(reading.Intents[0].Money);

        Assert.False(money.IsFirm);
        Assert.Equal(issue, money.Issue);
    }

    [Fact]
    public void Money_CapitalIsNeverUpgradedToBudget()
    {
        var message = "با سرمایه یک میلیارد تومان کدام اختیار خرید اهرم";
        var envelope = IntentEnvelopeReader.TryRead(Envelope(
            [Intent("contract_selection", parameters: [Field("underlying", text: "اهرم"), Field("money", text: "یک میلیارد تومان", role: "total_capital")])]), out _)!;

        var reading = Assert.IsType<OptionsReading>(IntentValidator.Validate(new OptionsIntentPack(), envelope, Turn(message)).Reading).Intents[0];

        Assert.Null(reading.MoneyOf(OptionIntentParameters.OptionBudget));
        Assert.Equal(10_000_000_000m, reading.MoneyOf(OptionIntentParameters.TotalCapital)!.Amount!.Rial);
    }

    [Fact]
    public void Money_MaxLossAboveCapital_IsAProblem()
    {
        var message = "با سرمایه ۱۰۰ میلیون تومان و حداکثر زیان ۲۰۰ میلیون تومان اختیار اهرم";
        var envelope = IntentEnvelopeReader.TryRead(Envelope(
        [
            Intent("contract_selection", parameters:
            [
                Field("underlying", text: "اهرم"),
                Field("money", text: "۱۰۰ میلیون تومان", role: "total_capital"),
                Field("money", text: "۲۰۰ میلیون تومان", role: "max_loss")
            ])
        ]), out _)!;

        var reading = Assert.IsType<OptionsReading>(IntentValidator.Validate(new OptionsIntentPack(), envelope, Turn(message)).Reading).Intents[0];

        Assert.Contains("max_loss_above_capital", reading.Problems);
    }

    [Fact]
    public void Move_BelowMinusOneHundredPercent_IsInvalid()
    {
        var message = "اگر اهرم ۱۲۰ درصد افت کند ضهرم9012";
        var envelope = IntentEnvelopeReader.TryRead(Envelope(
            [Intent("scenario_analysis", parameters: [Field("contract", text: "ضهرم9012"), Field("expected_move", text: "۱۲۰ درصد افت")])]), out _)!;

        var reading = Assert.IsType<OptionsReading>(IntentValidator.Validate(new OptionsIntentPack(), envelope, Turn(message)).Reading).Intents[0];

        Assert.Contains("move_below_zero", reading.Problems);
        Assert.Null(reading.MovePercent);
    }

    // ── G1 plan mode ────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void PlanMode_IsAlternatives_UnlessTheUserSaysTogether()
    {
        var message = "با ۲۰۰ میلیون تومان هم اختیار خرید اهرم و هم اختیار خرید وبملت را با هم بخرم";
        var plain = IntentEnvelopeReader.TryRead(Envelope(
            [Intent("contract_selection", parameters: [Field("underlying", text: "اهرم"), Field("plan_mode", value: "allocation")])]), out _)!;
        var stated = IntentEnvelopeReader.TryRead(Envelope(
            [Intent("contract_selection", parameters: [Field("underlying", text: "اهرم"), Field("plan_mode", value: "allocation", evidence: "با هم بخرم")])]), out _)!;
        var pack = new OptionsIntentPack();

        Assert.Equal(IntentPlanMode.Alternatives, ((OptionsReading)IntentValidator.Validate(pack, plain, Turn(message)).Reading).Mode);
        Assert.Equal(IntentPlanMode.Allocation, ((OptionsReading)IntentValidator.Validate(pack, stated, Turn(message)).Reading).Mode);
    }

    // ── plan: execution limit, billing, G5 required parameters ───────────────────────────────────────────────────

    [Fact]
    public void Plan_KeepsEveryIntent_ExecutesUpToTheLimit_AndBillsTheMostExpensiveExecutedStep()
    {
        var steps = Enumerable.Range(1, 5).Select(index => new IntentPlanStep(0, "t" + index, "c", IntentStepStatus.Execute,
            new Dictionary<string, string>(), Credits: index == 5 ? 9 : index)).ToArray();

        var plan = IntentPlan.Create("options", steps, IntentPlanMode.Alternatives, 3);

        Assert.Equal(5, plan.Steps.Count);
        Assert.Equal(3, plan.Executed.Count);
        Assert.All(plan.NotExecuted, step => Assert.Equal(IntentStepStatus.NotExecutedLimit, step.Status));
        Assert.Equal(3, plan.BillingCredits);
        Assert.Equal([1, 2, 3, 4, 5], plan.Steps.Select(step => step.Order));
    }

    [Theory]
    // BUG-142: a selection (or a scenario over many contracts) without its symbol runs, and its answer asks for the symbol.
    [InlineData("contract_selection", IntentStepStatus.Execute, true)]
    [InlineData("volatility", IntentStepStatus.NeedsInput, true)]
    [InlineData("scenario_analysis", IntentStepStatus.Execute, true)]
    [InlineData("underlyings_list", IntentStepStatus.Execute, false)]
    [InlineData("valuation_compare", IntentStepStatus.Execute, false)]
    [InlineData("education", IntentStepStatus.Unsupported, false)]
    [InlineData("strategy_compare", IntentStepStatus.Unsupported, false)]
    public void RequiredInputs_FollowG5(string type, IntentStepStatus expected, bool underlyingMissing)
    {
        var plan = PlanFor(Turn("سوال اختیار معامله"), Envelope([Intent(type)]));

        Assert.Equal(expected, plan.Steps[0].Status);
        if (underlyingMissing)
            Assert.Equal([OptionIntentParameters.Underlying], plan.Steps[0].MissingInputs);
    }

    [Fact]
    public void Plan_ThePrimaryStepRunsFirst_EvenWhenAskedSecond()
    {
        var message = "نوسان ضمنی اهرم چقدر است و اختیارهای خرید اهرم را نشان بده";
        var plan = PlanFor(Turn(message), Envelope(
        [
            Intent("volatility", "secondary", [Field("underlying", text: "اهرم")]),
            Intent("chain_view", "primary", [Field("underlying", text: "اهرم"), Field("option_side", value: "call")])
        ]));

        Assert.Equal("chain_view", plan.PrimaryStep!.IntentType);
        var comparison = Assert.IsType<OptionStepPayload>(plan.PrimaryStep.Payload).Comparison!;
        Assert.Equal(OptionComparisonView.Call, comparison.View);
        Assert.Equal("اهرم", comparison.CompanyText);
    }

    [Fact]
    public void Plan_Selection_RunsTheSelectionEngine_WithCapitalNeverUsedAsAllocation()
    {
        var message = "با سرمایه یک میلیارد تومان، برای خرید اختیار معامله در سهم اهرم با سررسید برج ۹، کدام قرارداد رو پیشنهاد میدی؟";
        var plan = PlanFor(Turn(message), Envelope(
        [
            Intent("contract_selection", parameters:
            [
                Field("underlying", text: "اهرم"),
                Field("money", text: "یک میلیارد تومان", role: "total_capital", evidence: "با سرمایه یک میلیارد تومان"),
                Field("expiry", text: "برج ۹")
            ])
        ]));

        var step = Assert.Single(plan.Steps);
        Assert.Equal(IntentStepStatus.Execute, step.Status);
        Assert.Equal(OptionsDomainHandover.SelectionCode, step.CapabilityCode);
        Assert.Equal(3, step.Credits);
        var spec = Assert.IsType<OptionStepPayload>(step.Payload).Analytics!.Selection!;
        Assert.Equal(10_000_000_000m, spec.CapitalRial);
        Assert.Null(spec.AllocationRial);
        Assert.False(spec.GoalStated);
        Assert.Equal("اهرم", step.Parameters["underlying"]);
        Assert.Equal("9", step.Parameters["expiry"]);
        Assert.Equal("10000000000 rial", step.Parameters["money.total_capital"]);
        Assert.Contains("option_side_call_assumed", plan.Assumptions);
    }

    /// <summary>BUG-140 (OQ-463): shares to buy through the options are their own value and state the acquisition goal.</summary>
    [Fact]
    public void Plan_Selection_SharesToAcquire_StateTheAcquisitionGoal_AndAHoldingIsKept()
    {
        var message = "می‌خواهم با اختیار خرید ۵۰۰ هزار سهم اهرم بخرم، بودجه ۳ میلیارد تومان";
        var plan = PlanFor(Turn(message), Envelope(
        [
            Intent("contract_selection", parameters:
            [
                Field("underlying", text: "اهرم"),
                Field("shares_to_acquire", text: "۵۰۰ هزار سهم"),
                Field("money", text: "۳ میلیارد تومان", role: "option_budget")
            ])
        ]));

        var spec = Assert.IsType<OptionStepPayload>(plan.PrimaryStep!.Payload).Analytics!.Selection!;
        Assert.Equal(500_000, spec.SharesToAcquire);
        Assert.Null(spec.SharesHeld);
        Assert.Equal(SelectionGoal.AcquireUnderlying, spec.Goal);
        Assert.True(spec.GoalStated);
        Assert.Equal("500000", plan.PrimaryStep.Parameters["shares_to_acquire"]);
        Assert.Equal(spec, OptionSelectionSpec.Parse(spec.SlotParts) with { NotRun = spec.NotRun });

        var held = PlanFor(Turn("۲۰۰ هزار سهم وبملت دارم کدام اختیار فروش مناسب است"), Envelope(
        [
            Intent("contract_selection", parameters:
            [
                Field("underlying", text: "وبملت"),
                Field("option_side", value: "put", evidence: "اختیار فروش"),
                Field("shares_held", text: "۲۰۰ هزار سهم")
            ])
        ]));
        Assert.Equal(200_000, Assert.IsType<OptionStepPayload>(held.PrimaryStep!.Payload).Analytics!.Selection!.SharesHeld);
    }

    [Fact]
    public void Plan_Selection_NextExpiry_KeepsEveryExpiry_AndMarksItAsked()
    {
        var message = "۲۰۰ میلیون تومان برای اختیار خرید وبملت کنار گذاشتم؛ اگر تا سررسید بعدی ۱۵ درصد رشد کند کدام بهتر است؟";
        var plan = PlanFor(Turn(message), Envelope(
        [
            Intent("contract_selection", parameters:
            [
                Field("underlying", text: "وبملت"),
                Field("money", text: "۲۰۰ میلیون تومان", role: "option_budget"),
                Field("expiry", text: "سررسید بعدی", value: "next")
            ])
        ]));

        var spec = Assert.IsType<OptionStepPayload>(plan.PrimaryStep!.Payload).Analytics!.Selection!;
        Assert.True(spec.NextExpiryAsked);
        Assert.Null(spec.ExpiryMonths);
        Assert.True(OptionSelectionSpec.Parse(spec.SlotParts).NextExpiryAsked);
        Assert.True(spec.ToQuery(Guid.Empty, Guid.Empty, "وبملت").NextExpiryAsked);
    }

    [Theory]
    [InlineData("می‌خواهم با اختیار خرید ۵۰۰ هزار سهم اهرم بخرم، بودجه ۳ میلیارد تومان", "shares_to_acquire", "contract_selection")]
    [InlineData("۵۰۰ هزار سهم وبملت دارم کدام اختیار فروش بخرم", "shares_held", "hedge")]
    public void Fallback_TellsSharesToBuyFromSharesHeld(string message, string expected, string primary)
    {
        var envelope = new OptionsIntentPack().ExtractDeterministic(message, Turn(message));
        Assert.True(envelope.Shared.ContainsKey(expected));
        Assert.Equal(primary, envelope.Intents[0].Type);
        Assert.Contains(expected, envelope.Intents[0].InheritsShared);
    }

    [Fact]
    public void Plan_ScenarioOnAContract_BuildsTheFeature171Request_BothWaysWhenTheDirectionIsUnsaid()
    {
        var message = "اگر پایه ۱۰ درصد تغییر کند ضهرم9012 چقدر سود میدهد";
        var plan = PlanFor(Turn(message), Envelope(
            [Intent("scenario_analysis", parameters: [Field("contract", text: "ضهرم9012"), Field("expected_move", text: "۱۰ درصد")])]));

        var analytics = Assert.IsType<OptionStepPayload>(plan.PrimaryStep!.Payload).Analytics!;
        Assert.Equal(OptionAnalyticsKind.Scenario, analytics.Kind);
        Assert.Equal("ضهرم9012", analytics.SubjectText);
        Assert.Equal([0.1m, -0.1m], analytics.Scenario!.Moves);
    }

    [Fact]
    public void Plan_Hedge_BuildsTheFeature188Spec_FromTheReading()
    {
        var message = "۲۰۰ هزار سهم وبملت دارم با بودجه ۳۰ میلیون تومان و حداکثر زیان ۱۰ درصد پوشش ریسک بده";
        var plan = PlanFor(Turn(message), Envelope(
        [
            Intent("hedge", parameters:
            [
                Field("underlying", text: "وبملت"),
                Field("shares_held", text: "۲۰۰ هزار سهم"),
                Field("money", text: "۳۰ میلیون تومان", role: "option_budget"),
                Field("money", text: "۱۰ درصد", role: "max_loss")
            ])
        ]));

        var hedge = Assert.IsType<OptionStepPayload>(plan.PrimaryStep!.Payload).Analytics!.Hedge!;
        Assert.Equal(200_000, hedge.Shares);
        Assert.Equal(30_000_000m, hedge.Budget!.Value);
        Assert.Equal(OptionHedgeMoneyUnit.Toman, hedge.Budget.Unit);
        Assert.Equal(10m, hedge.LossPercent);
        Assert.Null(hedge.Problem);
    }

    // ── frame and follow-ups (3.6) ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Frame_RoundTrips_AndFillsWhatAFollowUpDoesNotChange()
    {
        var frame = new OptionDecisionFrame("option_comparison", "اهرم", null, "call", [9],
            [("total_capital", 1_000_000_000m, IntentMoneyUnit.Toman, false)], 0.15m, "high", "trade_profit", null, ["scenario_analysis"]);

        var parsed = OptionDecisionFrame.Parse(frame.Text)!;
        Assert.Equal(frame.Text, parsed.Text);

        var followUp = new OptionIntentReading("chain_view", IntentRole.Primary, null, null, null, null, [], null, null, [10],
            IntentRelativeExpiry.None, null, null, null, null, null, null, []);
        var filled = parsed.Fill(followUp);
        Assert.Equal("اهرم", filled.Underlying);
        Assert.Equal("call", filled.OptionSide);
        Assert.Equal([10], filled.ExpiryMonths);
        Assert.Equal(0.15m, filled.SignedMoveFraction);
        Assert.Equal(10_000_000_000m, filled.MoneyOf("total_capital")!.Amount!.Rial);
    }

    [Fact]
    public void Frame_FromTaskState_ReadsTheFeature168Slot()
    {
        var frame = OptionDecisionFrame.FromTaskState(OptionComparisonCapability.Code, "اهرم", "view=put;qty=1;month=10")!;

        Assert.Equal("put", frame.OptionSide);
        Assert.Equal([10], frame.ExpiryMonths);
        Assert.Null(OptionDecisionFrame.FromTaskState("financial_statement_table", "اهرم", null));
    }

    [Fact]
    public void RunRest_RunsThePendingStepsOfTheFrame()
    {
        var frame = new OptionDecisionFrame("option_comparison", "اهرم", null, "call", [9], [], 0.1m, null, null, null,
            ["volatility", "chain_view"]).Text;
        var plan = PlanFor(Turn("بقیه را هم انجام بده", OptionComparisonCapability.Code, frame), Envelope([]));

        Assert.Equal(["volatility", "chain_view"], plan.Steps.Select(step => step.IntentType));
        Assert.All(plan.Steps, step => Assert.Equal("اهرم", step.Parameters["underlying"]));
    }

    // ── detector (3.1, 3.2) ─────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("سهامی که در اختیار دارم را تحلیل کن")]
    [InlineData("اختیارات هیئت مدیره فملی چیست")]
    [InlineData("سود سال1403 فولاد")]
    [InlineData("قیمت فملی چند است")]
    public void Detector_LeavesEverydayWordsAlone(string message) => Assert.False(OptionDomainDetector.Detect(Turn(message)).InDomain);

    [Theory]
    [InlineData("75000 واحد صندوق اهرم خریدم به قیمت 115000 میخوام بیمه کنم")]
    [InlineData("۲۰۰ هزار سهم وبملت دارم، چطور بیمه‌اش کنم؟")]
    [InlineData("سهام فملی را بیمه کنم با چه هزینه‌ای")]
    public void Detector_InsuringAHolding_IsAnOptionQuestion(string message)
    {
        var detection = OptionDomainDetector.Detect(Turn(message));
        Assert.True(detection.InDomain);
        Assert.Contains("option_term", detection.Signals);
    }

    [Theory]
    [InlineData("سهام بیمه البرز چقدر سود داد")]
    [InlineData("صنعت بیمه در سال 1403")]
    [InlineData("صورت مالی بیمه دانا را نشان بده")]
    public void Detector_TheInsuranceIndustry_IsNotAnOptionQuestion(string message) =>
        Assert.False(OptionDomainDetector.Detect(Turn(message)).InDomain);

    [Fact]
    public void Detector_SimpleGateWording_IsNotComplex()
    {
        var detection = OptionDomainDetector.Detect(Turn("اختیارهای خرید اهرم را نشان بده", gateMatched: true));
        Assert.True(detection.InDomain);
        Assert.False(detection.Complex);
    }

    [Fact]
    public void Detector_OwnersQuestion_IsComplex()
    {
        var detection = OptionDomainDetector.Detect(Turn(
            "با سرمایه یک میلیارد تومان، برای خرید اختیار معامله در سهم اهرم با سررسید برج ۹، کدام قرارداد رو پیشنهاد میدی؟"));
        Assert.True(detection.Complex);
        Assert.Contains("money", detection.Signals);
        Assert.Contains("decision", detection.Signals);
    }

    // ── chunker, circuit ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Chunker_KeepsTheWholeMessage_InOrder_WithinTheBudget()
    {
        var message = string.Join("، ", Enumerable.Range(1, 120).Select(index => $"پرسش شماره {index} دربارهٔ اختیار خرید اهرم"));
        var chunks = IntentChunker.Split(message, 500);

        Assert.True(chunks.Count > 1);
        Assert.Equal(message, string.Concat(chunks));
        Assert.All(chunks, chunk => Assert.True(chunk.Length <= 500));
    }

    [Fact]
    public void Circuit_OpensAfterTheThreshold_AndClosesAfterTheOpenPeriod()
    {
        var time = new ManualTime(DateTimeOffset.Parse("2026-12-08T20:00:00Z"));
        var circuit = new SemanticIntentCircuit(new SemanticIntentOptions { CircuitFailureThreshold = 3 }, time);

        circuit.RecordFailure();
        circuit.RecordFailure();
        Assert.False(circuit.IsOpen);
        circuit.RecordFailure();
        Assert.True(circuit.IsOpen);
        time.Advance(TimeSpan.FromSeconds(301));
        Assert.False(circuit.IsOpen);
    }

    // ── coordinator (1.7, 1.9, G4) ──────────────────────────────────────────────────────────────────────────────

    private const string OwnersQuestion =
        "با سرمایه یک میلیارد تومان، برای خرید اختیار معامله در سهم اهرم با سررسید برج ۹، کدام قرارداد رو پیشنهاد میدی؟";

    private static string OwnersEnvelope => Envelope(
    [
        Intent("contract_selection", parameters:
        [
            Field("underlying", text: "اهرم"),
            Field("money", text: "یک میلیارد تومان", role: "total_capital"),
            Field("expiry", text: "برج ۹")
        ])
    ]);

    [Fact]
    public async Task Off_DoesNothing_AndCallsNoModel()
    {
        var extractor = new ScriptedExtractor(OwnersEnvelope);
        var coordinator = Coordinator(new SemanticIntentOptions(), extractor, out var telemetry, out _);

        var decision = await coordinator.DecideAsync(Turn(OwnersQuestion), CancellationToken.None);

        Assert.Equal(SemanticIntentOutcome.Off, decision.Outcome);
        Assert.Empty(extractor.Requests);
        Assert.Empty(telemetry.Records);
    }

    [Fact]
    public async Task FastPath_SimpleGateMatch_MakesNoModelCall()
    {
        var extractor = new ScriptedExtractor(OwnersEnvelope);
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, extractor, out var telemetry, out _);

        var decision = await coordinator.DecideAsync(Turn("اختیارهای خرید اهرم را نشان بده", gateMatched: true), CancellationToken.None);

        Assert.Equal(SemanticIntentOutcome.FastPath, decision.Outcome);
        Assert.Empty(extractor.Requests);
        Assert.Equal(0, Assert.Single(telemetry.Records).LlmCalls);
    }

    [Fact]
    public async Task Shadow_NeverWaitsForTheModel_AndOnlyQueues()
    {
        var slow = new ScriptedExtractor(TimeSpan.FromSeconds(5));
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Shadow }, slow, out _, out var queue);

        var watch = Stopwatch.StartNew();
        var decision = await coordinator.DecideAsync(Turn(OwnersQuestion), CancellationToken.None);

        Assert.True(watch.ElapsedMilliseconds < 500, $"Shadow took {watch.ElapsedMilliseconds} ms.");
        Assert.Equal(SemanticIntentOutcome.ShadowQueued, decision.Outcome);
        Assert.False(decision.Decides);
        Assert.Null(decision.Analysis);
        Assert.Empty(slow.Requests);
        Assert.True(queue.Reader.TryRead(out var work));
        Assert.Equal(OwnersQuestion, work!.Turn.Message);
    }

    [Fact]
    public async Task Shadow_WhenTheQueueIsFull_DropsAndCounts()
    {
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Shadow, ShadowQueueCapacity = 1 }, null, out var telemetry, out var queue);

        await coordinator.DecideAsync(Turn(OwnersQuestion), CancellationToken.None);
        var second = await coordinator.DecideAsync(Turn(OwnersQuestion), CancellationToken.None);

        Assert.Equal(SemanticIntentOutcome.ShadowDropped, second.Outcome);
        Assert.Equal(1, queue.Dropped);
        Assert.Equal(1, telemetry.Records.Single(record => record.Outcome == SemanticIntentOutcome.ShadowDropped).ShadowDropped);
    }

    [Fact]
    public async Task ShadowReading_ExtractsAndPlans_ButIsRecordedAsShadow()
    {
        var extractor = new ScriptedExtractor(OwnersEnvelope);
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Shadow }, extractor, out var telemetry, out var queue);
        await coordinator.DecideAsync(Turn(OwnersQuestion), CancellationToken.None);
        Assert.True(queue.Reader.TryRead(out var work));

        var analysis = await coordinator.AnalyzeAsync(work!.Pack, work.Detection, work.Turn, shadow: true, CancellationToken.None);

        Assert.Equal(IntentExtractionPath.Llm, analysis.Path);
        Assert.Equal("contract_selection", analysis.Plan.PrimaryStep!.IntentType);
        Assert.True(Assert.Single(telemetry.Records).Shadow);
    }

    [Fact]
    public async Task Primary_ReadsWithTheModel_AndPlans()
    {
        var extractor = new ScriptedExtractor(OwnersEnvelope);
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, extractor, out var telemetry, out _);

        var decision = await coordinator.DecideAsync(Turn(OwnersQuestion), CancellationToken.None);

        Assert.True(decision.Decides);
        Assert.Equal(IntentExtractionPath.Llm, decision.Analysis!.Path);
        Assert.Single(extractor.Requests);
        Assert.Contains(OwnersQuestion, extractor.Requests[0].UserMessage, StringComparison.Ordinal);
        var record = Assert.Single(telemetry.Records);
        Assert.Equal(1, record.LlmCalls);
        Assert.True(record.SchemaValid);
        Assert.Equal(IntentEntry.Detector, record.Entry);
        Assert.Equal(16, record.QueryHash.Length);
        Assert.DoesNotContain("اهرم", record.QueryHash, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("provider")]
    [InlineData("invalid")]
    [InlineData("timeout")]
    public async Task ModelFailure_FallsBackToTheFixedRules_NeverToTheTable(string failure)
    {
        object step = failure switch
        {
            "provider" => new IntentExtractionException("ProviderError", null),
            "invalid" => "{\"oops\":true}",
            _ => TimeSpan.FromSeconds(10)
        };
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary, TimeoutMilliseconds = 500 },
            new ScriptedExtractor(step), out var telemetry, out _);

        var watch = Stopwatch.StartNew();
        var decision = await coordinator.DecideAsync(Turn(OwnersQuestion), CancellationToken.None);

        Assert.True(watch.ElapsedMilliseconds < 3000);
        Assert.Equal(IntentExtractionPath.Deterministic, decision.Analysis!.Path);
        Assert.NotNull(decision.Analysis.FallbackReason);
        Assert.Equal("contract_selection", decision.Analysis.Plan.PrimaryStep!.IntentType);
        Assert.Equal("اهرم", decision.Analysis.Plan.PrimaryStep.Parameters["underlying"]);
        if (failure == "invalid") Assert.False(telemetry.Records.Single().SchemaValid);
    }

    [Fact]
    public async Task CircuitOpen_SkipsTheModel()
    {
        var options = new SemanticIntentOptions { Mode = SemanticIntentMode.Primary, CircuitFailureThreshold = 2 };
        var extractor = new ScriptedExtractor(new IntentExtractionException("ProviderError", null));
        var coordinator = Coordinator(options, extractor, out _, out _);

        await coordinator.DecideAsync(Turn(OwnersQuestion), CancellationToken.None);
        await coordinator.DecideAsync(Turn(OwnersQuestion), CancellationToken.None);
        var third = await coordinator.DecideAsync(Turn(OwnersQuestion), CancellationToken.None);

        Assert.Equal(2, extractor.Requests.Count);
        Assert.Equal("circuit_open", third.Analysis!.FallbackReason);
    }

    [Fact]
    public async Task Overflow_ReadsAgain_WithWhatWasAlreadyRead_AndMergesInOrder()
    {
        var message = "اختیارهای خرید اهرم را نشان بده و نوسان ضمنی اهرم چقدر است و کدام نمادها اختیار فروش دارند";
        var first = Envelope([Intent("chain_view", parameters: [Field("underlying", text: "اهرم")])], moreIntents: true);
        var second = Envelope(
        [
            Intent("volatility", parameters: [Field("underlying", text: "اهرم")]),
            Intent("underlyings_list", "secondary", [Field("option_side", value: "put")])
        ]);
        var extractor = new ScriptedExtractor(first, second);
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, extractor, out _, out _);

        var decision = await coordinator.DecideAsync(Turn(message), CancellationToken.None);

        Assert.Equal(2, extractor.Requests.Count);
        Assert.Contains("Already read", extractor.Requests[1].UserMessage, StringComparison.Ordinal);
        Assert.Equal(IntentExtractionPath.LlmChunked, decision.Analysis!.Path);
        Assert.Equal(["chain_view", "volatility", "underlyings_list"], decision.Analysis.Plan.Steps.Select(step => step.IntentType));
        Assert.Equal("chain_view", decision.Analysis.Plan.PrimaryStep!.IntentType);
    }

    [Fact]
    public async Task CallBudget_Ends_TheFixedRulesReadTheRest_AndNameIt()
    {
        var options = new SemanticIntentOptions { Mode = SemanticIntentMode.Primary, ModelInputBudgetCharacters = 500, MaxCallsPerTurn = 1 };
        var message = "با سرمایه یک میلیارد تومان کدام اختیار خرید اهرم مناسب است. " +
                      string.Concat(Enumerable.Repeat("توضیح بیشتر دربارهٔ هدف من از این معامله. ", 12)) +
                      "برای ۲۰۰ هزار سهم وبملت پوشش ریسک انجام بده.";
        var extractor = new ScriptedExtractor(OwnersEnvelope);
        var coordinator = Coordinator(options, extractor, out var telemetry, out _);

        var decision = await coordinator.DecideAsync(Turn(message), CancellationToken.None);

        Assert.Single(extractor.Requests);
        Assert.Equal(IntentExtractionPath.Mixed, decision.Analysis!.Path);
        Assert.NotEmpty(decision.Analysis.UnreadParts);
        Assert.Contains(decision.Analysis.Plan.Steps, step => step.IntentType == "hedge");
        Assert.NotEmpty(telemetry.Records.Single().UnreadParts);
    }

    [Fact]
    public async Task TruncatedOutput_ReadsTheChunkInHalves()
    {
        var message = string.Concat(Enumerable.Repeat("اختیار خرید اهرم را با جزئیات نشان بده. ", 8));
        var extractor = new ScriptedExtractor(
            new IntentExtractionException("ModelOutputTruncated", null),
            Envelope([Intent("chain_view", parameters: [Field("underlying", text: "اهرم")])]));
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary }, extractor, out _, out _);

        var decision = await coordinator.DecideAsync(Turn(message), CancellationToken.None);

        Assert.Equal(3, extractor.Requests.Count);
        Assert.True(decision.Analysis!.Chunks >= 2);
        Assert.Equal("chain_view", decision.Analysis.Plan.PrimaryStep!.IntentType);
    }

    [Fact]
    public async Task EmptyModelReading_IsOutOfDomain_TheRouteStaysToday()
    {
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Primary },
            new ScriptedExtractor(Envelope([])), out _, out _);

        var decision = await coordinator.DecideAsync(Turn("اختیار خرید یا خرید سهم؟ کدام بهتر است"), CancellationToken.None);

        Assert.Empty(decision.Analysis!.Plan.Steps);
        Assert.Null(decision.Analysis.Plan.PrimaryStep);
    }

    [Theory]
    [InlineData(0, SemanticIntentOutcome.ShadowQueued)]
    [InlineData(100, SemanticIntentOutcome.Planned)]
    public async Task Canary_DecidesOnlyForTheCohort(int percent, SemanticIntentOutcome expected)
    {
        var coordinator = Coordinator(new SemanticIntentOptions { Mode = SemanticIntentMode.Canary, CanaryPercent = percent },
            new ScriptedExtractor(OwnersEnvelope), out _, out _);

        Assert.Equal(expected, (await coordinator.DecideAsync(Turn(OwnersQuestion), CancellationToken.None)).Outcome);
    }

    [Fact]
    public void Options_DefaultsAreValid_AndModeIsOff()
    {
        var options = new SemanticIntentOptions();
        Assert.True(options.IsValid(out _));
        Assert.Equal(SemanticIntentMode.Off, options.Mode);
        Assert.False(new SemanticIntentOptions { ExecutionLimit = 0 }.IsValid(out _));
    }

    // ── handover entry (3.2) ────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(SemanticIntentMode.Off, false)]
    [InlineData(SemanticIntentMode.Shadow, false)]
    [InlineData(SemanticIntentMode.Canary, true)]
    [InlineData(SemanticIntentMode.Primary, true)]
    public void HandoverEntry_IsModelVisible_OnlyInCanaryAndPrimary(SemanticIntentMode mode, bool visible)
    {
        var registry = new ConversationalCapabilityRegistry(
            OptionsDomainHandover.WithHandover(InitialConversationalCapabilityCatalog.Create(), mode));

        Assert.Equal(visible, registry.GetEnabled().Any(definition => definition.Code == OptionsDomainHandover.Code));
        Assert.All(registry.GetAll().Where(definition => definition.Code != OptionsDomainHandover.Code && definition.Code.StartsWith("option", StringComparison.Ordinal)),
            definition => Assert.True(definition.GateRoutedOnly));
    }

    private static IntentPlan PlanFor(IntentTurnContext turn, string json)
    {
        var pack = new OptionsIntentPack();
        var envelope = IntentEnvelopeReader.TryRead(json, out var error) ?? throw new InvalidOperationException(error);
        var validation = IntentValidator.Validate(pack, envelope, turn);
        return pack.BuildPlan(validation.Reading, turn, 3);
    }

    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
