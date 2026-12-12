namespace FinancialCopilot.ArchitectureTests;

/// <summary>
/// Feature 204 (AC-10): the Market Filter Expression language and the Data Tools use cases are plain policy. They
/// reference no web, persistence or MCP detail; only the MCP host project references the MCP SDK.
/// </summary>
public sealed class DataTools204ArchitectureTests
{
    private static readonly string[] ForbiddenInPolicy =
    [
        "Microsoft.AspNetCore",
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "ModelContextProtocol",
        "FinancialCopilot.Infrastructure",
        "System.Net.Http"
    ];

    [Theory]
    [InlineData("FinancialCopilot.Domain", "Financial", "MarketFilters")]
    [InlineData("FinancialCopilot.Application", "DataTools")]
    public void DataToolsPolicy_HasNoDeliveryOrPersistenceDependency(params string[] relative)
    {
        var folder = Path.Combine([FindSolutionRoot(), .. relative]);
        var files = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).ToArray();
        Assert.NotEmpty(files);

        var failures = files
            .SelectMany(path => ForbiddenInPolicy
                .Where(token => File.ReadAllText(path).Contains(token, StringComparison.Ordinal))
                .Select(token => $"{Path.GetFileName(path)} must not depend on {token}."))
            .ToArray();

        Assert.Empty(failures);
    }

    [Fact]
    public void OnlyTheMcpHost_ReferencesTheMcpSdk()
    {
        var root = FindSolutionRoot();
        var offenders = Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !Path.GetFileName(path).Equals("FinancialCopilot.McpServer.csproj", StringComparison.Ordinal))
            .Where(path => File.ReadAllText(path).Contains("ModelContextProtocol", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToArray();

        Assert.Empty(offenders);
        Assert.Contains("ModelContextProtocol.AspNetCore",
            File.ReadAllText(Path.Combine(root, "FinancialCopilot.McpServer", "FinancialCopilot.McpServer.csproj")), StringComparison.Ordinal);
    }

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
