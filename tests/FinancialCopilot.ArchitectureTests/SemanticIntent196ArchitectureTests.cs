namespace FinancialCopilot.ArchitectureTests;

/// <summary>
/// Feature 196 task 4.5: the Semantic Intent Layer is domain-free (no options or other domain type), the options pack
/// depends on Application contracts only, and the extractor port is owned by Application (the model adapter lives in
/// Infrastructure).
/// </summary>
public sealed class SemanticIntent196ArchitectureTests
{
    private static readonly string[] ForbiddenInGenericLayer =
    [
        "Packs.",
        "OptionAnalytics",
        "OptionComparison",
        "OptionHedge",
        "OptionScreen",
        "OptionScenario",
        "FinancialData.",
        "Domain.Financial",
        "AI.ModelProviders",
        "IAiModelExecutionService",
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "FinancialCopilot.Infrastructure",
        "System.Net.Http"
    ];

    private static readonly string[] ForbiddenInPack =
    [
        "AI.ModelProviders",
        "IAiModelExecutionService",
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "FinancialCopilot.Infrastructure",
        "System.Net.Http",
        "Billing"
    ];

    [Fact]
    public void GenericLayer_KnowsNoDomain()
    {
        var folder = Path.Combine(FindSolutionRoot(), "FinancialCopilot.Application", "AI", "SemanticIntent");
        var files = Directory.EnumerateFiles(folder, "*.cs", SearchOption.TopDirectoryOnly).ToArray();
        Assert.NotEmpty(files);
        Assert.Empty(Failures(files, ForbiddenInGenericLayer));
    }

    [Fact]
    public void OptionsPack_DependsOnApplicationContractsOnly()
    {
        var folder = Path.Combine(FindSolutionRoot(), "FinancialCopilot.Application", "AI", "SemanticIntent", "Packs", "Options");
        var files = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).ToArray();
        Assert.NotEmpty(files);
        Assert.Empty(Failures(files, ForbiddenInPack));
    }

    [Fact]
    public void ExtractorPort_IsOwnedByApplication_AndOnlyInfrastructureCallsTheModel()
    {
        var root = FindSolutionRoot();
        var port = File.ReadAllText(Path.Combine(root, "FinancialCopilot.Application", "AI", "SemanticIntent", "IntentExtraction.cs"));
        Assert.Contains("public interface IIntentExtractor", port, StringComparison.Ordinal);
        var adapter = File.ReadAllText(Path.Combine(root, "FinancialCopilot.Infrastructure", "AI", "SemanticIntent", "LlmIntentExtractor.cs"));
        Assert.Contains(": IIntentExtractor", adapter, StringComparison.Ordinal);
        Assert.Contains("IAiModelExecutionService", adapter, StringComparison.Ordinal);
    }

    private static string[] Failures(IEnumerable<string> files, IEnumerable<string> forbidden) =>
        files.SelectMany(path => forbidden
                .Where(token => File.ReadAllText(path).Contains(token, StringComparison.Ordinal))
                .Select(token => $"{Path.GetFileName(path)} must not depend on {token}."))
            .ToArray();

    private static string FindSolutionRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var solutionRoot = Path.Combine(directory.FullName, "src", "backend");
            if (File.Exists(Path.Combine(solutionRoot, "FinancialCopilot.sln"))) return solutionRoot;
        }

        throw new DirectoryNotFoundException("Could not find src/backend/FinancialCopilot.sln from the test output directory.");
    }
}
