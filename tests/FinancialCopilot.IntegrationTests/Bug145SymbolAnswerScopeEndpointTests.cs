using FinancialCopilot.API.Controllers;
using FinancialCopilot.Application.AI.Orchestration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>BUG-145 FR-6: the answer-scope endpoint fails visibly (503) so the menu keeps today's items.</summary>
public sealed class Bug145SymbolAnswerScopeEndpointTests
{
    [Fact]
    public async Task AnswerScopeEndpoint_ReadFailure_Is503()
    {
        var controller = new SymbolAnswerScopeController(
            new FailingScope(), NullLogger<SymbolAnswerScopeController>.Instance);

        var result = await controller.Get(CancellationToken.None);

        var problem = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(503, problem.StatusCode);
    }

    [Fact]
    public async Task AnswerScopeEndpoint_ReturnsTheScope()
    {
        var scope = new SymbolAnswerScope([new SymbolAnswerScopeFund("اطلس", true)], ["شگل"], DateTimeOffset.UnixEpoch);
        var controller = new SymbolAnswerScopeController(new FixedScope(scope), NullLogger<SymbolAnswerScopeController>.Instance);

        var result = await controller.Get(CancellationToken.None);

        Assert.Same(scope, Assert.IsType<OkObjectResult>(result.Result).Value);
    }

    private sealed class FailingScope : IGetSymbolAnswerScopeUseCase
    {
        public Task<SymbolAnswerScope> ExecuteAsync(CancellationToken cancellationToken) => throw new TimeoutException("db");
    }

    private sealed class FixedScope(SymbolAnswerScope scope) : IGetSymbolAnswerScopeUseCase
    {
        public Task<SymbolAnswerScope> ExecuteAsync(CancellationToken cancellationToken) => Task.FromResult(scope);
    }
}
