using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.ArchitectureTests;

/// <summary>
/// Feature 169 (AC-12): the option pricing kernel is pure Domain code. It references no infrastructure,
/// delivery, persistence, HTTP or AI code, reads no clock and does no I/O, and it is the only owner of the
/// option pricing math (Feature 168 calls it instead of keeping its own copy).
/// </summary>
public sealed class OptionPricingKernel169ArchitectureTests
{
    private const string KernelNamespace = "FinancialCopilot.Domain.Financial.Options.Pricing";

    private static readonly string[] ForbiddenInKernel =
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

    // AC-12: the pricing kernel, the price-adjustment rules and the governed rate are pure Domain code.
    [Theory]
    [InlineData("Options", "Pricing")]
    [InlineData("Options", "RiskFreeRates")]
    [InlineData("MarketPrices", "Adjustments")]
    [InlineData("MarketPrices", "TradingStates")]
    public void PricingKernel_SourceHasNoInfrastructureAiClockOrIoDependency(string area, string module)
    {
        var folder = Path.Combine(FindSolutionRoot(), "FinancialCopilot.Domain", "Financial", area, module);
        var files = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).ToArray();
        Assert.NotEmpty(files);

        var failures = files
            .SelectMany(path =>
            {
                var source = File.ReadAllText(path);
                var tokens = ForbiddenInKernel
                    .Where(token => source.Contains(token, StringComparison.Ordinal))
                    .Select(token => $"{Path.GetFileName(path)} must not depend on {token}.");
                var usings = source.Split('\n')
                    .Select(line => line.Trim())
                    .Where(line => line.StartsWith("using ", StringComparison.Ordinal) && !line.StartsWith("using System;", StringComparison.Ordinal))
                    .Select(line => $"{Path.GetFileName(path)} has an unexpected '{line}'.");
                return tokens.Concat(usings);
            })
            .ToArray();

        Assert.Empty(failures);
    }

    [Fact]
    public void PricingKernel_TypesLiveInTheDomainAssembly_WhichReferencesNoOtherProjectOrFramework()
    {
        var assembly = typeof(BlackScholesMerton).Assembly;
        var kernelTypes = assembly.GetTypes().Where(type => type.Namespace == KernelNamespace).ToArray();

        Assert.Contains(typeof(NormalDistribution), kernelTypes);
        Assert.Contains(typeof(ImpliedVolatilitySolver), kernelTypes);
        Assert.Contains(typeof(HistoricalVolatility), kernelTypes);
        Assert.Equal("FinancialCopilot.Domain", assembly.GetName().Name);

        string[] forbiddenAssemblyPrefixes =
        [
            "FinancialCopilot.", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Microsoft.Extensions",
            "Microsoft.Agents", "OpenAI", "System.Net.Http"
        ];
        var references = assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty).ToArray();
        Assert.DoesNotContain(references, name => forbiddenAssemblyPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)));
    }

    [Fact]
    public void OptionPricingMath_HasOneOwner()
    {
        var applicationOptions = Path.Combine(FindSolutionRoot(), "FinancialCopilot.Application", "FinancialData", "Options");
        string[] duplicateMarkers = ["class BlackScholes", "NormalCdf", "0.3275911", "ImpliedVolatility(OptionSide"];

        var failures = Directory.EnumerateFiles(applicationOptions, "*.cs", SearchOption.AllDirectories)
            .SelectMany(path => duplicateMarkers
                .Where(marker => File.ReadAllText(path).Contains(marker, StringComparison.Ordinal))
                .Select(marker => $"{Path.GetFileName(path)} duplicates the pricing kernel ({marker})."))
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
