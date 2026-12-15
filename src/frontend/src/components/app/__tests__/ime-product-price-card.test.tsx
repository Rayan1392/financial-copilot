import { fireEvent, render, screen } from "@testing-library/react";
import { beforeAll, describe, expect, it, vi } from "vitest";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import { chartRows, parseImeProductPriceCard, trendQuestion } from "@/lib/chat/ime-product-price";
import { ImeProductPriceCard } from "../ime-product-price-card";

// Feature 208 Slice B (B4): the product price card, its parser and its chips.

beforeAll(() => {
  globalThis.ResizeObserver ??= class {
    observe() {}
    unobserve() {}
    disconnect() {}
  } as unknown as typeof ResizeObserver;
});

const DISCLAIMER = "قیمت معاملات بورس کالا؛ فروش خارج از بورس و قراردادهای بلندمدت در آن نیست.";

const point = (from: string, yearMonth: number, price: number) => ({
  from,
  to: from,
  yearMonth,
  price,
  basePrice: price * 0.9,
  competitionPercent: 11.1,
  demandToSupply: 2,
  soldQuantity: 1000,
  offeredQuantity: 1000,
  valueThousandRial: 1,
  trades: 1,
});

function trendJson(extra: Record<string, unknown> = {}): Record<string, unknown> {
  return {
    mode: "Trend",
    symbol: "کگهر",
    companyName: "سنگ آهن گهرزمین",
    fromLabelFa: "آبان ۱۴۰۵",
    toLabelFa: "آذر ۱۴۰۵",
    productLabel: "گندله",
    grades: ["گندله", "گندله اکسیدی"],
    mainSeries: {
      bucket: "Cash",
      sourceUnit: "تن",
      currency: null,
      priceUnit: "تومان بر تن",
      quantityUnit: "تن",
      days: [point("2026-11-01", 140508, 5_000_000), point("2026-11-29", 140509, 6_000_000)],
      months: [point("2026-11-01", 140508, 5_000_000), point("2026-11-29", 140509, 6_000_000)],
    },
    otherSeries: [
      {
        bucket: 1,
        currency: null,
        priceUnit: "تومان بر تن",
        quantityUnit: "تن",
        days: [point("2026-11-29", 140509, 7_000_000)],
        months: [point("2026-11-29", 140509, 7_000_000)],
      },
    ],
    summary: {
      lastTradeDateFa: "۸ آذر ۱۴۰۵",
      lastPrice: 6_000_000,
      lastMonthLabelFa: "آذر ۱۴۰۵",
      lastMonthPrice: 6_000_000,
      previousMonthLabelFa: "آبان ۱۴۰۵",
      monthChangePercent: 20,
      firstMonthLabelFa: "آبان ۱۴۰۵",
      windowChangePercent: 20,
      lastMonthCompetitionPercent: 11.1,
      lastMonthDemandToSupply: 2,
      lastMonthSoldQuantity: 1000,
    },
    codalRates: [{ yearMonth: 140508, monthLabelFa: "آبان ۱۴۰۵", rateToman: 4_800_000 }],
    codalTitle: "گندله",
    codalNoteFa: null,
    products: [],
    noteFa: null,
    disclaimerFa: DISCLAIMER,
    ...extra,
  };
}

describe("ime product price card", () => {
  it("parses a trend card, numeric buckets included", () => {
    const card = parseImeProductPriceCard(trendJson())!;
    expect(card.mode).toBe("Trend");
    expect(card.otherSeries[0].bucket).toBe("Credit");
    expect(chartRows(card).map((row) => row.codal)).toEqual([4_800_000, null]);
  });

  it("rejects an unknown shape so the text answer shows", () => {
    expect(parseImeProductPriceCard({ symbol: "کگهر" })).toBeNull();
    expect(parseImeProductPriceCard(trendJson({ mainSeries: null }))).toBeNull();
  });

  it("shows the headline, the credit line apart and asks a grade by its chip", () => {
    const onAsk = vi.fn();
    render(<ImeProductPriceCard data={parseImeProductPriceCard(trendJson())!} onAsk={onAsk} />);

    expect(screen.getByText(/قیمت گندله کگهر در بورس کالا/)).toBeTruthy();
    expect(screen.getByTestId("ime-price-summary").textContent).toContain(
      "۶,۰۰۰,۰۰۰".replace(/,/g, "٬"),
    );
    expect(screen.getByTestId("ime-price-others").textContent).toContain("نسیه");
    expect(screen.getByText(DISCLAIMER)).toBeTruthy();

    fireEvent.click(screen.getByRole("button", { name: "گندله اکسیدی" }));
    expect(onAsk).toHaveBeenCalledWith(trendQuestion("گندله اکسیدی", "کگهر"));
  });

  it("lists products with their last price as chips", () => {
    const list = parseImeProductPriceCard(
      trendJson({
        mode: "ProductList",
        mainSeries: null,
        summary: null,
        products: [
          {
            key: "گندله",
            label: "گندله",
            grades: [],
            lastTradeDateFa: "۸ آذر ۱۴۰۵",
            lastPrice: 6_000_000,
            priceUnit: "تومان بر تن",
          },
          {
            key: "کنسانتره",
            label: "کنسانتره",
            grades: [],
            lastTradeDateFa: null,
            lastPrice: null,
            priceUnit: null,
          },
        ],
      }),
    )!;
    const onAsk = vi.fn();
    render(<ImeProductPriceCard data={list} onAsk={onAsk} />);

    expect(screen.getByTestId("ime-product-list").textContent).toContain("کنسانتره");
    fireEvent.click(screen.getByRole("button", { name: "کنسانتره" }));
    expect(onAsk).toHaveBeenCalledWith("روند قیمت کنسانتره کگهر در بورس کالا");
  });

  it("is mapped from the stored assistant payload", () => {
    const block = mapAssistantBlock(
      { message: "x", imeProductPriceCard: trendJson() } as never,
      "x",
    );
    expect(block.imeProductPrice?.symbol).toBe("کگهر");
  });
});
