import { describe, expect, it } from "vitest";
import { fireEvent, render, screen } from "@testing-library/react";
import type { ReactNode } from "react";
import { AnswerDensityContext } from "@/components/app/answer-density";
import { OptionAnalyticsCard } from "../option-analytics-card";
import { hasOptionAnalyticsCard } from "@/lib/chat/option-analytics";
import {
  OPTION_HEDGE,
  OPTION_HEDGE_ALL_TEXT,
  OPTION_HEDGE_EMPTINESS,
  OPTION_HEDGE_VISIBLE_CONTRACTS,
  marginalCostPerPercent,
  maximumStatement,
  zeroLossStatement,
  type OptionHedgeAnalysis,
  type OptionHedgeContractRow,
  type OptionHedgeExpiryView,
  type OptionHedgeFrontierPoint,
  type OptionHedgeResultView,
} from "@/lib/chat/option-hedge";
import { OPTIONS_GUIDE_ANCHORS, OPTIONS_GUIDE_CARD_ANCHOR } from "@/lib/options-guide/navigation";
import { symbolAnalysisPrompts } from "@/lib/chat/symbol-prompts";

// Feature 188 part B: the hedge card (B.7), its statements by status (B.4.7) and its wording (OQ-410).

const BANNED = ["بهترین", "مناسب", "پیشنهاد", "فرصت"];

const result = (overrides: Partial<OptionHedgeResultView> = {}): OptionHedgeResultView => ({
  status: "optimal",
  legs: [
    {
      contractSymbol: "طمخا1002",
      level: 1,
      strikeRial: 10_000,
      contracts: 50,
      priceRial: 700,
      contractSize: 1_000,
    },
    {
      contractSymbol: "طمخا1002",
      level: 2,
      strikeRial: 10_000,
      contracts: 50,
      priceRial: 760,
      contractSize: 1_000,
    },
  ],
  coveredShares: 100_000,
  coverage: 1,
  requiredBudgetRial: 73_073_000,
  outcomes: [
    {
      baseline: "current",
      maxNetLossRial: 82_573_000,
      outcome: "loss",
      amountRial: 82_573_000,
      percentOfBaseline: 0.0826,
    },
  ],
  execution: {
    bookFillability: "fillable_from_book",
    positionLimit: "not_checked",
    settlementConditions: ["exercise_request_at_expiry"],
  },
  ...overrides,
});

const point = (
  samplePercent: number,
  cost: number,
  loss: number,
  certified = true,
): OptionHedgeFrontierPoint => ({
  samplePercent,
  isMaximumProtectionSample: false,
  certifiedParetoOptimal: certified,
  costGapRial: certified ? null : 5_000,
  lossGapRial: certified ? null : 7_000,
  result: result({
    requiredBudgetRial: cost,
    outcomes: [
      {
        baseline: "current",
        maxNetLossRial: loss,
        outcome: loss > 0 ? "loss" : "break_even",
        amountRial: loss,
        percentOfBaseline: loss / 1_000_000_000,
      },
    ],
  }),
});

const expiry = (overrides: Partial<OptionHedgeExpiryView> = {}): OptionHedgeExpiryView => ({
  expiry: "2027-02-10",
  daysToExpiry: 73,
  evaluated: 3,
  executable: 3,
  isOpen: true,
  maximumProtection: result({
    scenario: [
      {
        move: 0,
        dayOffset: 73,
        hedgedProfitLossRial: -73_073_000,
        unhedgedProfitLossRial: 0,
        isModelValue: false,
      },
      {
        move: -0.3,
        dayOffset: 73,
        hedgedProfitLossRial: -82_573_000,
        unhedgedProfitLossRial: -300_000_000,
        isModelValue: false,
      },
    ],
  }),
  zeroLoss: [
    {
      baseline: "current",
      result: result({
        status: "infeasible",
        legs: [],
        outcomes: [],
        coveredShares: 0,
        coverage: 0,
        requiredBudgetRial: 0,
        minimumLossRial: 82_573_000,
      }),
    },
  ],
  sampledFrontier: [point(10, 20_000_000, 100_000_000), point(20, 10_000_000, 200_000_000, false)],
  undeterminedSamples: 1,
  ...overrides,
});

const contractRow = (symbol: string, status = "executable"): OptionHedgeContractRow => ({
  contractSymbol: symbol,
  expiry: "2027-02-10",
  strikeRial: 10_000,
  contractSize: 1_000,
  openInterest: 500,
  status,
  bestAskRial: 700,
  askDepth: 130,
  effectiveSalePriceRial: 9_243.3,
  impliedVolatility: 0.41,
  impliedToHistorical90: 1.3,
});

const analysis = (overrides: Partial<OptionHedgeAnalysis> = {}): OptionHedgeAnalysis => ({
  version: 1,
  underlyingSymbol: "اخابر",
  underlyingClass: "Share",
  underlyingPrice: 10_000,
  tradingDate: "2026-11-29",
  underlyingObservedAt: "2026-11-29T09:00:00Z",
  orderBookIsCurrent: true,
  orderBookObservedAt: "2026-11-29T09:00:00Z",
  holding: { shares: 100_000, reading: "shares" },
  unhedged: [
    {
      baseline: "current",
      maxNetLossRial: 1_000_000_000,
      outcome: "loss",
      amountRial: 1_000_000_000,
      percentOfBaseline: 1,
    },
  ],
  emptiness: "none",
  expiries: [expiry(), expiry({ expiry: "2027-04-28", daysToExpiry: 150, isOpen: false })],
  openExpiry: "2027-02-10",
  contracts: [contractRow("طمخا1002"), contractRow("طمخا1001", "stale_book")],
  positionLimit: "not_checked",
  notes: ["at_expiry_only", "calculation_not_advice", "entry_price_can_be_added"],
  ...overrides,
});

const renderWith = (node: ReactNode, density: "compact" | "default" = "default") =>
  render(<AnswerDensityContext.Provider value={density}>{node}</AnswerDensityContext.Provider>);

describe("option hedge card", () => {
  it("draws every hedge answer, empty cases included", () => {
    expect(hasOptionAnalyticsCard({ version: 7, kind: "Hedge", hedge: analysis() })).toBe(true);
    expect(
      hasOptionAnalyticsCard({
        version: 7,
        kind: "Hedge",
        hedge: analysis({ emptiness: "no_put", expiries: [] }),
      }),
    ).toBe(true);
    expect(hasOptionAnalyticsCard({ version: 7, kind: "Hedge" })).toBe(false);
  });

  it("puts the results before the contract table", () => {
    renderWith(<OptionAnalyticsCard data={{ version: 7, kind: "Hedge", hedge: analysis() }} />);

    const card = screen.getByTestId("option-hedge-card");
    const text = card.textContent ?? "";
    expect(text.indexOf(OPTION_HEDGE.maximumProtection)).toBeLessThan(
      text.indexOf(OPTION_HEDGE.contractsTitle),
    );
    expect(text).toContain("کمترین زیان ممکن ۸٬۲۵۷٬۳۰۰ تومان");
    expect(text).toContain("زیان صفر در این سررسید ممکن نیست؛ کمترین زیان ممکن ۸٬۲۵۷٬۳۰۰ تومان");
    expect(text).toContain(OPTION_HEDGE.qualifier);
    expect(screen.getAllByTestId("hedge-result").length).toBeGreaterThan(1);
    expect(screen.getByTestId("hedge-frontier")).toBeTruthy();
  });

  it("lists the expiries in the server's date order", () => {
    renderWith(<OptionAnalyticsCard data={{ version: 7, kind: "Hedge", hedge: analysis() }} />);

    const dates = [...screen.getByTestId("hedge-expiries").querySelectorAll("[data-expiry]")].map(
      (item) => item.getAttribute("data-expiry"),
    );
    expect(dates).toEqual(["2027-02-10", "2027-04-28"]);
  });

  it("draws certified points solid and approximate points hollow", () => {
    renderWith(<OptionAnalyticsCard data={{ version: 7, kind: "Hedge", hedge: analysis() }} />);

    const circles = [
      ...screen.getByTestId("hedge-frontier").querySelectorAll("circle[data-certified]"),
    ];
    // In cost order: the 20% point costs 10M rial, the 10% point 20M rial.
    expect(circles.map((circle) => circle.getAttribute("data-key"))).toEqual(["p20", "p10"]);
    expect(circles.map((circle) => circle.getAttribute("data-certified"))).toEqual([
      "false",
      "true",
    ]);
    expect(screen.getByTestId("hedge-frontier").textContent).toContain("تقریبی");
  });

  it("titles the chart and both axes in toman and percent of today's value", () => {
    renderWith(<OptionAnalyticsCard data={{ version: 7, kind: "Hedge", hedge: analysis() }} />);

    const chart = screen.getByTestId("hedge-frontier");
    expect(chart.textContent).toContain(OPTION_HEDGE.chartTitle);
    expect(screen.getByTestId("hedge-chart-axis-x").textContent).toBe(OPTION_HEDGE.chartAxisX);
    expect(screen.getByTestId("hedge-chart-axis-y").textContent).toBe(OPTION_HEDGE.chartAxisY);
    const yTicks = screen.getAllByTestId("hedge-chart-ytick").map((tick) => tick.textContent);
    expect(yTicks[0]).toBe("۰٪");
    expect(yTicks.at(-1)).toMatch(/٪$/);
    const xTicks = screen.getAllByTestId("hedge-chart-xtick").map((tick) => tick.textContent);
    expect(xTicks[0]).toBe("۰");
    expect(xTicks.at(-1)).toContain("میلیون");
    expect(screen.getByTestId("hedge-chart-connector").getAttribute("stroke-dasharray")).toBe(
      "4 4",
    );
  });

  it("pins the unhedged loss to the top edge when it lies above the scale", () => {
    renderWith(<OptionAnalyticsCard data={{ version: 7, kind: "Hedge", hedge: analysis() }} />);

    const marker = screen.getByTestId("hedge-chart-unhedged");
    expect(marker.querySelector("text")?.textContent).toBe("بدون پوشش: زیان تا ۱۰۰٪، هزینه ۰");
    expect(marker.querySelector("path")).not.toBeNull();
  });

  it("shows a point's figures on hover and its contract mix on selection", () => {
    renderWith(<OptionAnalyticsCard data={{ version: 7, kind: "Hedge", hedge: analysis() }} />);

    const chart = screen.getByTestId("hedge-frontier");
    expect(screen.getByTestId("hedge-chart-selection").textContent).toBe(
      OPTION_HEDGE.chartSelectHint,
    );
    const target = chart.querySelector('circle[data-key="p10"]')!;
    fireEvent.mouseEnter(target);
    const tooltip = screen.getByTestId("hedge-chart-tooltip").textContent ?? "";
    expect(tooltip).toContain(OPTION_HEDGE.chartCost);
    expect(tooltip).toContain("۲٬۰۰۰٬۰۰۰ تومان");
    expect(tooltip).toContain("۱۰٬۰۰۰٬۰۰۰ تومان (۱۰٫۰٪)");
    expect(tooltip).toContain(OPTION_HEDGE.chartMinimumNetValue);
    expect(tooltip).toContain("۹۰٬۰۰۰٬۰۰۰ تومان");
    expect(tooltip).toContain("۱۰۰٫۰٪");
    fireEvent.mouseLeave(target);
    expect(screen.queryByTestId("hedge-chart-tooltip")).toBeNull();

    fireEvent.click(target);
    const selection = screen.getByTestId("hedge-chart-selection");
    expect(selection.textContent).toContain(OPTION_HEDGE.chartSelected);
    expect(selection.textContent).toContain("طمخا1002");
    expect(target.getAttribute("aria-pressed")).toBe("true");
    fireEvent.click(target);
    expect(selection.textContent).toBe(OPTION_HEDGE.chartSelectHint);
  });

  it("selects a point from its chip or with the keyboard", () => {
    renderWith(<OptionAnalyticsCard data={{ version: 7, kind: "Hedge", hedge: analysis() }} />);

    const chips = screen.getByTestId("hedge-chart-chips").querySelectorAll("button");
    expect(chips).toHaveLength(2);
    fireEvent.click(chips[1]);
    expect(screen.getByTestId("hedge-chart-selection").textContent).toContain("طمخا1002");

    const point = screen.getByTestId("hedge-frontier").querySelector('circle[data-key="p10"]')!;
    expect(point.getAttribute("tabindex")).toBe("0");
    fireEvent.keyDown(point, { key: "Enter" });
    expect(point.getAttribute("aria-pressed")).toBe("true");
  });

  it("keeps the solver terms under technical details", () => {
    renderWith(<OptionAnalyticsCard data={{ version: 7, kind: "Hedge", hedge: analysis() }} />);

    const technical = screen.getByTestId("hedge-technical");
    expect(technical.tagName).toBe("DETAILS");
    expect(technical.hasAttribute("open")).toBe(false);
    expect(technical.textContent).toContain("Sampled Pareto Frontier");
    expect(technical.textContent).toContain("۱ نقطهٔ قطعی و ۱ نقطهٔ تقریبی");
    expect(technical.querySelectorAll('[data-testid="hedge-frontier-point"]')).toHaveLength(2);
    const outside = screen
      .getByTestId("hedge-frontier")
      .textContent!.replace(technical.textContent!, "");
    expect(outside).not.toContain("Pareto");
  });

  it("opens the scenario of a result on request", () => {
    renderWith(<OptionAnalyticsCard data={{ version: 7, kind: "Hedge", hedge: analysis() }} />);

    expect(screen.queryByTestId("hedge-scenario")).toBeNull();
    fireEvent.click(screen.getAllByRole("button", { name: OPTION_HEDGE.showScenario })[0]);
    expect(screen.getByTestId("hedge-scenario").textContent).toContain(
      OPTION_HEDGE.scenarioUnhedged,
    );
  });

  it("shows thirty contracts and reveals the rest", () => {
    const rows = Array.from({ length: OPTION_HEDGE_VISIBLE_CONTRACTS + 4 }, (_, index) =>
      contractRow(`طمخا${3000 + index}`),
    );
    renderWith(
      <OptionAnalyticsCard
        data={{ version: 7, kind: "Hedge", hedge: analysis({ contracts: rows }) }}
      />,
      "compact",
    );

    const table = screen.getByTestId("hedge-contracts");
    expect(table.querySelectorAll("[data-contract]")).toHaveLength(OPTION_HEDGE_VISIBLE_CONTRACTS);
    fireEvent.click(screen.getByRole("button", { name: OPTION_HEDGE.showMore }));
    expect(table.querySelectorAll("[data-contract]")).toHaveLength(rows.length);
  });

  it("says why there is no hedge and shows no result", () => {
    renderWith(
      <OptionAnalyticsCard
        data={{
          version: 7,
          kind: "Hedge",
          hedge: analysis({ emptiness: "holding_below_one_contract", expiries: [] }),
        }}
      />,
    );

    expect(screen.getByTestId("hedge-emptiness").textContent).toBe(
      OPTION_HEDGE_EMPTINESS.holding_below_one_contract,
    );
    expect(screen.queryByTestId("hedge-result")).toBeNull();
    expect(screen.queryByTestId("hedge-expiries")).toBeNull();
  });

  it("says the only put offers are implausible and labels their rows (BUG-143)", () => {
    renderWith(
      <OptionAnalyticsCard
        data={{
          version: 7,
          kind: "Hedge",
          hedge: analysis({
            emptiness: "only_implausible_asks",
            expiries: [],
            contracts: [{ ...contractRow("طمخا1043"), status: "implausible_ask" }],
          }),
        }}
      />,
    );

    expect(screen.getByTestId("hedge-emptiness").textContent).toBe(
      OPTION_HEDGE_EMPTINESS.only_implausible_asks,
    );
    expect(screen.getByTestId("hedge-contracts").textContent).toContain("قیمت عرضهٔ غیرعادی");
  });

  it("follows the status table of B.4.7", () => {
    expect(maximumStatement(result({ status: "within_gap", gapRial: 12_340 }))).toBe(
      "زیان ۸٬۲۵۷٬۳۰۰ تومان با این ترکیب؛ کمترین زیان ممکن تا ۱٬۲۳۴ تومان کمتر است",
    );
    expect(maximumStatement(result({ status: "undetermined", legs: [], outcomes: [] }))).toBe(
      OPTION_HEDGE.notDetermined,
    );
    expect(
      maximumStatement(
        result({
          outcomes: [
            {
              baseline: "current",
              maxNetLossRial: -5_000,
              outcome: "gain",
              amountRial: 5_000,
              percentOfBaseline: -0.01,
            },
          ],
        }),
      ),
    ).toBe("کمترین سود ۵۰۰ تومان");
    expect(zeroLossStatement(result({ requiredBudgetRial: 90_000_000 }))).toBe(
      "زیان صفر با کمترین هزینهٔ ۹٬۰۰۰٬۰۰۰ تومان",
    );
    expect(
      zeroLossStatement(
        result({ status: "within_gap", requiredBudgetRial: 90_000_000, gapRial: 30_000 }),
      ),
    ).toBe(
      "زیان صفر با هزینهٔ ۹٬۰۰۰٬۰۰۰ تومان ممکن است؛ کمترین هزینه ممکن است تا ۳٬۰۰۰ تومان کمتر باشد",
    );
    expect(
      zeroLossStatement(
        result({
          status: "infeasible",
          legs: [],
          minimumLossRial: 10_000,
          minimumLossUpperRial: 20_000,
        }),
      ),
    ).toBe("زیان صفر ممکن نیست؛ کمترین زیان ممکن بین ۱٬۰۰۰ تومان و ۲٬۰۰۰ تومان");
    expect(zeroLossStatement(result({ status: "undetermined", legs: [] }))).toBe(
      OPTION_HEDGE.zeroLossNotDetermined,
    );
  });

  it("states the marginal cost of each frontier step", () => {
    const points = [point(10, 20_000_000, 100_000_000), point(20, 10_000_000, 200_000_000)];

    expect(marginalCostPerPercent(points, 0)).toBe(1_000_000);
    expect(marginalCostPerPercent(points, 1)).toBeNull();
  });

  it("uses no ranking or advice word, and never «تضمین»", () => {
    for (const text of OPTION_HEDGE_ALL_TEXT) {
      for (const word of BANNED) expect(text.includes(word), `${word} in «${text}»`).toBe(false);
      expect(text.includes("تضمین"), `«${text}»`).toBe(false);
    }
  });

  it("links to the protective put section of the guide", () => {
    expect(OPTIONS_GUIDE_CARD_ANCHOR.hedge).toBe("protective-put");
    expect(OPTIONS_GUIDE_ANCHORS).toContain("protective-put");
  });
});

describe("hedge shortcut", () => {
  it("offers «پوشش ریسک X» only when asked for", () => {
    expect(
      symbolAnalysisPrompts("اخابر", { optionPuts: true }).some(
        (prompt) => prompt.id === "option-hedge",
      ),
    ).toBe(false);
    expect(
      symbolAnalysisPrompts("اخابر", { optionPuts: true, optionHedge: true }).find(
        (prompt) => prompt.id === "option-hedge",
      )?.text,
    ).toBe("پوشش ریسک اخابر");
  });
});
