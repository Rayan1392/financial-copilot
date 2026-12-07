import { beforeEach, describe, expect, it, vi } from "vitest";

const quarterlyCanvas = { toDataURL: () => "data:image/png;base64,quarterly" };
const balanceCanvas = { toDataURL: () => "data:image/png;base64,balance" };
const cashCanvas = { toDataURL: () => "data:image/png;base64,cash" };

const renderQuarterly = vi.fn((..._args: unknown[]) => quarterlyCanvas);
const renderBalance = vi.fn((..._args: unknown[]) => balanceCanvas as unknown);
const renderCash = vi.fn(async (..._args: unknown[]) => cashCanvas);

vi.mock("@/components/app/quarterly-financial-table-image", () => ({
  renderQuarterlyFinancialTableCanvas: (...args: unknown[]) => renderQuarterly(...args),
}));
vi.mock("@/components/app/balance-sheet-report/balance-sheet-report-image", () => ({
  ensureBalanceSheetPngFonts: async () => true,
  renderBalanceSheetCanvas: (...args: unknown[]) => renderBalance(...args),
}));
vi.mock("@/components/app/cash-flow-report/cash-flow-report-image", () => ({
  renderCashFlowReportCanvas: (...args: unknown[]) => renderCash(...args),
}));

import { renderStatementImage, type StatementImageRequest } from "../statement-image";

const quarterly = {
  templateId: "GeneralIncomeStatement",
  companySymbol: "فولاد",
  status: "Available",
  periodsNewestFirst: [
    { fiscalYear: 1405, quarter: 2, start: "2026-06-22", end: "2026-09-22", label: "1405 Q2" },
  ],
  rows: [],
  comparisons: [],
};

describe("Feature 191 Telegram statement image", () => {
  beforeEach(() => {
    renderQuarterly.mockClear();
    renderBalance.mockClear();
    renderCash.mockClear();
  });

  it("draws the quarterly picture with the web download function at 2x and the chart switch", async () => {
    const url = await renderStatementImage({
      kind: "quarterly",
      result: quarterly,
      showChart: true,
    } as unknown as StatementImageRequest);
    expect(url).toBe("data:image/png;base64,quarterly");
    expect(renderQuarterly).toHaveBeenCalledTimes(1);
    expect(renderQuarterly.mock.calls[0][1]).toBe(true);
    expect(renderQuarterly.mock.calls[0][2]).toBe(2);
  });

  it("always shows the chart for banks, as the web button does", async () => {
    await renderStatementImage({
      kind: "quarterly",
      result: { ...quarterly, templateId: "BankingIncomeStatement" },
      showChart: false,
    } as unknown as StatementImageRequest);
    expect(renderQuarterly.mock.calls[0][1]).toBe(true);
  });

  it("draws the balance sheet default view without a comparison column", async () => {
    const url = await renderStatementImage({
      kind: "balanceSheet",
      result: { contractVersion: "v1" },
    } as unknown as StatementImageRequest);
    expect(url).toBe("data:image/png;base64,balance");
    expect(renderBalance.mock.calls[0][1]).toBeNull();
    expect(renderBalance.mock.calls[0][2]).toBe(2);
  });

  it("draws an available cash flow report and refuses an unavailable one", async () => {
    expect(
      await renderStatementImage({
        kind: "cashFlow",
        result: { outcome: "available" },
      } as unknown as StatementImageRequest),
    ).toBe("data:image/png;base64,cash");
    await expect(
      renderStatementImage({
        kind: "cashFlow",
        result: { outcome: "no_data" },
      } as unknown as StatementImageRequest),
    ).rejects.toMatchObject({ code: "NotRenderable" });
  });

  it("rejects an unknown kind and an unrenderable quarterly result", async () => {
    await expect(
      renderStatementImage({ kind: "ratios" } as unknown as StatementImageRequest),
    ).rejects.toMatchObject({ code: "UnknownKind" });
    await expect(
      renderStatementImage({
        kind: "quarterly",
        result: { ...quarterly, status: "Unavailable" },
        showChart: false,
      } as unknown as StatementImageRequest),
    ).rejects.toMatchObject({ code: "NotRenderable" });
    expect(renderQuarterly).not.toHaveBeenCalled();
  });
});
