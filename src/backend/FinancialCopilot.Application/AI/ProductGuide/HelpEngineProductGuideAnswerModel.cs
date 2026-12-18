using FinancialCopilot.Application.AI.HelpAssistant;

namespace FinancialCopilot.Application.AI.ProductGuide;

/// <summary>
/// Feature 194 slice 4: Feature 186's guide answer through the help assistant's model port (one Chat Completions
/// call, the helper's provider config). Everything else stays Feature 186's: its prompt, corpus (the product guide),
/// output rules, own 20/day allowance and timeout. The helper's allowance, breaker and log are not touched, so the two
/// features cannot use up each other's budget. One fallback call on a retryable failure, as in the helper.
/// </summary>
public sealed class HelpEngineProductGuideAnswerModel(
    IHelpAssistantModel model,
    HelpAssistantOptions helpOptions,
    ProductGuideOptions options) : IProductGuideAnswerModel
{
    /// <summary>The Chat Completions JSON mode has no schema, so the prompt states the shape.</summary>
    internal const string OutputShape = """
        خروجی فقط یک شیء JSON با این شکل است و هیچ متن دیگری ندارد:
        {"disposition":"Answered|NotSupported|NotAboutSapio","answer":"...","pagePaths":["/..."]}
        """;

    public async Task<ProductGuideModelReply> AnswerAsync(
        string question,
        ProductGuideView guide,
        Guid tenantId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<HelpPromptMessage> messages =
        [
            new(null, $"{LlmProductGuideAnswerModel.SystemPrompt}\n{OutputShape}"),
            new(HelpRole.User, LlmProductGuideAnswerModel.UserContent(question, guide))
        ];

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        HelpModelReply reply;
        try
        {
            reply = await CallAsync(messages, timeout.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ProductGuideModelUnavailableException("timeout", exception);
        }
        catch (HelpModelException exception) when (HelpTimeoutReasons.IsTimeout(exception.Reason))
        {
            throw new ProductGuideModelUnavailableException("timeout", exception);
        }
        catch (HelpModelException exception)
        {
            throw new ProductGuideModelUnavailableException($"help_engine:{exception.Reason}", exception);
        }

        return LlmProductGuideAnswerModel.Parse(reply.Content, guide.Paths);
    }

    private async Task<HelpModelReply> CallAsync(IReadOnlyList<HelpPromptMessage> messages, CancellationToken cancellationToken)
    {
        try
        {
            return await HelpModelCalls.CompleteAsync(model, HelpModelTarget.Primary, messages, helpOptions.CallLimits, cancellationToken);
        }
        catch (HelpModelException exception) when (exception.Retryable && helpOptions.HasFallback)
        {
            return await HelpModelCalls.CompleteAsync(model, HelpModelTarget.Fallback, messages, helpOptions.CallLimits, cancellationToken);
        }
    }
}

/// <summary>
/// Owner's choice for slice 4: Feature 186 moves to the help engine only once the helper's primary provider has a key;
/// until then it keeps the chat's model path, so a release changes nothing in production by itself.
/// </summary>
public sealed class ProductGuideAnswerModelSelector(
    HelpAssistantOptions helpOptions,
    Func<IProductGuideAnswerModel> helpEngine,
    Func<IProductGuideAnswerModel> chatModel) : IProductGuideAnswerModel
{
    public static bool UsesHelpEngine(HelpAssistantOptions options) =>
        !string.IsNullOrWhiteSpace(options.Primary.ApiKey)
        && options.Primary.IsConfigured
        && HelpAssistantProviders.IsKnown(options.Primary.Provider)
        && !string.IsNullOrWhiteSpace(options.Primary.ResolvedBaseUrl);

    public Task<ProductGuideModelReply> AnswerAsync(
        string question,
        ProductGuideView guide,
        Guid tenantId,
        string correlationId,
        CancellationToken cancellationToken) =>
        (UsesHelpEngine(helpOptions) ? helpEngine() : chatModel())
            .AnswerAsync(question, guide, tenantId, correlationId, cancellationToken);
}
