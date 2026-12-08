namespace FinancialCopilot.Application.AI.ModelProviders;

/// <summary>
/// Feature 195 (FR-7, D4): which provider failures may be answered by one call on the other provider. Only failures of
/// the route itself qualify (region refusal, auth, rate limit, 5xx, timeout, network); a bad request, invalid or
/// truncated structured output and client bugs would fail the same way elsewhere, so they never fall back.
/// </summary>
public static class AiProviderFallback
{
    public const int MaxProviderAttempts = 2;

    public static bool IsEligible(AiModelProviderException exception)
    {
        if (exception.Status is AiExecutionStatus.InvalidStructuredOutput ||
            string.Equals(exception.Code, "ModelOutputTruncated", StringComparison.Ordinal))
            return false;

        if (exception.HttpStatusCode is int status)
            return status is 401 or 403 or 408 or 429 || status >= 500;

        return exception.Status is AiExecutionStatus.RuntimeUnavailable or AiExecutionStatus.TimedOut
            or AiExecutionStatus.CapabilityUnavailable;
    }
}
