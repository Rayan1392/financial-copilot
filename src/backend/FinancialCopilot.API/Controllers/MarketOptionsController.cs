using FinancialCopilot.API.Contracts;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FinancialCopilot.API.Controllers;

/// <summary>Feature 167: option chain of an underlying symbol and the call exercise ranking.</summary>
[ApiController]
[Route("api/v1/market/options")]
[Authorize(Policy = AuthorizationPolicies.MarketSummaryRead)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedActor)]
public sealed class MarketOptionsController(
    IOptionChainReader chainReader,
    CallExerciseRankingUseCase callExerciseRanking,
    IOptionComparisonUseCase comparisonUseCase,
    IOptionMarketSnapshotReader snapshotReader,
    OptionAnalyticsOptions? analyticsOptions = null,
    IOptionContractAnalyticsUseCase? contractAnalytics = null,
    IOptionChainAnalyticsUseCase? chainAnalytics = null,
    IUnderlyingVolatilityUseCase? volatility = null,
    IOptionScenarioUseCase? scenarios = null,
    IOptionScreenerUseCase? screener = null,
    IOptionUnderlyingsUseCase? underlyings = null,
    FinancialCopilot.Application.FinancialData.Options.Hedging.IProtectivePutHedgeUseCase? hedges = null,
    ILogger<MarketOptionsController>? logger = null) : ControllerBase
{
    /// <summary>
    /// Feature 188 part B: the protective put hedge optimizer for one holding (design B.8). POST only: the path holds
    /// only the public symbol; holding, prices, budget and loss limit stay in the body, are never logged and are never
    /// echoed (a 400 carries field codes only). <c>Cache-Control: no-store</c>. Not charged. 503 while
    /// <c>OptionAnalytics:HedgeEnabled</c> is off or when the stored book cannot be read in time; 404 for an underlying
    /// without listed puts; 409 without an underlying price.
    /// </summary>
    [HttpPost("{underlying}/hedge-plan")]
    public async Task<ActionResult<FinancialCopilot.Application.FinancialData.Options.Hedging.OptionHedgeAnalysis>> PostHedgePlan(
        string underlying,
        [FromBody] OptionHedgeHttpRequest? request,
        CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "no-store";
        if (analyticsOptions is not { HedgeEnabled: true } || hedges is null)
            return AnalyticsOff();

        if (OptionHedgeHttpMapping.TryMap(underlying, request, out var query) is { } invalid)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "The hedge request is not valid.", detail: invalid);

        FinancialCopilot.Application.FinancialData.Options.Hedging.OptionHedgeOutcome outcome;
        try
        {
            outcome = await hedges.ExecuteAsync(query!, cancellationToken);
        }
        catch (TimeoutException)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "The stored order book could not be read in time.");
        }

        if (outcome.Analysis is { } analysis)
        {
            // Counts, nodes, statuses and timing only; never an input value (AC-B14).
            logger?.LogInformation(
                "Hedge plan computed: {Expiries} expiries, {Items} items, {Nodes} nodes, guard {GuardFired}, emptiness {Emptiness}, {Duration} ms",
                analysis.Metrics.Expiries, analysis.Metrics.Items, analysis.Metrics.NodesUsed, analysis.Metrics.GuardFired,
                analysis.Emptiness, analysis.Metrics.DurationMilliseconds);
            return Ok(analysis);
        }

        return outcome.Failure switch
        {
            FinancialCopilot.Application.FinancialData.Options.Hedging.OptionHedgeFailure.NoOptionContracts => NotFound(),
            FinancialCopilot.Application.FinancialData.Options.Hedging.OptionHedgeFailure.NoUnderlyingPrice => Problem(
                statusCode: StatusCodes.Status409Conflict, title: "The underlying has no stored price."),
            FinancialCopilot.Application.FinancialData.Options.Hedging.OptionHedgeFailure.AmountReadingNeeded => Problem(
                statusCode: StatusCodes.Status400BadRequest, title: "The hedge request is not valid.", detail: "holding.reading_required"),
            _ => Problem(statusCode: StatusCodes.Status400BadRequest, title: "The hedge request is not valid.", detail: "holding.out_of_range")
        };
    }

    /// <summary>
    /// Feature 172: listed contracts filtered and ordered from the latest daily snapshot, with the current book and open
    /// interest. The same versioned payload as the assistant answer. Read-only, not charged; 503 while the screen switch
    /// is off, 422 for a filter outside its bounds, 404 without a snapshot or for an underlying without options.
    /// Ratios, volatilities, spreads and differences are fractions (0.05 = 5%).
    /// </summary>
    [HttpGet("screener")]
    public async Task<ActionResult<OptionAnalytics>> GetScreen(
        [FromQuery] OptionScreenHttpQuery query,
        CancellationToken cancellationToken = default)
    {
        if (analyticsOptions is not { ScreenEnabled: true } || screener is null)
            return AnalyticsOff();

        OptionRight? right = null;
        if (!string.IsNullOrWhiteSpace(query.Side))
        {
            if (Enum.TryParse<OptionRight>(query.Side, ignoreCase: true, out var parsedSide)) right = parsedSide;
            else ModelState.AddModelError(nameof(query.Side), "Side must be call or put.");
        }

        var moneyness = new List<OptionMoneyness>();
        foreach (var code in (query.Moneyness ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Enum.TryParse<OptionMoneyness>(code.Replace("_", string.Empty), ignoreCase: true, out var state)) moneyness.Add(state);
            else ModelState.AddModelError(nameof(query.Moneyness), "Moneyness must be in_the_money, at_the_money or out_of_the_money.");
        }

        OptionScreenSortKey? sortKey = null;
        if (!string.IsNullOrWhiteSpace(query.Sort))
        {
            if (Enum.TryParse<OptionScreenSortKey>(query.Sort.Replace("_", string.Empty), ignoreCase: true, out var key)) sortKey = key;
            else ModelState.AddModelError(nameof(query.Sort), "Unknown sort key.");
        }

        OptionScreenSortDirection? direction = null;
        if (!string.IsNullOrWhiteSpace(query.Direction))
        {
            if (Enum.TryParse<OptionScreenSortDirection>(query.Direction, ignoreCase: true, out var parsedDirection)) direction = parsedDirection;
            else ModelState.AddModelError(nameof(query.Direction), "Direction must be ascending or descending.");
        }

        if (!ModelState.IsValid)
            return Unprocessable();

        var rejections = OptionScreenCriteria.TryCreate(
            new OptionScreenRequestValues(
                right, query.MinDaysToExpiry, query.MaxDaysToExpiry, moneyness,
                query.MinAbsoluteDelta, query.MaxAbsoluteDelta, query.MinOpenInterest, query.MinTradeValue,
                query.MaxRelativeSpread, query.MinDepth, query.MinImpliedVolatility, query.MaxImpliedVolatility,
                query.MinImpliedToHistorical, query.MaxImpliedToHistorical, query.MinDifference, query.MaxDifference,
                sortKey, direction, query.Limit),
            out var criteria);
        if (criteria is null)
        {
            foreach (var rejection in rejections)
                ModelState.AddModelError(OptionAnalyticsCodes.Of(rejection.Field), OptionAnalyticsCodes.Of(rejection.Reason));
            return Unprocessable();
        }

        var outcome = await screener.ExecuteAsync(
            new OptionScreenQuery(criteria, string.IsNullOrWhiteSpace(query.Underlying) ? null : query.Underlying.Trim()),
            cancellationToken);
        return outcome.Analysis is { } analysis
            ? Ok(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Screen, Screen: analysis))
            : Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: outcome.Failure == OptionScreenFailure.NoOptionContracts
                    ? "No listed option contracts are stored for the underlying."
                    : "No daily option analytics snapshot is stored yet.",
                detail: OptionAnalyticsCodes.Of(outcome.Failure));
    }

    /// <summary>
    /// Feature 171: the P&amp;L grid of one position on a listed contract over underlying changes, valuation dates and
    /// volatility shifts, with fees. Read-only, not charged; 503 while the scenario switch is off.
    /// </summary>
    [HttpPost("scenarios")]
    public async Task<ActionResult<OptionScenarioAnalysis>> PostScenario(
        [FromBody] OptionScenarioHttpRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (analyticsOptions is not { ScenarioEnabled: true } || scenarios is null)
            return AnalyticsOff();
        var stance = OptionStance.Long;
        if (string.IsNullOrWhiteSpace(request?.Contract))
            ModelState.AddModelError("contract", "Contract symbol is required.");
        if (request?.Quantity is < 1 or > MaxQuantity)
            ModelState.AddModelError("quantity", $"Quantity must be between 1 and {MaxQuantity} contracts.");
        if (request?.EntryPrice is <= 0)
            ModelState.AddModelError("entryPrice", "Entry price must be positive.");
        if (!string.IsNullOrWhiteSpace(request?.Position))
        {
            switch (request.Position.Trim().ToLowerInvariant())
            {
                case "long": stance = OptionStance.Long; break;
                case "short": stance = OptionStance.Short; break;
                case "covered" or "covered_call": stance = OptionStance.Covered; break;
                default: ModelState.AddModelError("position", "Position must be long, short or covered_call."); break;
            }
        }

        if (!ModelState.IsValid)
            return Unprocessable();

        var outcome = await scenarios.ExecuteAsync(
            new OptionScenarioQuery(
                request!.Contract!,
                stance,
                request.Quantity ?? 1,
                request.EntryPrice,
                request.Moves,
                request.TargetPrices,
                request.Days,
                request.VolatilityShifts),
            cancellationToken);
        switch (outcome.Failure)
        {
            case OptionScenarioFailure.None:
                return Ok(outcome.Analysis);
            case OptionScenarioFailure.NoUnderlyingPrice or OptionScenarioFailure.NoVolatility or OptionScenarioFailure.NoRiskFreeRate:
                return Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "The stored data is not enough to compute the scenario.",
                    detail: OptionAnalyticsCodes.Of(outcome.Failure));
            case OptionScenarioFailure.AxesRejected:
                ModelState.AddModelError("axes", OptionAnalyticsCodes.Of(outcome.Rejection));
                return Unprocessable();
            case OptionScenarioFailure.NoEntryPrice:
                ModelState.AddModelError("entryPrice", "The contract has no market price today; give the entry price.");
                return Unprocessable();
            case OptionScenarioFailure.PositionNotForContract:
                ModelState.AddModelError("position", "A covered call needs a call contract.");
                return Unprocessable();
            default:
                return NotFound();
        }
    }

    /// <summary>
    /// Feature 170: every figure of one contract (price basis, theoretical value, IV, Greeks, break-even, leverages,
    /// flags). Not charged; reads stored data only. 503 while the contract analysis switch is off.
    /// </summary>
    [HttpGet("contracts/{symbol}/analytics")]
    public async Task<ActionResult<OptionContractAnalysis>> GetContractAnalytics(
        [FromRoute] string symbol,
        [FromQuery] int quantity = 1,
        CancellationToken cancellationToken = default)
    {
        if (analyticsOptions is not { ContractAnalysisEnabled: true } || contractAnalytics is null)
            return AnalyticsOff();
        if (string.IsNullOrWhiteSpace(symbol))
            ModelState.AddModelError(nameof(symbol), "Contract symbol is required.");
        if (quantity is < 1 or > MaxQuantity)
            ModelState.AddModelError(nameof(quantity), $"Quantity must be between 1 and {MaxQuantity} contracts.");
        if (!ModelState.IsValid)
            return Unprocessable();

        var outcome = await contractAnalytics.ExecuteAsync(new OptionContractAnalysisQuery(symbol, quantity), cancellationToken);
        return outcome.Failure == OptionAnalyticsFailure.None ? Ok(outcome.Analysis) : AnalyticsFailure(outcome.Failure);
    }

    /// <summary>Feature 170: the figures of every contract of one expiry (nearest by default) and side of an underlying.</summary>
    [HttpGet("analytics")]
    public async Task<ActionResult<OptionChainAnalysis>> GetChainAnalytics(
        [FromQuery] string? underlying,
        [FromQuery] DateOnly? expiry,
        [FromQuery] string? side,
        CancellationToken cancellationToken = default)
    {
        if (analyticsOptions is not { ContractAnalysisEnabled: true } || chainAnalytics is null)
            return AnalyticsOff();
        var requestedSide = OptionSide.Call;
        if (string.IsNullOrWhiteSpace(underlying))
            ModelState.AddModelError(nameof(underlying), "Underlying symbol is required.");
        if (!string.IsNullOrWhiteSpace(side) && !Enum.TryParse(side, ignoreCase: true, out requestedSide))
            ModelState.AddModelError(nameof(side), "Side must be call or put.");
        if (!ModelState.IsValid)
            return Unprocessable();

        var outcome = await chainAnalytics.ExecuteAsync(new OptionChainAnalysisQuery(underlying!, expiry, requestedSide), cancellationToken);
        return outcome.Failure == OptionAnalyticsFailure.None ? Ok(outcome.Analysis) : AnalyticsFailure(outcome.Failure);
    }

    /// <summary>Feature 170: HV 30/60/90 with their quality and the ATM IV of every listed expiry, calls and puts.</summary>
    [HttpGet("volatility")]
    public async Task<ActionResult<OptionVolatilityAnalysis>> GetVolatility(
        [FromQuery] string? underlying,
        CancellationToken cancellationToken = default)
    {
        if (analyticsOptions is not { VolatilityEnabled: true } || volatility is null)
            return AnalyticsOff();
        if (string.IsNullOrWhiteSpace(underlying))
        {
            ModelState.AddModelError(nameof(underlying), "Underlying symbol is required.");
            return Unprocessable();
        }

        var outcome = await volatility.ExecuteAsync(underlying, cancellationToken);
        return outcome.Failure == OptionAnalyticsFailure.None ? Ok(outcome.Analysis) : AnalyticsFailure(outcome.Failure);
    }

    private ActionResult AnalyticsOff() => Problem(
        statusCode: StatusCodes.Status503ServiceUnavailable,
        title: "Option analytics are turned off.");

    private ActionResult Unprocessable() =>
        ValidationProblem(statusCode: StatusCodes.Status422UnprocessableEntity, modelStateDictionary: ModelState);

    private ActionResult AnalyticsFailure(OptionAnalyticsFailure failure) => failure switch
    {
        OptionAnalyticsFailure.NoUnderlyingPrice => Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "No price is stored for the underlying symbol, so the option figures cannot be computed."),
        _ => NotFound()
    };

    /// <summary>
    /// Feature 168: the option comparison of one underlying (calls, puts and covered calls with
    /// fees), the same payload the assistant answer carries. Not charged; reads stored data only.
    /// </summary>
    [HttpGet("comparison")]
    public async Task<ActionResult<OptionComparison>> GetComparison(
        [FromQuery] string? underlying,
        [FromQuery] string? view,
        [FromQuery] DateOnly? expiry,
        [FromQuery] int quantity = 1,
        CancellationToken cancellationToken = default)
    {
        var requestedView = OptionComparisonView.Call;
        if (string.IsNullOrWhiteSpace(underlying))
            ModelState.AddModelError(nameof(underlying), "Underlying symbol is required.");
        if (quantity is < 1 or > MaxQuantity)
            ModelState.AddModelError(nameof(quantity), $"Quantity must be between 1 and {MaxQuantity} contracts.");
        if (!string.IsNullOrWhiteSpace(view) && !Enum.TryParse(view.Replace("_", string.Empty), ignoreCase: true, out requestedView))
            ModelState.AddModelError(nameof(view), "View must be call, put or covered_call.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var outcome = await comparisonUseCase.ExecuteAsync(
            new OptionComparisonQuery(underlying!, requestedView, quantity, expiry), cancellationToken);
        return outcome.Failure switch
        {
            OptionComparisonFailure.None => Ok(outcome.Comparison),
            OptionComparisonFailure.NoUnderlyingPrice => Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "No price is stored for the underlying symbol, so options cannot be compared."),
            _ => NotFound()
        };
    }

    /// <summary>
    /// Feature 168: symbols that have at least one unexpired listed option; used to show option entry points. Feature 188
    /// part A: with <c>detail=true</c>, one row per underlying with its call and put counts, expiries, put open interest
    /// and puts with an ask in a current book, ordered by put open interest. Without it the response is unchanged.
    /// Read-only market data, not charged.
    /// </summary>
    [HttpGet("underlyings")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    [ProducesResponseType<OptionUnderlyingsAnalysis>(StatusCodes.Status200OK)]
    public async Task<ActionResult> GetUnderlyings(
        [FromQuery] bool detail = false,
        CancellationToken cancellationToken = default)
    {
        if (!detail || underlyings is null)
            return Ok(await snapshotReader.ListUnderlyingSymbolsAsync(cancellationToken));
        var outcome = await underlyings.ExecuteAsync(new OptionUnderlyingsQuery(), cancellationToken);
        return Ok(outcome.Analysis ?? new OptionUnderlyingsAnalysis(OptionUnderlyingsSide.Any, null, [], 0, null));
    }

    private const int MaxQuantity = 100_000;

    /// <summary>Calls and puts per strike for one underlying and expiry (nearest unexpired expiry by default).</summary>
    [HttpGet("chain")]
    public async Task<ActionResult<OptionChain>> GetChain(
        [FromQuery] string? underlying,
        [FromQuery] DateOnly? expiry,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(underlying))
        {
            ModelState.AddModelError(nameof(underlying), "Underlying symbol is required.");
            return ValidationProblem(ModelState);
        }

        var chain = await chainReader.GetChainAsync(underlying, expiry, cancellationToken);
        return chain is null ? NotFound() : Ok(chain);
    }

    /// <summary>Calls of one underlying ordered by the cost of buying the share through exercise at expiry.</summary>
    [HttpGet("call-exercise-ranking")]
    public async Task<ActionResult<CallExerciseRankingResult>> GetCallExerciseRanking(
        [FromQuery] string? underlying,
        [FromQuery] DateOnly? expiry,
        [FromQuery] int quantity = 1,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(underlying))
            ModelState.AddModelError(nameof(underlying), "Underlying symbol is required.");
        if (quantity is < 1 or > MaxQuantity)
            ModelState.AddModelError(nameof(quantity), $"Quantity must be between 1 and {MaxQuantity} contracts.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var (result, failure) = await callExerciseRanking.ExecuteAsync(underlying!, expiry, quantity, cancellationToken);
        return failure switch
        {
            CallExerciseRankingFailure.None => Ok(result),
            CallExerciseRankingFailure.NoUnderlyingPrice => Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "No price is stored for the underlying symbol, so calls cannot be ranked."),
            _ => NotFound()
        };
    }
}
