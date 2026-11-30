import { describe, expect, it } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { AnswerDensityContext } from "@/components/app/answer-density";
import { OptionAnalyticsCard, OptionVolatilityCard } from "../option-analytics-card";
import { OptionScreenCard } from "../option-screen-card";
import {
  OPTION_ANALYTICS_WORDING,
  OPTION_IV_HISTORY,
  hasOptionAnalyticsCard,
  type OptionAnalytics,
  type OptionVolatilityAnalysis,
} from "@/lib/chat/option-analytics";
import {
  OPTION_SCREEN,
  OPTION_SCREEN_WORDING,
  screenDifferenceParts,
  screenFilterText,
  sortScreenRows,
} from "@/lib/chat/option-screen";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import {
  IV_HISTORY_FIXTURES,
  SCREEN_FIXTURES,
  ivHistory,
  screenAnalysis,
  screenRow,
} from "./option-screen-fixture";

const BANNED = ["بهترین", "مناسب", "پیشنهاد", "فرصت"];

const renderWith = (node: ReactNode, density: "compact" | "default" = "default") =>
  render(<AnswerDensityContext.Provider value={density}>{node}</AnswerDensityContext.Provider>);

const contractsIn = (element: HTMLElement) =>
  [...element.querySelectorAll("[data-contract]")].map((item) =>
    item.getAttribute("data-contract"),
  );

describe("option screen wording and helpers", () => {
  it("never recommends or ranks", () => {
    for (const text of [...OPTION_SCREEN_WORDING, ...OPTION_ANALYTICS_WORDING])
      for (const banned of BANNED) expect(text).not.toContain(banned);
  });

  it("says what the server's wording says", () => {
    expect(OPTION_SCREEN.title).toBe("غربال اختیار معامله");
    expect(OPTION_SCREEN.note).toBe(
      "این فهرست فقط نتیجهٔ فیلتر و ترتیبی است که خواستید؛ نشانهٔ خرید یا فروش نیست.",
    );
    expect(OPTION_SCREEN.bookNotCurrent).toBe("سرخط، اسپرد و عمق: به‌روز نیست");
    expect(OPTION_IV_HISTORY.title).toBe("نوسان ضمنی در برابر گذشتهٔ خودش");
    expect(OPTION_IV_HISTORY.flatRange).toBe(
      "کمینه و بیشینهٔ بازه برابرند؛ جایگاه در بازه معنا ندارد",
    );
  });

  it("writes each kind of filter as the server does, in Persian digits", () => {
    expect(screenFilterText({ field: "side", values: ["call", "put"] })).toBe(
      "نوع اختیار خرید یا اختیار فروش",
    );
    expect(screenFilterText({ field: "days_to_expiry", minimum: 10, maximum: 60 })).toBe(
      "روز تا سررسید ۱۰ تا ۶۰",
    );
    expect(screenFilterText({ field: "relative_spread", maximum: 0.05 })).toBe(
      "اسپرد نسبی حداکثر ۵٫۰٪",
    );
    expect(screenFilterText({ field: "open_interest", minimum: 12000 })).toBe(
      "موقعیت باز دست‌کم ۱۲٬۰۰۰",
    );
    expect(screenFilterText({ field: "delta", minimum: 0.3, maximum: 0.55 })).toBe(
      "قدر مطلق دلتا ۰٫۳ تا ۰٫۵۵",
    );
    expect(screenFilterText({ field: "difference", minimum: -0.1 })).toBe(
      "اختلاف ارزش نظری با بازار دست‌کم ۱۰٫۰٪ پایین‌تر",
    );
    expect(screenFilterText({ field: "moneyness", values: ["at_the_money"] })).toBe(
      "وضعیت در حوالی قیمت اعمال",
    );
  });

  it("writes a difference as an unsigned amount plus words", () => {
    expect(screenDifferenceParts(0.123)).toEqual({ amount: "۱۲٫۳٪", words: "بالاتر از بازار" });
    expect(screenDifferenceParts(-0.05)).toEqual({ amount: "۵٫۰٪", words: "پایین‌تر از بازار" });
    expect(screenDifferenceParts(null)).toBeNull();
  });

  it("reorders with the server's rule: direction, missing last, symbol as tie-breaker", () => {
    const rows = [
      screenRow(0, { contractSymbol: "ضب", openInterest: 10 }),
      screenRow(1, { contractSymbol: "ضا", openInterest: 10 }),
      screenRow(2, { contractSymbol: "ضج", openInterest: null }),
      screenRow(3, { contractSymbol: "ضد", openInterest: 30 }),
    ];
    expect(
      sortScreenRows(rows, "open_interest", "descending").map((row) => row.contractSymbol),
    ).toEqual(["ضد", "ضا", "ضب", "ضج"]);
    expect(
      sortScreenRows(rows, "open_interest", "ascending").map((row) => row.contractSymbol),
    ).toEqual(["ضا", "ضب", "ضد", "ضج"]);
    const leverage = [
      screenRow(0, { contractSymbol: "طا", effectiveLeverage: { value: -9 } }),
      screenRow(1, { contractSymbol: "ضا", effectiveLeverage: { value: 4 } }),
    ];
    expect(
      sortScreenRows(leverage, "effective_leverage", "descending").map((row) => row.contractSymbol),
    ).toEqual(["طا", "ضا"]);
  });

  it("draws a screen card only with rows, and maps the persisted payload", () => {
    const payload: OptionAnalytics = { version: 4, kind: "Screen", screen: screenAnalysis() };
    expect(hasOptionAnalyticsCard(payload)).toBe(true);
    expect(
      hasOptionAnalyticsCard({ version: 4, kind: "Screen", screen: SCREEN_FIXTURES.empty() }),
    ).toBe(false);
    expect(hasOptionAnalyticsCard({ version: 4, kind: "Screen" })).toBe(false);
    expect(mapAssistantBlock({ optionAnalytics: payload } as never, "").optionAnalytics).toEqual(
      payload,
    );
  });
});

// 50 rows are drawn in both layouts (jsdom applies no container query), so these tests take longer than the default.
describe("OptionScreenCard", { timeout: 30_000 }, () => {
  it("shows the scope, counts, order, filters and the three data times", () => {
    renderWith(
      <OptionAnalyticsCard data={{ version: 4, kind: "Screen", screen: screenAnalysis() }} />,
    );
    const card = screen.getByTestId("option-screen-card");
    expect(within(card).getByRole("heading", { level: 3 }).textContent).toBe(
      "غربال اختیار معامله — همهٔ بازار",
    );
    expect(within(card).getByTestId("screen-counts").textContent).toBe(
      "۱۳۷ قرارداد از ۱٬۸۶۴ قرارداد قابل معامله با فیلترها جور است.",
    );
    expect(within(card).getByTestId("screen-sort-line").textContent).toBe(
      "ترتیب: موقعیت باز، از زیاد به کم (پیش‌فرض)",
    );
    const chips = within(within(card).getByTestId("screen-filters")).getAllByRole("listitem");
    expect(chips.map((chip) => chip.textContent)).toEqual([
      "نوع اختیار خرید یا اختیار فروش",
      "روز تا سررسید ۵ تا ۱۸۰",
      "اسپرد نسبی حداکثر ۲۰٫۰٪",
      "موقعیت باز دست‌کم ۱٬۰۰۰",
      "اختلاف ارزش نظری با بازار ۲۵٫۰٪ پایین‌تر تا ۲۵٫۰٪ بالاتر",
    ]);
    expect(chips.every((chip) => chip.querySelector("button") === null)).toBe(true);
    const times = within(card).getByTestId("screen-data-times");
    expect(times.querySelector("[data-time='snapshot']")?.textContent).toMatch(
      /^قیمت، ارزش نظری، نوسان و یونانی‌ها: پایان روز ۱۴۰۵\/۰۹\/۰۸ \(محاسبه ۱۴۰۵\/۰۹\/۰۸ ۱۷:۳۵\)$/u,
    );
    expect(times.querySelector("[data-time='book']")?.textContent).toBe(
      "سرخط، اسپرد و عمق: ۱۴۰۵/۰۹/۰۹ ۱۲:۱۱",
    );
    expect(times.querySelector("[data-time='open-interest']")?.textContent).toBe(
      "موقعیت باز: ۱۴۰۵/۰۹/۰۹ ۱۲:۰۰",
    );
    expect(within(card).queryByTestId("screen-book-stale")).toBeNull();
    expect(card.textContent).toContain(OPTION_SCREEN.note);
  });

  it("shows 20 rows, then the rest, then 20 again", () => {
    renderWith(<OptionScreenCard data={screenAnalysis()} />);
    const table = screen.getByTestId("screen-table");
    const cards = screen.getByTestId("screen-cards");
    expect(contractsIn(table)).toHaveLength(20);
    expect(contractsIn(cards)).toHaveLength(20);
    expect(screen.getByTestId("screen-shown").textContent).toBe("۲۰ ردیف از ۵۰ ردیف این پاسخ");
    const more = screen.getByTestId("screen-show-more");
    expect(more.textContent).toBe("نمایش ۳۰ ردیف دیگر");
    fireEvent.click(more);
    expect(contractsIn(table)).toHaveLength(50);
    expect(more.getAttribute("aria-expanded")).toBe("true");
    fireEvent.click(more);
    expect(contractsIn(table)).toHaveLength(20);
  });

  it("has no show-more control when every row fits", () => {
    renderWith(<OptionScreenCard data={SCREEN_FIXTURES.partial()} />);
    expect(screen.queryByTestId("screen-show-more")).toBeNull();
  });

  it("sorts the answer's rows from the column headers, with aria-sort, a note and a reset", () => {
    const data = screenAnalysis();
    renderWith(<OptionScreenCard data={data} />);
    const table = screen.getByTestId("screen-table");
    const header = (key: string) => screen.getByTestId(`screen-sort-${key}`).closest("th")!;
    expect(header("open_interest").getAttribute("aria-sort")).toBe("descending");
    expect(header("days_to_expiry").getAttribute("aria-sort")).toBe("none");
    expect(contractsIn(table)[0]).toBe(data.rows[0].contractSymbol);

    fireEvent.click(screen.getByTestId("screen-sort-days_to_expiry"));
    expect(header("days_to_expiry").getAttribute("aria-sort")).toBe("ascending");
    expect(header("open_interest").getAttribute("aria-sort")).toBe("none");
    const ascending = sortScreenRows(data.rows, "days_to_expiry", "ascending");
    expect(contractsIn(table)).toEqual(ascending.slice(0, 20).map((row) => row.contractSymbol));
    expect(screen.getByTestId("screen-sort-line").textContent).toBe(
      "ترتیب: روز تا سررسید، از کم به زیاد",
    );
    expect(screen.getByTestId("screen-reordered").textContent).toContain(
      "ترتیب تازه فقط ۵۰ ردیفِ همین پاسخ را جابه‌جا می‌کند؛ ۱۳۷ قرارداد با فیلترها جور بود.",
    );

    fireEvent.click(screen.getByTestId("screen-sort-days_to_expiry"));
    expect(header("days_to_expiry").getAttribute("aria-sort")).toBe("descending");

    fireEvent.click(screen.getByTestId("screen-sort-reset"));
    expect(screen.queryByTestId("screen-reordered")).toBeNull();
    expect(contractsIn(table)[0]).toBe(data.rows[0].contractSymbol);
    expect(header("open_interest").getAttribute("aria-sort")).toBe("descending");
  });

  it("does not claim more matches when the answer holds them all", () => {
    renderWith(<OptionScreenCard data={SCREEN_FIXTURES.partial()} />);
    fireEvent.click(screen.getByTestId("screen-sort-open_interest"));
    const note = screen.getByTestId("screen-reordered");
    expect(note.textContent).not.toContain("جور بود");
    expect(within(note).getByRole("button").textContent).toBe("ترتیب پاسخ");
  });

  it("sorts on a narrow card with a labelled control and a direction toggle", () => {
    const data = screenAnalysis();
    renderWith(<OptionScreenCard data={data} />, "compact");
    expect(screen.queryByTestId("screen-table")).toBeNull();
    const cards = screen.getByTestId("screen-cards");
    const select = screen.getByLabelText("ترتیب ردیف‌ها") as HTMLSelectElement;
    expect(select.value).toBe("open_interest");
    fireEvent.change(select, { target: { value: "relative_spread" } });
    const direction = screen.getByTestId("screen-direction");
    expect(direction.textContent).toBe("جهت ترتیب: از کم به زیاد");
    expect(contractsIn(cards)).toEqual(
      sortScreenRows(data.rows, "relative_spread", "ascending")
        .slice(0, 20)
        .map((row) => row.contractSymbol),
    );
    fireEvent.click(direction);
    expect(direction.textContent).toBe("جهت ترتیب: از زیاد به کم");
    expect(contractsIn(cards)[0]).toBe(
      sortScreenRows(data.rows, "relative_spread", "descending")[0].contractSymbol,
    );
  });

  it("expands and collapses a row in the table and on a card", () => {
    renderWith(<OptionScreenCard data={SCREEN_FIXTURES.partial()} />);
    const toggle = within(screen.getByTestId("screen-table")).getAllByTestId(
      "screen-row-toggle",
    )[0];
    const details = document.getElementById(toggle.getAttribute("aria-controls")!)!;
    expect(toggle.getAttribute("aria-expanded")).toBe("false");
    expect(details.hidden).toBe(true);
    fireEvent.click(toggle);
    expect(toggle.getAttribute("aria-expanded")).toBe("true");
    expect(details.hidden).toBe(false);
    expect(details.textContent).toContain("نوسان تاریخی ۹۰ روزه");
    expect(details.textContent).toContain("اهرم مؤثر");

    const cardToggle = within(screen.getByTestId("screen-cards")).getAllByTestId(
      "screen-card-toggle",
    )[1];
    fireEvent.click(cardToggle);
    expect(cardToggle.getAttribute("aria-expanded")).toBe("true");
    expect(cardToggle.textContent).toContain("بستن جزئیات");
    fireEvent.click(cardToggle);
    expect(cardToggle.getAttribute("aria-expanded")).toBe("false");
  });

  it("shows «—» with a reason for every missing figure, never a zero", () => {
    renderWith(<OptionScreenCard data={SCREEN_FIXTURES.partial()} />, "compact");
    const cards = screen.getByTestId("screen-cards");
    const noPrice = [...cards.querySelectorAll("[data-testid='screen-row-card']")].find((card) =>
      card.textContent?.includes("قیمت بازار امروز وجود ندارد"),
    )!;
    const figures = within(noPrice as HTMLElement).getByTestId("screen-card-figures");
    expect(figures.textContent).toContain("قیمت بازار امروز وجود ندارد");
    expect(figures.textContent).toContain("سفارشی نیست");
    expect(cards.textContent).toContain("قیمت زیر ارزش ذاتی تنزیل‌شده است");
    expect(cards.textContent).toContain("نوسان تاریخی کافی نیست");
    expect(cards.textContent).toContain("فقط یک سمت");
    for (const reason of within(cards).getAllByTestId("figure-reason"))
      expect(reason.textContent).not.toBe("");
    expect(cards.textContent).not.toMatch(/(^|[\s:])[0۰](?![0-9۰-۹٫٬.,])/u);
  });

  it("writes the difference in words and colours nothing as gain or loss", () => {
    const { container } = renderWith(<OptionScreenCard data={screenAnalysis()} />);
    expect(screen.getByTestId("screen-table").textContent).toMatch(
      /بالاتر از بازار|پایین‌تر از بازار/u,
    );
    expect(container.innerHTML).not.toMatch(
      /text-(emerald|red|green|rose|success|destructive|gain|loss)/u,
    );
  });

  it("marks a book that is not current, with its own time line", () => {
    renderWith(<OptionScreenCard data={SCREEN_FIXTURES.stale()} />);
    expect(screen.getByTestId("screen-book-stale").textContent).toContain("عمق سفارش به‌روز نیست");
    expect(
      screen.getByTestId("screen-data-times").querySelector("[data-time='book']")?.textContent,
    ).toBe("سرخط، اسپرد و عمق: به‌روز نیست");
    expect(screen.getByRole("heading", { level: 3 }).textContent).toBe(
      "غربال اختیار معامله — خودرو",
    );
    expect(screen.getByTestId("screen-table").textContent).toContain("به‌روز نیست");
  });

  it("says so when no contract matched", () => {
    renderWith(<OptionScreenCard data={SCREEN_FIXTURES.empty()} />);
    expect(screen.getByTestId("screen-empty").textContent).toContain(
      "هیچ قراردادی با این فیلترها جور نیست.",
    );
    expect(screen.queryByTestId("screen-table")).toBeNull();
    expect(screen.queryByTestId("screen-sort-control")).toBeNull();
  });

  it("explains the terms in a popover", () => {
    renderWith(<OptionScreenCard data={SCREEN_FIXTURES.partial()} />);
    fireEvent.click(screen.getByRole("button", { name: "توضیح ارزش نظری" }));
    expect(screen.getByRole("dialog").textContent).toContain("قیمت هدف نیست");
  });
});

const volatility = (
  history?: OptionVolatilityAnalysis["impliedVolatilityHistory"],
): OptionVolatilityAnalysis => ({
  underlyingSymbol: "اخابر",
  underlyingPrice: 10000,
  underlyingTradingDate: "2026-11-29",
  underlyingObservedAt: "2026-11-30T08:41:00Z",
  historicalVolatility: [],
  atTheMoney: [],
  flags: [],
  inputs: {
    riskFreeAnnualRate: 0.415,
    riskFreeEffectiveFrom: "2026-11-01",
    modelVolatilityWindow: 90,
    modelVolatility: 0.4,
    model: "black_scholes_merton_q0",
    modelVersion: 1,
    fees: { trade: 0.001, exercise: 0.0005, shareTransferTax: 0.005 },
    underlyingClass: "Share",
    orderBookObservedAt: null,
  },
  ...(history === undefined ? {} : { impliedVolatilityHistory: history }),
});

describe("IV history of the volatility card", () => {
  it("shows per side the latest value, a rank range bar and a separate percentile bar with sentences", () => {
    renderWith(<OptionVolatilityCard data={volatility(IV_HISTORY_FIXTURES.full())} />);
    const sides = screen.getAllByTestId("iv-history-side");
    expect(sides.map((side) => side.getAttribute("data-side"))).toEqual(["Call", "Put"]);
    const call = sides[0];
    expect(call.textContent).toContain("اختیار خرید");
    expect(call.textContent).toContain("۴۴٫۱٪");
    expect(call.textContent).toContain("۱۴۰۵/۰۹/۰۸، قرارداد ضخابر۹۰۲۰");
    expect(within(call).getByTestId("iv-rank-text").textContent).toBe(
      "کمینه و بیشینهٔ بازه ۳۱٫۱٪ تا ۶۸٫۷٪؛ جایگاه آخرین مقدار میان این دو ۳۵٪ است (۰٪ یعنی کمینه، ۱۰۰٪ یعنی بیشینه)",
    );
    expect(within(call).getByTestId("iv-percentile-text").textContent).toBe(
      "در ۴۲٪ روزهای بازه نوسان ضمنی کمتر از آخرین مقدار بوده است",
    );
    expect(within(call).getByTestId("iv-rank-bar").getAttribute("aria-hidden")).toBe("true");
    expect(within(call).getByTestId("iv-percentile-bar").getAttribute("aria-hidden")).toBe("true");
    expect(within(call).getByTestId("iv-history-window").textContent).toBe(
      "۲۳۸ روز داده از ۱۴۰۴/۰۹/۱۲ تا ۱۴۰۵/۰۹/۰۸ (بازهٔ حداکثر ۲۴۰ روز معاملاتی)",
    );
    expect(within(call).queryByTestId("iv-history-backfilled")).toBeNull();
    expect(screen.getByTestId("iv-history").textContent).toContain(OPTION_IV_HISTORY.basis);
  });

  it("notes backfilled days and a flat range without drawing a rank bar", () => {
    renderWith(<OptionVolatilityCard data={volatility(IV_HISTORY_FIXTURES.backfilled())} />);
    const [call, put] = screen.getAllByTestId("iv-history-side");
    expect(within(call).getByTestId("iv-history-backfilled").textContent).toBe(
      "۲۱۲ روز از این داده‌ها تا ۱۴۰۵/۰۸/۰۶ از قیمت پایانی همان روز بازسازی شده است",
    );
    expect(within(put).queryByTestId("iv-rank-bar")).toBeNull();
    expect(within(put).getByTestId("iv-rank-text").textContent).toBe(OPTION_IV_HISTORY.flatRange);
    expect(within(put).getByTestId("iv-percentile-text").textContent).toContain(
      "در ۰٪ روزهای بازه",
    );
  });

  it("says how many days there are when history is insufficient or absent, without bars or zeros", () => {
    renderWith(<OptionVolatilityCard data={volatility(IV_HISTORY_FIXTURES.insufficient())} />);
    const [call, put] = screen.getAllByTestId("iv-history-side");
    expect(within(call).getByTestId("iv-history-insufficient").textContent).toBe(
      "تنها ۳۷ روز داده هست؛ برای مقایسه با گذشته دست‌کم ۶۰ روز لازم است",
    );
    expect(within(call).queryByTestId("iv-rank-bar")).toBeNull();
    expect(within(call).queryByTestId("iv-percentile-bar")).toBeNull();
    expect(within(put).getByTestId("iv-history-none").textContent).toBe(OPTION_IV_HISTORY.none);
    expect(put.textContent).not.toContain("۰٪");
  });

  it("renders payload versions 1–3 as before: no IV history section", () => {
    for (const history of [undefined, null, []]) {
      const { unmount } = renderWith(<OptionVolatilityCard data={volatility(history as never)} />);
      expect(screen.queryByTestId("iv-history")).toBeNull();
      expect(screen.getByTestId("option-volatility-card")).toBeTruthy();
      unmount();
    }
  });

  it("explains rank and percentile apart", () => {
    renderWith(<OptionVolatilityCard data={volatility([ivHistory("Call")])} />);
    fireEvent.click(screen.getByRole("button", { name: "توضیح صدک" }));
    expect(screen.getByRole("dialog").textContent).toContain("سهم روزهای بازه");
  });
});
