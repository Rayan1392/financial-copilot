using System.Diagnostics;
using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.AI.ModelProviders;

namespace FinancialCopilot.Application.AI.SemanticIntent.FrontDoor;

/// <summary>
/// What the reader gets for one message (safeguard S1): the question and the snapshot of earlier turns only. It has no
/// field for gold labels, the current turn's legacy route or the production outcome, so none can reach the prompt.
/// </summary>
public sealed record FrontDoorReaderInput(
    string Question,
    ConversationStateSnapshot Snapshot,
    Guid TenantId,
    string CorrelationId);

/// <summary>One provider-facing call of a reading and what it cost (S5).</summary>
public sealed record FrontDoorCall(string Purpose, IntentCallUsage Usage, int ProviderCalls, decimal CostUsd, bool CostReported);

/// <summary>
/// The reading of one message (review R4: separate dimensions). <see cref="Recognized"/>: intents of the catalog were
/// read; <see cref="Validated"/>: every parameter and reference passed; <see cref="Executable"/>: validated and every
/// intent can be answered today. A clarification or unsupported parts can come with any of them.
/// </summary>
public sealed record FrontDoorReading(
    FrontDoorEnvelope? Envelope,
    IReadOnlyList<FrontDoorIntentCheck> Checks,
    IReadOnlyList<FrontDoorCall> Calls,
    bool RepairUsed,
    string? FailureCode,
    TimeSpan Latency)
{
    public bool Recognized => Envelope is { Intents.Count: > 0 } && Checks.All(check => check.Known);

    public bool Validated => Recognized && Checks.All(check => check.Valid);

    public bool Executable => Validated && Checks.All(check => check.Executable);

    public bool AsksClarification => Envelope?.Clarification is not null;

    public bool UnsupportedOnly => Envelope is { Intents.Count: 0, UnsupportedParts.Count: > 0 };

    public bool Unrecognized => Envelope is null || (Envelope.Intents.Count == 0 && Envelope.UnsupportedParts.Count == 0 && Envelope.Clarification is null);

    public int ProviderCalls => Calls.Sum(call => call.ProviderCalls);

    public decimal CostUsd => Calls.Sum(call => call.CostUsd);
}

/// <summary>Supplies the static prompt set (built once from the catalog, the registry and the filter language).</summary>
public interface IFrontDoorPromptSource
{
    FrontDoorPromptSet Current { get; }
}

/// <summary>
/// Feature 217 FR-6, phase 0 (Offline): one structured call through <see cref="IIntentExtractor"/>, code validation of
/// every parameter, at most one repair call. It reads; it never executes, bills or writes a conversation. It has its own
/// circuit instance, so its failures never open the circuit of production chat (review R11).
/// </summary>
public sealed class FrontDoorReader
{
    private readonly SemanticFrontDoorOptions _options;
    private readonly IIntentExtractor _extractor;
    private readonly FrontDoorValidator _validator;
    private readonly IFrontDoorPromptSource _prompts;
    private readonly SemanticIntentCircuit _circuit;

    public FrontDoorReader(
        SemanticFrontDoorOptions options,
        IIntentExtractor extractor,
        FrontDoorValidator validator,
        IFrontDoorPromptSource prompts,
        TimeProvider timeProvider)
    {
        _options = options;
        _extractor = extractor;
        _validator = validator;
        _prompts = prompts;
        _circuit = new SemanticIntentCircuit(options.CircuitSettings(), timeProvider);
    }

    public string CircuitState => _circuit.State;

    public async Task<FrontDoorReading> ReadAsync(FrontDoorReaderInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var started = Stopwatch.GetTimestamp();
        var calls = new List<FrontDoorCall>();
        if (string.IsNullOrWhiteSpace(input.Question))
            return Done(started, null, [], calls, false, "empty_question");
        if (input.Question.Length > _options.MaxQuestionCharacters)
            return Done(started, null, [], calls, false, "question_too_long");
        if (_circuit.IsOpen)
            return Done(started, null, [], calls, false, "circuit_open");

        var prompt = _prompts.Current;
        var userMessage = FrontDoorPrompt.UserMessage(input.Question, input.Snapshot);
        using var reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        reading.CancelAfter(TimeSpan.FromMilliseconds(_options.ReadingTimeoutMilliseconds));

        try
        {
            return await ReadWithRepairAsync(started, input, prompt, userMessage, calls, reading.Token, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The whole-reading limit ran out outside a model call (validation, symbol catalog load).
            return Done(started, null, [], calls, false, "timeout");
        }
    }

    private static FrontDoorReading Done(long started, FrontDoorEnvelope? result, IReadOnlyList<FrontDoorIntentCheck> checks,
        List<FrontDoorCall> calls, bool repairUsed, string? failureCode) =>
        new(result, checks, calls, repairUsed, failureCode, Stopwatch.GetElapsedTime(started));

    private async Task<FrontDoorReading> ReadWithRepairAsync(
        long started,
        FrontDoorReaderInput input,
        FrontDoorPromptSet prompt,
        string userMessage,
        List<FrontDoorCall> calls,
        CancellationToken readingToken,
        CancellationToken cancellationToken)
    {
        var first = await CallAsync("read", prompt, userMessage, input, calls, readingToken, cancellationToken);
        if (first.Failure is { } failure && first.Json is null)
            return Done(started, null, [], calls, false, failure);

        var envelope = FrontDoorEnvelopeReader.TryRead(first.Json, out var shapeError);
        IReadOnlyList<FrontDoorIntentCheck> checks = envelope is null
            ? []
            : await _validator.ValidateAsync(envelope, prompt.Intents, input.Question, input.Snapshot, readingToken);
        var problems = envelope is null ? ["invalid_output:" + shapeError] : Problems(checks);
        if (problems.Count == 0 || _options.MaxRepairs == 0)
            return Done(started, envelope, checks, calls, false, envelope is null ? "invalid_output:" + shapeError : null);

        // One repair call with the error text (design §3.4); the reader keeps the better of the two readings.
        var repairMessage = RepairMessage(userMessage, first.Json, problems);
        var second = await CallAsync("repair", prompt, repairMessage, input, calls, readingToken, cancellationToken);
        var repaired = second.Json is null ? null : FrontDoorEnvelopeReader.TryRead(second.Json, out _);
        if (repaired is null)
            return Done(started, envelope, checks, calls, true, envelope is null ? second.Failure ?? "invalid_output:" + shapeError : null);
        var repairedChecks = await _validator.ValidateAsync(repaired, prompt.Intents, input.Question, input.Snapshot, readingToken);
        return envelope is not null && Problems(repairedChecks).Count > problems.Count
            ? Done(started, envelope, checks, calls, true, null)
            : Done(started, repaired, repairedChecks, calls, true, null);
    }

    /// <summary>Validation errors a repair can fix, as «intent.parameter: error» lines.</summary>
    private static IReadOnlyList<string> Problems(IReadOnlyList<FrontDoorIntentCheck> checks) =>
        checks.SelectMany(check => check.IntentErrors.Select(error => check.Type + ": " + error)
                .Concat(check.Parameters.Where(parameter => parameter.Error is not null && FrontDoorValidator.RepairableErrors.Contains(parameter.Error))
                    .Select(parameter => check.Type + "." + parameter.Name + ": " + parameter.Error)))
            .ToArray();

    private static string RepairMessage(string userMessage, string? previousJson, IReadOnlyList<string> problems)
    {
        var text = new StringBuilder(userMessage);
        text.AppendLine();
        text.AppendLine();
        text.AppendLine("Your previous reading of this message:");
        text.AppendLine(previousJson ?? "(no valid JSON)");
        text.AppendLine("It had these problems; return a corrected reading (evidence must be copied from the message or the earlier turns, codes from the lists):");
        foreach (var problem in problems.Take(20))
            text.Append("- ").AppendLine(problem);
        return text.ToString();
    }

    private sealed record CallOutcome(string? Json, string? Failure);

    private async Task<CallOutcome> CallAsync(
        string purpose,
        FrontDoorPromptSet prompt,
        string userMessage,
        FrontDoorReaderInput input,
        List<FrontDoorCall> calls,
        CancellationToken readingToken,
        CancellationToken callerToken)
    {
        var request = new IntentExtractionRequest(
            "front_door",
            prompt.ContractName,
            prompt.SystemPrompt,
            prompt.SchemaJson,
            prompt.RequiredFields,
            userMessage,
            input.TenantId,
            input.CorrelationId,
            string.IsNullOrWhiteSpace(_options.ModelKey) ? null : _options.ModelKey,
            _options.MaxOutputTokens,
            string.IsNullOrWhiteSpace(_options.ReasoningEffort) ? null : _options.ReasoningEffort);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(readingToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(_options.CallTimeoutMilliseconds));
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await _extractor.ExtractAsync(request, timeout.Token);
            calls.Add(Priced(purpose, result.Usage, Math.Max(1, result.Usage.AttemptNumber ?? 1)));
            if (result.Json is null)
            {
                _circuit.RecordFailure();
                return new CallOutcome(null, "empty_output");
            }

            _circuit.RecordSuccess();
            return new CallOutcome(result.Json, null);
        }
        catch (IntentExtractionException exception)
        {
            // The execution service may have tried the fallback provider before failing: count the worst case (S5).
            var usage = exception.Usage ?? new IntentCallUsage(null, null, null, null, null, Stopwatch.GetElapsedTime(started), FailureCode: exception.Code);
            calls.Add(Priced(purpose, usage, AiProviderFallback.MaxProviderAttempts));
            _circuit.RecordFailure();
            return new CallOutcome(null, exception.Truncated ? "output_truncated" : "provider:" + exception.Code);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && exception is not IntentExtractionException)
        {
            // An adapter fault outside its contract: counted like a failed provider call, the run goes on.
            calls.Add(Priced(purpose, new IntentCallUsage(null, null, null, null, null, Stopwatch.GetElapsedTime(started), FailureCode: "unexpected"),
                AiProviderFallback.MaxProviderAttempts));
            _circuit.RecordFailure();
            return new CallOutcome(null, "provider:unexpected");
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            calls.Add(Priced(purpose, new IntentCallUsage(null, null, null, null, null, Stopwatch.GetElapsedTime(started), FailureCode: "timeout"), 1));
            _circuit.RecordFailure();
            return new CallOutcome(null, "timeout");
        }
    }

    /// <summary>
    /// The cost of one call: the provider's USD cost when reported, else tokens × configured prices. A call answered by
    /// the fallback provider also pays for the failed first attempt, estimated as one more input of the same size.
    /// </summary>
    private FrontDoorCall Priced(string purpose, IntentCallUsage usage, int providerCalls)
    {
        var reported = usage.ProviderReportedCost is { } cost && string.Equals(usage.ProviderReportedCurrency, "USD", StringComparison.OrdinalIgnoreCase);
        var cached = usage.CachedInputTokens ?? 0;
        var input = Math.Max(0, (usage.InputTokens ?? 0) - cached);
        var estimate = (input * _options.InputUsdPerMillionTokens + cached * _options.CachedInputUsdPerMillionTokens +
                        (usage.OutputTokens ?? 0) * _options.OutputUsdPerMillionTokens) / 1_000_000m;
        var extraAttempts = Math.Max(0, providerCalls - 1);
        var extra = extraAttempts * ((usage.InputTokens ?? 0) * _options.InputUsdPerMillionTokens) / 1_000_000m;
        var total = (reported ? usage.ProviderReportedCost!.Value : estimate) + extra;
        return new FrontDoorCall(purpose, usage, providerCalls, total, reported);
    }
}

/// <summary>A prompt source that builds the prompt set once from its inputs.</summary>
public sealed class FrontDoorPromptSource(Func<FrontDoorPromptSet> build) : IFrontDoorPromptSource
{
    private readonly Lazy<FrontDoorPromptSet> _current = new(build, LazyThreadSafetyMode.ExecutionAndPublication);

    public FrontDoorPromptSet Current => _current.Value;
}

/// <summary>Serializes an envelope for reports (never logged).</summary>
public static class FrontDoorEnvelopeJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string Write(FrontDoorEnvelope envelope) => JsonSerializer.Serialize(envelope, Options);
}
