using System.Diagnostics;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.SemanticIntent;

namespace FinancialCopilot.Infrastructure.AI.SemanticIntent;

/// <summary>
/// Feature 196 task 2.1: the extraction call over the existing model execution service (structured output, the route of
/// Feature 195 and its provider fallback). The static system prompt comes first so providers can cache it. Never retries:
/// the coordinator owns time limits, the circuit and the fallback.
/// </summary>
public sealed class LlmIntentExtractor(IAiModelExecutionService executionService) : IIntentExtractor
{
    public async Task<IntentExtractionResult> ExtractAsync(IntentExtractionRequest request, CancellationToken cancellationToken)
    {
        var selection = new AiModelSelectionRequest(
            request.TenantId,
            AiWorkloadKind.ScannerParsing,
            AiModelCapability.ChatCompletion | AiModelCapability.StructuredOutput,
            request.CorrelationId);
        var modelRequest = new AiModelRequest(
            request.CorrelationId,
            request.TenantId,
            AiWorkloadKind.ScannerParsing,
            [
                new AiConversationMessage(AiMessageRole.System, request.SystemPrompt),
                new AiConversationMessage(AiMessageRole.User, request.UserMessage)
            ],
            StructuredOutput: new AiStructuredOutputContract(request.ContractName, request.RequiredFields.ToArray(), request.SchemaJson),
            MaxOutputTokens: request.MaxOutputTokens,
            ModelKeyOverride: request.ModelKey,
            ReasoningEffort: request.ReasoningEffort);
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await executionService.ExecuteAsync(selection, modelRequest, cancellationToken);
            return new IntentExtractionResult(result.StructuredJson, Usage(result.Usage, Stopwatch.GetElapsedTime(started)));
        }
        catch (AiModelProviderException exception)
        {
            throw new IntentExtractionException(
                exception.Code,
                new IntentCallUsage(null, null, exception.ProviderReportedInputTokens, exception.ProviderReportedOutputTokens, null,
                    Stopwatch.GetElapsedTime(started), FailureCode: exception.Code),
                exception);
        }
    }

    private static IntentCallUsage Usage(AiExecutionUsageFacts usage, TimeSpan elapsed) => new(
        usage.ProviderKey,
        usage.ModelKey,
        usage.InputTokens,
        usage.OutputTokens,
        usage.CachedInputTokens,
        elapsed,
        usage.ProviderReportedCost,
        usage.ProviderReportedCurrency,
        usage.FailureCode,
        usage.AttemptNumber);
}
