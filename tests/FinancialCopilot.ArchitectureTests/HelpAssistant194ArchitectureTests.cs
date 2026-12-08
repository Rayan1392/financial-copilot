namespace FinancialCopilot.ArchitectureTests;

/// <summary>
/// Feature 194 (AC-3): the help assistant is independent of the analysis chat. Its policy references no orchestration,
/// routing, capability, tool-calling, billing or chat provider-registry type, and no delivery or persistence detail.
/// </summary>
public sealed class HelpAssistant194ArchitectureTests
{
    private static readonly string[] ForbiddenInHelpAssistant =
    [
        "AI.Orchestration",
        "OrchestrationV2",
        "Capability",
        "IAiModelExecutionService",
        "AI.ModelProviders",
        "Billing",
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "FinancialCopilot.Infrastructure",
        "System.Net.Http",
        "Microsoft.Agents"
    ];

    [Theory]
    [InlineData("FinancialCopilot.Application", "AI", "HelpAssistant")]
    [InlineData("FinancialCopilot.Infrastructure", "AI", "HelpAssistant")]
    public void HelpAssistant_DoesNotReferenceTheChatPipeline(params string[] relative)
    {
        var folder = Path.Combine([FindSolutionRoot(), .. relative]);
        var files = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).ToArray();
        Assert.NotEmpty(files);
        var infrastructure = relative[0] == "FinancialCopilot.Infrastructure";

        var failures = files
            .SelectMany(path => ForbiddenInHelpAssistant
                // The adapter is the outer layer: it may use HTTP and hosting, never the chat pipeline.
                .Where(token => !(infrastructure && token is "System.Net.Http" or "FinancialCopilot.Infrastructure"))
                .Where(token => File.ReadAllText(path).Contains(token, StringComparison.Ordinal))
                .Select(token => $"{Path.GetFileName(path)} must not depend on {token}."))
            .ToArray();

        Assert.Empty(failures);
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
