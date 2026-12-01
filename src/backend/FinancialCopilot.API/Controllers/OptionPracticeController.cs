using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Domain.OptionPractice;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 174: practice with virtual money on stored option data. Web users only, each on their own account; 503 while
/// the switch is off. No provider or model call, no credit.
/// </summary>
[ApiController]
[Route("api/v1/option-practice/me")]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class OptionPracticeController(
    ICurrentActorContext actorContext,
    OptionPracticeOptions options,
    IOptionPracticeUseCases practice) : ControllerBase
{
    /// <summary>What the user types to erase their practice data.</summary>
    public const string EraseConfirmation = "حذف";

    public const int DefaultPageSize = 20;

    private Guid Tenant => actorContext.Actor.TenantId;
    private Guid Actor => actorContext.Actor.ActorId;

    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.OptionPracticeReadSelf)]
    public async Task<ActionResult<OptionPracticeResponse>> Get(CancellationToken cancellationToken)
    {
        if (Off() is { } off) return off;
        return await practice.GetAsync(Tenant, Actor, cancellationToken) is { } view
            ? Ok(OptionPracticeResponse.From(view))
            : Failure(StatusCodes.Status404NotFound, "not_started");
    }

    /// <summary>Starts the account; starting again returns the same account.</summary>
    [HttpPost("account")]
    [Authorize(Policy = AuthorizationPolicies.OptionPracticeWriteSelf)]
    [EnableRateLimiting(RateLimitPolicies.OptionPracticeWrite)]
    public async Task<ActionResult<OptionPracticeResponse>> Start(CancellationToken cancellationToken)
    {
        if (Off() is { } off) return off;
        return Ok(OptionPracticeResponse.From(await practice.StartAsync(Tenant, Actor, cancellationToken)));
    }

    /// <summary>Terms, last stored book and figures of a contract, and the date an order placed now would be judged on.</summary>
    [HttpGet("quote")]
    [Authorize(Policy = AuthorizationPolicies.OptionPracticeReadSelf)]
    public async Task<ActionResult<OptionPracticeQuoteResponse>> Quote([FromQuery] string contract, CancellationToken cancellationToken)
    {
        if (Off() is { } off) return off;
        if (string.IsNullOrWhiteSpace(contract) || contract.Length > 64) return Failure(StatusCodes.Status404NotFound, "unknown_contract");
        return await practice.QuoteAsync(contract, cancellationToken) is { } view
            ? Ok(OptionPracticeQuoteResponse.From(view))
            : Failure(StatusCodes.Status404NotFound, "unknown_contract");
    }

    /// <summary>Places a limit order. 201 with the order; 422 with a reason code when it is refused.</summary>
    [HttpPost("orders")]
    [Authorize(Policy = AuthorizationPolicies.OptionPracticeWriteSelf)]
    [EnableRateLimiting(RateLimitPolicies.OptionPracticeWrite)]
    public Task<ActionResult<OptionPracticeOrderResponse>> Place(
        PlaceOptionPracticeOrderRequest request, CancellationToken cancellationToken) =>
        WriteAsync<OptionPracticeOrderResponse>(async () =>
        {
            var outcome = await practice.PlaceAsync(
                new PlacePracticeOrderCommand(
                    Tenant, Actor, request.Action == "sell" ? PracticeOrderAction.Sell : PracticeOrderAction.Buy,
                    request.ContractSymbol.Trim(), request.Quantity, request.LimitPrice, request.Reason, request.IdempotencyKey),
                cancellationToken);
            return outcome.Failure == PracticeFailure.None
                ? StatusCode(
                    outcome.Replayed ? StatusCodes.Status200OK : StatusCodes.Status201Created,
                    OptionPracticeOrderResponse.From(outcome.Order!))
                : Failure(outcome.Failure, outcome.Rejection);
        });

    /// <summary>Cancels a pending order. 409 when it was already decided, or its close may already be known.</summary>
    [HttpDelete("orders/{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.OptionPracticeWriteSelf)]
    [EnableRateLimiting(RateLimitPolicies.OptionPracticeWrite)]
    public Task<ActionResult<OptionPracticeOrderResponse>> Cancel(Guid id, CancellationToken cancellationToken) =>
        WriteAsync<OptionPracticeOrderResponse>(async () =>
        {
            var outcome = await practice.CancelAsync(Tenant, Actor, id, cancellationToken);
            return outcome.Failure == PracticeFailure.None
                ? Ok(OptionPracticeOrderResponse.From(outcome.Order!))
                : Failure(outcome.Failure, outcome.Rejection);
        });

    /// <summary>Files the exercise request. 422 <c>loss_not_accepted</c> carries the estimate the user has to accept.</summary>
    [HttpPut("positions/{id:guid}/exercise-request")]
    [Authorize(Policy = AuthorizationPolicies.OptionPracticeWriteSelf)]
    [EnableRateLimiting(RateLimitPolicies.OptionPracticeWrite)]
    public Task<ActionResult<OptionPracticeExerciseResponse>> RequestExercise(
        Guid id, OptionPracticeExerciseRequest request, CancellationToken cancellationToken) =>
        WriteAsync<OptionPracticeExerciseResponse>(async () =>
        {
            var outcome = await practice.RequestExerciseAsync(Tenant, Actor, id, request.AcceptLoss, cancellationToken);
            return outcome.Failure == PracticeFailure.None
                ? Ok(new OptionPracticeExerciseResponse(id, true, outcome.Estimate?.Amount))
                : Failure(outcome.Failure, outcome.Rejection, outcome.Estimate);
        });

    [HttpDelete("positions/{id:guid}/exercise-request")]
    [Authorize(Policy = AuthorizationPolicies.OptionPracticeWriteSelf)]
    [EnableRateLimiting(RateLimitPolicies.OptionPracticeWrite)]
    public Task<ActionResult<OptionPracticeExerciseResponse>> WithdrawExercise(Guid id, CancellationToken cancellationToken) =>
        WriteAsync<OptionPracticeExerciseResponse>(async () =>
        {
            var outcome = await practice.WithdrawExerciseAsync(Tenant, Actor, id, cancellationToken);
            return outcome.Failure == PracticeFailure.None
                ? Ok(new OptionPracticeExerciseResponse(id, false, null))
                : Failure(outcome.Failure, outcome.Rejection);
        });

    /// <summary>One page of <c>orders</c>, <c>events</c>, <c>ledger</c> or <c>records</c>, newest first, at most 50 items.</summary>
    [HttpGet("history")]
    [Authorize(Policy = AuthorizationPolicies.OptionPracticeReadSelf)]
    public async Task<ActionResult<OptionPracticeHistoryResponse>> History(
        [FromQuery] string kind, [FromQuery] string? cursor, [FromQuery] int? take, CancellationToken cancellationToken)
    {
        if (Off() is { } off) return off;
        PracticeHistoryKind? wanted = kind switch
        {
            "orders" => PracticeHistoryKind.Orders,
            "events" => PracticeHistoryKind.Events,
            "ledger" => PracticeHistoryKind.Ledger,
            "records" => PracticeHistoryKind.Records,
            _ => null
        };
        if (wanted is null || cursor is { Length: > 64 }) return Failure(StatusCodes.Status400BadRequest, "bad_history_request");
        return await practice.HistoryAsync(Tenant, Actor, wanted.Value, cursor, take ?? DefaultPageSize, cancellationToken) is { } page
            ? Ok(OptionPracticeHistoryResponse.From(page))
            : Failure(StatusCodes.Status404NotFound, "not_started");
    }

    /// <summary>Closes the cycle and starts the next one with the full balance; once in 30 days.</summary>
    [HttpPost("reset")]
    [Authorize(Policy = AuthorizationPolicies.OptionPracticeWriteSelf)]
    [EnableRateLimiting(RateLimitPolicies.OptionPracticeWrite)]
    public Task<ActionResult<OptionPracticeResponse>> Reset(
        OptionPracticeResetRequest request, CancellationToken cancellationToken) =>
        WriteAsync<OptionPracticeResponse>(async () =>
        {
            var outcome = await practice.ResetAsync(Tenant, Actor, request.Cycle, cancellationToken);
            return outcome.Failure == PracticeFailure.None
                ? Ok(OptionPracticeResponse.From(outcome.View!))
                : Failure(outcome.Failure, outcome.Rejection);
        });

    /// <summary>Erases every row of the user's practice, after the typed confirmation. Always allowed.</summary>
    [HttpDelete]
    [Authorize(Policy = AuthorizationPolicies.OptionPracticeWriteSelf)]
    [EnableRateLimiting(RateLimitPolicies.OptionPracticeWrite)]
    public async Task<ActionResult> Erase([FromBody] OptionPracticeEraseRequest request, CancellationToken cancellationToken)
    {
        if (Off() is { } off) return off;
        if (request.Confirmation.Trim() != EraseConfirmation)
            return Failure(StatusCodes.Status422UnprocessableEntity, "confirmation_needed");
        await practice.EraseAsync(Tenant, Actor, cancellationToken);
        return NoContent();
    }

    private async Task<ActionResult<TResponse>> WriteAsync<TResponse>(Func<Task<ActionResult<TResponse>>> write)
    {
        if (Off() is { } off) return off;
        try
        {
            return await write();
        }
        catch (PracticeConcurrencyException)
        {
            return Failure(StatusCodes.Status409Conflict, "try_again");
        }
    }

    private ObjectResult? Off()
    {
        Response.Headers.CacheControl = "private, no-store";
        return options.Enabled ? null : Failure(StatusCodes.Status503ServiceUnavailable, "option_practice_off");
    }

    private ObjectResult Failure(PracticeFailure failure, PracticeRejection rejection, Rial? estimate = null) => failure switch
    {
        PracticeFailure.NotStarted => Failure(StatusCodes.Status404NotFound, "not_started"),
        PracticeFailure.UnknownContract => Failure(StatusCodes.Status404NotFound, "unknown_contract"),
        PracticeFailure.IdempotencyKeyReused => Failure(StatusCodes.Status409Conflict, "idempotency_key_reused"),
        _ => Failure(
            rejection switch
            {
                // Another user's object is not found either: it is looked for in the actor's own account only.
                PracticeRejection.OrderNotFound or PracticeRejection.NoOpenPosition => StatusCodes.Status404NotFound,
                PracticeRejection.OrderDecided or PracticeRejection.AwaitingJudgement or PracticeRejection.ExerciseClosed =>
                    StatusCodes.Status409Conflict,
                _ => StatusCodes.Status422UnprocessableEntity
            },
            OptionPracticeCodes.Snake(rejection), estimate)
    };

    private ObjectResult Failure(int status, string code, Rial? estimate = null)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status, title: "Option practice request was not accepted.");
        problem.Extensions["code"] = code;
        if (estimate is { } amount) problem.Extensions["estimate"] = amount.Amount;
        return new ObjectResult(problem) { StatusCode = status };
    }
}

/// <summary>
/// Feature 174: the operator's run and counts. Reads stored data only; a rerun changes nothing. It works while the page
/// is off, so the data can be brought up to date before opening it.
/// </summary>
[ApiController]
[Route("api/v1/admin/option-practice")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
public sealed class AdminOptionPracticeController(
    IRunPracticeEndOfDayUseCase endOfDay,
    IGetPracticeAdminSummaryUseCase summary,
    TimeProvider timeProvider,
    ILogger<AdminOptionPracticeController> logger) : ControllerBase
{
    /// <summary>Processes every account through <paramref name="date"/>, or through the newest end-of-day date.</summary>
    [HttpPost("end-of-day")]
    public async Task<ActionResult<OptionPracticeEndOfDayResponse>> RunEndOfDay([FromQuery] DateOnly? date, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "private, no-store";
        var today = timeProvider.Now().Date;
        var result = await endOfDay.ExecuteAsync(date is { } wanted && wanted < today ? wanted : today, cancellationToken);
        logger.LogInformation(
            "Admin {Actor} ran the option practice end-of-day of {Date}: {Processed} accounts, {Failed} failed, {Filled} filled, {Unfilled} unfilled, {Expiries} closed without a sale.",
            User.Identity?.Name ?? "unknown", result.Date, result.AccountsProcessed, result.AccountsFailed, result.OrdersFilled,
            result.OrdersUnfilled, result.Expiries);
        return Ok(OptionPracticeEndOfDayResponse.From(result));
    }

    [HttpGet("summary")]
    public async Task<ActionResult<OptionPracticeSummaryResponse>> Summary(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "private, no-store";
        return Ok(OptionPracticeSummaryResponse.From(await summary.ExecuteAsync(cancellationToken)));
    }
}
