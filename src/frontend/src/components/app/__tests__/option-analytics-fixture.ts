import type {
  OptionAnalyticsInputs,
  OptionContractAnalysis,
  OptionHistoricalVolatilityView,
  OptionVolatilityAnalysis,
} from "@/lib/chat/option-analytics";

/*
 * A contract analysis and a volatility answer as the API sends them (Feature 170), for tests that need a whole
 * payload. The same figures as `option-analytics-card.test.tsx`.
 */

export const analyticsInputs: OptionAnalyticsInputs = {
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

export const contractAnalysis = (
  overrides: Partial<OptionContractAnalysis> = {},
): OptionContractAnalysis => ({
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
  inputs: analyticsInputs,
  ...overrides,
});

export const volatilityAnalysis = (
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
  inputs: analyticsInputs,
  ...overrides,
});
