import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type {
  ImePricePoint,
  ImeProductPriceResult,
} from "@/integrations/financial-copilot/ime-admin-client";

const getImeProductPrices =
  vi.fn<(query: { symbol: string; product?: string }) => Promise<ImeProductPriceResult>>();

vi.mock("@/integrations/financial-copilot/ime-admin-client", () => ({
  getImeProductPrices: (query: { symbol: string; product?: string }) => getImeProductPrices(query),
}));

// Recharts' ResponsiveContainer needs ResizeObserver, which jsdom lacks.
globalThis.ResizeObserver ??= class {
  observe() {}
  unobserve() {}
  disconnect() {}
} as unknown as typeof ResizeObserver;

const { ImeProductPricesTab } = await import("../ime-product-prices-tab");

// Feature 208 Slice A (A5): symbol → product chips → chart and monthly table of the cash line.

const point = (from: string, yearMonth: number, price: number): ImePricePoint => ({
  from,
  to: from,
  yearMonth,
  price,
  basePrice: 4_000_000,
  minPrice: price - 100_000,
  maxPrice: price + 100_000,
  competitionPercent: 25,
  demandToSupply: 1.5,
  soldQuantity: 20_000,
  offeredQuantity: 30_000,
  valueThousandRial: 1_000_000_000,
  trades: 1,
});

const base: ImeProductPriceResult = {
  status: "Ok",
  company: {
    companyId: "c1",
    name: "سنگ آهن گهر زمین",
    companySymbol: "کگهر",
    providerName: "NoavaranAmin",
    externalCompanyId: "1",
  },
  from: "2025-12-14",
  to: "2026-12-13",
  products: [
    {
      key: "گندله",
      label: "گندله",
      names: ["گندله"],
      valueThousandRial: 5e10,
      lastTradeDate: "2026-12-13",
    },
    {
      key: "کنسانتره",
      label: "کنسانتره سنگ آهن",
      names: ["کنسانتره سنگ آهن"],
      valueThousandRial: 1e10,
      lastTradeDate: "2026-12-10",
    },
  ],
  product: null,
  goodsNames: [],
  series: [],
};

describe("ImeProductPricesTab", () => {
  it("lists the company's products, then shows the chosen product's months", async () => {
    getImeProductPrices.mockResolvedValueOnce(base).mockResolvedValueOnce({
      ...base,
      product: base.products[0],
      goodsNames: ["گندله"],
      series: [
        {
          bucket: "Cash",
          sourceUnit: "تن",
          currency: null,
          priceUnit: "تومان بر تن",
          quantityUnit: "تن",
          days: [point("2026-11-22", 140509, 5_000_000), point("2026-11-29", 140509, 5_200_000)],
          months: [point("2026-10-23", 140508, 4_800_000), point("2026-11-22", 140509, 5_100_000)],
        },
      ],
    });
    render(<ImeProductPricesTab />);

    fireEvent.change(screen.getByLabelText("نماد شرکت"), { target: { value: "کگهر" } });
    fireEvent.click(screen.getByRole("button", { name: "محصولات" }));
    const chip = await screen.findByRole("button", { name: /^گندله/ });
    expect(getImeProductPrices).toHaveBeenLastCalledWith({ symbol: "کگهر", product: undefined });

    fireEvent.click(chip);
    await waitFor(() =>
      expect(getImeProductPrices).toHaveBeenLastCalledWith({ symbol: "کگهر", product: "گندله" }),
    );
    expect(await screen.findByText("میانگین ماه آخر")).toBeInTheDocument();
    expect(screen.getAllByText("۵٬۱۰۰٬۰۰۰").length).toBeGreaterThan(0);
    expect(screen.getByText(/\+۶٫۳٪ نسبت به ماه قبل/)).toBeInTheDocument();
  });

  it("says when the symbol is not mapped", async () => {
    getImeProductPrices.mockRejectedValueOnce(new Error("404 Not Found"));
    render(<ImeProductPricesTab />);
    fireEvent.change(screen.getByLabelText("نماد شرکت"), { target: { value: "نماد" } });
    fireEvent.click(screen.getByRole("button", { name: "محصولات" }));
    expect(await screen.findByText(/نگاشت نشده/)).toBeInTheDocument();
  });
});
