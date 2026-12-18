namespace FinancialCopilot.ArchitectureTests;

/// <summary>
/// Feature 217 phase 0 (task 2.6, AC-7): production chat never reaches the front door reader; the reader reads only, so it
/// references no executor, billing, conversation store, persistence or web type; it never logs (S6); the admin endpoint is
/// admin-only and switched.
/// </summary>
public sealed class SemanticFrontDoor217ArchitectureTests
{
    private static readonly string[] AllowedOutsideFrontDoor =
    [
        Path.Combine("FinancialCopilot.Infrastructure", "ServiceCollectionExtensions.cs"),
        Path.Combine("FinancialCopilot.API", "Controllers", "AdminFrontDoorEvalController.cs")
    ];

    private static readonly string[] ForbiddenInFrontDoor =
    [
        "IConversationalCapabilityExecutor",
        "CapabilityExecutor",
        "Billing",
        "ICreditLedger",
        "IMessageRepository",
        "IConversationRepository",
        "IConversationTaskStateRepository",
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "FinancialCopilot.Infrastructure",
        "System.Net.Http",
        "IAiModelExecutionService",
        "ILogger"
    ];

    [Fact]
    public void ProductionCode_NeverReferencesTheFrontDoor_OutsideTheEvalPath()
    {
        var root = FindSolutionRoot();
        var offenders = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
                           !path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Where(path => !InFrontDoorFolder(path) && !AllowedOutsideFrontDoor.Any(allowed => path.EndsWith(allowed, StringComparison.Ordinal)))
            .Where(path => File.ReadAllText(path).Contains("FrontDoor", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(root, path))
            .ToArray();
        Assert.Empty(offenders);
    }

    [Fact]
    public void FrontDoor_ReadsOnly_AndNeverLogs()
    {
        var folder = Path.Combine(FindSolutionRoot(), "FinancialCopilot.Application", "AI", "SemanticIntent", "FrontDoor");
        var files = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).ToArray();
        Assert.NotEmpty(files);
        var failures = files.SelectMany(path => ForbiddenInFrontDoor
                .Where(token => File.ReadAllText(path).Contains(token, StringComparison.Ordinal))
                .Select(token => $"{Path.GetFileName(path)} must not depend on {token}."))
            .ToArray();
        Assert.Empty(failures);
    }

    [Fact]
    public void EvalRunner_LogsNoQuestionOrReading()
    {
        var runner = File.ReadAllText(Path.Combine(FindSolutionRoot(), "FinancialCopilot.Infrastructure", "AI", "SemanticIntent", "FrontDoor", "FrontDoorEvalRunner.cs"));
        foreach (var token in new[] { ".Question", ".Items)", "ReadingJson", ".Gold", "ex.Message", "LogError(ex" })
            Assert.DoesNotContain(token, runner, StringComparison.Ordinal);
    }

    [Fact]
    public void EvalEndpoint_IsAdminOnly_AndSwitched()
    {
        var controller = File.ReadAllText(Path.Combine(FindSolutionRoot(), "FinancialCopilot.API", "Controllers", "AdminFrontDoorEvalController.cs"));
        Assert.Contains("[Authorize(Policy = AuthorizationPolicies.DataAdmin)]", controller, StringComparison.Ordinal);
        Assert.Equal(3, CountOf(controller, "if (!options.EvalEnabled)"));
    }

    private static bool InFrontDoorFolder(string path) =>
        path.Contains(Path.DirectorySeparatorChar + "FrontDoor" + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static int CountOf(string text, string token)
    {
        var count = 0;
        for (var index = text.IndexOf(token, StringComparison.Ordinal); index >= 0; index = text.IndexOf(token, index + token.Length, StringComparison.Ordinal))
            count++;
        return count;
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
