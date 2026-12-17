using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using FinancialCopilot.Application.AI.Orchestration.ScreenPaging;
using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Middleware;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.AI.GroundedAnalysis;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Billing;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.Memory;
using FinancialCopilot.Application.Notifications;
using FinancialCopilot.Application.Scanner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using static FinancialCopilot.API.Controllers.AiFacadeHttpMapper;

namespace FinancialCopilot.API.Controllers;

[ApiController]
[Route("api/ai/v1")]
[Authorize(Policy = AuthorizationPolicies.AiFacade)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class AiFacadeController(
    ICurrentActorContext actorContext,
    IAiQueryOrchestrationService orchestrationService,
    IConversationRepository conversationRepository,
    IMessageRepository messageRepository,
    IAlertHistoryUseCases alertHistory,
    ICapabilityGuidanceService guidanceService,
    // Change «sol-deep-analysis-web-search», OQ-113 (a): registered with the V2 workflow only.
    GroundedAnalysisHintFactory? groundedAnalysisHints = null,
    TimeProvider? timeProvider = null,
    // Feature 159 change «standalone-valuation-gauge-cards»: what the symbol menu may offer.
    IChatCapabilityAvailability? capabilityAvailability = null,
    Feature154RoutingScope? routingScope = null,
    // Change «option-starter-card-switch»: whether the new-chat option card is offered.
    FinancialCopilot.Application.FinancialData.Options.OptionAnswersOptions? optionAnswers = null,
    // Feature 174: whether the entry points of the practice page are shown.
    FinancialCopilot.Application.OptionPractice.OptionPracticeOptions? optionPractice = null,
    // Feature 183: the questions the assistant answers now.
    IAskableQuestionCatalog? askableQuestions = null,
    // Feature 210: filter answers in pages of ten from the stored answer.
    ScreenResultPaging? screenPaging = null,
    // Owner 2026-12-16: one credit per web answer picture.
    FinancialCopilot.Application.AI.Orchestration.AnswerPictures.AnswerPictureCharging? answerPictures = null) : ControllerBase
{
    [HttpGet("capabilities/guidance")]
    public ActionResult<IReadOnlyCollection<CapabilityStarterPromptHttpResponse>> GetCapabilityGuidance(
        [FromQuery] string language = "fa")
    {
        var safeLanguage = language.Equals("en", StringComparison.OrdinalIgnoreCase) ? "en" : "fa";
        return Ok(guidanceService.StarterPrompts(safeLanguage)
            .Select(item => new CapabilityStarterPromptHttpResponse(
                item.CapabilityCode, item.LocalizedLabel, item.Example, item.RegistryVersion))
            .ToArray());
    }

    /// <summary>
    /// Feature 159 change «standalone-valuation-gauge-cards»: optional chat capabilities evaluated on the server, so the
    /// client shows a shortcut only when the same request would be answered (V2, flag on, CyclicalWaves source).
    /// </summary>
    [HttpGet("capabilities/availability")]
    public ActionResult<ChatCapabilityAvailabilityHttpResponse> GetCapabilityAvailability()
    {
        var optionComparison = IsOffered(CapabilityExecutionRoutes.OptionComparison, OptionComparisonCapability.Code);
        return Ok(new ChatCapabilityAvailabilityHttpResponse(
            ValuationGaugeCards: IsOffered(CapabilityExecutionRoutes.ValuationGauges, ValuationGaugeCapability.Code),
            OptionComparison: optionComparison,
            OptionComparisonStarterCard: optionAnswers?.ShowsStarterCard(optionComparison) == true,
            OptionContractAnalysis: IsOffered(CapabilityExecutionRoutes.OptionContractAnalysis, OptionAnalyticsCapability.ContractAnalysisCode),
            OptionVolatility: IsOffered(CapabilityExecutionRoutes.OptionVolatility, OptionAnalyticsCapability.VolatilityCode),
            OptionScenario: IsOffered(CapabilityExecutionRoutes.OptionScenario, OptionAnalyticsCapability.ScenarioCode),
            OptionScreen: IsOffered(CapabilityExecutionRoutes.OptionScreen, OptionAnalyticsCapability.ScreenCode),
            ProductionSalesTrend: IsOffered(CapabilityExecutionRoutes.ProductionSalesTrend, ProductionSalesTrendCapability.Code),
            OptionPractice: optionPractice?.Enabled == true,
            OptionAnswerRefresh: optionAnswers?.RefreshEnabled == true,
            OptionAnswerRefreshGapSeconds: optionAnswers?.RefreshEnabled == true ? optionAnswers.RefreshMinimumGapSeconds : 0,
            FundPortfolio: IsOffered(CapabilityExecutionRoutes.FundPortfolio, FundPortfolioCapability.Code),
            MajorShareholders: IsOffered(CapabilityExecutionRoutes.MajorShareholders, MajorShareholdersCapability.Code),
            OptionUnderlyings: IsOffered(CapabilityExecutionRoutes.OptionUnderlyings, OptionAnalyticsCapability.UnderlyingsCode),
            OptionHedge: IsOffered(CapabilityExecutionRoutes.OptionHedge, OptionAnalyticsCapability.HedgeCode),
            TechnicalOverview: IsOffered(CapabilityExecutionRoutes.TechnicalOverview, TechnicalOverviewCapability.Code)));
    }

    /// <summary>
    /// Feature 183: the askable question catalog. The web and phone pages show it; the Telegram bot and the help reply
    /// read the same catalog on the server.
    /// </summary>
    [HttpGet("questions/catalog")]
    public ActionResult<AskableQuestionCatalogHttpResponse> GetAskableQuestionCatalog() =>
        Ok(AskableQuestionCatalogHttpResponse.From(askableQuestions?.Read() ?? AskableQuestionCatalogView.Empty));

    private bool IsOffered(string executionRoute, string capabilityCode) =>
        ChatCapabilityOffer.IsV2Available(routingScope, capabilityAvailability, executionRoute, capabilityCode);

    [HttpPost("query")]
    public async Task<ActionResult<AiQueryHttpResponse>> Query(
        [FromBody] AiQueryHttpRequest httpRequest,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(httpRequest.Message))
        {
            ModelState.AddModelError(nameof(httpRequest.Message), "Message is required.");
            return ValidationProblem(ModelState);
        }

        if (httpRequest.IdempotencyKey == Guid.Empty)
        {
            ModelState.AddModelError(nameof(httpRequest.IdempotencyKey), "IdempotencyKey must be a non-empty GUID.");
            return ValidationProblem(ModelState);
        }

        if (!TryMapAnalysisOptions(httpRequest.AnalysisOptions, out var analysisOptions))
        {
            ModelState.AddModelError(nameof(httpRequest.AnalysisOptions), "AnalysisOptions.Depth must be 'simple' or 'deep'.");
            return ValidationProblem(ModelState);
        }

        var actor = actorContext.Actor;
        var correlationId = HttpContext.TraceIdentifier;
        // Keep the legacy optional field usable while returning the generated key so clients can
        // persist it for future retries. First-party chat clients send their stable key directly.
        var billingOperationId = httpRequest.IdempotencyKey ?? Guid.NewGuid();
        Response.Headers["Idempotency-Key"] = billingOperationId.ToString("D");

        var message = httpRequest.Message;
        if (httpRequest.Context?.AlertId is Guid alertId)
        {
            var alertContext = await alertHistory.BuildAiContextAsync(actor, alertId, cancellationToken);
            if (alertContext is null) return NotFound();
            message = $"{alertContext}\n\nUser question:\n{httpRequest.Message}";
        }

        // Feature 210: a first-party chat that pages filter answers asks once for every row it may open (up to
        // ScreenPagingPolicy.MaxRows) and shows ten; partner API clients keep their own paging.
        var pagesScreens = httpRequest.ScreenPaging && screenPaging is not null && actor.ApiClientId is null;
        AiQueryResponse result;
        try
        {
            result = await orchestrationService.ExecuteAsync(
                new AiQueryRequest(
                    message,
                    actor.TenantId,
                    actor.ActorId,
                    correlationId,
                    httpRequest.ConversationId,
                    actor.UserId,
                    actor.ApiClientId,
                    ScannerPage: pagesScreens ? 1 : Math.Max(1, httpRequest.ScannerPage),
                    ScannerPageSize: pagesScreens ? ScreenPagingPolicy.MaxRows : Math.Clamp(httpRequest.ScannerPageSize, 1, 100),
                    DisclosurePage: Math.Max(1, httpRequest.DisclosurePage),
                    ActorType: actor.ActorType,
                    AuthenticationMode: actor.AuthenticationMode,
                    Context: httpRequest.Context is null
                        ? null
                        : new AiQueryContext(httpRequest.Context.InsightEventId, httpRequest.Context.AlertId),
                    OriginalUserMessage: httpRequest.Message,
                    SuggestedActionId: httpRequest.SuggestedActionId,
                    BillingOperationId: billingOperationId,
                    AnalysisOptions: analysisOptions),
                cancellationToken);
        }
        catch (BillingIdempotencyConflictException)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Idempotency key conflict",
                Detail = "This idempotency key has already been used with a different request payload."
            });
        }
        catch (ConversationNotFoundException)
        {
            return NotFound();
        }

        if (!pagesScreens)
            return Ok(MapQueryResponse(result));
        try
        {
            var (firstPage, page) = await screenPaging!.CaptureAsync(result, actor.TenantId, actor.ActorId, cancellationToken);
            return Ok(MapQueryResponse(firstPage) with { ScreenPage = MapScreenPage(page) });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The answer is already stored and charged: show its first page without further pages rather than fail it.
            HttpContext.RequestServices.GetService<ILogger<AiFacadeController>>()?.LogWarning(
                exception,
                "Feature 210: paging state of message {AssistantMessageId} was not saved; the answer shows one page.",
                result.AssistantMessageId);
            return Ok(MapQueryResponse(ScreenResultPaging.FirstPageOnly(result)));
        }
    }

    /// <summary>
    /// Owner 2026-12-16: charges one credit before the web makes an answer picture (copy, share or chart download); a
    /// comparison card's picture costs one per symbol (change «card-v2», read from the stored answer). The
    /// web sends one key per tap, so a retry of the tap is charged once; a short balance returns the insufficient-credit
    /// problem (402).
    /// </summary>
    [HttpPost("answer-pictures")]
    public async Task<ActionResult<AnswerPictureChargeHttpResponse>> ChargeAnswerPicture(
        [FromBody] AnswerPictureChargeHttpRequest httpRequest,
        CancellationToken cancellationToken)
    {
        if (!FinancialCopilot.Application.AI.Orchestration.AnswerPictures.AnswerPictureBillingPolicy.IsValidKey(httpRequest.PictureKey))
        {
            ModelState.AddModelError(nameof(httpRequest.PictureKey), "PictureKey must be 1 to 200 printable characters.");
            return ValidationProblem(ModelState);
        }

        if (answerPictures is null)
            return NotFound();
        var actor = actorContext.Actor;
        var credits = await answerPictures.ChargeAsync(
            new FinancialCopilot.Application.AI.Orchestration.AnswerPictures.AnswerPictureCaller(
                actor.TenantId, actor.ActorId, actor.UserId, actor.ApiClientId, HttpContext.TraceIdentifier),
            httpRequest.PictureKey,
            httpRequest.MessageId,
            cancellationToken);
        return Ok(new AnswerPictureChargeHttpResponse(
            FinancialCopilot.Application.AI.Orchestration.AnswerPictures.AnswerPictureBillingPolicy.CreditsPerPicture, credits));
    }

    /// <summary>
    /// Feature 210: opens the next ten rows of one filter answer, read from the stored answer (no new run, no message, no
    /// model call) and charged <see cref="ScreenPagingPolicy.CreditsPerPage"/> credits. The idempotency key makes a retry
    /// or a double tap return the same rows with one charge.
    /// </summary>
    [HttpPost("conversations/{conversationId:guid}/messages/{messageId:guid}/screen-pages")]
    public async Task<ActionResult<ScreenPageRowsHttpResponse>> OpenScreenPage(
        Guid conversationId,
        Guid messageId,
        [FromBody] ScreenPageHttpRequest httpRequest,
        CancellationToken cancellationToken)
    {
        if (httpRequest.IdempotencyKey == Guid.Empty)
        {
            ModelState.AddModelError(nameof(httpRequest.IdempotencyKey), "IdempotencyKey must be a non-empty GUID.");
            return ValidationProblem(ModelState);
        }

        if (screenPaging is null)
            return NotFound();
        var actor = actorContext.Actor;
        ScreenPageResult page;
        try
        {
            page = await screenPaging.OpenNextPageAsync(
                new ScreenPageCaller(actor.TenantId, actor.ActorId, actor.UserId, actor.ApiClientId, HttpContext.TraceIdentifier),
                conversationId,
                messageId,
                httpRequest.IdempotencyKey,
                cancellationToken);
        }
        catch (ScreenPageConflictException)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Page already opened",
                Detail = "Another request opened the next page of this answer first; reload the conversation."
            });
        }

        return page.Outcome switch
        {
            ScreenPageOutcome.Opened => Ok(new ScreenPageRowsHttpResponse(
                messageId,
                page.RankFrom,
                MapScreenPage(page.State)!,
                MapScannerTable(page.ScannerTable),
                page.TechnicalScreenCard)),
            ScreenPageOutcome.Expired => StatusCode(StatusCodes.Status410Gone, new ProblemDetails
            {
                Status = StatusCodes.Status410Gone,
                Title = "Screen result expired",
                Detail = "The saved rows of this answer have expired; ask the question again."
            }),
            ScreenPageOutcome.NoMoreRows => Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "No more rows",
                Detail = "Every saved row of this answer is already shown."
            }),
            _ => NotFound()
        };
    }

    [HttpPost("conversations")]
    public async Task<ActionResult<ConversationSummaryResponse>> CreateConversation(
        CancellationToken cancellationToken)
    {
        var actor = actorContext.Actor;
        var conversationId = await conversationRepository.CreateEmptyAsync(
            actor.TenantId,
            actor.ActorId,
            DateTimeOffset.UtcNow,
            cancellationToken);
        var summary = await conversationRepository.FindAsync(
            conversationId,
            actor.TenantId,
            actor.ActorId,
            cancellationToken);

        return CreatedAtAction(
            nameof(Conversation),
            new { conversationId },
            MapConversationSummary(summary!));
    }

    [HttpGet("conversations")]
    public async Task<ActionResult<IReadOnlyCollection<ConversationSummaryResponse>>> Conversations(
        [FromQuery] int limit = 20,
        [FromQuery] Guid? includeId = null,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > 100)
        {
            ModelState.AddModelError(nameof(limit), "Limit must be between 1 and 100.");
            return ValidationProblem(ModelState);
        }

        var actor = actorContext.Actor;
        // Feature 213: greeting-only conversations are hidden, except the open one named by includeId.
        var conversations = await conversationRepository.ListVisibleByActorAsync(
            actor.TenantId,
            actor.ActorId,
            limit,
            includeId,
            cancellationToken);

        return Ok(conversations.Select(MapConversationSummary).ToList());
    }

    [HttpGet("conversations/{conversationId:guid}")]
    public async Task<ActionResult<ConversationSummaryResponse>> Conversation(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var actor = actorContext.Actor;
        var summary = await conversationRepository.FindAsync(
            conversationId,
            actor.TenantId,
            actor.ActorId,
            cancellationToken);

        if (summary is null)
        {
            return NotFound();
        }

        return Ok(MapConversationSummary(summary));
    }

    [HttpGet("conversations/{conversationId:guid}/messages")]
    public async Task<ActionResult<ConversationDetailResponse>> Messages(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var actor = actorContext.Actor;
        var summary = await conversationRepository.FindAsync(
            conversationId,
            actor.TenantId,
            actor.ActorId,
            cancellationToken);

        if (summary is null)
        {
            return NotFound();
        }

        var messages = await messageRepository.ListByConversationAsync(
            conversationId,
            cancellationToken);

        var records = messages.ToList();
        // Feature 210: a paged filter answer shows the rows its owner opened, with its paging state.
        var pages = screenPaging is null
            ? null
            : await screenPaging.ApplyToStoredAsync(actor.TenantId, actor.ActorId, records, cancellationToken);
        var mapped = records.Select(MapMessage).ToList();
        if (pages is { Count: > 0 })
        {
            for (var index = 0; index < records.Count; index++)
            {
                if (pages.TryGetValue(records[index].MessageId, out var state) && mapped[index].AssistantContent is { } content)
                    mapped[index] = mapped[index] with { AssistantContent = content with { ScreenPage = MapScreenPage(state) } };
            }
        }

        await AttachLatestAnalysisHintAsync(actor, conversationId, records, mapped, cancellationToken);

        return Ok(new ConversationDetailResponse(
            summary.ConversationId,
            summary.StartedAt,
            summary.UpdatedAt,
            mapped));
    }

    /// <summary>
    /// OQ-113 (a): a reloaded conversation shows the same analysis settings and 163 offer as the live answer. Only the
    /// latest assistant message carries the hint; the policy (stored availability, offer expiry, current prices and
    /// balance) is <see cref="GroundedAnalysisHintFactory.ForSavedAnswerAsync"/>.
    /// </summary>
    private async Task AttachLatestAnalysisHintAsync(
        CurrentActor actor,
        Guid conversationId,
        IReadOnlyList<MessageRecord> messages,
        List<MessageResponse> mapped,
        CancellationToken cancellationToken)
    {
        if (groundedAnalysisHints is not { Enabled: true }) return;
        var index = messages.Count - 1;
        while (index >= 0 && messages[index].Role != MessageRole.Assistant) index--;
        if (index < 0 || messages[index].AssistantPayload is not { } payload || mapped[index].AssistantContent is not { } content)
            return;

        var caller = new AiQueryRequest(
            string.Empty,
            actor.TenantId,
            actor.ActorId,
            HttpContext.TraceIdentifier,
            conversationId,
            actor.UserId,
            actor.ApiClientId,
            ActorType: actor.ActorType,
            AuthenticationMode: actor.AuthenticationMode);
        var hint = await groundedAnalysisHints.ForSavedAnswerAsync(
            caller, payload, (timeProvider ?? TimeProvider.System).GetUtcNow(), cancellationToken);
        if (hint is not null)
            mapped[index] = mapped[index] with { AssistantContent = content with { GroundedAnalysis = MapGroundedAnalysisHint(hint) } };
    }

    [HttpDelete("conversations/{conversationId:guid}")]
    public async Task<IActionResult> DeleteConversation(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var actor = actorContext.Actor;
        var deleted = await conversationRepository.DeleteAsync(
            conversationId,
            actor.TenantId,
            actor.ActorId,
            cancellationToken);

        return deleted ? NoContent() : NotFound();
    }

    // Change «sol-deep-analysis-web-search» (FR-4): only the depth and web choice cross the boundary; never an amount.
    private static bool TryMapAnalysisOptions(AnalysisOptionsHttpRequest? options, out AnalysisOptionsRequest? mapped)
    {
        mapped = null;
        if (options is null) return true;
        AnalysisDepth? depth = null;
        if (!string.IsNullOrWhiteSpace(options.Depth))
        {
            if (string.Equals(options.Depth, "simple", StringComparison.OrdinalIgnoreCase)) depth = AnalysisDepth.Simple;
            else if (string.Equals(options.Depth, "deep", StringComparison.OrdinalIgnoreCase)) depth = AnalysisDepth.Deep;
            else return false;
        }

        mapped = new AnalysisOptionsRequest(
            depth,
            options.WebSearch,
            string.IsNullOrWhiteSpace(options.PricingVersion) ? null : options.PricingVersion.Trim());
        return true;
    }
}
