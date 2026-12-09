using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.FinancialData.Options.Selection;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using FinancialCopilot.Domain.Financial.Options.Selection;

namespace FinancialCopilot.UnitTests.OptionSelection;

/// <summary>
/// Feature 196 group 7: the selection spec in the task state, the payload (§9.1), credits (§10) and the Persian text
/// (§9.2, OQ-193 neutrality: no imperative, no guarantee, «مناسب‌تر برای هدف شما» only with its criteria).
/// </summary>
public sealed partial class OptionSelection196UseCaseTests
{
    private static readonly string[] BannedWords = ["بهترین", "فرصت", "حتما", "حتماً", "قطعا", "قطعاً", "بخرید", "بفروشید", "تضمینی", "سود قطعی"];

    [Fact]
    public void Spec_round_trips_through_the_slot()
    {
        var spec = new OptionSelectionSpec(OptionRight.Put, [9, 10], SelectionGoal.AcquireUnderlying, true, 10_000_000_000m, 2_000_000_000m,
            500_000_000m, -0.1m, 9_500m, RiskLevel.Medium, 200_000, [new OptionSelectionNotRunStep("hedge", "execution_limit")]);

        var parsed = OptionSelectionSpec.Parse("kind=selection;qty=1;" + spec.SlotParts);

        Assert.Equal(spec.SlotParts, parsed.SlotParts);
        Assert.Equal(OptionRight.Put, parsed.Right);
        Assert.Equal(-0.1m, parsed.ExpectedMove);
        Assert.Equal("hedge", Assert.Single(parsed.NotRun!).Intent);
    }

    [Fact]
    public void Spec_ignores_non_positive_money_and_foreign_codes()
    {
        var parsed = OptionSelectionSpec.Parse("scap=-5;salc=0;sml=abc;snr=a b:c|ok:fine;sem=13|9");

        Assert.Null(parsed.CapitalRial);
        Assert.Null(parsed.AllocationRial);
        Assert.Null(parsed.MaxLossRial);
        Assert.Equal([9], parsed.ExpiryMonths);
        Assert.Equal("ok", Assert.Single(parsed.NotRun!).Intent);
    }

    [Fact]
    public async Task Payload_marks_shown_rows_and_keeps_every_contract()
    {
        var analysis = await AnalysisAsync(Query(OptionRight.Call, allocation: 300_000_000m));

        Assert.Equal(4, analysis.Rows.Count);
        Assert.Contains(analysis.Rows, row => row.Shown);
        Assert.All(analysis.Rows.Where(row => !row.Shown), row => Assert.Empty(row.Grid));
        Assert.All(analysis.Rows.Where(row => row.Shown), row => Assert.NotEmpty(row.Grid));
        Assert.All(analysis.Rows, row => Assert.True(row.AbsoluteDelta is null or >= 0));
        Assert.True(analysis.HasComparedContracts);
        Assert.Equal(Now.AddDays(30), analysis.SnapshotExpiresAt);
    }

    [Fact]
    public async Task A_selection_answer_with_contracts_costs_three_credits()
    {
        var analysis = await AnalysisAsync(Query(OptionRight.Call));
        var payload = new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Selection, Selection: analysis);

        Assert.True(payload.HasFigures());
        var status = OptionAnalyticsBillingPolicy.AnsweredStatus(OptionAnalyticsKind.Selection);
        Assert.Equal(3m, OptionAnalyticsBillingPolicy.FixedCredits(status));
        Assert.False(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Selection, Selection: analysis with { Rows = [] }).HasFigures());
    }

    [Fact]
    public async Task Capital_only_shows_hypothetical_rows_and_asks_for_the_allocation()
    {
        var text = OptionSelectionTextComposer.Compose(await AnalysisAsync(Query(OptionRight.Call, capital: 1_000_000_000m)));

        Assert.Contains(OptionSelectionTextComposer.HypotheticalTitle, text);
        Assert.Contains("کل سرمایه، فقط برای مقایسه", text);
        Assert.Contains(OptionSelectionTextComposer.AllocationQuestion, text);
        Assert.Contains(OptionSelectionTextComposer.NeutralityLine, text);
        Assert.DoesNotContain("مناسب‌تر برای هدف شما", text);
    }

    [Fact]
    public async Task The_fit_line_needs_a_stated_goal_and_carries_its_criteria()
    {
        var query = Query(OptionRight.Call, allocation: 300_000_000m) with { GoalStated = true, ExpectedMove = 0.15m };
        var analysis = await AnalysisAsync(query);
        var text = OptionSelectionTextComposer.Compose(analysis);

        Assert.NotNull(analysis.Fit.Symbol);
        Assert.Contains("مناسب‌تر برای هدف شما: " + analysis.Fit.Symbol, text);
        Assert.Contains("معیارها:", text);
        Assert.Contains("بیشترین بازده در سناریوی شما", text);
    }

    [Fact]
    public async Task A_move_beyond_three_sigma_is_answered_and_marked_unusual()
    {
        var usual = await AnalysisAsync(Query(OptionRight.Call, allocation: 300_000_000m) with { ExpectedMove = 0.05m });
        Assert.DoesNotContain(OptionSelectionTextComposer.UnusualMove, OptionSelectionTextComposer.Compose(usual));

        var far = await AnalysisAsync(Query(OptionRight.Call, allocation: 300_000_000m) with { ExpectedMove = 2.00m });
        Assert.Contains(far.Expiries, expiry => expiry.StatedMoveUnusual && expiry.StatedMoveInSigmas > 3m);
        Assert.Contains(OptionSelectionTextComposer.UnusualMove, OptionSelectionTextComposer.Compose(far));
    }

    [Fact]
    public async Task Acquisition_with_confirmed_terms_shows_the_risk_after_exercise_apart_from_the_option_max_loss()
    {
        // Test-only terms: the real values wait for the owner's confirmation (task 5.4 / G6).
        var options = new OptionSelectionOptions
        {
            SettlementTerms =
            [
                new SettlementTermsSetting
                {
                    Version = "test", EffectiveFrom = new DateOnly(2020, 1, 1), ExerciseFeeRate = 0.0005m, TransferTaxRate = 0.005m,
                    PhysicalSettlementAvailable = true, Source = "unit test", OwnerConfirmed = true
                }
            ]
        };
        var query = Query(OptionRight.Call, allocation: 500_000_000m) with
        {
            Goal = SelectionGoal.AcquireUnderlying, GoalStated = true, ExpectedMove = 0.10m
        };
        var analysis = await AnalysisAsync(query, options);
        var text = OptionSelectionTextComposer.Compose(analysis);

        var row = Assert.Single(analysis.Rows.Where(r => r.Shown && r.Sizing is { Contracts: > 0 }).Take(1));
        var after = Assert.IsType<OptionSelectionAfterExerciseView>(row.AfterExercise);
        Assert.Equal(row.Sizing!.PremiumCost, row.Sizing.OptionMaxLoss);
        Assert.Equal(row.Sizing.PremiumCost + row.Sizing.ExerciseCash, after.MaximumLoss);
        Assert.Contains("(حداکثر زیان خود اختیار)", text);
        Assert.Contains(OptionSelectionTextComposer.AfterExerciseTitle, text);
        Assert.Contains("در سناریوی شما", text);

        var trade = await AnalysisAsync(Query(OptionRight.Call, allocation: 300_000_000m), options);
        Assert.All(trade.Rows, r => Assert.Null(r.AfterExercise));
        Assert.DoesNotContain(OptionSelectionTextComposer.AfterExerciseTitle, OptionSelectionTextComposer.Compose(trade));
    }

    [Fact]
    public async Task Acquisition_without_confirmed_terms_names_them_and_the_exercise_request()
    {
        var query = Query(OptionRight.Call, allocation: 500_000_000m) with { Goal = SelectionGoal.AcquireUnderlying, GoalStated = true };
        var text = OptionSelectionTextComposer.Compose(await AnalysisAsync(query, NoConfirmedTerms));

        Assert.Contains("برآورد خرید سهم از راه اعمال قابل اجرا نیست", text);
        Assert.Contains("نرخ کارمزد اعمال", text);
        Assert.Contains(OptionSelectionTextComposer.ExerciseNote, text);
        Assert.Contains(OptionSelectionTextComposer.NoSizingAcquisition, text);
        Assert.DoesNotContain(OptionSelectionTextComposer.NoSizingBudget, text);
    }

    [Theory]
    [InlineData(null, null, null, false)]
    [InlineData(1_000_000_000d, null, null, false)]
    [InlineData(null, 300_000_000d, 0.15d, true)]
    [InlineData(null, 50_000d, -0.2d, true)]
    public async Task The_text_has_no_imperative_or_guarantee_wording(double? capital, double? allocation, double? move, bool goal)
    {
        var query = Query(OptionRight.Call, capital: (decimal?)capital, allocation: (decimal?)allocation) with
        {
            ExpectedMove = (decimal?)move,
            GoalStated = goal
        };
        var text = OptionSelectionTextComposer.Compose(await AnalysisAsync(query));

        Assert.All(BannedWords, word => Assert.DoesNotContain(word, text));
        // «پیشنهاد» only inside the fixed hypothetical heading («فرضی؛ پیشنهاد تخصیص نیست», design §8.6).
        Assert.DoesNotContain("پیشنهاد", text.Replace(OptionSelectionTextComposer.HypotheticalTitle, string.Empty));
        Assert.Contains(OptionSelectionTextComposer.NeutralityLine, text);
    }

    [Fact]
    public async Task The_answer_announces_the_parts_that_did_not_run()
    {
        var analysis = OptionSelectionPayloadMapper.Map(
            (await UseCase(new MemoryStore()).ExecuteAsync(Query(OptionRight.Call), CancellationToken.None)).Run!,
            Query(OptionRight.Call), Now.AddDays(30), 2,
            [new OptionSelectionNotRunView("hedge", "execution_limit", new Dictionary<string, string>())]);

        Assert.Contains("بخش اجرا‌نشده: hedge — بیش از سقف اجرا در یک پرسش", OptionSelectionTextComposer.Compose(analysis));
    }

    [Fact]
    public void Unavailable_lists_the_listed_expiries()
    {
        var text = OptionSelectionTextComposer.Unavailable(new OptionSelectionUnavailable("اخابر", OptionSelectionFailure.NoExpiryInHorizon, [Near, Far]));

        Assert.Contains("سررسیدهای فهرست‌شده", text);
    }

    /// <summary>
    /// The web card's fixtures (src/frontend/src/components/app/__tests__/fixtures/option-selection-*.json) are this
    /// test's payloads, written when SELECTION_FIXTURES_OUT names a folder, so the card reads the server's contract.
    /// </summary>
    [Fact]
    public async Task Writes_the_web_card_fixtures_when_asked()
    {
        var sized = await AnalysisAsync(Query(OptionRight.Call, allocation: 300_000_000m) with { GoalStated = true, ExpectedMove = 0.15m });
        var capital = await AnalysisAsync(Query(OptionRight.Call, capital: 1_000_000_000m));
        var acquire = await AnalysisAsync(Query(OptionRight.Call, allocation: 500_000_000m) with { Goal = SelectionGoal.AcquireUnderlying, GoalStated = true });
        Assert.True(sized.HasComparedContracts && capital.HasComparedContracts && acquire.HasComparedContracts);

        if (Environment.GetEnvironmentVariable("SELECTION_FIXTURES_OUT") is not { Length: > 0 } folder) return;
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) { WriteIndented = true };
        options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase));
        foreach (var (name, analysis) in new[] { ("sized", sized), ("capital", capital), ("acquire", acquire) })
            await File.WriteAllTextAsync(Path.Combine(folder, $"option-selection-{name}.json"), System.Text.Json.JsonSerializer.Serialize(analysis, options));
    }

    private static async Task<OptionSelectionAnalysis> AnalysisAsync(OptionSelectionQuery query, OptionSelectionOptions? options = null)
    {
        var run = (await UseCase(new MemoryStore(), options: options).ExecuteAsync(query, CancellationToken.None)).Run!;
        return OptionSelectionPayloadMapper.Map(run, query, run.SnapshotExpiresAt, 2);
    }
}
