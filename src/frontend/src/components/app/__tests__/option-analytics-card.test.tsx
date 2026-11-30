import { describe, expect, it } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { AnswerDensityContext } from "@/components/app/answer-density";
import {
  OptionAnalyticsCard,
  OptionContractAnalysisCard,
  OptionVolatilityCard,
} from "../option-analytics-card";
import {
  OPTION_ANALYTICS_DISCLAIMER,
  OPTION_ANALYTICS_FLAG_TEXT,
  OPTION_ANALYTICS_THEORETICAL_PRICE_NOTE,
  OPTION_ANALYTICS_WORDING,
  hasOptionAnalyticsCard,
  optionContractAnalysisQuestion,
  optionFigureReason,
  optionVolatilityQuestion,
  volatilityBars,
  volatilityChartSummary,
  type OptionAnalyticsInputs,
  type OptionContractAnalysis,
  type OptionHistoricalVolatilityView,
  type OptionVolatilityAnalysis,
} from "@/lib/chat/option-analytics";
import { OPTION_COMPARISON_WORDING } from "@/lib/chat/option-comparison";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";

const BANNED = ["بهترین", "مناسب", "پیشنهاد", "فرصت"];

const inputs: OptionAnalyticsInputs = {
  riskFreeAnnualRate: 0.415,
  riskFreeEffectiveFrom: "2026-11-01",
  modelVolatilityWindow: 90,
  modelVolatility: 0.4,
  model: "black_scholes_merton_q0",
  modelVersion: 1,
  fees: { trade: 0.001, exercise: 0.0005, shareTransferTax: 0.005 },
  underlyingClass: "Share",
  orderBookObservedAt: "2026-11-28T06:30:00Z",
};

const hvWindow = (
  windowReturns: number,
  volatility: number | null,
): OptionHistoricalVolatilityView => ({
  windowReturns,
  volatility,
  returnsUsed: volatility == null ? 20 : windowReturns,
  missing: volatility == null ? "insufficient_history" : null,
  limitHitShare: 0,
  daysWithBand: 0,
  limitHitNote: false,
  adjustmentDays: 0,
  provisionalAdjustment: false,
});

const contract = (overrides: Partial<OptionContractAnalysis> = {}): OptionContractAnalysis => ({
  contractSymbol: "ضمخا9021",
  underlyingSymbol: "اخابر",
  side: "Call",
  strikePrice: 10500,
  expiryDate: "2027-02-10",
  daysToExpiry: 73,
  contractSize: 1000,
  underlyingPrice: 10000,
  underlyingTradingDate: "2026-11-28",
  underlyingObservedAt: "2026-11-28T06:30:00Z",
  priceBasis: {
    kind: "mid",
    price: 310,
    book: "two_sided",
    bid: 300,
    ask: 320,
    relativeSpread: 0.0645,
    tradedOnTradingDate: false,
  },
  theoreticalValue: { value: 812.22 },
  differenceFromMarket: { value: 1.6201 },
  impliedVolatility: { value: 0.108 },
  impliedVolatilityAtBid: { value: 0.1018 },
  impliedVolatilityAtAsk: { value: 0.1142 },
  greeks: {
    perShare: {
      delta: 0.6741,
      gamma: 0.00074584,
      thetaPerDay: -7.3085,
      vegaPerPoint: 16.1137,
      rhoPerPoint: 12.8623,
    },
    perContract: {
      delta: 674.12,
      gamma: 0.745842,
      thetaPerDay: -7309,
      vegaPerPoint: 16114,
      rhoPerPoint: 12862,
    },
    position: {
      delta: 674.12,
      gamma: 0.745842,
      thetaPerDay: -7309,
      vegaPerPoint: 16114,
      rhoPerPoint: 12862,
    },
    volatility: 0.108,
    volatilitySource: "implied_at_basis",
  },
  greeksMissing: null,
  intrinsicValue: 0,
  timeValueAtMarket: { value: 310 },
  timeValueAtTheoretical: { value: 812.22 },
  priceSource: "market_basis",
  breakEven: { value: 10815.56 },
  breakEvenDistance: { value: 0.0816 },
  simpleLeverage: { value: 32.26 },
  effectiveLeverage: { value: 21.75 },
  moneynessRatio: 0.9524,
  moneyness: "out_of_the_money",
  quantity: 1,
  positionValue: { value: 310000 },
  historicalVolatility: [hvWindow(30, 0.35), hvWindow(60, 0.38), hvWindow(90, 0.4)],
  flags: ["not_traded_today"],
  inputs,
  ...overrides,
});

const volatility = (
  overrides: Partial<OptionVolatilityAnalysis> = {},
): OptionVolatilityAnalysis => ({
  underlyingSymbol: "اخابر",
  underlyingPrice: 10000,
  underlyingTradingDate: "2026-11-28",
  underlyingObservedAt: "2026-11-28T06:30:00Z",
  historicalVolatility: [hvWindow(30, 0.35), hvWindow(60, 0.38), hvWindow(90, null)],
  atTheMoney: [
    {
      expiryDate: "2026-12-09",
      daysToExpiry: 11,
      side: "Call",
      contractSymbol: "ضمخا9019",
      strikePrice: 10000,
      basisKind: "mid",
      impliedVolatility: {
        value: null,
        missing: "implied_volatility_not_solved",
        solverFailure: "below_intrinsic",
      },
      flags: [],
    },
    {
      expiryDate: "2026-12-09",
      daysToExpiry: 11,
      side: "Put",
      contractSymbol: "طمخا9019",
      strikePrice: 10000,
      basisKind: "last_trade",
      impliedVolatility: { value: 0.52 },
      flags: [],
    },
  ],
  flags: ["underlying_status_unknown", "historical_window_incomplete"],
  inputs,
  ...overrides,
});

const renderWith = (node: React.ReactNode, density: "compact" | "default" = "default") =>
  render(<AnswerDensityContext.Provider value={density}>{node}</AnswerDensityContext.Provider>);

describe("option analytics wording", () => {
  it("never recommends, in either option wording module", () => {
    for (const text of [...OPTION_ANALYTICS_WORDING, ...OPTION_COMPARISON_WORDING])
      for (const banned of BANNED) expect(text).not.toContain(banned);
  });

  it("states why a figure is missing, the solver's reason first", () => {
    expect(
      optionFigureReason({
        value: null,
        missing: "implied_volatility_not_solved",
        solverFailure: "below_intrinsic",
      }),
    ).toBe("قیمت زیر ارزش ذاتی تنزیل‌شده است");
    expect(optionFigureReason({ value: null, missing: "no_risk_free_rate" })).toBe(
      "نرخ بدون ریسک برای این روز ثبت نشده است",
    );
    expect(optionFigureReason({ value: 1 })).toBe("");
  });

  it("offers the typed questions", () => {
    expect(optionContractAnalysisQuestion(" ضمخا9021 ")).toBe("تحلیل ضمخا9021");
    expect(optionVolatilityQuestion("اخابر")).toBe("نوسان اخابر");
  });

  it("draws a card only for a kind with its payload", () => {
    expect(
      hasOptionAnalyticsCard({ version: 1, kind: "ContractAnalysis", contract: contract() }),
    ).toBe(true);
    expect(hasOptionAnalyticsCard({ version: 1, kind: "Volatility", volatility: null })).toBe(
      false,
    );
    expect(hasOptionAnalyticsCard({ version: 1, kind: "Scenario" })).toBe(false);
    expect(hasOptionAnalyticsCard(undefined)).toBe(false);
  });

  it("maps the persisted payload onto the message block", () => {
    const payload = { version: 1, kind: "ContractAnalysis" as const, contract: contract() };
    const block = mapAssistantBlock({ optionAnalytics: payload } as never, "");
    expect(block.optionAnalytics).toEqual(payload);
  });
});

describe("OptionContractAnalysisCard", () => {
  it("shows the contract, the main figures, the Greeks, the flags and the inputs", () => {
    renderWith(<OptionContractAnalysisCard data={contract()} />);
    const card = screen.getByTestId("option-contract-analysis-card");

    expect(within(card).getByRole("heading", { level: 3 }).textContent).toBe(
      "تحلیل قرارداد ضمخا۹۰۲۱",
    );
    expect(card.textContent).toContain("اختیار خرید اخابر");
    const main = screen.getByTestId("contract-main-figures");
    expect([...main.querySelectorAll("dt")].map((dt) => dt.textContent)).toEqual([
      "قیمت بازار",
      "ارزش نظری",
      "نوسان ضمنی",
      "سربه‌سر در سررسید",
    ]);
    expect(main.textContent).toContain("۳۱۰");
    expect(main.textContent).toContain("میانگین سرخط خرید و فروش");
    expect(main.textContent).toContain("۸۱۲");
    expect(main.textContent).toContain("۱۰٫۸٪");
    expect(main.textContent).toContain("بازهٔ خرید تا فروش: ۱۰٫۲٪ تا ۱۱٫۴٪");
    expect(main.textContent).toContain("۱۰٬۸۱۶");
    expect(main.textContent).toContain("۸٫۲٪ بالاتر");

    const greeks = screen.getByTestId("greeks");
    expect(
      within(greeks)
        .getAllByRole("columnheader")
        .map((th) => th.textContent),
    ).toEqual(["یونانی‌ها", "هر سهم", "هر قرارداد"]);
    const deltaRow = within(greeks).getByRole("rowheader", { name: "دلتا" }).closest("tr")!;
    expect([...deltaRow.querySelectorAll("td")].map((td) => td.textContent)).toEqual([
      "۰٫۶۷۴۱",
      "۶۷۴٫۱۲",
    ]);
    const thetaRow = within(greeks).getByRole("rowheader", { name: "تتا (هر روز)" }).closest("tr")!;
    expect(thetaRow.querySelectorAll("td")[1].textContent).toBe("-۷٬۳۰۹");
    expect(card.textContent).toContain("با نوسان ضمنی ۱۰٫۸٪");

    const details = screen.getByTestId("contract-details");
    expect(details.textContent).toContain("اهرم ساده:۳۲٫۳");
    expect(details.textContent).toContain("اهرم مؤثر:۲۱٫۸");
    expect(details.textContent).toContain("در زیان (نسبت قیمت به اعمال ۰٫۹۵۲)");
    expect(details.textContent).not.toContain("ارزش موقعیت");

    expect(
      within(screen.getByTestId("option-analytics-flags")).getByText(
        OPTION_ANALYTICS_FLAG_TEXT.not_traded_today,
      ),
    ).toBeTruthy();
    expect(card.textContent).toContain("نرخ بدون ریسک ۴۱٫۵٪");
    expect(card.textContent).toContain("نوسان مدل: تاریخی ۹۰ روز ۴۰٫۰٪");
    expect(card.textContent).toContain("کارمزدها: معامله ۰٫۱۰٪، اعمال ۰٫۰۵٪");
    expect(card.textContent).toContain(OPTION_ANALYTICS_DISCLAIMER);
    for (const banned of BANNED) expect(card.textContent).not.toContain(banned);
  });

  it("shows «—» with the reason for every figure the server left out", () => {
    renderWith(
      <OptionContractAnalysisCard
        data={contract({
          priceBasis: {
            kind: "none",
            price: null,
            book: "one_sided",
            bid: 300,
            tradedOnTradingDate: false,
          },
          impliedVolatility: { value: null, missing: "no_market_price" },
          impliedVolatilityAtBid: { value: null, missing: "no_two_sided_book" },
          impliedVolatilityAtAsk: { value: null, missing: "no_two_sided_book" },
          theoreticalValue: { value: null, missing: "no_risk_free_rate" },
          differenceFromMarket: { value: null, missing: "no_risk_free_rate" },
          greeks: null,
          greeksMissing: "no_risk_free_rate",
          priceSource: "theoretical",
          flags: ["one_sided_book", "not_traded_today"],
        })}
      />,
    );

    const reasons = screen.getAllByTestId("figure-reason").map((node) => node.textContent);
    expect(reasons).toContain("قیمت بازار امروز وجود ندارد");
    expect(reasons).toContain("نرخ بدون ریسک برای این روز ثبت نشده است");
    expect(
      screen.getByText(/یونانی‌ها: — \(نرخ بدون ریسک برای این روز ثبت نشده است\)/u),
    ).toBeTruthy();
    expect(screen.queryByTestId("greeks")).toBeNull();
    expect(screen.getByText(OPTION_ANALYTICS_THEORETICAL_PRICE_NOTE)).toBeTruthy();
    expect(screen.getByTestId("contract-main-figures").textContent).toContain("قیمت بازار ندارد");
    expect(
      [...screen.getByTestId("option-analytics-flags").querySelectorAll("li")].map(
        (li) => li.dataset.flag,
      ),
    ).toEqual(["one_sided_book", "not_traded_today"]);
  });

  it("adds the whole-position column and value for several contracts", () => {
    renderWith(
      <OptionContractAnalysisCard
        data={contract({ quantity: 3, positionValue: { value: 930000 } })}
      />,
    );

    expect(within(screen.getByTestId("greeks")).getAllByRole("columnheader")).toHaveLength(4);
    expect(screen.getByTestId("contract-details").textContent).toContain(
      "ارزش موقعیت (۳ قرارداد):۹۳۰٬۰۰۰ ریال",
    );
  });

  it("names the historical volatility when the Greeks use it, and the transfer tax of a put", () => {
    const base = contract();
    renderWith(
      <OptionContractAnalysisCard
        data={contract({
          side: "Put",
          greeks: { ...base.greeks!, volatility: 0.4, volatilitySource: "historical" },
        })}
      />,
    );

    const card = screen.getByTestId("option-contract-analysis-card");
    expect(card.textContent).toContain("با نوسان تاریخی ۴۰٫۰٪");
    expect(card.textContent).toContain("اختیار فروش اخابر");
    expect(card.textContent).toContain("مالیات نقل‌وانتقال ۰٫۵۰٪");
  });

  it("keeps two columns of figures in the phone workspace", () => {
    renderWith(<OptionContractAnalysisCard data={contract()} />, "compact");
    expect(screen.getByTestId("contract-main-figures").className).not.toContain("grid-cols-4");
  });
});

describe("OptionVolatilityCard", () => {
  it("shows the historical windows, the ATM implied volatility per expiry and side, and the flags", () => {
    renderWith(<OptionVolatilityCard data={volatility()} />);
    const card = screen.getByTestId("option-volatility-card");

    expect(within(card).getByRole("heading", { level: 3 }).textContent).toBe("نوسان اخابر");
    const windows = screen.getByTestId("historical-volatility");
    expect([...windows.querySelectorAll("dt")].map((dt) => dt.textContent)).toEqual([
      "۳۰ روز",
      "۶۰ روز",
      "۹۰ روز",
    ]);
    expect(windows.textContent).toContain("۳۵٫۰٪");
    expect(windows.textContent).toContain("تاریخچه کافی نیست");

    const rows = [...screen.getByTestId("atm-volatility").querySelectorAll("li")];
    expect(rows).toHaveLength(2);
    expect(rows[0].textContent).toContain("خرید ضمخا۹۰۱۹");
    expect(rows[0].textContent).toContain("قیمت زیر ارزش ذاتی تنزیل‌شده است");
    expect(rows[1].textContent).toContain("فروش طمخا۹۰۱۹");
    expect(rows[1].textContent).toContain("۵۲٫۰٪");
    expect(rows[1].textContent).toContain("مبنا: آخرین معاملهٔ امروز");

    const flags = [...screen.getByTestId("option-analytics-flags").querySelectorAll("li")].map(
      (li) => li.textContent,
    );
    expect(flags).toEqual([
      OPTION_ANALYTICS_FLAG_TEXT.underlying_status_unknown,
      OPTION_ANALYTICS_FLAG_TEXT.historical_window_incomplete,
    ]);
    for (const banned of BANNED) expect(card.textContent).not.toContain(banned);
  });

  it("draws bars only for figures with a value, with the same numbers as a text alternative", () => {
    const bars = volatilityBars(volatility());
    expect(bars.map((bar) => bar.key)).toEqual(["hv-30", "hv-60", "iv-طمخا9019"]);
    expect(volatilityChartSummary(bars)).toBe(
      "تاریخی ۳۰ روز: ۳۵٫۰٪؛ تاریخی ۶۰ روز: ۳۸٫۰٪؛ ضمنی فروش ۱۱ روز: ۵۲٫۰٪",
    );

    renderWith(<OptionVolatilityCard data={volatility()} />);
    const chart = screen.getByTestId("volatility-chart");
    expect(chart.querySelector("ul")?.getAttribute("aria-hidden")).toBe("true");
    expect(chart.querySelector(".sr-only")?.textContent).toBe(volatilityChartSummary(bars));
  });

  it("leaves the chart out when no figure has a value", () => {
    renderWith(
      <OptionVolatilityCard
        data={volatility({ historicalVolatility: [hvWindow(30, null)], atTheMoney: [] })}
      />,
    );
    expect(screen.queryByTestId("volatility-chart")).toBeNull();
    expect(screen.queryByTestId("atm-volatility")).toBeNull();
  });

  it("notes a window whose closes sat at the band limit", () => {
    renderWith(
      <OptionVolatilityCard
        data={volatility({
          historicalVolatility: [
            { ...hvWindow(30, 0.2), limitHitShare: 0.25, daysWithBand: 30, limitHitNote: true },
          ],
        })}
      />,
    );
    expect(screen.getByText(/در بازهٔ ۳۰ روز، ۲۵٪ روزها در سقف یا کف دامنه بوده/u)).toBeTruthy();
  });
});

describe("OptionAnalyticsCard", () => {
  it("picks the card by kind", () => {
    const { rerender } = renderWith(
      <OptionAnalyticsCard data={{ version: 1, kind: "ContractAnalysis", contract: contract() }} />,
    );
    expect(screen.getByTestId("option-contract-analysis-card")).toBeTruthy();

    rerender(
      <AnswerDensityContext.Provider value="default">
        <OptionAnalyticsCard data={{ version: 1, kind: "Volatility", volatility: volatility() }} />
      </AnswerDensityContext.Provider>,
    );
    expect(screen.getByTestId("option-volatility-card")).toBeTruthy();
  });
});

describe("options guide link (Feature 173)", () => {
  const footerLink = (card: HTMLElement) => {
    const link = within(card).getByTestId("option-guide-link");
    expect(link.closest("footer")?.lastElementChild?.contains(link)).toBe(true);
    return link.getAttribute("href");
  };

  it("links the contract analysis card to the Black–Scholes section", () => {
    renderWith(<OptionContractAnalysisCard data={contract()} />);
    expect(footerLink(screen.getByTestId("option-contract-analysis-card"))).toBe(
      "/options-guide?source=desktop#black-scholes",
    );
  });

  it("links the volatility card to the implied volatility section, also without IV history", () => {
    renderWith(<OptionVolatilityCard data={volatility()} />, "compact");
    expect(footerLink(screen.getByTestId("option-volatility-card"))).toBe(
      "/options-guide?source=mobile#implied-volatility",
    );
  });
});
