using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.Domain.OptionPractice;
using FinancialCopilot.Infrastructure.OptionPractice.Persistence;

namespace FinancialCopilot.Infrastructure.OptionPractice;

/// <summary>Between the practice's objects and their rows.</summary>
internal static class PracticeRows
{
    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static PracticeOrderRow NewRow(Guid accountId, PracticeOrder order)
    {
        var terms = order.Terms;
        return WriteContract(new PracticeOrderRow
        {
            Id = order.Id, AccountId = accountId, Cycle = terms.Cycle, Action = terms.Action.ToString(), Quantity = terms.Quantity,
            LimitPrice = terms.LimitPrice, Reserve = terms.Reserve.Amount, Reason = terms.Reason,
            IdempotencyKey = terms.IdempotencyKey, CreatedAt = terms.CreatedAt, TradingDate = terms.TradingDate
        }, terms.Contract);
    }

    public static void Write(PracticeOrderRow row, PracticeOrder order)
    {
        var state = order.State;
        row.Status = state.Status.ToString();
        row.Outcome = state.Outcome.ToString();
        row.SessionCheckedAt = state.SessionCheckedAt;
        row.SessionOutcome = state.SessionOutcome.ToString();
        row.DatesWithoutRow = state.DatesWithoutRow;
        row.DecidedAt = state.DecidedAt;
        row.DecidedOn = state.DecidedOn;
        row.FillPrice = state.FillPrice;
        row.Fee = state.Fee?.Amount;
    }

    public static PracticeOrder ToDomain(PracticeOrderRow row) => new(
        new PracticeOrderTerms(
            row.Id, row.Cycle, ContractOf(row), Enum.Parse<PracticeOrderAction>(row.Action), row.Quantity, row.LimitPrice,
            new Rial(row.Reserve), row.Reason, row.IdempotencyKey, row.CreatedAt, row.TradingDate),
        new PracticeOrderState(
            Enum.Parse<PracticeOrderStatus>(row.Status), Enum.Parse<PracticeOrderOutcome>(row.Outcome), row.SessionCheckedAt,
            Enum.Parse<PracticeOrderOutcome>(row.SessionOutcome), row.DatesWithoutRow, row.DecidedAt, row.DecidedOn, row.FillPrice,
            ToRial(row.Fee)));

    public static PracticePositionRow NewRow(Guid accountId, PracticePosition position) =>
        new() { Id = position.Id, AccountId = accountId, Cycle = position.Cycle, OpenedOn = position.OpenedOn };

    public static void Write(PracticePositionRow row, PracticePosition position, int reservedQuantity)
    {
        var state = position.State;
        WriteContract(row, state.Contract);
        row.Quantity = state.Quantity;
        row.ReservedQuantity = reservedQuantity;
        row.Cost = state.Cost.Amount;
        row.LastBuyDate = state.LastBuyDate;
        row.BoughtOnLastBuyDate = state.BoughtOnLastBuyDate;
        row.LastPrice = state.LastPrice;
        row.LastPriceDate = state.LastPriceDate;
        row.ExerciseRequestedAt = state.ExerciseRequestedAt;
        row.DatesAwaitingPrice = state.DatesAwaitingPrice;
        row.ClosedOn = state.ClosedOn;
        row.ClosingKind = state.Closing?.ToString();
    }

    public static PracticePosition ToDomain(PracticePositionRow row) => new(
        row.Id, row.Cycle, row.OpenedOn,
        new PracticePositionState(
            ContractOf(row), row.Quantity, new Rial(row.Cost), row.LastBuyDate, row.BoughtOnLastBuyDate, row.LastPrice,
            row.LastPriceDate, row.ExerciseRequestedAt, row.DatesAwaitingPrice, row.ClosedOn,
            row.ClosingKind is { } closing ? Enum.Parse<PracticeClosing>(closing) : null));

    public static PracticeLedgerEntryRow NewRow(Guid accountId, PracticeLedgerEntry entry) => new()
    {
        Id = Guid.NewGuid(), AccountId = accountId, Cycle = entry.Cycle, Sequence = entry.Sequence, Date = entry.Date,
        Kind = entry.Kind.ToString(), Amount = entry.Amount.Amount, BalanceAfter = entry.BalanceAfter.Amount,
        ReferenceId = entry.ReferenceId, CreatedAt = entry.CreatedAt
    };

    public static PracticeLedgerEntry ToDomain(PracticeLedgerEntryRow row) => new(
        row.Sequence, row.Cycle, row.Date, Enum.Parse<PracticeLedgerKind>(row.Kind), new Rial(row.Amount),
        new Rial(row.BalanceAfter), row.ReferenceId, row.CreatedAt);

    public static PracticeDailyRecordRow NewRow(Guid accountId, PracticeDailyRecord record) => new()
    {
        Id = Guid.NewGuid(), AccountId = accountId, Cycle = record.Cycle, Date = record.Date, Cash = record.Cash.Amount,
        PositionsValue = record.PositionsValue.Amount, PositionsNotCurrent = record.PositionsNotCurrent
    };

    public static PracticeDailyRecord ToDomain(PracticeDailyRecordRow row) =>
        new(row.Date, row.Cycle, new Rial(row.Cash), new Rial(row.PositionsValue), row.PositionsNotCurrent);

    public static PracticePositionEventRow NewRow(PracticePositionEvent item) => new()
    {
        Id = item.Id, PositionId = item.PositionId, Date = item.Date, Kind = item.Kind.ToString(), CreatedAt = item.CreatedAt,
        Details = JsonSerializer.Serialize(
            new StoredDetails(
                item.Details.Quantity, item.Details.Cost?.Amount, item.Details.Amount?.Amount, item.Details.UnderlyingPrice,
                item.Details.Before, item.Details.After),
            Json)
    };

    public static PracticePositionEvent ToDomain(PracticePositionEventRow row)
    {
        var details = JsonSerializer.Deserialize<StoredDetails>(row.Details, Json)!;
        return new PracticePositionEvent(
            row.Id, row.PositionId, row.Date, Enum.Parse<PracticeEventKind>(row.Kind), row.CreatedAt,
            new PracticeEventDetails(
                details.Quantity, ToRial(details.Cost), ToRial(details.Amount), details.UnderlyingPrice, details.Before,
                details.After));
    }

    public static PracticeContract ContractOf(PracticeContractColumns row) => new(
        row.ContractInstrumentId, row.ContractSymbol, row.UnderlyingInstrumentId, row.UnderlyingSymbol, row.UnderlyingIsFund,
        Enum.Parse<PracticeOptionSide>(row.OptionSide), row.Strike, row.ContractSize, row.Expiry);

    private static TRow WriteContract<TRow>(TRow row, PracticeContract contract) where TRow : PracticeContractColumns
    {
        row.ContractInstrumentId = contract.InstrumentId;
        row.ContractSymbol = contract.Symbol;
        row.UnderlyingInstrumentId = contract.UnderlyingInstrumentId;
        row.UnderlyingSymbol = contract.UnderlyingSymbol;
        row.UnderlyingIsFund = contract.UnderlyingIsFund;
        row.OptionSide = contract.Side.ToString();
        row.Strike = contract.Strike;
        row.ContractSize = contract.Size;
        row.Expiry = contract.Expiry;
        return row;
    }

    private static Rial? ToRial(decimal? amount) => amount is { } value ? new Rial(value) : null;

    /// <summary>The stored form of an event's figures; add only optional members.</summary>
    private sealed record StoredDetails(
        int? Quantity, decimal? Cost, decimal? Amount, decimal? UnderlyingPrice, PracticeTerms? Before, PracticeTerms? After);
}
