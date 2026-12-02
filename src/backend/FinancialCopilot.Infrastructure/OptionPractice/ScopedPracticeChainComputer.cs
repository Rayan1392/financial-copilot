using System.Diagnostics;
using FinancialCopilot.Application.OptionPractice;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.OptionPractice;

/// <summary>
/// Change 174 broker-style-terminal: computes one shared chain in a service scope of its own, so it neither uses nor
/// outlives the database context of the request that started it. Logs the cost, never a user.
/// </summary>
public sealed class ScopedPracticeChainComputer(
    IServiceScopeFactory scopes, ILogger<ScopedPracticeChainComputer> logger) : IPracticeChainComputer
{
    public async Task<PracticeChainOutcome> ComputeAsync(PracticeChainKey key, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        await using var scope = scopes.CreateAsyncScope();
        var outcome = await scope.ServiceProvider.GetRequiredService<PracticeChainBuilder>().BuildAsync(key, cancellationToken);
        var elapsed = Stopwatch.GetElapsedTime(started);
        if (outcome.Chain is { } chain)
            logger.LogInformation(
                "Option practice chain computed: {Underlying} {Expiry}, {Contracts} contracts, {Milliseconds} ms, figures available {FiguresAvailable}.",
                chain.UnderlyingSymbol, chain.Expiry, chain.ContractCount, (long)elapsed.TotalMilliseconds, chain.FiguresAvailable);
        else
            logger.LogInformation(
                "Option practice chain not found: {Failure} after {Milliseconds} ms.", outcome.Failure, (long)elapsed.TotalMilliseconds);
        return outcome;
    }
}
