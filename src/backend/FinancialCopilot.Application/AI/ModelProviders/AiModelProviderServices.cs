using System.Text.Json;

namespace FinancialCopilot.Application.AI.ModelProviders;

public sealed class CapabilityBasedAiModelProviderResolver(
    IEnumerable<IAiModelClient> clients,
    IAiModelProviderRoutingPolicy? routingPolicy = null) :
    IAiModelProviderResolver,
    IAiProviderCapabilityRegistry,
    IAiModelProviderDiagnostics
{
    private readonly IReadOnlyCollection<IAiModelClient> _clients = clients.ToArray();

    public IReadOnlyCollection<IAiModelClient> ResolveCandidates(AiModelSelectionRequest request)
    {
        var order = ProviderOrder(request.RequiredProviderKey);
        return _clients
            .Where(client => IsAllowed(client.Descriptor, request))
            .Where(client => order is null || order.Contains(client.Descriptor.ProviderKey, StringComparer.OrdinalIgnoreCase))
            .OrderBy(client => order is null ? 0 : IndexOf(order, client.Descriptor.ProviderKey))
            .ThenBy(client => client.Descriptor.Priority)
            .ToArray();
    }

    public IReadOnlyCollection<AiModelProviderDescriptor> GetAvailableProviders(Guid tenantId)
    {
        var order = ProviderOrder(requiredProviderKey: null);
        return _clients
            .Select(client => client.Descriptor)
            .Where(descriptor => order is null || order.Contains(descriptor.ProviderKey, StringComparer.OrdinalIgnoreCase))
            .Where(descriptor =>
                descriptor.Enabled &&
                (descriptor.AllowedTenantIds is null || descriptor.AllowedTenantIds.Contains(tenantId)))
            .OrderBy(descriptor => order is null ? 0 : IndexOf(order, descriptor.ProviderKey))
            .ThenBy(descriptor => descriptor.Priority)
            .ToArray();
    }

    public ActiveAiModelProviderDescriptor GetActiveProvider(Guid tenantId)
    {
        var providerKey = Normalize(routingPolicy?.DefaultProviderKey);
        var descriptor = GetAvailableProviders(tenantId).FirstOrDefault();
        return new ActiveAiModelProviderDescriptor(
            providerKey,
            descriptor?.ProviderKey,
            descriptor?.ModelKey,
            descriptor?.Capabilities ?? AiModelCapability.None,
            descriptor is not null);
    }

    /// <summary>
    /// Feature 195 (FR-3): the providers allowed for this selection, in call order, or null when nothing narrows it.
    /// The default provider and the required provider each expand through the routing policy (OpenAI → routed provider,
    /// then its fallback); when both are set, the required provider's order is kept and the default's narrows it.
    /// </summary>
    private IReadOnlyList<string>? ProviderOrder(string? requiredProviderKey)
    {
        var selected = Expand(Normalize(routingPolicy?.DefaultProviderKey));
        var required = Expand(Normalize(requiredProviderKey));
        if (selected is null) return required;
        if (required is null) return selected;
        var narrowed = required.Where(key => selected.Contains(key, StringComparer.OrdinalIgnoreCase)).ToArray();
        // A required key outside the default route (e.g. Required=OpenAI while Default=Arvan) keeps today's rule: the
        // filters intersect, so an empty result means no provider, exactly as before this feature.
        return narrowed;
    }

    private IReadOnlyList<string>? Expand(string? providerKey) =>
        providerKey is null
            ? null
            : (routingPolicy?.ProvidersFor(providerKey) ?? [providerKey])
                .Where(key => !string.IsNullOrWhiteSpace(key))
                .Select(key => key.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

    private static int IndexOf(IReadOnlyList<string> order, string providerKey)
    {
        for (var index = 0; index < order.Count; index++)
            if (string.Equals(order[index], providerKey, StringComparison.OrdinalIgnoreCase)) return index;
        return int.MaxValue;
    }

    private static bool IsAllowed(
        AiModelProviderDescriptor descriptor,
        AiModelSelectionRequest request) =>
        descriptor.Enabled &&
        (descriptor.Capabilities & request.RequiredCapabilities) == request.RequiredCapabilities &&
        (request.AllowLocalRuntime || descriptor.HostingMode != AiProviderHostingMode.Local) &&
        (descriptor.AllowedTenantIds is null || descriptor.AllowedTenantIds.Contains(request.TenantId)) &&
        (request.RequiredDataResidency is null ||
            string.Equals(descriptor.DataResidency, request.RequiredDataResidency, StringComparison.OrdinalIgnoreCase));

    private static string? Normalize(string? providerKey) =>
        string.IsNullOrWhiteSpace(providerKey) ? null : providerKey.Trim();
}

public sealed class JsonStructuredOutputValidator : IAiStructuredOutputValidator
{
    public void Validate(AiStructuredOutputContract contract, string? structuredJson)
    {
        if (string.IsNullOrWhiteSpace(structuredJson))
        {
            throw Invalid(contract.SchemaName, "Structured output was not provided.");
        }

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(structuredJson);
        }
        catch (JsonException exception)
        {
            throw new AiModelProviderException(
                AiExecutionStatus.InvalidStructuredOutput,
                "invalid_json",
                $"Structured output for '{contract.SchemaName}' is invalid JSON.",
                exception);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw Invalid(contract.SchemaName, "Structured output must be a JSON object.");
            }

            foreach (var property in contract.RequiredRootProperties)
            {
                if (!document.RootElement.TryGetProperty(property, out _))
                {
                    throw Invalid(contract.SchemaName, $"Required property '{property}' is missing.");
                }
            }
        }
    }

    private static AiModelProviderException Invalid(string schemaName, string detail) =>
        new(
            AiExecutionStatus.InvalidStructuredOutput,
            "schema_validation_failed",
            $"Structured output for '{schemaName}' failed validation. {detail}");
}

public sealed class AiModelExecutionService(
    IAiModelProviderResolver resolver,
    IAiStructuredOutputValidator structuredOutputValidator,
    IAiExecutionTelemetrySink telemetrySink,
    TimeProvider timeProvider,
    IAiExecutionUsageAccumulator? usageAccumulator = null) : IAiModelExecutionService
{
    public async Task<AiModelResult> ExecuteAsync(
        AiModelSelectionRequest selection,
        AiModelRequest request,
        CancellationToken cancellationToken)
    {
        if (selection.TenantId != request.TenantId ||
            selection.Workload != request.Workload ||
            !string.Equals(selection.CorrelationId, request.CorrelationId, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "AI model selection and execution request must carry the same tenant, workload, and correlation identifiers.");
        }

        var required = selection.RequiredCapabilities | AiWorkloadCapabilities.RequiredFor(selection.Workload);
        var normalizedSelection = selection with { RequiredCapabilities = required };
        var candidates = resolver.ResolveCandidates(normalizedSelection);

        if (candidates.Count == 0)
        {
            throw new AiModelProviderException(
                AiExecutionStatus.CapabilityUnavailable,
                "compatible_provider_not_configured",
                "No configured AI model provider satisfies the requested capabilities and routing policy.");
        }

        AiModelProviderException? lastFailure = null;
        var attempt = 0;

        foreach (var client in candidates.Take(AiProviderFallback.MaxProviderAttempts))
        {
            attempt++;
            var startedAt = timeProvider.GetUtcNow();
            AiModelResult? result = null;

            try
            {
                result = await client.CompleteAsync(request, cancellationToken);

                if (request.StructuredOutput is not null)
                {
                    structuredOutputValidator.Validate(request.StructuredOutput, result.StructuredJson);
                }

                var facts = result.Usage with
                {
                    CorrelationId = selection.CorrelationId,
                    ProviderKey = client.Descriptor.ProviderKey,
                    ModelKey = ModelKeyCalled(client, request),
                    AttemptNumber = attempt,
                    Duration = timeProvider.GetUtcNow() - startedAt,
                    Status = AiExecutionStatus.Completed
                };
                await telemetrySink.RecordAttemptAsync(facts, cancellationToken);
                RecordUsageSafely(facts);
                return result with { Usage = facts };
            }
            catch (AiModelProviderException exception)
            {
                lastFailure = exception;
                var failedUsage = result?.Usage;
                await telemetrySink.RecordAttemptAsync(
                    new AiExecutionUsageFacts(
                        selection.CorrelationId,
                        client.Descriptor.ProviderKey,
                        ModelKeyCalled(client, request),
                        exception.Status,
                        timeProvider.GetUtcNow() - startedAt,
                        attempt,
                        failedUsage?.InputTokens,
                        failedUsage?.OutputTokens,
                        failedUsage?.CacheHit ?? false,
                        failedUsage?.UsedTools ?? false,
                        failedUsage?.EmbeddingOperation ?? false,
                        failedUsage?.ProviderReportedCost,
                        failedUsage?.ProviderReportedCurrency,
                        FailureCode: exception.Code),
                    cancellationToken);
                if (string.Equals(exception.Code, "ModelOutputTruncated", StringComparison.Ordinal))
                    throw new AiModelProviderException(exception.Status, exception.Code, exception.Message, exception,
                        exception.HttpStatusCode, exception.ProviderErrorCode, exception.ProviderRequestId,
                        exception.RequestHost, exception.ProviderQuotaMetadata, exception.ProviderResponseId,
                        exception.ProviderReportedInputTokens, exception.ProviderReportedOutputTokens,
                        exception.ProviderCompletionReason, timeProvider.GetUtcNow() - startedAt);
                RecordFailedUsage(failedUsage, selection, client, request, attempt, startedAt, exception);
                // Feature 195 (FR-7): a failure of the route itself, or (as before this feature) a structured answer that
                // failed validation, is retried once on the next provider; any other failure ends the call.
                if (!AiProviderFallback.IsEligible(exception) &&
                    exception.Status != AiExecutionStatus.InvalidStructuredOutput) throw;
            }
        }

        throw lastFailure!;
    }

    private void RecordFailedUsage(
        AiExecutionUsageFacts? failedUsage,
        AiModelSelectionRequest selection,
        IAiModelClient client,
        AiModelRequest request,
        int attempt,
        DateTimeOffset startedAt,
        AiModelProviderException exception)
    {
        if (failedUsage is null) return;
        RecordUsageSafely(failedUsage with
        {
            CorrelationId = selection.CorrelationId,
            ProviderKey = client.Descriptor.ProviderKey,
            ModelKey = ModelKeyCalled(client, request),
            AttemptNumber = attempt,
            Duration = timeProvider.GetUtcNow() - startedAt,
            Status = exception.Status,
            FailureCode = exception.Code
        });
    }

    /// <summary>Usage records the model actually called (change «sol-deep-analysis-web-search», FR-1).</summary>
    private static string ModelKeyCalled(IAiModelClient client, AiModelRequest request) =>
        string.IsNullOrWhiteSpace(request.ModelKeyOverride) ? client.Descriptor.ModelKey : request.ModelKeyOverride.Trim();

    private void RecordUsageSafely(AiExecutionUsageFacts facts)
    {
        try
        {
            usageAccumulator?.Record(facts);
        }
        catch (Exception)
        {
            // Usage aggregation is best-effort; the provider result and provider-attempt
            // telemetry must remain usable if this optional observer fails.
        }
    }
}
