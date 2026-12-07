// Feature 191: the Telegram picture of a financial statement answer is the web «دانلود تصویر» picture.
// The API runs this file (bundled by `npm run build:telegram-image`) in headless Chromium; it draws with
// the same functions the web download buttons use, so there is one owner of each picture's layout.
import {
  isRenderableQuarterlyResult,
  quarterlyFinancialTableModelFromTypedResult,
} from "@/components/app/quarterly-financial-table";
import { renderQuarterlyFinancialTableCanvas } from "@/components/app/quarterly-financial-table-image";
import {
  ensureBalanceSheetPngFonts,
  renderBalanceSheetCanvas,
} from "@/components/app/balance-sheet-report/balance-sheet-report-image";
import { isRenderableBalanceSheet } from "@/components/app/balance-sheet-report/balance-sheet-report-model";
import { renderCashFlowReportCanvas } from "@/components/app/cash-flow-report/cash-flow-report-image";
import { isRenderableCashFlowReport } from "@/components/app/cash-flow-report/cash-flow-report-model";
import type { QuarterlyFinancialReportTableResult } from "@/lib/chat.functions";
import type { BalanceSheetReportResult } from "@/components/app/balance-sheet-report/balance-sheet-report-types";
import type { CashFlowReportResult } from "@/components/app/cash-flow-report/cash-flow-report-types";

export type StatementImageRequest =
  | { kind: "quarterly"; result: QuarterlyFinancialReportTableResult; showChart: boolean }
  | { kind: "balanceSheet"; result: BalanceSheetReportResult }
  | { kind: "cashFlow"; result: CashFlowReportResult };

export class StatementImageError extends Error {
  constructor(
    readonly code: "UnknownKind" | "NotRenderable" | "CanvasUnavailable",
    message: string,
  ) {
    super(message);
    this.name = "StatementImageError";
  }
}

/** The fixed 2x scale of the web download, so the picture does not depend on the browser's pixel ratio. */
const SCALE = 2;

async function loadFonts(): Promise<void> {
  // Bounded wait; on timeout the canvas falls back to the font stack, as the web download does.
  await ensureBalanceSheetPngFonts();
}

/** Draws the picture of one statement answer; the web download buttons call the same render functions. */
export async function renderStatementCanvas(
  request: StatementImageRequest,
): Promise<HTMLCanvasElement> {
  await loadFonts();
  switch (request?.kind) {
    case "quarterly": {
      if (!isRenderableQuarterlyResult(request.result))
        throw new StatementImageError("NotRenderable", "Quarterly result is not renderable.");
      const model = quarterlyFinancialTableModelFromTypedResult(request.result);
      // Same rule as the web button: banks always show the chart.
      const showChart = request.showChart === true || model.templateId === "BankingIncomeStatement";
      return renderQuarterlyFinancialTableCanvas(model, showChart, SCALE);
    }
    case "balanceSheet": {
      if (!isRenderableBalanceSheet(request.result))
        throw new StatementImageError("NotRenderable", "Balance sheet result is not renderable.");
      // The web's first view: no comparison column.
      const canvas = renderBalanceSheetCanvas(request.result, null, SCALE);
      if (!canvas) throw new StatementImageError("NotRenderable", "Balance sheet is unavailable.");
      return canvas;
    }
    case "cashFlow": {
      if (!isRenderableCashFlowReport(request.result))
        throw new StatementImageError("NotRenderable", "Cash flow result is not renderable.");
      return renderCashFlowReportCanvas(request.result);
    }
    default:
      throw new StatementImageError(
        "UnknownKind",
        `Unknown statement image kind: ${String((request as { kind?: unknown })?.kind)}.`,
      );
  }
}

/** Returns the picture as a PNG data URL. */
export async function renderStatementImage(request: StatementImageRequest): Promise<string> {
  const canvas = await renderStatementCanvas(request);
  return canvas.toDataURL("image/png");
}
