using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;
using Xunit.Abstractions;
using static FinancialCopilot.UnitTests.SemanticIntent.SemanticIntentTestKit;

namespace FinancialCopilot.UnitTests.SemanticIntent;

/// <summary>
/// Feature 196 task 4.1: the offline corpus (<c>Fixtures/Feature196/option-intent-corpus.tsv</c>, 200+ questions). No
/// model is called: the detector and the fixed-rule fallback (the path used when the model is off, slow or broken) are
/// measured against it. Gate B addition G3 is absolute: the fallback never states a wrong amount, unit or role as firm.
/// Rows marked <c>known</c> are counted, not asserted, and the counts may not grow.
/// </summary>
public sealed class OptionIntentCorpus196Tests(ITestOutputHelper output)
{
    private const int MaxDetectorMisses = 4;
    private const int MaxFallbackMisses = 28;

    private static readonly OptionsIntentPack Pack = new();

    public sealed record CorpusRow(
        string Id, string Section, string? Active, string Question, bool InDomain, string Complex, string Primary,
        string Money, string Shares, string Months, string Known);

    private static readonly Lazy<IReadOnlyList<CorpusRow>> Rows = new(Load);

    private static IReadOnlyList<CorpusRow> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Feature196", "option-intent-corpus.tsv");
        return File.ReadAllLines(path)
            .Skip(1)
            .Where(line => line.Length > 0)
            .Select(line => line.Split('\t'))
            .Select(cells => new CorpusRow(cells[0], cells[1], cells[2] == "-" ? null : cells[2], cells[3], cells[4] == "1",
                cells[5], cells[6], cells[7], cells[8], cells[9], cells[10]))
            .ToArray();
    }

    private static OptionsReading? Fallback(CorpusRow row, IntentTurnContext turn)
    {
        var envelope = Pack.ExtractDeterministic(row.Question, turn);
        return IntentValidator.Validate(Pack, envelope, turn).Reading as OptionsReading;
    }

    [Fact]
    public void Corpus_HasAtLeast200Questions_AndUniqueIds()
    {
        Assert.True(Rows.Value.Count >= 200, $"corpus has {Rows.Value.Count} rows");
        Assert.Equal(Rows.Value.Count, Rows.Value.Select(row => row.Id).Distinct().Count());
    }

    [Fact]
    public void Detector_MatchesTheCorpus_OutsideKnownMisses()
    {
        var errors = new List<string>();
        var knownMisses = 0;
        foreach (var row in Rows.Value)
        {
            var detection = Pack.Detect(Turn(row.Question, row.Active));
            var complexOk = !row.InDomain || row.Complex == "-" || detection.Complex == (row.Complex == "1");
            if (detection.InDomain == row.InDomain && complexOk)
                continue;
            if (row.Known == "detector_miss")
            {
                knownMisses++;
                continue;
            }

            errors.Add($"{row.Id} [{row.Section}] in={detection.InDomain}/{row.InDomain} complex={detection.Complex}/{row.Complex}: {row.Question}");
        }

        output.WriteLine($"detector known misses: {knownMisses}");
        errors.ForEach(output.WriteLine);
        Assert.Empty(errors);
        Assert.True(knownMisses <= MaxDetectorMisses);
    }

    /// <summary>G3: zero accepted errors. Every firm money value the fallback reads must be in the row's answer.</summary>
    [Fact]
    public void Fallback_NeverStatesAWrongAmountUnitOrRoleAsFirm()
    {
        var errors = new List<string>();
        foreach (var row in Rows.Value.Where(row => row.InDomain))
        {
            var reading = Fallback(row, Turn(row.Question, row.Active));
            if (reading is null)
                continue;
            var expected = ExpectedMoney(row.Money);
            foreach (var money in reading.Intents.SelectMany(intent => intent.Money).Where(money => money.IsFirm))
            {
                var ok = money.Percent is not null
                    ? expected.Contains((money.Role, "pct"))
                    : expected.Contains((money.Role, money.Amount!.Rial!.Value.ToString("0")));
                if (!ok)
                    errors.Add($"{row.Id}: firm {money.Role}={money.Amount?.Rial?.ToString("0") ?? "pct"} not in '{row.Money}': {row.Question}");
            }
        }

        errors.ForEach(output.WriteLine);
        Assert.Empty(errors);
    }

    /// <summary>Amounts with no unit, or with no clear role, are never firm (G3).</summary>
    [Fact]
    public void Fallback_KeepsUnresolvedMoneyUnresolved()
    {
        var rows = Rows.Value.Where(row => row.Money.Contains("unresolved", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(rows);
        foreach (var row in rows)
        {
            var reading = Fallback(row, Turn(row.Question, row.Active));
            Assert.DoesNotContain(reading?.Intents.SelectMany(intent => intent.Money) ?? [],
                money => money.IsFirm && money.Percent is null &&
                         !ExpectedMoney(row.Money).Contains((money.Role, money.Amount!.Rial!.Value.ToString("0"))));
        }
    }

    /// <summary>Primary intent, money, shares and months of rows the fallback is expected to read in full.</summary>
    [Fact]
    public void Fallback_ReadsTheRowsItIsExpectedToRead()
    {
        var errors = new List<string>();
        var knownMisses = 0;
        foreach (var row in Rows.Value.Where(row => row.InDomain))
        {
            if (row.Known == "fallback_miss")
            {
                knownMisses++;
                continue;
            }

            var reading = Fallback(row, Turn(row.Question, row.Active));
            var primary = reading?.Intents.FirstOrDefault(intent => intent.Role == IntentRole.Primary) ?? reading?.Intents.FirstOrDefault();
            var problems = new List<string>();
            if (row.Primary != "-" && primary?.Type != row.Primary)
                problems.Add($"primary {primary?.Type ?? "none"}≠{row.Primary}");
            if (row.Shares != "-" && primary?.SharesHeld?.ToString() != row.Shares)
                problems.Add($"shares {primary?.SharesHeld}≠{row.Shares}");
            if (row.Months != "-" && !(primary?.ExpiryMonths ?? []).Select(month => month.ToString()).Contains(row.Months))
                problems.Add($"months [{string.Join(',', primary?.ExpiryMonths ?? [])}]∌{row.Months}");
            foreach (var (role, value) in ExpectedMoney(row.Money).Where(pair => pair.Role != "unresolved" && pair.Value != "-"))
            {
                var money = primary?.MoneyOf(role);
                var actual = money is null ? "none"
                    : money.Percent is not null ? "pct"
                    : money.Amount?.Rial?.ToString("0") ?? "no-unit";
                if (actual != value || money?.IsFirm != true)
                    problems.Add($"{role} {actual}≠{value}");
            }

            if (problems.Count > 0)
                errors.Add($"{row.Id} [{row.Section}] {string.Join("; ", problems)}: {row.Question}");
        }

        output.WriteLine($"fallback known misses: {knownMisses}");
        errors.ForEach(output.WriteLine);
        Assert.Empty(errors);
        Assert.True(knownMisses <= MaxFallbackMisses);
    }

    private static HashSet<(string Role, string Value)> ExpectedMoney(string money) =>
        money == "-"
            ? []
            : money.Split(';').Select(pair => pair.Split('=')).Select(pair => (pair[0], pair[1])).ToHashSet();
}
