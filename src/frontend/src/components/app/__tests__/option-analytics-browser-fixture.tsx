import { createRoot } from "react-dom/client";
import type {
  OptionAnalyticsInputs,
  OptionContractAnalysis,
  OptionHistoricalVolatilityView,
  OptionVolatilityAnalysis,
} from "@/lib/chat/option-analytics";
import { AnswerDensityContext } from "../answer-density";
import { OptionContractAnalysisCard, OptionVolatilityCard } from "../option-analytics-card";
import "../../../styles.css";

// Feature 170 browser fixture: ?fixture=contract|missing|volatility&theme=dark|light[&density=compact]. The figures follow
// the unit-test contract (S 10,000, K 10,500, 73 days, r 41.5%, HV90 40%, bid/ask 300/320); «missing» has no rate, a
// one-sided book and three contracts, so every figure that depends on them shows its reason.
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
  extra: Partial<OptionHistoricalVolatilityView> = {},
): OptionHistoricalVolatilityView => ({
  windowReturns,
  volatility,
  returnsUsed: volatility == null ? 41 : windowReturns,
  missing: volatility == null ? "insufficient_history" : null,
  limitHitShare: 0.05,
  daysWithBand: windowReturns,
  limitHitNote: false,
  adjustmentDays: 0,
  provisionalAdjustment: false,
  ...extra,
});

const contract: OptionContractAnalysis = {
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
};

const missing: OptionContractAnalysis = {
  ...contract,
  quantity: 3,
  priceBasis: {
    kind: "none",
    price: null,
    book: "one_sided",
    bid: 300,
    tradedOnTradingDate: false,
  },
  theoreticalValue: { value: null, missing: "no_risk_free_rate" },
  differenceFromMarket: { value: null, missing: "no_risk_free_rate" },
  impliedVolatility: { value: null, missing: "no_market_price" },
  impliedVolatilityAtBid: { value: null, missing: "no_two_sided_book" },
  impliedVolatilityAtAsk: { value: null, missing: "no_two_sided_book" },
  greeks: null,
  greeksMissing: "no_risk_free_rate",
  timeValueAtMarket: { value: null, missing: "no_market_price" },
  priceSource: null,
  breakEven: { value: null, missing: "no_price" },
  breakEvenDistance: { value: null, missing: "no_price" },
  simpleLeverage: { value: null, missing: "no_price" },
  effectiveLeverage: { value: null, missing: "no_price" },
  positionValue: { value: null, missing: "no_price" },
  historicalVolatility: [hvWindow(30, 0.35), hvWindow(60, null), hvWindow(90, null)],
  flags: [
    "underlying_status_unknown",
    "contract_status_unknown",
    "underlying_at_upper_limit",
    "one_sided_book",
    "not_traded_today",
    "historical_window_incomplete",
  ],
  inputs: {
    ...inputs,
    riskFreeAnnualRate: null,
    riskFreeEffectiveFrom: null,
    modelVolatilityWindow: 30,
    modelVolatility: 0.35,
  },
};

const atm = (
  expiryDate: string,
  daysToExpiry: number,
  side: "Call" | "Put",
  contractSymbol: string,
  strikePrice: number,
  value: number | null,
) => ({
  expiryDate,
  daysToExpiry,
  side,
  contractSymbol,
  strikePrice,
  basisKind: value == null ? "none" : "mid",
  impliedVolatility: value == null ? { value: null, missing: "no_market_price" } : { value },
  flags: [],
});

const volatility: OptionVolatilityAnalysis = {
  underlyingSymbol: "اخابر",
  underlyingPrice: 10000,
  underlyingTradingDate: "2026-11-28",
  underlyingObservedAt: "2026-11-28T06:30:00Z",
  historicalVolatility: [
    hvWindow(30, 0.35, { limitHitShare: 0.27, limitHitNote: true }),
    hvWindow(60, 0.38),
    hvWindow(90, 0.4),
  ],
  atTheMoney: [
    atm("2026-12-09", 11, "Call", "ضمخا9019", 10000, 0.46),
    atm("2026-12-09", 11, "Put", "طمخا9019", 10000, 0.52),
    atm("2027-01-13", 46, "Call", "ضمخا9020", 10000, 0.41),
    atm("2027-01-13", 46, "Put", "طمخا9020", 10000, null),
    atm("2027-02-10", 73, "Call", "ضمخا9021", 10500, 0.108),
  ],
  flags: ["underlying_status_unknown"],
  inputs,
};

const params = new URLSearchParams(window.location.search);
const fixture = params.get("fixture");
document.documentElement.classList.toggle("light", params.get("theme") === "light");

createRoot(document.getElementById("root")!).render(
  <main className="mx-auto min-h-screen max-w-3xl bg-background p-3 sm:p-6">
    <AnswerDensityContext.Provider
      value={params.get("density") === "compact" ? "compact" : "default"}
    >
      {fixture === "volatility" ? (
        <OptionVolatilityCard data={volatility} />
      ) : (
        <OptionContractAnalysisCard data={fixture === "missing" ? missing : contract} />
      )}
    </AnswerDensityContext.Provider>
  </main>,
);
