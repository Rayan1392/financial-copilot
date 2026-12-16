import { fireEvent, render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import {
  compactPriceText,
  companyProductsQuestion,
  parseImeProductPriceCard,
} from "@/lib/chat/ime-product-price";
import { ImeProductPriceCard } from "../ime-product-price-card";
import { AnswerPictureContext } from "../answer-picture";

// Feature 214 Slice A (A5): the company products card, its parser, filters, window switch and product questions.

const figures = (segment: string, value: number, extra: Record<string, unknown> = {}) => ({
  segment,
  valueThousandRial: value * 10_000_000,
  valueBillionToman: value,
  sharePercent: null,
  soldQuantity: 1000,
  offeredQuantity: 1200,
  quantityUnit: "تن",
  lastPrice: 68_400_000,
  priceUnit: "تومان بر تن",
  monthChangePercent: 4.1,
  competitionPercent: 12,
  demandToSupply: 1.6,
  lastTradeDate: "2026-12-16",
  lastTradeDateFa: "۲۵ آذر ۱۴۰۵",
  unsoldOffers: 0,
  lastOfferDate: "2026-12-16",
  lastOfferDateFa: "۲۵ آذر ۱۴۰۵",
  ...extra,
});

function cardJson(products = 3): Record<string, unknown> {
  const rows = [
    {
      key: "پلی اتیلن",
      label: "پلی اتیلن سنگین",
      grades: [],
      segments: [
        figures("All", 23820, { sharePercent: 85.8 }),
        figures("Cash", 20000, { sharePercent: 90 }),
        figures("Forward", 3820, { sharePercent: 100 }),
      ],
    },
    {
      key: "تری اتانول",
      label: "تری اتانول آمین",
      grades: [
        { name: "تری اتانول آمین TEAB", figures: figures("All", 1874) },
        { name: "تری اتانول آمین TEAKG", figures: figures("All", 962) },
      ],
      segments: [figures("All", 2836, { sharePercent: 10.2 }), figures("Cash", 2836)],
    },
    {
      key: "پروپیلن",
      label: "پروپیلن گلایکول",
      grades: [],
      segments: [
        figures("All", 0, {
          lastPrice: null,
          lastTradeDateFa: null,
          unsoldOffers: 3,
          lastOfferDateFa: "۱۸ آذر ۱۴۰۵",
        }),
        figures("Cash", 0, { lastPrice: null, unsoldOffers: 3 }),
      ],
    },
  ];
  for (let index = rows.length; index < products; index++)
    rows.push({
      key: `k${index}`,
      label: `کالای ${index}`,
      grades: [],
      segments: [figures("All", 1), figures("Cash", 1)],
    });
  return {
    mode: "CompanyProducts",
    symbol: "شاراک",
    companyName: "پتروشیمی شازند",
    fromLabelFa: "۲۶ شهریور ۱۴۰۵",
    toLabelFa: "۲۵ آذر ۱۴۰۵",
    grades: [],
    otherSeries: [],
    codalRates: [],
    products: [],
    noteFa: null,
    disclaimerFa: "قیمت معاملات بورس کالا؛ فروش خارج از بورس و قراردادهای بلندمدت در آن نیست.",
    companyProducts: {
      days: 90,
      previousValueBillionToman: 23500,
      changePercent: 18,
      exportSharePercent: 0,
      forwardSharePercent: 13.8,
      totals: [
        { segment: "All", valueBillionToman: 27750, soldOfOfferedPercent: 84, products: 3 },
        { segment: "Cash", valueBillionToman: 22836, soldOfOfferedPercent: 80, products: 3 },
        { segment: "Forward", valueBillionToman: 3820, soldOfOfferedPercent: 100, products: 1 },
      ],
      products: rows,
    },
  };
}

describe("ime company products card", () => {
  it("parses the payload and refuses a CompanyProducts card without rows", () => {
    const card = parseImeProductPriceCard(cardJson());
    expect(card?.mode).toBe("CompanyProducts");
    expect(card?.companyProducts?.products).toHaveLength(3);
    expect(card?.companyProducts?.products[1].grades).toHaveLength(2);
    const empty = cardJson();
    (empty.companyProducts as { products: unknown[] }).products = [];
    expect(parseImeProductPriceCard(empty)).toBeNull();
  });

  it("shows totals and every product, offer-only last", () => {
    const card = parseImeProductPriceCard(cardJson())!;
    render(<ImeProductPriceCard data={card} onAsk={vi.fn()} />);
    const list = screen.getByTestId("ime-products-list");
    const items = within(list)
      .getAllByRole("listitem")
      .filter((item) => item.parentElement === list);
    expect(items).toHaveLength(3);
    expect(items[0].textContent).toContain("پلی اتیلن سنگین");
    expect(items[2].textContent).toContain("فروش نرفت");
    expect(items[2].textContent).toContain("۳ عرضهٔ بی‌خریدار");
    expect(screen.getByTestId("ime-products-totals").textContent).toContain("۲۷٬۷۵۰");
  });

  it("filters rows and totals by segment on the client", () => {
    const card = parseImeProductPriceCard(cardJson())!;
    render(<ImeProductPriceCard data={card} onAsk={vi.fn()} />);
    fireEvent.click(within(screen.getByTestId("ime-products-segments")).getByText("سلف"));
    const list = screen.getByTestId("ime-products-list");
    expect(
      within(list)
        .getAllByRole("listitem")
        .filter((item) => item.parentElement === list),
    ).toHaveLength(1);
    expect(screen.getByTestId("ime-products-totals").textContent).toContain("۳٬۸۲۰");
  });

  it("asks the trend of a product and a new window", () => {
    const onAsk = vi.fn();
    const card = parseImeProductPriceCard(cardJson())!;
    render(<ImeProductPriceCard data={card} onAsk={onAsk} />);
    fireEvent.click(within(screen.getByTestId("ime-products-list")).getByText("پلی اتیلن سنگین"));
    expect(onAsk).toHaveBeenCalledWith("روند قیمت پلی اتیلن سنگین شاراک در بورس کالا");
    fireEvent.click(within(screen.getByTestId("ime-products-window")).getByText("۳۰ روز"));
    expect(onAsk).toHaveBeenCalledWith("محصولات شاراک در بورس کالا ۳۰ روز اخیر");
    expect(within(screen.getByTestId("ime-products-window")).getByText("۹۰ روز")).toHaveProperty(
      "disabled",
      true,
    );
  });

  it("collapses after ten rows and shows all on request", () => {
    const card = parseImeProductPriceCard(cardJson(14))!;
    render(<ImeProductPriceCard data={card} onAsk={vi.fn()} />);
    const list = () => screen.getByTestId("ime-products-list");
    const count = () =>
      within(list())
        .getAllByRole("listitem")
        .filter((item) => item.parentElement === list()).length;
    expect(count()).toBe(10);
    fireEvent.click(screen.getByText(/نمایش همه/));
    expect(count()).toBe(14);
  });

  it("draws the picture without buttons", () => {
    const card = parseImeProductPriceCard(cardJson())!;
    render(
      <AnswerPictureContext.Provider value={true}>
        <ImeProductPriceCard data={card} onAsk={vi.fn()} />
      </AnswerPictureContext.Provider>,
    );
    expect(screen.queryByTestId("ime-products-window")).toBeNull();
    expect(screen.queryByTestId("ime-products-segments")).toBeNull();
    expect(screen.getByTestId("ime-company-products-card").querySelectorAll("button")).toHaveLength(
      0,
    );
  });

  it("formats prices and questions", () => {
    expect(compactPriceText(68_400_000, "تومان بر تن")).toBe("۶۸٫۴ میلیون تومان/تن");
    expect(companyProductsQuestion("شاراک")).toBe("محصولات شاراک در بورس کالا");
  });
});
