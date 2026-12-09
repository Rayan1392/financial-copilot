using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

namespace FinancialCopilot.Application.AI.SemanticIntent;

public enum SemanticIntentOutcome
{
    /// <summary>Mode Off: the layer did nothing.</summary>
    Off,

    /// <summary>No pack took the message.</summary>
    NotInDomain,

    /// <summary>A fixed rule matched and the question is simple: today's route, no model call (design §3.2).</summary>
    FastPath,

    /// <summary>Shadow (or a canary user outside the cohort): the reading was queued; today's route answers.</summary>
    ShadowQueued,

    /// <summary>The shadow queue was full; nothing was read (counted).</summary>
    ShadowDropped,

    /// <summary>The layer read the question and built a plan.</summary>
    Planned
}

public enum IntentExtractionPath
{
    None,
    Llm,

    /// <summary>The model read the message in several chunks or passes.</summary>
    LlmChunked,

    /// <summary>The fixed-rule extractor read the whole message (fallback).</summary>
    Deterministic,

    /// <summary>The model read part of the message and the fixed rules read the rest (call budget reached).</summary>
    Mixed
}

/// <summary>The layer's reading of one turn: the plan and how it was reached.</summary>
public sealed record SemanticIntentAnalysis(
    string PackCode,
    IntentDetection Detection,
    IntentValidationResult Validation,
    IntentPlan Plan,
    IntentExtractionPath Path,
    string? FallbackReason,
    IReadOnlyList<IntentCallUsage> Calls,
    int Chunks,
    IReadOnlyList<string> UnreadParts,
    bool LowConfidence);

public sealed record SemanticIntentDecision(
    SemanticIntentOutcome Outcome,
    SemanticIntentMode Mode,
    IntentDetection Detection,
    SemanticIntentAnalysis? Analysis = null)
{
    public static SemanticIntentDecision Off { get; } = new(SemanticIntentOutcome.Off, SemanticIntentMode.Off, IntentDetection.None);

    /// <summary>True when the answer may follow the plan (mode Primary, or Canary inside the cohort).</summary>
    public bool Decides => Outcome == SemanticIntentOutcome.Planned && Analysis is not null;
}

/// <summary>One record per turn the layer took part in (C5, C7). Holds a hash of the question, never the text.</summary>
public sealed record SemanticIntentTelemetry(
    string CorrelationId,
    string QueryHash,
    SemanticIntentMode Mode,
    bool Shadow,
    string? PackCode,
    IntentEntry Entry,
    SemanticIntentOutcome Outcome,
    IntentExtractionPath Path,
    int LlmCalls,
    int Chunks,
    IReadOnlyList<IntentCallUsage> Calls,
    bool? SchemaValid,
    int HallucinatedFields,
    int DroppedFields,
    int IntentsAsked,
    int IntentsExecuted,
    string? PrimaryIntent,
    string? PrimaryCapability,
    string? FallbackReason,
    string CircuitState,
    long LatencyMilliseconds,
    IReadOnlyList<string> UnreadParts,
    bool LowConfidence,
    long ShadowDropped,
    Guid TenantId = default,
    Guid? ConversationId = null,
    DateTimeOffset? TurnStartedAt = null);

public interface ISemanticIntentTelemetrySink
{
    void Record(SemanticIntentTelemetry telemetry);
}

/// <summary>Shadow work waiting for the background reader.</summary>
public sealed record SemanticIntentShadowWork(IIntentDomainPack Pack, IntentDetection Detection, IntentTurnContext Turn);

/// <summary>
/// The bounded queue of Shadow readings (G4: Shadow never delays or changes the answer). When full, new work is dropped
/// and counted; nothing waits.
/// </summary>
public sealed class SemanticIntentShadowQueue
{
    private readonly Channel<SemanticIntentShadowWork> _channel;
    private long _dropped;

    public SemanticIntentShadowQueue(SemanticIntentOptions options) =>
        _channel = Channel.CreateBounded<SemanticIntentShadowWork>(new BoundedChannelOptions(options.ShadowQueueCapacity)
        {
            // Wait mode makes TryWrite return false when full (DropWrite would report success), so drops are counted.
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

    public ChannelReader<SemanticIntentShadowWork> Reader => _channel.Reader;

    public long Dropped => Interlocked.Read(ref _dropped);

    public bool TryEnqueue(SemanticIntentShadowWork work)
    {
        if (_channel.Writer.TryWrite(work))
            return true;
        Interlocked.Increment(ref _dropped);
        return false;
    }
}

/// <summary>
/// Feature 196 task 1.9: entry → fast path → extractor (chunks, overflow passes, call budget, timeout, circuit) →
/// validator → plan. Mode Off does nothing; Shadow only queues a reading; Canary decides for the cohort; Primary for all.
/// The layer never runs a financial tool, writes state or charges credits: the caller executes the plan.
/// </summary>
public sealed class SemanticIntentCoordinator(
    SemanticIntentOptions options,
    IIntentDomainPackRegistry registry,
    SemanticIntentCircuit circuit,
    SemanticIntentShadowQueue shadowQueue,
    IIntentExtractor? extractor = null,
    ISemanticIntentTelemetrySink? telemetry = null)
{
    public SemanticIntentMode Mode => options.Mode;

    public async Task<SemanticIntentDecision> DecideAsync(IntentTurnContext turn, CancellationToken cancellationToken)
    {
        if (options.Mode == SemanticIntentMode.Off || string.IsNullOrWhiteSpace(turn.Message))
            return SemanticIntentDecision.Off;

        IIntentDomainPack? pack = null;
        var detection = IntentDetection.None;
        foreach (var candidate in registry.Packs)
        {
            var seen = candidate.Detect(turn);
            if (!seen.InDomain) continue;
            pack = candidate;
            detection = seen;
            break;
        }

        if (pack is null)
            return new SemanticIntentDecision(SemanticIntentOutcome.NotInDomain, options.Mode, detection);

        if (turn.GateMatched && !detection.Complex)
        {
            Record(turn, pack, detection, SemanticIntentOutcome.FastPath, shadow: false, analysis: null, latency: 0);
            return new SemanticIntentDecision(SemanticIntentOutcome.FastPath, options.Mode, detection);
        }

        var decides = options.Mode == SemanticIntentMode.Primary ||
                      options.Mode == SemanticIntentMode.Canary && InCanaryCohort(turn.ActorId);
        if (!decides)
        {
            var queued = shadowQueue.TryEnqueue(new SemanticIntentShadowWork(pack, detection, turn));
            if (!queued)
                Record(turn, pack, detection, SemanticIntentOutcome.ShadowDropped, shadow: true, analysis: null, latency: 0);
            return new SemanticIntentDecision(
                queued ? SemanticIntentOutcome.ShadowQueued : SemanticIntentOutcome.ShadowDropped, options.Mode, detection);
        }

        var analysis = await AnalyzeAsync(pack, detection, turn, shadow: false, cancellationToken);
        return new SemanticIntentDecision(SemanticIntentOutcome.Planned, options.Mode, detection, analysis);
    }

    /// <summary>Extraction, validation and plan only (used by Primary/Canary and by the Shadow reader).</summary>
    public async Task<SemanticIntentAnalysis> AnalyzeAsync(
        IIntentDomainPack pack, IntentDetection detection, IntentTurnContext turn, bool shadow, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var calls = new List<IntentCallUsage>();
        var unread = new List<string>();
        string? fallback = null;
        bool? schemaValid = null;
        IntentEnvelope? envelope = null;
        var chunks = IntentChunker.Split(turn.Message, options.ModelInputBudgetCharacters).ToList();
        var chunkCount = chunks.Count;
        var passes = 0;

        if (extractor is null)
            fallback = "no_extractor";
        else if (circuit.IsOpen)
            fallback = "circuit_open";
        else
        {
            var systemPrompt = IntentSchemaBuilder.SystemPrompt(pack, options.MaxIntentsPerResponse);
            var schema = IntentSchemaBuilder.Schema(pack, options.MaxIntentsPerResponse);
            var callsLeft = options.MaxCallsPerTurn;
            for (var index = 0; index < chunks.Count && fallback is null; index++)
            {
                var alreadyRead = new List<string>();
                while (true)
                {
                    if (callsLeft == 0)
                    {
                        unread.Add(chunks[index]);
                        break;
                    }

                    callsLeft--;
                    passes++;
                    var outcome = await CallAsync(pack, turn, chunks[index], alreadyRead, systemPrompt, schema, calls, cancellationToken);
                    if (outcome.Truncated && chunks[index].Length >= 200 && callsLeft > 0)
                    {
                        // C6: the output did not fit; read the chunk in two halves.
                        var halves = IntentChunker.Split(chunks[index], (chunks[index].Length + 1) / 2);
                        chunks.RemoveAt(index);
                        chunks.InsertRange(index, halves);
                        chunkCount = chunks.Count;
                        index--;
                        break;
                    }

                    if (outcome.Truncated)
                    {
                        unread.Add(chunks[index]);
                        break;
                    }

                    if (outcome.Failure is { } failure)
                    {
                        fallback = failure;
                        schemaValid = outcome.SchemaInvalid ? false : schemaValid;
                        break;
                    }

                    schemaValid = true;
                    envelope = envelope is null ? outcome.Envelope! : envelope.Append(outcome.Envelope!);
                    if (outcome.Envelope!.Overflow.Any && callsLeft > 0)
                    {
                        alreadyRead.AddRange(outcome.Envelope.Intents.Select(intent => intent.Type));
                        continue;
                    }

                    if (outcome.Envelope.Overflow.Any)
                        unread.Add(chunks[index]);
                    break;
                }
            }

            // An envelope with no intents is the model saying the message is not a question of this pack: kept as is,
            // the plan is empty and today's route answers.
        }

        IntentExtractionPath path;
        if (fallback is not null || envelope is null)
        {
            fallback ??= "no_reading";
            envelope = pack.ExtractDeterministic(turn.Message, turn);
            path = IntentExtractionPath.Deterministic;
            unread.Clear();
        }
        else if (unread.Count > 0)
        {
            // The call budget ended before the whole message was read: the fixed rules read the rest, named in the answer.
            foreach (var part in unread)
                envelope = envelope.Append(pack.ExtractDeterministic(part, turn));
            path = IntentExtractionPath.Mixed;
        }
        else
            path = passes > 1 ? IntentExtractionPath.LlmChunked : IntentExtractionPath.Llm;

        var validation = IntentValidator.Validate(pack, envelope, turn);
        var plan = pack.BuildPlan(validation.Reading, turn, options.ExecutionLimit) with { Dropped = validation.Dropped };
        var lowConfidence = path is IntentExtractionPath.Llm or IntentExtractionPath.LlmChunked &&
                            envelope.Confidence < options.LowConfidence;
        var analysis = new SemanticIntentAnalysis(pack.Code, detection, validation, plan, path, fallback, calls, chunkCount, unread, lowConfidence);
        var elapsed = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        Record(turn, pack, detection, SemanticIntentOutcome.Planned, shadow, analysis, elapsed, schemaValid);
        return analysis;
    }

    private sealed record CallOutcome(IntentEnvelope? Envelope, string? Failure, bool Truncated, bool SchemaInvalid);

    private async Task<CallOutcome> CallAsync(
        IIntentDomainPack pack,
        IntentTurnContext turn,
        string text,
        IReadOnlyList<string> alreadyRead,
        string systemPrompt,
        string schema,
        List<IntentCallUsage> calls,
        CancellationToken cancellationToken)
    {
        var request = new IntentExtractionRequest(
            pack.Code,
            IntentSchemaBuilder.ContractName(pack),
            systemPrompt,
            schema,
            IntentSchemaBuilder.RequiredFields,
            IntentSchemaBuilder.UserMessage(text, turn.Today, turn.PreviousFrame, alreadyRead, JalaliDate(turn.Today)),
            turn.TenantId,
            turn.CorrelationId,
            string.IsNullOrWhiteSpace(options.ModelKey) ? null : options.ModelKey,
            options.MaxOutputTokens,
            string.IsNullOrWhiteSpace(options.ReasoningEffort) ? null : options.ReasoningEffort);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(options.TimeoutMilliseconds));
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await extractor!.ExtractAsync(request, timeout.Token);
            calls.Add(result.Usage);
            var envelope = IntentEnvelopeReader.TryRead(result.Json, out var error);
            if (envelope is null)
            {
                circuit.RecordFailure();
                return new CallOutcome(null, "invalid_output:" + error, false, true);
            }

            circuit.RecordSuccess();
            return new CallOutcome(envelope, null, false, false);
        }
        catch (IntentExtractionException exception)
        {
            calls.Add(exception.Usage ?? new IntentCallUsage(null, null, null, null, null, Stopwatch.GetElapsedTime(started), FailureCode: exception.Code));
            if (exception.Truncated)
                return new CallOutcome(null, null, true, false);
            circuit.RecordFailure();
            return new CallOutcome(null, "provider:" + exception.Code, false, false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            calls.Add(new IntentCallUsage(null, null, null, null, null, Stopwatch.GetElapsedTime(started), FailureCode: "timeout"));
            circuit.RecordFailure();
            return new CallOutcome(null, "timeout", false, false);
        }
    }

    private bool InCanaryCohort(Guid actorId)
    {
        if (options.CanaryPercent <= 0) return false;
        if (options.CanaryPercent >= 100) return true;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("semantic-intent:" + actorId.ToString("N")));
        return BitConverter.ToUInt32(hash, 0) % 100 < options.CanaryPercent;
    }

    private static string JalaliDate(DateOnly date)
    {
        var calendar = new PersianCalendar();
        var time = date.ToDateTime(TimeOnly.MinValue);
        return string.Create(CultureInfo.InvariantCulture,
            $"{calendar.GetYear(time):0000}/{calendar.GetMonth(time):00}/{calendar.GetDayOfMonth(time):00}");
    }

    public static string QueryHash(string message) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(IntentEvidence.Normalize(message))))[..16].ToLowerInvariant();

    private void Record(
        IntentTurnContext turn,
        IIntentDomainPack pack,
        IntentDetection detection,
        SemanticIntentOutcome outcome,
        bool shadow,
        SemanticIntentAnalysis? analysis,
        long latency,
        bool? schemaValid = null)
    {
        if (telemetry is null) return;
        var plan = analysis?.Plan;
        telemetry.Record(new SemanticIntentTelemetry(
            turn.CorrelationId,
            QueryHash(turn.Message),
            options.Mode,
            shadow,
            pack.Code,
            detection.Entry,
            outcome,
            analysis?.Path ?? IntentExtractionPath.None,
            analysis?.Calls.Count ?? 0,
            analysis?.Chunks ?? 0,
            analysis?.Calls ?? [],
            schemaValid,
            analysis?.Validation.HallucinatedFields ?? 0,
            analysis?.Validation.Dropped.Count ?? 0,
            plan?.Steps.Count ?? 0,
            plan?.Executed.Count ?? 0,
            plan?.PrimaryStep?.IntentType,
            plan?.PrimaryStep?.CapabilityCode,
            analysis?.FallbackReason,
            circuit.State,
            latency,
            analysis?.UnreadParts.Select(part => part.Length.ToString(CultureInfo.InvariantCulture) + " chars").ToArray() ?? [],
            analysis?.LowConfidence ?? false,
            shadowQueue.Dropped,
            turn.TenantId,
            turn.ConversationId,
            turn.StartedAt));
    }
}
