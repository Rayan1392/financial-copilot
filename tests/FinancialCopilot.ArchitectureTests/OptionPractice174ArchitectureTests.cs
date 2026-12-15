namespace FinancialCopilot.ArchitectureTests;

/// <summary>
/// Feature 174: the practice Domain is pure and knows no other context except the option figures its settlement reuses,
/// so no formula exists twice; its Application knows the market only through
/// its own ports (the fee rates are the one setting it shares); only its Infrastructure maps the market's rows.
/// </summary>
public sealed class OptionPractice174ArchitectureTests
{
    [Fact]
    public void Domain_HasNoUsingExceptTheOptionFigures_NoClockAndNoIo()
    {
        string[] figures =
        [
            "PracticeSettlement.cs: using FinancialCopilot.Domain.Financial.Options.Analytics;",
            "PracticeSettlement.cs: using FinancialCopilot.Domain.Financial.Options.Pricing;",
            // Feature 207: the session hours come from the one owner of the Tehran trading hours (pure, no clock).
            "PracticeCalendar.cs: using FinancialCopilot.Domain.Financial.MarketCalendar;"
        ];
        var failures = Files("FinancialCopilot.Domain").SelectMany(path =>
        {
            var source = File.ReadAllText(path);
            var usings = source.Split('\n').Where(line => line.TrimStart().StartsWith("using ", StringComparison.Ordinal))
                .Select(line => $"{Path.GetFileName(path)}: {line.Trim()}");
            var tokens = new[] { "UtcNow", "DateTime.Now", "TimeProvider", "Random", "Task<", "async ", "System.IO", "System.Net", "HttpClient" }
                .Where(token => source.Contains(token, StringComparison.Ordinal))
                .Select(token => $"{Path.GetFileName(path)}: {token}");
            return usings.Concat(tokens);
        });
        Assert.Empty(failures.Except(figures));
    }

    [Fact]
    public void Application_UsesOnlyItsDomainAndTheFeeRates()
    {
        string[] allowed =
        [
            "using System.Diagnostics;",
            "using System.Globalization;",
            "using FinancialCopilot.Domain.Financial.Services;",
            "using FinancialCopilot.Domain.OptionPractice;",
            "using FinancialCopilot.Application.FinancialData.Options;"
        ];
        var failures = Files("FinancialCopilot.Application").SelectMany(path =>
        {
            var source = File.ReadAllText(path);
            var usings = source.Split('\n').Select(line => line.Trim())
                .Where(line => line.StartsWith("using ", StringComparison.Ordinal) && !line.StartsWith("using var ", StringComparison.Ordinal))
                .Except(allowed);
            // Market types of other features may not become part of the practice's model.
            var types = new[] { "OptionMarketSnapshot", "OptionDailySnapshot", "IOptionMarketSnapshotReader", "OptionContractAnalysis" }
                .Where(type => source.Contains(type, StringComparison.Ordinal));
            return usings.Concat(types).Select(item => $"{Path.GetFileName(path)}: {item}");
        });
        Assert.Empty(failures);
    }

    [Fact]
    public void NoPartOfTheFeature_ReferencesAnAiOrProviderPackage()
    {
        string[] forbidden = ["OpenAI", "Anthropic", "Microsoft.Agents", "ModelProviders", "HttpClient", "ITsetmc", "Billing"];
        var failures = new[] { "FinancialCopilot.Domain", "FinancialCopilot.Application", "FinancialCopilot.Infrastructure" }
            .SelectMany(Files)
            .SelectMany(path => forbidden
                .Where(token => File.ReadAllText(path).Contains(token, StringComparison.Ordinal))
                .Select(token => $"{Path.GetFileName(path)}: {token}"));
        Assert.Empty(failures);
    }

    [Fact]
    public void PracticeTables_HaveNoKeyToAnotherContext()
    {
        var context = File.ReadAllText(Path.Combine(
            Root(), "FinancialCopilot.Infrastructure", "OptionPractice", "Persistence", "OptionPracticeDbContext.cs"));
        Assert.DoesNotContain("Financial.Ingestion", context, StringComparison.Ordinal);
        Assert.DoesNotContain("HasOne<TradingInstrumentRow>", context, StringComparison.Ordinal);
    }

    private static string[] Files(string project)
    {
        var files = Directory.EnumerateFiles(Path.Combine(Root(), project, "OptionPractice"), "*.cs", SearchOption.AllDirectories).ToArray();
        Assert.NotEmpty(files);
        return files;
    }

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var backend = Path.Combine(directory.FullName, "src", "backend");
            if (File.Exists(Path.Combine(backend, "FinancialCopilot.sln"))) return backend;
            directory = directory.Parent;
        }

        throw new InvalidOperationException("The solution folder was not found.");
    }
}
