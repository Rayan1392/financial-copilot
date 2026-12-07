import { createRoot } from "react-dom/client";
import { AnswerDensityContext } from "../answer-density";
import { AnswerPictureContext } from "../answer-picture";
import { OptionHedgeCard } from "../option-hedge-card";
import type {
  OptionHedgeAnalysis,
  OptionHedgeFrontierPoint,
  OptionHedgeLegView,
  OptionHedgeResultView,
} from "@/lib/chat/option-hedge";
import "../../../styles.css";

// Feature 188 change «frontier-chart-redesign» browser fixture: ?theme=dark|light[&picture=1]. A payload shaped like
// the engine's: 200,000 shares at 2,500 rial (today's value 500M rial), one open expiry whose Sampled Pareto Frontier
// has a point per 1% from 0% to 30% plus the maximum-protection point; every fifth point is approximate. The figures
// are made up for layout only; the card draws what it is given.
const params = new URLSearchParams(window.location.search);
document.documentElement.classList.toggle("light", params.get("theme") === "light");

const SHARES = 200_000;
const PRICE = 2_500;
const TODAY = SHARES * PRICE;

const legs = (contracts: number): OptionHedgeLegView[] => [
  {
    contractSymbol: "ضملت2003",
    level: 1,
    strikeRial: 2_400,
    contracts: Math.ceil(contracts / 2),
    priceRial: 180,
    contractSize: 1_000,
  },
  {
    contractSymbol: "ضملت2004",
    level: 1,
    strikeRial: 2_200,
    contracts: Math.floor(contracts / 2),
    priceRial: 95,
    contractSize: 1_000,
  },
];

const result = (costRial: number, lossRial: number, coverage: number): OptionHedgeResultView => ({
  status: "optimal",
  legs: legs(Math.round(coverage * 200)),
  coveredShares: Math.round(coverage * SHARES),
  coverage,
  requiredBudgetRial: costRial,
  outcomes: [
    {
      baseline: "current",
      maxNetLossRial: lossRial,
      outcome: lossRial > 0 ? "loss" : lossRial < 0 ? "gain" : "break_even",
      amountRial: Math.abs(lossRial),
      percentOfBaseline: lossRial / TODAY,
    },
  ],
  execution: {
    bookFillability: "fillable_from_book",
    positionLimit: "not_checked",
    settlementConditions: ["exercise_request_at_expiry"],
  },
});

const frontier: OptionHedgeFrontierPoint[] = [
  {
    samplePercent: 0,
    isMaximumProtectionSample: true,
    certifiedParetoOptimal: true,
    result: result(41_800_000, -1_500_000, 1),
  },
  ...Array.from({ length: 31 }, (_, percent) => {
    const certified = percent % 5 !== 3;
    const cost = Math.round(40_000_000 * (1 - percent / 34) ** 2);
    return {
      samplePercent: percent,
      isMaximumProtectionSample: false,
      certifiedParetoOptimal: certified,
      costGapRial: certified ? null : 120_000,
      lossGapRial: certified ? null : 900_000,
      result: result(cost, (percent / 100) * TODAY, Math.max(0.1, 1 - percent / 32)),
    };
  }),
];

const data: OptionHedgeAnalysis = {
  version: 1,
  underlyingSymbol: "وبملت",
  underlyingClass: "Share",
  underlyingPrice: PRICE,
  tradingDate: "2026-12-07",
  underlyingObservedAt: "2026-12-07T09:00:00Z",
  orderBookIsCurrent: true,
  orderBookObservedAt: "2026-12-07T09:00:00Z",
  holding: { shares: SHARES, reading: "shares" },
  unhedged: [
    {
      baseline: "current",
      maxNetLossRial: TODAY,
      outcome: "loss",
      amountRial: TODAY,
      percentOfBaseline: 1,
    },
  ],
  emptiness: "none",
  expiries: [
    {
      expiry: "2027-02-10",
      daysToExpiry: 65,
      evaluated: 12,
      executable: 9,
      isOpen: true,
      maximumProtection: frontier[0].result,
      zeroLoss: [{ baseline: "current", result: frontier[1].result }],
      sampledFrontier: frontier,
      undeterminedSamples: 0,
    },
  ],
  openExpiry: "2027-02-10",
  contracts: [],
  positionLimit: "not_checked",
  notes: ["at_expiry_only", "calculation_not_advice"],
};

createRoot(document.getElementById("root")!).render(
  <main className="mx-auto min-h-screen max-w-3xl bg-background p-3 sm:p-6">
    <AnswerPictureContext.Provider value={params.get("picture") === "1"}>
      <AnswerDensityContext.Provider value="default">
        <OptionHedgeCard data={data} />
      </AnswerDensityContext.Provider>
    </AnswerPictureContext.Provider>
  </main>,
);
