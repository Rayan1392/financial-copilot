import { describe, expect, it } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { AnswerDensityContext } from "@/components/app/answer-density";
import { OptionComparisonCard } from "../option-comparison-card";
import {
  OPTION_ADVICE_NOTE,
  OPTION_BOOK_NOT_CURRENT_NOTE,
  OPTION_COMPARISON_WORDING,
  OPTION_IMPLAUSIBLE_NOTE,
  OPTION_VIEW_NOTE,
  OPTION_VOLUME_NOTE,
  OPTION_VOLUME_NOTE_VERSION_1,
  formatOptionDate,
  formatOptionDistance,
  formatOptionFeePercent,
  formatOptionMoney,
  formatOptionPercent,
  initialOptionExpiry,
  initialOptionView,
  optionFeesText,
  optionViewsWithRows,
  type OptionComparison,
  type OptionComparisonRow,
} from "@/lib/chat/option-comparison";
import { symbolAnalysisPrompts } from "@/lib/chat/symbol-prompts";

const row = (
  overrides: Partial<OptionComparisonRow> & { symbol: string },
): OptionComparisonRow => ({
  strikePrice: 1000,
  contractSize: 1000,
  openInterest: 100,
  state: "Fillable",
  fillPrice: 544,
  availableVolume: 10,
  lastPrice: 540,
  isNearestToMoney: false,
  isRequestedContract: false,
  highlights: [],
  ...overrides,
});

const comparison = (overrides: Partial<OptionComparison> = {}): OptionComparison => ({
  version: 1,
  underlyingSymbol: "اخابر",
  underlyingClass: "Share",
  underlyingPrice: 1489,
  underlyingTradingDate: "2026-11-28",
  underlyingObservedAt: "2026-11-28T06:30:00Z",
  quantityInContracts: 1,
  requestedView: "Call",
  availableExpiryDates: ["2026-12-09", "2027-01-13"],
  fees: { trade: 0.001, exercise: 0.0005, shareTransferTax: 0.005 },
  orderBookIsCurrent: true,
  orderBookObservedAt: "2026-11-28T06:30:00Z",
  openInterestObservedAt: "2026-11-28T06:30:00Z",
  views: [
    {
      view: "Call",
      expiries: [
        {
          expiryDate: "2026-12-09",
          daysToExpiry: 11,
          rows: [
            row({
              symbol: "ضمخا9019",
              strikePrice: 800,
              fillPrice: 730,
              effectivePurchaseCost: 1531.13,
              breakEvenDistance: 0.0283,
              timeValue: 41,
              impliedAnnualRate: 1.7,
              leverage: 2.04,
              cashAtExpiry: 800400,
              highlights: ["lowest_effective_purchase_cost"],
            }),
            row({
              symbol: "ضمخا9021",
              effectivePurchaseCost: 1545.044,
              breakEvenDistance: 0.0376,
              timeValue: 55,
              impliedAnnualRate: 1.825,
              leverage: 2.74,
              cashAtExpiry: 1000500,
              isNearestToMoney: true,
            }),
            row({
              symbol: "ضمخا9027",
              strikePrice: 1600,
              state: "NoOrder",
              fillPrice: null,
              availableVolume: 0,
            }),
            row({
              symbol: "ضمخا9028",
              strikePrice: 1700,
              state: "NotFillable",
              fillPrice: null,
              availableVolume: 3,
            }),
          ],
        },
        {
          expiryDate: "2027-01-13",
          daysToExpiry: 46,
          rows: [
            row({
              symbol: "ضمخا1051",
              strikePrice: 1200,
              fillPrice: 454,
              effectivePurchaseCost: 1655,
            }),
          ],
        },
      ],
    },
    {
      view: "Put",
      expiries: [
        {
          expiryDate: "2026-12-09",
          daysToExpiry: 11,
          rows: [
            row({
              symbol: "طمخا9025",
              strikePrice: 1400,
              fillPrice: 20,
              effectiveSalePrice: 1372.28,
              distanceFromMarket: -0.0784,
              protectionCost: 0.0134,
            }),
          ],
        },
      ],
    },
    { view: "CoveredCall", expiries: [] },
  ],
  ...overrides,
});

describe("option comparison formatting", () => {
  it("formats money, percentages, distances and dates in the product's Persian style", () => {
    expect(formatOptionMoney(1545.044)).toBe("۱٬۵۴۵");
    expect(formatOptionMoney(null)).toBe("—");
    expect(formatOptionPercent(0.0376)).toBe("۳٫۸٪");
    expect(formatOptionPercent(1.825, 0)).toBe("۱۸۳٪");
    expect(formatOptionDistance(0.0376)).toBe("۳٫۸٪ بالاتر");
    expect(formatOptionDistance(-0.0784)).toBe("۷٫۸٪ پایین‌تر");
    expect(formatOptionDate("2026-12-09")).toBe("۱۴۰۵/۰۹/۱۸");
  });

  it("offers only the views that have rows and opens on the asked one", () => {
    const data = comparison();
    expect(optionViewsWithRows(data).map((item) => item.view)).toEqual(["Call", "Put"]);
    expect(initialOptionView(data)).toBe("Call");
    expect(initialOptionView(comparison({ requestedView: "CoveredCall" }))).toBe("Call");
    expect(initialOptionView(comparison({ requestedView: "Put" }))).toBe("Put");
    expect(initialOptionExpiry(data.views[0])).toBe("2026-12-09");
  });

  it("states the transfer tax only where the underlying is delivered, and none for fund units", () => {
    expect(optionFeesText(comparison(), "Call")).toBe("کارمزدها: معامله ۰٫۱۰٪، اعمال ۰٫۰۵٪");
    expect(optionFeesText(comparison(), "Put")).toContain("مالیات نقل‌وانتقال ۰٫۵۰٪");
    expect(optionFeesText(comparison({ underlyingClass: "FundUnit" }), "Put")).toContain(
      "مالیات نقل‌وانتقال ۰٫۰۰٪",
    );
  });

  it("shows a fee rate with three decimals only when it needs them (BUG-137)", () => {
    expect(formatOptionFeePercent(0.00103)).toBe("۰٫۱۰۳٪");
    expect(formatOptionFeePercent(0.0005)).toBe("۰٫۰۵٪");
    expect(
      optionFeesText(
        comparison({ fees: { trade: 0.00103, exercise: 0.0005, shareTransferTax: 0.005 } }),
        "Call",
      ),
    ).toBe("کارمزدها: معامله ۰٫۱۰۳٪، اعمال ۰٫۰۵٪");
  });

  it("never uses recommending words", () => {
    for (const text of OPTION_COMPARISON_WORDING)
      for (const banned of ["بهترین", "مناسب", "پیشنهاد", "فرصت"])
        expect(text).not.toContain(banned);
  });
});

const cardList = () => screen.getByRole("list", { name: "قراردادها" });

const renderCompact = (data: OptionComparison) =>
  render(
    <AnswerDensityContext.Provider value="compact">
      <OptionComparisonCard data={data} />
    </AnswerDensityContext.Provider>,
  );

describe("OptionComparisonCard", () => {
  it("shows the asked view with fillable rows, highlights, notes and data time", () => {
    render(<OptionComparisonCard data={comparison()} />);

    const card = screen.getByTestId("option-comparison-card");
    expect(
      within(card).getByRole("heading", {
        name: "مقایسهٔ هزینهٔ خرید از مسیر اختیار خرید — اخابر",
      }),
    ).toBeTruthy();
    expect(within(card).getByText("۱٬۴۸۹")).toBeTruthy();
    const rows = within(card).getAllByRole("row").slice(1);
    expect(rows).toHaveLength(2);
    expect(within(rows[0]).getByText("ضمخا۹۰۱۹")).toBeTruthy();
    expect(within(rows[0]).getByText("کمترین هزینهٔ مؤثر")).toBeTruthy();
    expect(within(rows[1]).getByText("۱٬۵۴۵")).toBeTruthy();
    expect(within(rows[1]).getByText("۳٫۸٪ بالاتر")).toBeTruthy();
    expect(within(rows[1]).getByText("نزدیک به قیمت سهم")).toBeTruthy();
    expect(within(card).getByText(OPTION_VIEW_NOTE.Call)).toBeTruthy();
    expect(within(card).getByText(OPTION_ADVICE_NOTE)).toBeTruthy();
    expect(within(card).getByText("کارمزدها: معامله ۰٫۱۰٪، اعمال ۰٫۰۵٪")).toBeTruthy();
    expect(within(card).getByText(/زمان عمق سفارش: ۱۴۰۵\/۰۹\/۰۷/)).toBeTruthy();
    expect(within(card).getByText(/مبلغ لازم در سررسید برای اعمال فیزیکی یک قرارداد/)).toBeTruthy();
  });

  it("keeps rows without orders collapsed until asked", () => {
    render(<OptionComparisonCard data={comparison()} />);

    const toggle = screen.getByRole("button", { name: /نمایش بدون سفارش‌ها/ });
    expect(toggle.getAttribute("aria-expanded")).toBe("false");
    expect(screen.queryByText("ضمخا۹۰۲۷")).toBeNull();

    fireEvent.click(toggle);

    const table = within(screen.getByRole("table"));
    expect(table.getByText("ضمخا۹۰۲۷")).toBeTruthy();
    expect(table.getByText("بدون سفارش")).toBeTruthy();
    expect(table.getByText("حجم ناکافی (۳)")).toBeTruthy();
    expect(within(cardList()).getByText("حجم ناکافی (۳)")).toBeTruthy();
    expect(screen.getByRole("button", { name: /پنهان‌کردن بدون سفارش‌ها/ })).toBeTruthy();
  });

  it("labels an implausible order, keeps its quoted price, and explains it (BUG-137)", () => {
    const data = comparison({ version: 4 });
    const expiry = data.views[0].expiries[0];
    expiry.rows = [
      ...expiry.rows,
      row({
        symbol: "ضمخا9030",
        strikePrice: 1900,
        state: "ImplausibleOrder",
        fillPrice: 100000,
        availableVolume: 3,
      }),
    ];
    render(<OptionComparisonCard data={data} />);

    expect(screen.queryByText("ضمخا۹۰۳۰")).toBeNull();
    expect(screen.getByText(OPTION_IMPLAUSIBLE_NOTE)).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: /نمایش بدون سفارش‌ها/ }));

    const table = within(screen.getByRole("table"));
    const implausible = table.getByText("ضمخا۹۰۳۰").closest("tr")!;
    expect(within(implausible).getByText("قیمت عرضهٔ غیرعادی")).toBeTruthy();
    expect(within(implausible).getByText("۱۰۰٬۰۰۰")).toBeTruthy();
  });

  it("switches view and expiry with tabs", () => {
    render(<OptionComparisonCard data={comparison()} />);

    fireEvent.click(screen.getByRole("tab", { name: /۱۴۰۵\/۱۰\/۲۳/ }));
    expect(within(screen.getByRole("table")).getByText("ضمخا۱۰۵۱")).toBeTruthy();
    expect(screen.queryByText("ضمخا۹۰۲۱")).toBeNull();

    fireEvent.click(screen.getByRole("tab", { name: "اختیار فروش" }));
    expect(
      screen.getByRole("heading", { name: "مقایسهٔ قیمت فروش از مسیر اختیار فروش — اخابر" }),
    ).toBeTruthy();
    const table = within(screen.getByRole("table"));
    expect(table.getByText("طمخا۹۰۲۵")).toBeTruthy();
    expect(table.getByText("۷٫۸٪ پایین‌تر")).toBeTruthy();
    expect(screen.getByText(OPTION_VIEW_NOTE.Put)).toBeTruthy();
    expect(screen.queryByRole("tab", { name: "کاورد کال" })).toBeNull();
  });

  it("shows trade prices only when the order book is not current", () => {
    render(<OptionComparisonCard data={comparison({ orderBookIsCurrent: false })} />);

    expect(screen.getByRole("status").textContent).toBe(OPTION_BOOK_NOT_CURRENT_NOTE);
    expect(screen.getByRole("columnheader", { name: "آخرین معامله" })).toBeTruthy();
    expect(screen.queryByRole("columnheader", { name: "هزینهٔ مؤثر" })).toBeNull();
    expect(screen.getAllByRole("row").slice(1)).toHaveLength(4);
    expect(screen.queryByRole("button", { name: /بدون سفارش‌ها/ })).toBeNull();
  });

  it("opens on the expiry of the asked contract and marks its row", () => {
    const data = comparison();
    data.views[0].expiries[1].rows[0].isRequestedContract = true;

    render(<OptionComparisonCard data={data} />);

    const requested = within(screen.getByRole("table")).getByText("ضمخا۱۰۵۱").closest("tr");
    expect(requested?.getAttribute("data-requested")).toBe("true");
    const card = within(cardList()).getByText("ضمخا۱۰۵۱").closest("li");
    expect(card?.getAttribute("data-requested")).toBe("true");
  });

  it("renders nothing when no view has rows", () => {
    const { container } = render(<OptionComparisonCard data={comparison({ views: [] })} />);
    expect(container.firstChild).toBeNull();
  });
});

// Change «option-card-no-sideways-scroll»: phones get one card per contract instead of a sideways-scrolling table.
describe("OptionComparisonCard contract cards", () => {
  it("renders both layouts outside the phone workspace, with no fixed minimum width or inner scroll", () => {
    const { container } = render(<OptionComparisonCard data={comparison()} />);

    expect(container.querySelector("[data-layout='table']")).toBeTruthy();
    expect(container.querySelector("[data-layout='cards']")).toBeTruthy();
    expect(container.innerHTML).not.toMatch(/min-w-\[|overflow-x-auto/);
  });

  it("shows only contract cards in the phone workspace", () => {
    renderCompact(comparison());

    expect(screen.queryByRole("table")).toBeNull();
    expect(screen.getAllByTestId("option-contract")).toHaveLength(2);
  });

  it("puts the three compared figures in tiles and every other figure on detail lines", () => {
    renderCompact(comparison());

    const [first, second] = screen.getAllByTestId("option-contract");
    const card = within(second);
    expect(card.getByText("ضمخا۹۰۲۱")).toBeTruthy();
    expect(card.getByText("نزدیک به قیمت سهم")).toBeTruthy();
    expect(second.getAttribute("data-nearest-to-money")).toBe("true");

    const [tiles, details] = second.querySelectorAll("dl");
    expect([...tiles.querySelectorAll("dt")].map((dt) => dt.textContent)).toEqual([
      "عرضه",
      "هزینهٔ مؤثر",
      "نسبت به قیمت سهم",
    ]);
    expect(within(tiles as HTMLElement).getByText("۱٬۵۴۵")).toBeTruthy();
    expect(within(tiles as HTMLElement).getByText("۳٫۸٪ بالاتر")).toBeTruthy();
    expect([...details.querySelectorAll("dt")].map((dt) => dt.textContent)).toEqual([
      "ارزش زمانی:",
      "نرخ ضمنی سالانه:",
      "اهرم ساده:",
      "جمع حجم عرضه (تا ۵ سطر):",
    ]);
    expect(within(details as HTMLElement).getByText("۲٫۷")).toBeTruthy();
    expect(within(first).getByText("کمترین هزینهٔ مؤثر")).toBeTruthy();
  });

  it("uses the put figures on the put view", () => {
    renderCompact(comparison({ requestedView: "Put" }));

    const contract = screen.getByTestId("option-contract");
    const [tiles, details] = contract.querySelectorAll("dl");
    expect([...tiles.querySelectorAll("dt")].map((dt) => dt.textContent)).toEqual([
      "عرضه",
      "قیمت فروش مؤثر",
      "نسبت به قیمت سهم",
    ]);
    expect(within(tiles as HTMLElement).getByText("۷٫۸٪ پایین‌تر")).toBeTruthy();
    expect([...details.querySelectorAll("dt")].map((dt) => dt.textContent)).toEqual([
      "هزینهٔ پوشش:",
      "جمع حجم عرضه (تا ۵ سطر):",
    ]);
  });

  it("keeps the four-column table for a stale order book, also on the phone", () => {
    renderCompact(comparison({ orderBookIsCurrent: false }));

    expect(screen.queryByTestId("option-contract")).toBeNull();
    expect(screen.getAllByRole("columnheader").map((header) => header.textContent)).toEqual([
      "نماد",
      "قیمت اعمال",
      "آخرین معامله",
      "موقعیت باز",
    ]);
  });
});

describe("option entry points", () => {
  // The option question of the new-chat catalog follows `OptionAnswers:StarterCardEnabled` on the server
  // (Feature 183, AskableQuestionCatalog183Tests).
  it("adds the symbol shortcut only for symbols that have listed options", () => {
    expect(symbolAnalysisPrompts("اخابر").some((prompt) => prompt.id === "option-calls")).toBe(
      false,
    );
    expect(
      symbolAnalysisPrompts("اخابر", { optionCalls: true }).find(
        (prompt) => prompt.id === "option-calls",
      )?.text,
    ).toBe("اختیار خرید اخابر");
  });
});

describe("options guide link (Feature 173)", () => {
  it("ends the footer with the guide link to the buying-through-options section", () => {
    render(<OptionComparisonCard data={comparison()} />);
    const link = screen.getByTestId("option-guide-link");
    expect(link.textContent).toBe("راهنما و آموزش اختیار معامله");
    expect(link.getAttribute("href")).toBe("/options-guide?source=desktop#buying-through-options");
    expect(link.closest("footer")?.lastElementChild?.contains(link)).toBe(true);
  });

  it("opens the guide in the phone workspace from the compact card", () => {
    renderCompact(comparison());
    expect(screen.getByTestId("option-guide-link").getAttribute("href")).toBe(
      "/options-guide?source=mobile#buying-through-options",
    );
  });
});

// Change «option-volume-columns» (BUG-078): order volume at the price and traded volume are two named figures.
describe("OptionComparisonCard volumes", () => {
  const version2 = (overrides: Partial<OptionComparison> = {}) => {
    const data = comparison({ version: 2, ...overrides });
    const volumes: Record<string, Partial<OptionComparisonRow>> = {
      ضمخا9019: { availableVolume: 618, topVolume: 281, tradedVolume: 21375 },
      ضمخا9021: { availableVolume: 10, topVolume: 10, tradedVolume: 0 },
      ضمخا9028: { availableVolume: 3, topVolume: 3, tradedVolume: null },
    };
    data.views[0].expiries[0].rows.forEach((item) => Object.assign(item, volumes[item.symbol]));
    return data;
  };
  const headers = () => screen.getAllByRole("columnheader").map((cell) => cell.textContent);
  const cells = (index: number) =>
    within(screen.getAllByRole("row")[index + 1])
      .getAllByRole("cell")
      .map((cell) => cell.textContent);

  it("names both figures, and keeps a known zero apart from an unknown value", () => {
    render(<OptionComparisonCard data={version2()} />);
    fireEvent.click(screen.getByRole("button", { name: /نمایش بدون سفارش‌ها/ }));

    expect(headers().slice(-2)).toEqual(["حجم عرضه (سطر اول)", "حجم معاملات"]);
    expect(cells(0).slice(-2)).toEqual(["۲۸۱", "۲۱٬۳۷۵"]);
    expect(cells(1).slice(-2)).toEqual(["۱۰", "۰"]);
    expect(cells(3).slice(-2)).toEqual(["۳", "—"]);
    expect(screen.getByText(OPTION_VOLUME_NOTE)).toBeTruthy();
  });

  it("names the bid side on the covered-call view", () => {
    const data = version2({ requestedView: "CoveredCall" });
    data.views[2].expiries = [
      {
        expiryDate: "2026-12-09",
        daysToExpiry: 11,
        rows: [row({ symbol: "ضمخا9026", topVolume: 200, tradedVolume: 5 })],
      },
    ];
    render(<OptionComparisonCard data={data} />);

    expect(headers().slice(-2)).toEqual(["حجم تقاضا (سطر اول)", "حجم معاملات"]);
    expect(cells(0).slice(-2)).toEqual(["۲۰۰", "۵"]);
  });

  it("shows both figures on the contract cards of the phone workspace", () => {
    renderCompact(version2());

    const details = screen.getAllByTestId("option-contract")[0].querySelectorAll("dl")[1];
    expect([...details.children].slice(-2).map((item) => item.textContent)).toEqual([
      "حجم عرضه (سطر اول):۲۸۱",
      "حجم معاملات:۲۱٬۳۷۵",
    ]);
  });

  it("keeps the sum of a version 1 answer under its true name, without a traded column", () => {
    render(<OptionComparisonCard data={comparison()} />);

    expect(headers()).toContain("جمع حجم عرضه (تا ۵ سطر)");
    expect(headers()).not.toContain("حجم معاملات");
    expect(screen.getByText(OPTION_VOLUME_NOTE_VERSION_1)).toBeTruthy();
    expect(screen.queryByText(OPTION_VOLUME_NOTE)).toBeNull();
  });

  it("never uses «حجم» alone and leaves the stale-book table as it was", () => {
    const { unmount } = render(<OptionComparisonCard data={version2()} />);
    expect(headers()).not.toContain("حجم");
    unmount();

    render(<OptionComparisonCard data={version2({ orderBookIsCurrent: false })} />);
    expect(headers()).toEqual(["نماد", "قیمت اعمال", "آخرین معامله", "موقعیت باز"]);
  });
});
