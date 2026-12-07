using System.Xml.Linq;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.ArchitectureTests;

/// <summary>
/// Feature 188 part B (T7): the hedge optimizer and the strategy engine are pure Domain code. They reference no
/// Application, Infrastructure, delivery or OR-Tools code and do no I/O; the wall-clock guard reads only the
/// <see cref="TimeProvider"/> it is given. Google OR-Tools (CP-SAT, glibc only) is referenced only by the separate
/// hedge solver service and its test projects (OQ-412): the API, Worker and their Alpine images never carry it.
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
    public void OrTools_IsReferencedOnlyByTheSolverServiceAndItsTests()
    {
        var repository = Directory.GetParent(FindBackendRoot())!.Parent!.FullName;
        var carriers = Directory.EnumerateFiles(repository, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => XDocument.Load(path).Descendants("PackageReference")
                .Any(reference => ((string?)reference.Attribute("Include"))?.StartsWith("Google.OrTools", StringComparison.Ordinal) == true))
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .ToArray();

        Assert.Equal(new[] { "FinancialCopilot.HedgeSolver", "FinancialCopilot.SolverOracleTests" }, carriers.Order(StringComparer.Ordinal).ToArray());
    }

    [Theory]
    [InlineData("FinancialCopilot.API")]
    [InlineData("FinancialCopilot.Worker")]
    [InlineData("FinancialCopilot.Infrastructure")]
    [InlineData("FinancialCopilot.Application")]
    [InlineData("FinancialCopilot.Domain")]
    [InlineData("FinancialCopilot.HedgeSolver.Contracts")]
    public void ProductionProjects_DoNotReferenceTheSolverService(string project)
    {
        var path = Path.Combine(FindBackendRoot(), project, project + ".csproj");
        var references = XDocument.Load(path).Descendants("ProjectReference")
            .Select(reference => Path.GetFileNameWithoutExtension(((string?)reference.Attribute("Include") ?? string.Empty).Replace('\\', Path.DirectorySeparatorChar)))
            .ToArray();

        Assert.DoesNotContain("FinancialCopilot.HedgeSolver", references);
    }

    [Fact]
    public void TheWireContract_ReferencesOnlyTheDomain()
    {
        var path = Path.Combine(FindBackendRoot(), "FinancialCopilot.HedgeSolver.Contracts", "FinancialCopilot.HedgeSolver.Contracts.csproj");
        var document = XDocument.Load(path);
        var references = document.Descendants("ProjectReference")
            .Select(reference => Path.GetFileNameWithoutExtension(((string?)reference.Attribute("Include") ?? string.Empty).Replace('\\', Path.DirectorySeparatorChar)))
            .ToArray();

        Assert.Equal(new[] { "FinancialCopilot.Domain" }, references);
        Assert.Empty(document.Descendants("PackageReference"));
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
