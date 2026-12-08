using System.Diagnostics;
using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;
using FinancialCopilot.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 196 task 4.4: the opt-in live evaluation of the option intent reading. The owner capped it at
/// <see cref="MaxQuestions"/> questions (2026-12-08: model tokens cost money); the 200+ offline corpus makes no model call.
/// The questions are spread over the corpus sections. Prints primary-intent accuracy, firm money errors (G3: must be
/// zero), fallbacks, tokens and latency.
/// Run with <c>SAPIO_LIVE_INTENT_EVAL=1</c> and the model provider configured through environment variables
/// (<c>AiModelProviders__Providers__0__...</c>, as in appsettings).
/// </summary>
public sealed class SemanticIntentLiveEvaluation196Tests(ITestOutputHelper output)
{
    public const int MaxQuestions = 50;

    [SkippableFact]
    public async Task OptionCorpusSample_IntentAccuracyAndMoneySafety()
    {
        Skip.IfNot(Environment.GetEnvironmentVariable("SAPIO_LIVE_INTENT_EVAL") == "1",
            "Set SAPIO_LIVE_INTENT_EVAL=1 and configure a model provider to run the live intent evaluation (50 questions).");
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddFinancialCopilotInfrastructure(configuration);
        await using var provider = services.BuildServiceProvider();
        var options = new SemanticIntentOptions { Mode = SemanticIntentMode.Primary };
        var sink = new Sink();
        var coordinator = new SemanticIntentCoordinator(
            options,
            new IntentDomainPackRegistry([new OptionsIntentPack()]),
            new SemanticIntentCircuit(options, TimeProvider.System),
            new SemanticIntentShadowQueue(options),
            provider.GetRequiredService<IIntentExtractor>(),
            sink);

        var rows = Sample(LoadCorpus());
        Assert.True(rows.Count <= MaxQuestions);
        int asked = 0, primaryHits = 0, moneyErrors = 0, fallbacks = 0;
        long inputTokens = 0, outputTokens = 0;
        var latencies = new List<long>();
        foreach (var row in rows)
        {
            var turn = new IntentTurnContext(row.Question, "f196-eval", Guid.Empty, Guid.Empty, DateOnly.FromDateTime(DateTime.UtcNow),
                row.Active, null, false, false);
            var watch = Stopwatch.StartNew();
            var decision = await coordinator.DecideAsync(turn, CancellationToken.None);
            latencies.Add(watch.ElapsedMilliseconds);
            var analysis = decision.Analysis;
            if (analysis is null)
            {
                output.WriteLine($"NONE {row.Id} {decision.Outcome}: {row.Question}");
                continue;
            }

            asked += row.Primary != "-" ? 1 : 0;
            if (analysis.Path == IntentExtractionPath.Deterministic) fallbacks++;
            inputTokens += analysis.Calls.Sum(call => call.InputTokens ?? 0);
            outputTokens += analysis.Calls.Sum(call => call.OutputTokens ?? 0);
            var reading = analysis.Validation.Reading as OptionsReading;
            var primary = reading?.Intents.FirstOrDefault(intent => intent.Role == IntentRole.Primary) ?? reading?.Intents.FirstOrDefault();
            var hit = row.Primary == "-" || primary?.Type == row.Primary;
            if (row.Primary != "-" && hit) primaryHits++;
            var expected = row.Money == "-" ? [] : row.Money.Split(';').Select(pair => pair.Split('=')).Select(pair => (pair[0], pair[1])).ToHashSet();
            var wrong = (reading?.Intents.SelectMany(intent => intent.Money) ?? []).Where(money => money.IsFirm).Where(money =>
                !expected.Contains((money.Role, money.Percent is not null ? "pct" : money.Amount!.Rial!.Value.ToString("0")))).ToArray();
            moneyErrors += wrong.Length;
            output.WriteLine($"{(hit ? "HIT " : "MISS")} {row.Id} [{row.Section}] {primary?.Type ?? "none"}/{row.Primary} path={analysis.Path}" +
                             $"{(wrong.Length > 0 ? " MONEY-ERROR " + string.Join(',', wrong.Select(money => money.Role + "=" + money.Text)) : "")} {watch.ElapsedMilliseconds} ms");
        }

        latencies.Sort();
        output.WriteLine($"questions: {rows.Count} (cap {MaxQuestions})");
        output.WriteLine($"primary intent: {primaryHits}/{asked}");
        output.WriteLine($"firm money errors (G3, must be 0): {moneyErrors}");
        output.WriteLine($"fallbacks: {fallbacks}");
        output.WriteLine($"tokens: input {inputTokens}, output {outputTokens}");
        output.WriteLine($"latency p50 {Percentile(latencies, 0.5)} ms, p95 {Percentile(latencies, 0.95)} ms");
        Assert.Equal(0, moneyErrors);
    }

    private static long Percentile(List<long> sorted, double p) =>
        sorted.Count == 0 ? 0 : sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(p * sorted.Count) - 1)];

    private sealed record Row(string Id, string Section, string? Active, string Question, string Primary, string Money);

    /// <summary>At most <see cref="MaxQuestions"/> in-domain rows, round-robin over the sections so each is represented.</summary>
    private static IReadOnlyList<Row> Sample(IReadOnlyList<Row> rows)
    {
        var queues = rows.GroupBy(row => row.Section).Select(group => new Queue<Row>(group)).ToList();
        var sample = new List<Row>();
        while (sample.Count < MaxQuestions && queues.Any(queue => queue.Count > 0))
            foreach (var queue in queues.Where(queue => queue.Count > 0))
            {
                if (sample.Count == MaxQuestions) break;
                sample.Add(queue.Dequeue());
            }

        return sample;
    }

    private static IReadOnlyList<Row> LoadCorpus()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "tests", "FinancialCopilot.UnitTests", "Fixtures", "Feature196", "option-intent-corpus.tsv")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return File.ReadAllLines(Path.Combine(directory!.FullName, "tests", "FinancialCopilot.UnitTests", "Fixtures", "Feature196", "option-intent-corpus.tsv"))
            .Skip(1)
            .Where(line => line.Length > 0)
            .Select(line => line.Split('\t'))
            .Where(cells => cells[4] == "1")
            .Select(cells => new Row(cells[0], cells[1], cells[2] == "-" ? null : cells[2], cells[3], cells[6], cells[7]))
            .ToArray();
    }

    private sealed class Sink : ISemanticIntentTelemetrySink
    {
        public void Record(SemanticIntentTelemetry telemetry)
        {
        }
    }
}
