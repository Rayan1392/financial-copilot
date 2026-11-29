using FinancialCopilot.Domain.Financial.Options.Analytics;

namespace FinancialCopilot.ArchitectureTests;

/// <summary>
/// Feature 170: the per-contract analytics are pure Domain code built only on the Feature 169 kernel and the
/// trading-state types, and the analytics use cases reference no AI package (no model produces a figure).
/// </summary>
public sealed class OptionContractAnalytics170ArchitectureTests
{
    private static readonly string[] ForbiddenInDomain =
    [
        "FinancialCopilot.Application",
        "FinancialCopilot.Infrastructure",
        "FinancialCopilot.API",
        "FinancialCopilot.Worker",
        "FinancialCopilot.Billing",
        "FinancialCopilot.TelegramGateway",
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "Microsoft.Extensions",
        "Microsoft.Agents",
        "System.Net",
        "HttpClient",
        "OpenAI",
        "Anthropic",
        "System.IO",
        "DateTime",
        "TimeProvider",
        "Random",
        "Task<",
        "async "
    ];

    private static readonly string[] AllowedDomainUsings =
    [
        "using System;",
        "using FinancialCopilot.Domain.Financial.Options.Pricing;",
        "using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;"
    ];

    [Fact]
    public void ContractAnalytics_SourceHasNoInfrastructureAiClockOrIoDependency()
    {
        var folder = Path.Combine(FindSolutionRoot(), "FinancialCopilot.Domain", "Financial", "Options", "Analytics");
        var files = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).ToArray();
        Assert.NotEmpty(files);

        var failures = files
            .SelectMany(path =>
            {
                var source = File.ReadAllText(path);
                var tokens = ForbiddenInDomain
                    .Where(token => source.Contains(token, StringComparison.Ordinal))
                    .Select(token => $"{Path.GetFileName(path)} must not depend on {token}.");
                var usings = source.Split('\n')
                    .Select(line => line.Trim())
                    .Where(line => line.StartsWith("using ", StringComparison.Ordinal) && !AllowedDomainUsings.Contains(line))
                    .Select(line => $"{Path.GetFileName(path)} has an unexpected '{line}'.");
                return tokens.Concat(usings);
            })
            .ToArray();

        Assert.Empty(failures);
    }

    [Fact]
    public void ContractAnalytics_TypesLiveInTheDomainAssembly()
    {
        Assert.Equal("FinancialCopilot.Domain", typeof(ContractAnalyticsCalculator).Assembly.GetName().Name);
        Assert.Equal(typeof(ContractAnalyticsCalculator).Assembly, typeof(PriceBasisPolicy).Assembly);
    }

    [Fact]
    public void AnalyticsUseCases_ReferenceNoAiPackage()
    {
        var folder = Path.Combine(FindSolutionRoot(), "FinancialCopilot.Application", "FinancialData", "Options", "Analytics");
        var files = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).ToArray();
        Assert.NotEmpty(files);
        string[] forbidden = ["FinancialCopilot.Application.AI", "Microsoft.Agents", "Microsoft.Extensions.AI", "OpenAI", "Anthropic"];

        var failures = files
            .SelectMany(path => forbidden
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
