using FinancialCopilot.Application.FinancialData.Ingestion;

namespace FinancialCopilot.Application.Telegram;

/// <summary>Feature 191: the statement answers Telegram sends as the web «دانلود تصویر» picture.</summary>
public enum FinancialStatementImageKind
{
    Quarterly,
    BalanceSheet,
    CashFlow
}

public static class FinancialStatementImageSelection
{
    /// <summary>
    /// The picture the web draws for this result, by the same rules as the web cards (message-list.tsx:
    /// `isRenderableQuarterlyResult`, `isRenderableBalanceSheet`, `isRenderableCashFlowReport`); null when the web
    /// shows the text answer instead.
    /// </summary>
    public static FinancialStatementImageKind? Select(FinancialStatementTableResult? result)
    {
        if (result is null) return null;
        if (result.QuarterlyResult is { } quarterly &&
            (quarterly.TemplateId == "BankingIncomeStatement" ||
             (quarterly.TemplateId == "GeneralIncomeStatement" &&
              quarterly.Status != "Unavailable" &&
              quarterly.PeriodsNewestFirst.Count > 0)))
            return FinancialStatementImageKind.Quarterly;
        if (result.BalanceSheetReport is { } balanceSheet && !string.IsNullOrEmpty(balanceSheet.ContractVersion))
            return FinancialStatementImageKind.BalanceSheet;
        if (result.CashFlowReport is { Outcome: "available" })
            return FinancialStatementImageKind.CashFlow;
        return null;
    }
}

public interface ITelegramFinancialStatementImageRenderer
{
    /// <summary>
    /// Draws the web download picture of <paramref name="kind"/> from <paramref name="result"/>. Throws when the
    /// picture cannot be made, or when it is too large for a photo and file delivery is switched off; the caller
    /// then sends the text fallback.
    /// </summary>
    TelegramAssistantMediaAttachment Render(FinancialStatementTableResult result, FinancialStatementImageKind kind);
}

public interface ITelegramValuationGaugeImageRenderer
{
    /// <summary>
    /// Feature 191 change «valuation-gauge-images»: draws the web share picture of a gauge answer (light theme).
    /// Throws when the picture cannot be made; the caller then sends the gauge text.
    /// </summary>
    TelegramAssistantMediaAttachment Render(FinancialCopilot.Application.FinancialData.ValuationGauges.ValuationGaugeCardsResult result);
}
