namespace FinancialCopilot.ArchitectureTests;

/// <summary>
/// Feature 175: the alert rules are pure Domain code; the Application reaches reports, credits and users only
/// through its own ports; billing and row types stay in Infrastructure; and the shared notification dispatcher
/// knows nothing of this feature.
/// </summary>
public sealed class MonthlyActivityAlerts175ArchitectureTests
{
    private const string DomainFolder = "FinancialCopilot.Domain/Financial/MonthlyActivityAlerts";
    private const string ApplicationFolder = "FinancialCopilot.Application/FinancialData/MonthlyActivityAlerts";

    [Fact]
    public void Domain_UsesNothingOutsideItself_NoClockAndNoIo()
    {
        var failures = Files(DomainFolder).SelectMany(path =>
        {
            var source = File.ReadAllText(path);
            var usings = Usings(source).Except(["using System.Text;"]);
            var tokens = new[] { "UtcNow", "DateTime.Now", "TimeProvider", "Random", "Task<", "async ", "System.IO", "System.Net", "HttpClient" }
                .Where(token => source.Contains(token, StringComparison.Ordinal));
            return usings.Concat(tokens).Select(item => $"{Path.GetFileName(path)}: {item}");
        });

        Assert.Empty(failures);
    }

    [Fact]
    public void Application_UsesItsDomainAndTheNotificationPort_AndNoRowBillingOrDatabaseType()
    {
        string[] allowed =
        [
            "using System.Globalization;",
            "using System.Text;",
            "using System.Text.Json;",
            "using FinancialCopilot.Application.Notifications;",
            "using FinancialCopilot.Domain.Financial.Insights;",
            "using FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;"
        ];
        string[] forbidden = ["Billing", "DbContext", "EntityFrameworkCore", "Row>", "Npgsql", "HttpClient", "IOptions<"];
        var failures = Files(ApplicationFolder).SelectMany(path =>
        {
            var source = File.ReadAllText(path);
            return Usings(source).Except(allowed)
                .Concat(forbidden.Where(token => source.Contains(token, StringComparison.Ordinal)))
                .Select(item => $"{Path.GetFileName(path)}: {item}");
        });

        Assert.Empty(failures);
    }

    [Fact]
    public void TheSharedDispatcher_DoesNotKnowThisFeature()
    {
        var dispatcher = File.ReadAllText(Path.Combine(Root(), "FinancialCopilot.Infrastructure", "Notifications", "NotificationDispatcher.cs"));

        Assert.DoesNotContain("MonthlyActivity", dispatcher, StringComparison.Ordinal);
        Assert.Contains("INotificationTextRenderer", dispatcher, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePriceOfAMessage_HasOneOwner()
    {
        // The tiers are numbers in the Domain policy only; billing derives its three operation prices from them.
        var gateway = File.ReadAllText(Path.Combine(
            Root(), "FinancialCopilot.Infrastructure", "Financial", "MonthlyActivityAlerts", "MonthlyActivityAlertAdapters.cs"));
        var pricing = File.ReadAllText(Path.Combine(Root(), "FinancialCopilot.Infrastructure", "Billing", "DefaultPricingPolicy.cs"));

        Assert.Contains("AlertPriceTierPolicy.SmallListCredits", gateway, StringComparison.Ordinal);
        Assert.Contains("AlertPriceTierPolicy.MediumListCredits", gateway, StringComparison.Ordinal);
        Assert.Contains("AlertPriceTierPolicy.WideCredits", gateway, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Alert.MonthlyActivity", pricing, StringComparison.Ordinal);
        Assert.Contains("BillingAlertCreditGateway.OperationCredits", pricing, StringComparison.Ordinal);
    }

    private static IEnumerable<string> Usings(string source) =>
        source.Split('\n').Select(line => line.Trim())
            .Where(line => line.StartsWith("using ", StringComparison.Ordinal)
                           && !line.StartsWith("using var ", StringComparison.Ordinal)
                           && !line.StartsWith("using (", StringComparison.Ordinal));

    private static string[] Files(string folder)
    {
        var files = Directory.EnumerateFiles(
            Path.Combine(Root(), folder.Replace('/', Path.DirectorySeparatorChar)), "*.cs", SearchOption.AllDirectories).ToArray();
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
