using System.Xml.Linq;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.ArchitectureTests;

/// <summary>
/// Feature 188 part B (T7): the hedge optimizer and the strategy engine are pure Domain code. They reference no
/// Application, Infrastructure, delivery or OR-Tools code and do no I/O; the wall-clock guard reads only the
/// <see cref="TimeProvider"/> it is given. Google OR-Tools (CP-SAT) is referenced only by the oracle test project
/// (OQ-412): no production project carries it.
/// </summary>
public sealed class OptionHedge188ArchitectureTests
{
    private static readonly string[] Forbidden =
    [
        "FinancialCopilot.Application",
        "FinancialCopilot.Infrastructure",
        "FinancialCopilot.API",
        "FinancialCopilot.Worker",
        "FinancialCopilot.Billing",
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "Microsoft.Extensions",
        "Google.",
        "OrTools",
        "CpSat",
        "System.Net",
        "System.IO",
        "DateTime.Now",
        "DateTime.UtcNow",
        "DateTimeOffset.Now",
        "DateTimeOffset.UtcNow",
        "Random",
        "async "
    ];

    [Theory]
    [InlineData("Hedging", null)]
    [InlineData("Analytics", "StrategyPosition.cs")]
    public void HedgeSources_HaveNoOuterLayerSolverLibraryClockOrIoDependency(string module, string? file)
    {
        var folder = Path.Combine(FindBackendRoot(), "FinancialCopilot.Domain", "Financial", "Options", module);
        var files = Directory.EnumerateFiles(folder, file ?? "*.cs", SearchOption.AllDirectories).ToArray();
        Assert.NotEmpty(files);

        var failures = files
            .SelectMany(path =>
            {
                var source = File.ReadAllText(path);
                return Forbidden
                    .Where(token => source.Contains(token, StringComparison.Ordinal))
                    .Select(token => $"{Path.GetFileName(path)} must not depend on {token}.");
            })
            .ToArray();

        Assert.Empty(failures);
    }

    [Fact]
    public void TheOptimizer_LivesInTheDomainAssembly()
    {
        var assembly = typeof(ProtectivePutHedgeOptimizer).Assembly;
        Assert.Equal("FinancialCopilot.Domain", assembly.GetName().Name);
        Assert.Equal(assembly, typeof(IHedgeSolver).Assembly);
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(),
            reference => reference.Name!.StartsWith("Google", StringComparison.Ordinal)
                || reference.Name.StartsWith("FinancialCopilot.", StringComparison.Ordinal));
    }

    [Fact]
    public void OrTools_IsReferencedOnlyByTheOracleTestProject()
    {
        var repository = Directory.GetParent(FindBackendRoot())!.Parent!.FullName;
        var carriers = Directory.EnumerateFiles(repository, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => XDocument.Load(path).Descendants("PackageReference")
                .Any(reference => ((string?)reference.Attribute("Include"))?.StartsWith("Google.OrTools", StringComparison.Ordinal) == true))
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .ToArray();

        Assert.Equal(new[] { "FinancialCopilot.SolverOracleTests" }, carriers);
    }

    private static string FindBackendRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "backend");
            if (Directory.Exists(Path.Combine(candidate, "FinancialCopilot.Domain")))
                return candidate;
            directory = directory.Parent;
        }

        throw new InvalidOperationException("The backend source folder was not found.");
    }
}
