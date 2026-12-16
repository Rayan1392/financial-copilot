using FinancialCopilot.Application.AI.Orchestration;
using Microsoft.Extensions.DependencyInjection;

namespace FinancialCopilot.Infrastructure.AI.OrchestrationV2;

/// <summary>
/// Feature 212: reads one comparison column in a scope of its own, so each column has its own DbContext and the columns
/// can run at the same time. Each read keeps the symbol card's own section timeouts and turn budget.
/// </summary>
public sealed class ScopedSymbolComparisonColumnReader(IServiceScopeFactory scopes) : ISymbolComparisonColumnReader
{
    public async Task<SymbolComparisonColumn?> ReadAsync(string symbol, string correlationId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var reader = scope.ServiceProvider.GetRequiredService<SymbolComparisonColumnReader>();
        return await reader.ReadAsync(symbol, correlationId, cancellationToken);
    }
}
