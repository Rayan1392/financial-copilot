namespace FinancialCopilot.ArchitectureTests;

/// <summary>
/// Feature 181: the shareholder rules are pure Domain code; the Application reaches TSETMC, the catalog and the database
/// only through its own ports and plain settings; the TSETMC JSON shape stays in the adapter; and the controller and the
/// worker only translate and log.
/// </summary>
public sealed class MajorShareholders181ArchitectureTests
{
    private const string DomainFolder = "FinancialCopilot.Domain/Financial/Shareholders";
    private const string ApplicationFolder = "FinancialCopilot.Application/FinancialData/Shareholders";

    [Fact]
    public void Domain_UsesNothingOutsideItself_NoClockAndNoIo()
    {
        string[] allowed =
        [
            "using System.Globalization;",
            "using System.Security.Cryptography;",
            "using System.Text;",
            "using FinancialCopilot.Domain.Financial.Services;",
            // Feature 207: the close comes from the one owner of the Tehran trading hours (pure, no clock).
            "using FinancialCopilot.Domain.Financial.MarketCalendar;"
        ];
        var failures = Files(DomainFolder).SelectMany(path =>
        {
            var source = File.ReadAllText(path);
            var tokens = new[] { "UtcNow", "DateTime.Now", "TimeProvider", "Random", "Task<", "async ", "System.IO", "System.Net", "HttpClient", "Json" }
                .Where(token => source.Contains(token, StringComparison.Ordinal));
            return Usings(source).Except(allowed).Concat(tokens).Select(item => $"{Path.GetFileName(path)}: {item}");
        });

        Assert.Empty(failures);
    }

    [Fact]
    public void Application_UsesItsDomainOnly_AndNoDatabaseHttpOrConfigurationType()
    {
        // Feature 182 adds the chat answer under Answers/: it also reads the stored prices through the Application's own
        // price port, so inner Application and Domain namespaces are allowed; storage, HTTP and configuration stay out.
        string[] allowed = ["using System.Globalization;", "using System.Text;"];
        string[] allowedPrefixes = ["using FinancialCopilot.Domain.", "using FinancialCopilot.Application."];
        string[] forbidden = ["DbContext", "EntityFrameworkCore", "Npgsql", "HttpClient", "IOptions<", "Json", "Infrastructure"];
        var failures = Files(ApplicationFolder).SelectMany(path =>
        {
            var source = File.ReadAllText(path);
            return Usings(source).Except(allowed)
                .Where(line => !allowedPrefixes.Any(prefix => line.StartsWith(prefix, StringComparison.Ordinal)))
                .Concat(forbidden.Where(token => source.Contains(token, StringComparison.Ordinal)))
                .Select(item => $"{Path.GetFileName(path)}: {item}");
        });

        Assert.Empty(failures);
    }

    [Fact]
    public void TheProviderJson_IsReadOnlyInTheAdapter()
    {
        var withJsonNames = Directory.EnumerateFiles(Root(), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                           !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => File.ReadAllText(path).Contains("shareShareholder", StringComparison.Ordinal))
            .Select(path => Path.GetFileName(path)!)
            .ToArray();

        Assert.Equal(["TsetmcShareholderCdnClient.cs"], withJsonNames);
    }

    [Fact]
    public void ControllerAndWorker_HoldNoStorageOrProviderDetail()
    {
        var controller = File.ReadAllText(Path.Combine(Root(), "FinancialCopilot.API", "Controllers", "AdminShareholdersController.cs"));
        var worker = File.ReadAllText(Path.Combine(Root(), "FinancialCopilot.Worker", "MajorShareholdersSyncWorker.cs"));

        foreach (var source in new[] { controller, worker })
        {
            Assert.DoesNotContain("DbContext", source, StringComparison.Ordinal);
            Assert.DoesNotContain("Infrastructure", source, StringComparison.Ordinal);
            Assert.DoesNotContain("HttpClient", source, StringComparison.Ordinal);
            Assert.DoesNotContain("ShareholdingStorageRule", source, StringComparison.Ordinal);
        }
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
