import type { OptionScenarioAnalysis, OptionScenarioNodeView } from "@/lib/chat/option-analytics";

/*
 * A small Feature 171 scenario payload shaped like the server's: a long call on ضمخا9021 (K 10,500, S 10,000, 73 days,
 * 2 contracts of 1,000 shares, entry 310). P&L values are synthetic but consistent per node, so tests can find them.
 */

const MOVES = [-0.3, -0.2, -0.1, -0.05, 0, 0.05, 0.1, 0.12, 0.2, 0.3];
const OFFSETS = [0, 20, 73];
const SHIFTS = [-10, 0, 10];

export function scenarioProfitLoss(move: number, offset: number, shift: number): number {
  const price = 10_000 * (1 + move);
  if (offset === 73) {
    const payoff = Math.max(price - 10_500 - 0.0005 * 10_500, 0);
    return Math.round((payoff - 310 - 0.31) * 2_000);
  }
  const time = (73 - offset) / 73;
  const value =
    Math.max(price - 10_500, 0) +
    300 * time * (1 + shift / 40) * Math.exp(-((price - 10_500) ** 2) / 4e6);
  return Math.round((value - 310 - 0.31 - value * 0.001) * 2_000);
}

function node(move: number, offset: number, shift: number): OptionScenarioNodeView {
  const price = Math.round(10_000 * (1 + move) * 100) / 100;
  const profitLoss = scenarioProfitLoss(move, offset, offset === 73 ? 0 : shift);
  return {
    move,
    dayOffset: offset,
    volatilityShift: shift,
    underlyingPrice: price,
    optionValue: Math.round((profitLoss / 2_000 + 310) * 100) / 100,
    profitLoss,
    exercised: offset === 73 && price > 10_505.25,
  };
}

export function scenario(overrides: Partial<OptionScenarioAnalysis> = {}): OptionScenarioAnalysis {
  const nodes = SHIFTS.flatMap((shift) =>
    OFFSETS.flatMap((offset) => MOVES.map((move) => node(move, offset, shift))),
  );
  const byProfit = [...nodes].sort((a, b) => a.profitLoss - b.profitLoss);
  return {
    contractSymbol: "ضمخا9021",
    underlyingSymbol: "اخابر",
    side: "Call",
    strikePrice: 10_500,
    expiryDate: "2027-02-10",
    daysToExpiry: 73,
    contractSize: 1_000,
    underlyingPrice: 10_000,
    underlyingTradingDate: "2026-11-29",
    underlyingObservedAt: "2026-11-29T06:30:00Z",
    stance: "long",
    position: "long_call",
    quantity: 2,
    entryPrice: 310,
    entryPriceSource: "market_basis",
    marketBasisKind: "mid",
    marketBasisPrice: 310,
    shareEntryPrice: null,
    volatility: 0.4,
    volatilitySource: "implied_at_basis",
    moves: MOVES,
    dayOffsets: OFFSETS,
    valuationDates: ["2026-11-29", "2026-12-19", "2027-02-10"],
    volatilityShifts: SHIFTS,
    requestedMoves: [0.12],
    requestedDays: [20],
    requestedVolatilityShifts: [],
    nodes,
    breakEvens: [10_815.56],
    minimum: byProfit[0],
    maximum: byProfit[byProfit.length - 1],
    bandWidth: 0.05,
    daysToReachMissing: null,
    daysToReach: [
      { move: -0.3, tradingDays: 8 },
      { move: -0.1, tradingDays: 3 },
      { move: 0.1, tradingDays: 2 },
      { move: 0.12, tradingDays: 3 },
      { move: 0.3, tradingDays: 6 },
    ],
    flags: ["not_traded_today"],
    inputs: {
      riskFreeAnnualRate: 0.415,
      riskFreeEffectiveFrom: "2026-11-01",
      modelVolatilityWindow: 90,
      modelVolatility: 0.38,
      model: "black_scholes_merton_q0",
      modelVersion: 1,
      fees: { trade: 0.001, exercise: 0.0005, shareTransferTax: 0.005 },
      underlyingClass: "Share",
      orderBookObservedAt: "2026-11-29T06:30:00Z",
    },
    ...overrides,
  };
}

/*
 * Version 3 (change 171 scenario-direct-answer-and-feasibility): the same grid with a 1% band whose today's limits are
 * 9,900–10,100 (so only "no change" is reachable today, ±20% not by day 20), percent on the total paid
 * (310 × 1.001 × 2,000 = 620,620), the call's lapse threshold 10,505, the direct answer for +12% and dense curves.
 */
export const V3_CAPITAL = 620_620;
const SESSIONS: Record<number, number> = { 0: 0, 20: 14, 73: 52 };
const BAND = { lower: 9_900, upper: 10_100, width: 0.01 };

export const v3Range = (offset: number) => ({
  lowest: Math.ceil(BAND.lower * (1 - BAND.width) ** SESSIONS[offset]),
  highest: Math.floor(BAND.upper * (1 + BAND.width) ** SESSIONS[offset]),
});

const floorPercent = (profitLoss: number) =>
  Math.floor((profitLoss / V3_CAPITAL) * 1000 + 1e-6) / 1000;

export function scenarioV3(
  overrides: Partial<OptionScenarioAnalysis> = {},
): OptionScenarioAnalysis {
  const base = scenario();
  const nodes = base.nodes.map((item) => {
    const range = v3Range(item.dayOffset);
    return {
      ...item,
      feasible: item.underlyingPrice >= range.lowest && item.underlyingPrice <= range.highest,
      profitLossPercent: floorPercent(item.profitLoss),
    };
  });
  const extremes = SHIFTS.map((shift) => {
    const pool = nodes
      .filter((item) => item.volatilityShift === shift && item.feasible)
      .sort((a, b) => a.profitLoss - b.profitLoss);
    return { volatilityShift: shift, minimum: pool[0], maximum: pool[pool.length - 1] };
  });
  const thresholdMove = 10_505.25 / 10_000 - 1;
  const curveMoves = [
    ...Array.from({ length: 61 }, (_, index) => Math.round(index - 30) / 100),
    thresholdMove,
  ].sort((a, b) => a - b);
  const curves = SHIFTS.flatMap((shift) =>
    OFFSETS.map((offset) => ({
      dayOffset: offset,
      volatilityShift: shift,
      profitLoss: curveMoves.map((move) =>
        scenarioProfitLoss(move, offset, offset === 73 ? 0 : shift),
      ),
    })),
  );
  const at = (move: number, offset: number) =>
    nodes.find(
      (item) => item.move === move && item.dayOffset === offset && item.volatilityShift === 0,
    )!;
  const entry = (offset: number) => ({
    dayOffset: offset,
    date: base.valuationDates[OFFSETS.indexOf(offset)],
    profitLoss: at(0.12, offset).profitLoss,
    profitLossPercent: at(0.12, offset).profitLossPercent!,
    feasible: at(0.12, offset).feasible!,
  });
  const current = extremes.find((item) => item.volatilityShift === 0)!;
  return {
    ...base,
    entryPriceSource: "ask_fill",
    nodes,
    minimum: current.minimum,
    maximum: current.maximum,
    bandWidth: BAND.width,
    daysToReach: [
      { move: -0.3, tradingDays: 36 },
      { move: -0.1, tradingDays: 10 },
      { move: 0.1, tradingDays: 9 },
      { move: 0.12, tradingDays: 11 },
      { move: 0.3, tradingDays: 26 },
    ],
    bandStatus: "current",
    reach: OFFSETS.map((offset, index) => ({
      dayOffset: offset,
      date: base.valuationDates[index],
      sessions: SESSIONS[offset],
      ...v3Range(offset),
    })),
    extremes,
    threshold: { price: 10_505, move: 0.0505, direction: "at_or_below", outcome: "full_loss" },
    capital: { basis: "total_paid", amount: V3_CAPITAL },
    headline: [
      {
        kind: "requested",
        move: 0.12,
        underlyingPrice: 11_200,
        minimumSessions: 11,
        entries: [entry(20), entry(73)],
      },
    ],
    curveMoves,
    curves,
    ...overrides,
  };
}
