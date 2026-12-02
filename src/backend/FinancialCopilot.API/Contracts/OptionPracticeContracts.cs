using System.ComponentModel.DataAnnotations;
using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Domain.OptionPractice;

namespace FinancialCopilot.API.Contracts;

/// <summary>Feature 174. Amounts are whole virtual rial; prices are rial per share; codes are snake_case.</summary>
/// <param name="OrderTradingDate">The date an order placed now is judged on.</param>
/// <param name="PositionsValue">Value at the newest processed date; null before the first one of this cycle.</param>
/// <param name="NextResetAt">Null when the account was never reset.</param>
/// <param name="ResetAllowed">False within 30 days of the last reset, and while an order awaits its judgement.</param>
/// <param name="TradeFeeRate">
/// Change 174 broker-style-terminal: the trade fee rate, for the estimate with the latest price beside each position.
/// </param>
public sealed record OptionPracticeResponse(
    Guid AccountId,
    int Cycle,
    DateOnly Today,
    DateOnly OrderTradingDate,
    decimal Cash,
    decimal Reserved,
    decimal FreeCash,
    DateOnly? LastProcessedDate,
    decimal? PositionsValue,
    IReadOnlyList<OptionPracticePositionResponse> Positions,
    IReadOnlyList<OptionPracticeOrderResponse> PendingOrders,
    IReadOnlyList<OptionPracticeOrderResponse> DecidedOrders,
    IReadOnlyList<OptionPracticeRecordResponse> Records,
    DateTimeOffset? NextResetAt,
    bool ResetAllowed,
    bool SessionCheckOn,
    bool EndOfDayOn,
    decimal TradeFeeRate)
{
    public static OptionPracticeResponse From(PracticeAccountView view)
    {
        var account = view.Account;
        return new OptionPracticeResponse(
            account.Id, account.Cycle, view.Today, view.OrderTradingDate, account.Cash.Amount, account.Reserved.Amount,
            account.FreeCash.Amount, account.LastProcessedDate, view.Records.Count > 0 ? view.Records[0].PositionsValue.Amount : null,
            account.OpenPositions.Select(position => new OptionPracticePositionResponse(
                position.Id, position.Contract.Symbol, position.Contract.UnderlyingSymbol, OptionPracticeCodes.Side(position.Contract),
                position.Contract.Strike, position.Contract.Size, position.Contract.Expiry, position.Quantity,
                account.SellableQuantity(position, view.OrderTradingDate), position.Cost.Amount, position.OpenedOn, position.LastPrice,
                position.LastPriceDate, position.Value?.Amount, position.ExerciseRequested,
                view.ExerciseClosed.Contains(position.Id),
                view.LatestPrices.GetValueOrDefault(position.Contract.InstrumentId)?.Price,
                view.LatestPrices.GetValueOrDefault(position.Contract.InstrumentId)?.TradingDate)).ToArray(),
            account.PendingOrders
                .Select(order => OptionPracticeOrderResponse.From(order, !view.AwaitingJudgement.Contains(order.Id))).ToArray(),
            view.DecidedOrders.Select(order => OptionPracticeOrderResponse.From(order)).ToArray(),
            view.Records.Select(OptionPracticeRecordResponse.From).ToArray(),
            account.NextResetAt, view.ResetAllowed, view.SessionFillEnabled, view.EndOfDayEnabled, view.TradeFeeRate);
    }
}

/// <param name="SellableQuantity">Contracts an order placed now may offer.</param>
/// <param name="LastPriceDate">Older than the account's newest processed date when that date had no market price.</param>
/// <param name="ExerciseClosed">The request can no longer be filed or withdrawn.</param>
/// <param name="LatestPrice">
/// Change 174 broker-style-terminal (OQ-267): the newest stored trade price, for an estimate beside the end-of-day value; it is
/// in no balance or total. Null without a quote.
/// </param>
/// <param name="LatestTradingDate">The session of <paramref name="LatestPrice"/>.</param>
public sealed record OptionPracticePositionResponse(
    Guid Id, string ContractSymbol, string UnderlyingSymbol, string Side, decimal Strike, int ContractSize, DateOnly Expiry,
    int Quantity, int SellableQuantity, decimal Cost, DateOnly OpenedOn, decimal? LastPrice, DateOnly? LastPriceDate, decimal? Value,
    bool ExerciseRequested, bool ExerciseClosed, decimal? LatestPrice, DateOnly? LatestTradingDate);

/// <param name="Outcome">Null while the order is pending.</param>
/// <param name="SessionOutcome">What the session check saw; null before it.</param>
/// <param name="Cancellable">Null in the history.</param>
public sealed record OptionPracticeOrderResponse(
    Guid Id, int Cycle, string Action, string ContractSymbol, string UnderlyingSymbol, string Side, decimal Strike, DateOnly Expiry,
    int Quantity, decimal LimitPrice, decimal Reserve, string? Reason, DateTimeOffset CreatedAt, DateOnly TradingDate, string Status,
    string? Outcome, DateTimeOffset? SessionCheckedAt, string? SessionOutcome, DateOnly? DecidedOn, decimal? FillPrice, decimal? Fee,
    bool? Cancellable)
{
    public static OptionPracticeOrderResponse From(PracticeOrder order, bool? cancellable = null) => new(
        order.Id, order.Terms.Cycle, OptionPracticeCodes.Snake(order.Action), order.Contract.Symbol, order.Contract.UnderlyingSymbol,
        OptionPracticeCodes.Side(order.Contract), order.Contract.Strike, order.Contract.Expiry, order.Quantity, order.LimitPrice,
        order.Reserve.Amount, order.Terms.Reason, order.Terms.CreatedAt, order.TradingDate, OptionPracticeCodes.Snake(order.Status),
        Code(order.Outcome), order.State.SessionCheckedAt, Code(order.State.SessionOutcome), order.State.DecidedOn,
        order.State.FillPrice, order.State.Fee?.Amount, cancellable);

    private static string? Code(PracticeOrderOutcome outcome) =>
        outcome == PracticeOrderOutcome.None ? null : OptionPracticeCodes.Snake(outcome);
}

public sealed record OptionPracticeRecordResponse(DateOnly Date, int Cycle, decimal Cash, decimal PositionsValue, int PositionsNotCurrent)
{
    public static OptionPracticeRecordResponse From(PracticeDailyRecord record) => new(
        record.Date, record.Cycle, record.Cash.Amount, record.PositionsValue.Amount, record.PositionsNotCurrent);
}

/// <param name="BreakEvenAtZero">Break-even at expiry is this plus <paramref name="BreakEvenPerRial"/> × the price paid.</param>
/// <param name="UnderlyingRecentlyQuoted">False: an order to buy would be refused.</param>
public sealed record OptionPracticeQuoteResponse(
    string ContractSymbol, string UnderlyingSymbol, string Side, decimal Strike, int ContractSize, DateOnly Expiry,
    decimal? Bid, long? BidDepth, decimal? Ask, long? AskDepth, DateTimeOffset? OrderBookObservedAt,
    decimal? UnderlyingPrice, DateOnly? UnderlyingTradingDate, DateOnly OrderTradingDate, decimal TradeFeeRate,
    decimal BreakEvenAtZero, decimal BreakEvenPerRial, bool UnderlyingRecentlyQuoted, decimal? TheoreticalValue,
    decimal? ImpliedVolatility, decimal? Delta)
{
    public static OptionPracticeQuoteResponse From(PracticeQuoteView view)
    {
        var (quote, contract) = (view.Quote, view.Quote.Contract);
        return new OptionPracticeQuoteResponse(
            contract.Symbol, contract.UnderlyingSymbol, OptionPracticeCodes.Side(contract), contract.Strike, contract.Size, contract.Expiry,
            quote.Level.Bid, quote.Level.BidDepth, quote.Level.Ask, quote.Level.AskDepth, quote.OrderBookObservedAt,
            quote.UnderlyingPrice, quote.UnderlyingTradingDate, view.TradingDate, view.Fees.Trade, view.BreakEvenAtZero,
            view.BreakEvenPerRial, view.UnderlyingRecentlyQuoted, view.Figures.TheoreticalValue, view.Figures.ImpliedVolatility,
            view.Figures.Delta);
    }
}

/// <summary>Change 174 broker-style-terminal: underlyings with an unexpired listed option.</summary>
/// <param name="Suggested">The one with the largest option trade value in the newest end-of-day snapshot; null without one.</param>
/// <param name="Names">The company's name of each symbol, by symbol; a symbol without a stored name is left out.</param>
public sealed record OptionPracticeUnderlyingsResponse(
    IReadOnlyList<string> Symbols, string? Suggested, IReadOnlyDictionary<string, string> Names)
{
    public static OptionPracticeUnderlyingsResponse From(PracticeUnderlyings underlyings) =>
        new(underlyings.Symbols, underlyings.Suggested, underlyings.Names);
}

/// <summary>One contract of the chain. A missing figure is null, never zero.</summary>
/// <param name="LastChangePercent">(last − yesterday's price) ÷ yesterday's price of <paramref name="SessionDate"/>, in percent.</param>
/// <param name="ClosingChangePercent">The same for the closing price.</param>
/// <param name="SessionDate">The session of the stored prices (the contract's last trade).</param>
/// <param name="ImpliedVolatility">A fraction (0.42 = 42%).</param>
public sealed record OptionPracticeChainContractResponse(
    string Symbol, string Side, decimal Strike, int ContractSize, decimal? LastPrice, decimal? LastChangePercent,
    decimal? ClosingPrice, decimal? ClosingChangePercent, DateOnly? SessionDate, decimal? Bid, long? BidDepth, decimal? Ask,
    long? AskDepth, long? OpenInterest, decimal? TheoreticalValue, decimal? ImpliedVolatility)
{
    public static OptionPracticeChainContractResponse? From(PracticeChainContract? contract) => contract is null
        ? null
        : new OptionPracticeChainContractResponse(
            contract.Symbol, contract.Side == PracticeOptionSide.Call ? "call" : "put", contract.Strike, contract.Size,
            contract.Session?.Last, contract.Session?.LastChangePercent, contract.Session?.Closing,
            contract.Session?.ClosingChangePercent, contract.Session?.Date, contract.Level.Bid, contract.Level.BidDepth,
            contract.Level.Ask, contract.Level.AskDepth, contract.OpenInterest, contract.Figures.TheoreticalValue,
            contract.Figures.ImpliedVolatility);
}

/// <summary>A strike with its call and its put; either may be null. A strike may come twice after an adjustment.</summary>
public sealed record OptionPracticeChainRowResponse(
    decimal Strike, OptionPracticeChainContractResponse? Call, OptionPracticeChainContractResponse? Put);

/// <summary>Change 174 broker-style-terminal: the two-sided chain of one underlying and expiry, shared by every user.</summary>
/// <param name="AtTheMoneyStrike">The listed strike nearest the underlying's price; the page opens there.</param>
/// <param name="OrderBookObservedAt">Time of the stored order books.</param>
/// <param name="FiguresAvailable">False: the model figures failed or were slow and are left out.</param>
/// <param name="ComputedAt">When the shared chain was read.</param>
public sealed record OptionPracticeChainResponse(
    string UnderlyingSymbol, decimal? UnderlyingPrice, DateOnly? UnderlyingTradingDate, decimal? UnderlyingChangePercent,
    DateOnly Expiry, IReadOnlyList<DateOnly> Expiries, decimal? AtTheMoneyStrike, IReadOnlyList<OptionPracticeChainRowResponse> Rows,
    DateTimeOffset? OrderBookObservedAt, bool FiguresAvailable, DateTimeOffset ComputedAt)
{
    public static OptionPracticeChainResponse From(PracticeChain chain) => new(
        chain.UnderlyingSymbol, chain.UnderlyingPrice, chain.UnderlyingTradingDate, chain.UnderlyingChangePercent, chain.Expiry,
        chain.Expiries, chain.AtTheMoneyStrike,
        chain.Rows.Select(row => new OptionPracticeChainRowResponse(
            row.Strike, OptionPracticeChainContractResponse.From(row.Call), OptionPracticeChainContractResponse.From(row.Put))).ToArray(),
        chain.OrderBookObservedAt, chain.FiguresAvailable, chain.ComputedAt);
}

public sealed class PlaceOptionPracticeOrderRequest
{
    /// <summary><c>buy</c> or <c>sell</c>.</summary>
    [Required, RegularExpression("^(buy|sell)$")]
    public string Action { get; init; } = string.Empty;

    [Required, StringLength(64, MinimumLength = 1)]
    public string ContractSymbol { get; init; } = string.Empty;

    public int Quantity { get; init; }

    public decimal LimitPrice { get; init; }

    [StringLength(500)]
    public string? Reason { get; init; }

    /// <summary>Generated by the client once per order; sending it again returns the same order.</summary>
    [Required, StringLength(64, MinimumLength = 8)]
    public string IdempotencyKey { get; init; } = string.Empty;
}

/// <param name="AcceptLoss">The user saw the estimated loss and still wants the request.</param>
public sealed record OptionPracticeExerciseRequest(bool AcceptLoss = false);

/// <param name="Estimate">What exercising would change in the cash at the underlying's latest price; null without one.</param>
public sealed record OptionPracticeExerciseResponse(Guid PositionId, bool ExerciseRequested, decimal? Estimate);

/// <param name="Cycle">The cycle the user saw; a repeated request changes nothing.</param>
public sealed record OptionPracticeResetRequest([Range(1, int.MaxValue)] int Cycle);

public sealed record OptionPracticeEraseRequest([Required] string Confirmation);

public sealed record OptionPracticeTermsResponse(decimal Strike, int ContractSize, DateOnly Expiry)
{
    public static OptionPracticeTermsResponse? From(PracticeTerms? terms) =>
        terms is null ? null : new OptionPracticeTermsResponse(terms.Strike, terms.Size, terms.Expiry);
}

public sealed record OptionPracticeEventResponse(
    Guid Id, DateOnly Date, string Kind, string ContractSymbol, string UnderlyingSymbol, string Side, int? Quantity, decimal? Cost,
    decimal? Amount, decimal? UnderlyingPrice, OptionPracticeTermsResponse? Before, OptionPracticeTermsResponse? After)
{
    public static OptionPracticeEventResponse From(PracticeEventItem item)
    {
        var details = item.Event.Details;
        return new OptionPracticeEventResponse(
            item.Event.Id, item.Event.Date, OptionPracticeCodes.Snake(item.Event.Kind), item.Contract.Symbol,
            item.Contract.UnderlyingSymbol, OptionPracticeCodes.Side(item.Contract), details.Quantity, details.Cost?.Amount,
            details.Amount?.Amount, details.UnderlyingPrice, OptionPracticeTermsResponse.From(details.Before),
            OptionPracticeTermsResponse.From(details.After));
    }
}

public sealed record OptionPracticeLedgerResponse(
    int Sequence, int Cycle, DateOnly Date, string Kind, decimal Amount, decimal BalanceAfter)
{
    public static OptionPracticeLedgerResponse From(PracticeLedgerEntry entry) => new(
        entry.Sequence, entry.Cycle, entry.Date, OptionPracticeCodes.Snake(entry.Kind), entry.Amount.Amount, entry.BalanceAfter.Amount);
}

/// <summary>One page; only the list of <paramref name="Kind"/> is filled.</summary>
/// <param name="Next">Opaque; null on the last page.</param>
public sealed record OptionPracticeHistoryResponse(
    string Kind,
    IReadOnlyList<OptionPracticeOrderResponse> Orders,
    IReadOnlyList<OptionPracticeEventResponse> Events,
    IReadOnlyList<OptionPracticeLedgerResponse> Ledger,
    IReadOnlyList<OptionPracticeRecordResponse> Records,
    string? Next)
{
    public static OptionPracticeHistoryResponse From(PracticeHistoryPage page) => new(
        OptionPracticeCodes.Snake(page.Kind),
        page.Orders.Select(order => OptionPracticeOrderResponse.From(order)).ToArray(),
        page.Events.Select(OptionPracticeEventResponse.From).ToArray(),
        page.Ledger.Select(OptionPracticeLedgerResponse.From).ToArray(),
        page.Records.Select(OptionPracticeRecordResponse.From).ToArray(),
        page.Next);
}

public sealed record OptionPracticeEndOfDayResponse(
    DateOnly? Date, DateOnly? NewestSnapshotDate, bool IsBehind, int AccountsProcessed, int AccountsFailed,
    IReadOnlyDictionary<string, int> Orders, int Expiries, int RowsCleaned, bool TimedOut, double Seconds)
{
    public static OptionPracticeEndOfDayResponse From(PracticeEndOfDayResult result) => new(
        result.Date, result.NewestSnapshotDate, result.IsBehind, result.AccountsProcessed, result.AccountsFailed,
        result.Orders.ToDictionary(item => OptionPracticeCodes.Snake(item.Key), item => item.Value), result.Expiries,
        result.RowsCleaned, result.TimedOut, Math.Round(result.Duration.TotalSeconds, 1));
}

public sealed record OptionPracticeRunResponse(
    string Kind, DateOnly? Date, DateTimeOffset StartedAt, DateTimeOffset CompletedAt, int AccountsProcessed, int AccountsSkipped,
    int AccountsFailed, int OrdersFilled, int OrdersUnfilled, int Expiries, bool TimedOut);

/// <summary>Counts only (OQ-251): nothing about a single account and no text a user wrote.</summary>
public sealed record OptionPracticeSummaryResponse(
    bool Enabled, bool EndOfDayOn, bool SessionCheckOn, int Accounts, int AccountsInUse, int PendingOrders, int OpenPositions,
    int FilledOrders, int UnfilledOrders, DateOnly? ProcessedThrough, DateOnly? NewestSnapshotDate, bool IsBehind,
    IReadOnlyList<OptionPracticeRunResponse> Runs)
{
    public static OptionPracticeSummaryResponse From(PracticeAdminSummary summary) => new(
        summary.Options.Enabled, summary.Options.EndOfDayEnabled, summary.Options.ChecksSession, summary.Counts.Accounts,
        summary.Counts.AccountsInUse, summary.Counts.PendingOrders, summary.Counts.OpenPositions, summary.Counts.FilledOrders,
        summary.Counts.UnfilledOrders, summary.ProcessedThrough, summary.NewestSnapshotDate, summary.IsBehind,
        summary.Runs.Select(run => new OptionPracticeRunResponse(
            OptionPracticeCodes.Snake(run.Kind), run.Date, run.StartedAt, run.CompletedAt, run.AccountsProcessed, run.AccountsSkipped,
            run.AccountsFailed, run.OrdersFilled, run.OrdersUnfilled, run.Expiries, run.TimedOut)).ToArray());
}

internal static class OptionPracticeCodes
{
    public static string Side(PracticeContract contract) => contract.Side == PracticeOptionSide.Call ? "call" : "put";

    /// <summary><c>DepthTooSmall</c> → <c>depth_too_small</c>.</summary>
    public static string Snake<TCode>(TCode code) where TCode : struct, Enum =>
        string.Concat(code.ToString().Select((letter, index) =>
            char.IsUpper(letter) ? (index == 0 ? "" : "_") + char.ToLowerInvariant(letter) : letter.ToString()));
}
