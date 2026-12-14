import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type {
  ImeSalesPreviewDetail,
  ImeSalesPreviewPage,
  ImeSalesPreviewRow,
} from "@/integrations/financial-copilot/ime-admin-client";

const getImeSalesPreview = vi.fn<(yearMonth?: number) => Promise<ImeSalesPreviewPage>>();
const getImeCompanyPreview =
  vi.fn<(id: string, yearMonth: number) => Promise<ImeSalesPreviewDetail>>();
const rebuildImeMonthlySales = vi.fn();

vi.mock("@/integrations/financial-copilot/ime-admin-client", () => ({
  getImeSalesPreview: (yearMonth?: number) => getImeSalesPreview(yearMonth),
  getImeCompanyPreview: (id: string, yearMonth: number) => getImeCompanyPreview(id, yearMonth),
  rebuildImeMonthlySales: () => rebuildImeMonthlySales(),
}));

const { ImeSalesPreviewTab } = await import("../ime-sales-preview-tab");
const { parseYearMonth } = await import("../ime-data-format");

function row(overrides: Partial<ImeSalesPreviewRow> = {}): ImeSalesPreviewRow {
  return {
    company: {
      companyId: "c1",
      name: "پتروشیمی شازند",
      companySymbol: "شاراک",
      providerName: "NoavaranAmin",
      externalCompanyId: "1001",
    },
    spotValue: 50_000_000_000,
    exportValue: 0,
    forwardValue: 10_000_000_000,
    matchingValue: 5_000_000_000,
    companyTradingDays: 12,
    preview: {
      targetYearMonth: 140509,
      monthValue: 50_000_000_000,
      elapsedTradingDays: 15,
      projectedValue: 70_000_000_000,
      calibrationUsed: [{ yearMonth: 140508, imeValue: 60, codalSales: 100, share: 0.6 }],
      medianShare: 0.6,
      minShare: 0.55,
      maxShare: 0.65,
      estimate: { low: 107_000_000_000, mid: 116_000_000_000, high: 127_000_000_000 },
      block: "None",
    },
    codalSales: null,
    estimateErrorPercent: null,
    ...overrides,
  };
}

const blocked = row({
  company: {
    companyId: "c2",
    name: "سیمان جوین",
    companySymbol: "سجوین",
    providerName: "NoavaranAmin",
    externalCompanyId: "1002",
  },
  preview: { ...row().preview, estimate: null, block: "TooFewCalibrationMonths" },
});

describe("ImeSalesPreviewTab", () => {
  it("parses Shamsi months in Persian or Latin digits", () => {
    expect(parseYearMonth("۱۴۰۵/۰۹")).toBe(140509);
    expect(parseYearMonth("140508")).toBe(140508);
    expect(parseYearMonth("1405/13")).toBeNull();
  });

  it("lists estimates, says why one is missing, filters and opens a company", async () => {
    getImeSalesPreview.mockResolvedValue({
      yearMonth: 140509,
      monthClosed: false,
      elapsedTradingDays: 15,
      previousMonthTradingDays: 20,
      rows: [row(), blocked],
    });
    getImeCompanyPreview.mockResolvedValue({
      month: {
        yearMonth: 140509,
        monthClosed: false,
        elapsedTradingDays: 15,
        previousMonthTradingDays: 20,
        rows: [],
      },
      row: row(),
      versusPreviousMonth: {
        yearMonth: 140508,
        tradingDaysCompared: 15,
        wholeMonthUsed: false,
        value: 40_000_000_000,
        quantity: 1,
        valueChangePercent: 25,
      },
      versusSameMonthLastYear: null,
      history: [
        {
          companyId: "c1",
          yearMonth: 140508,
          group: "Spot",
          valueThousandRial: 60_000_000_000,
          matchingValueThousandRial: 0,
          quantity: 1,
          unit: "تن",
          averagePriceThousandRial: 1,
          tradingDays: 20,
          trades: 50,
          offeredQuantity: 1,
        },
      ],
      codalHistory: { "140508": 100_000_000_000 },
    });
    render(<ImeSalesPreviewTab />);

    expect(await screen.findByText("شاراک")).toBeInTheDocument();
    expect(screen.getByText("کمتر از ۳ ماه سابقهٔ هم‌زمان با کدال")).toBeInTheDocument();
    expect(getImeSalesPreview).toHaveBeenCalledWith(undefined);

    fireEvent.click(screen.getByLabelText("فقط با تخمین"));
    expect(screen.queryByText("سجوین")).not.toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("ماه"), { target: { value: "۱۴۰۵/۰۸" } });
    fireEvent.click(screen.getByRole("button", { name: "نمایش" }));
    await waitFor(() => expect(getImeSalesPreview).toHaveBeenLastCalledWith(140508));

    fireEvent.click(screen.getByText("شاراک"));
    await waitFor(() => expect(getImeCompanyPreview).toHaveBeenCalledWith("c1", 140509));
    expect(await screen.findByText(/\+۲۵٪ در ۱۵ روز اول/)).toBeInTheDocument();
  });
});
