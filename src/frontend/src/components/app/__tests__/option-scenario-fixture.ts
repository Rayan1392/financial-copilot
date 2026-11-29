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
