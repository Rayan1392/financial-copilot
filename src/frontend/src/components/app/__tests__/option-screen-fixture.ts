import type {
  OptionImpliedVolatilityHistoryView,
  OptionScreenAnalysis,
  OptionScreenRow,
} from "@/lib/chat/option-analytics";

/*
 * Feature 172 fixtures shared by the Vitest tests and the browser fixture. Realistic market data: Persian symbols
 * (calls «ض…», puts «ط…»), long symbols, values up to the billions, rows with missing figures and books that are one
 * sided, empty or not current, 50 rows (the server limit), a stale book, and IV histories that are full, backfilled,
 * insufficient, flat and absent.
 */

const UNDERLYINGS = [
  { symbol: "اهرم", code: "هرم", price: 24_350 },
  { symbol: "خودرو", code: "خود", price: 2_874 },
  { symbol: "شستا", code: "شستا", price: 1_212 },
  { symbol: "فملی", code: "ملی", price: 6_480 },
  { symbol: "خساپا", code: "سپا", price: 2_103 },
  { symbol: "وبملت", code: "بملت", price: 3_917 },
  { symbol: "شپنا", code: "پنا", price: 712 },
] as const;

const round = (value: number, digits: number) => Number(value.toFixed(digits));

/** A deterministic row; `index` spreads the figures so that every sort key has distinct values. */
export function screenRow(
  index: number,
  overrides: Partial<OptionScreenRow> = {},
): OptionScreenRow {
  const underlying = UNDERLYINGS[index % UNDERLYINGS.length];
  const side = index % 3 === 2 ? "Put" : "Call";
  const strike = Math.round(underlying.price * (0.8 + ((index * 7) % 9) * 0.05));
  const days = 6 + ((index * 11) % 170);
  const market = Math.max(1, Math.round(underlying.price * (0.02 + ((index * 13) % 17) * 0.009)));
  const difference = round((((index * 37) % 41) - 20) / 100, 4);
  const implied = round(0.28 + ((index * 17) % 23) * 0.025, 4);
  const historical = round(0.31 + ((index * 5) % 9) * 0.02, 4);
  const delta = round((side === "Put" ? -1 : 1) * (0.12 + ((index * 19) % 13) * 0.06), 4);
  const bid = Math.max(1, market - 1 - (index % 4));
  const ask = market + 1 + (index % 5);
  return {
    contractSymbol: `${side === "Put" ? "ط" : "ض"}${underlying.code}${String(1000 + index * 7)}`,
    underlyingSymbol: underlying.symbol,
    side,
    strikePrice: strike,
    expiryDate: new Date(Date.UTC(2026, 10, 30 + days)).toISOString().slice(0, 10),
    daysToExpiry: days,
    contractSize: 1000,
    underlyingPrice: underlying.price,
    moneyness:
      Math.abs(strike - underlying.price) / underlying.price < 0.03
        ? "at_the_money"
        : (side === "Call") === strike < underlying.price
          ? "in_the_money"
          : "out_of_the_money",
    basisKind: index % 4 === 0 ? "last_trade" : "mid",
    marketPrice: { value: market },
    theoreticalValue: { value: Math.round(market * (1 + difference)) },
    differenceFromMarket: { value: difference },
    impliedVolatility: { value: implied },
    historicalVolatility90: historical,
    impliedToHistorical: { value: round(implied / historical, 2) },
    greeks: {
      delta,
      gamma: round(0.0002 + (index % 7) * 0.00003, 6),
      thetaPerDay: round(-0.8 - (index % 9) * 0.35, 2),
      vegaPerPoint: round(1.5 + (index % 6) * 0.8, 2),
      rhoPerPoint: round((side === "Put" ? -1 : 1) * (0.4 + (index % 5) * 0.2), 2),
    },
    greeksMissing: null,
    effectiveLeverage: { value: round((delta * underlying.price) / market, 1) },
    thetaToPrice: { value: round((0.8 + (index % 9) * 0.35) / market, 4) },
    book: "two_sided",
    bid,
    ask,
    relativeSpread: { value: round((ask - bid) / ((ask + bid) / 2), 4) },
    bidDepth: 50 + ((index * 97) % 900),
    askDepth: 30 + ((index * 61) % 700),
    openInterest: 1_000 + ((index * 7_919) % 250_000),
    volume: 200 + ((index * 331) % 60_000),
    tradeValue: (200 + ((index * 331) % 60_000)) * market * 1000,
    flags: [],
    ...overrides,
  };
}

/** Rows with long symbols, large values and every kind of missing figure, mixed into the list at fixed places. */
function specialRows(): Record<number, OptionScreenRow> {
  return {
    1: screenRow(1, {
      contractSymbol: "ضستاره40101234",
      underlyingSymbol: "ستاره‌خلیج‌فارس",
      strikePrice: 1_234_567,
      underlyingPrice: 1_198_000,
      marketPrice: { value: 9_876_543 },
      theoreticalValue: { value: 10_123_456 },
      openInterest: 12_345_678,
      tradeValue: 987_654_321_000,
      bidDepth: 1_234_567,
      askDepth: 987_654,
    }),
    3: screenRow(3, {
      book: "one_sided",
      ask: null,
      askDepth: null,
      relativeSpread: { value: null, missing: "no_two_sided_book" },
      flags: ["one_sided_book"],
    }),
    5: screenRow(5, {
      basisKind: "none",
      marketPrice: { value: null, missing: "no_market_price" },
      differenceFromMarket: { value: null, missing: "no_market_price" },
      impliedVolatility: { value: null, missing: "no_market_price" },
      impliedToHistorical: { value: null, missing: "no_market_price" },
      effectiveLeverage: { value: null, missing: "no_market_price" },
      thetaToPrice: { value: null, missing: "no_market_price" },
      book: "empty",
      bid: null,
      ask: null,
      bidDepth: null,
      askDepth: null,
      relativeSpread: { value: null, missing: "no_two_sided_book" },
      openInterest: null,
      volume: null,
      tradeValue: null,
      flags: ["no_orders", "not_traded_today"],
    }),
    8: screenRow(8, {
      impliedVolatility: {
        value: null,
        missing: "implied_volatility_not_solved",
        solverFailure: "below_intrinsic",
      },
      impliedToHistorical: {
        value: null,
        missing: "implied_volatility_not_solved",
        solverFailure: "below_intrinsic",
      },
    }),
    11: screenRow(11, {
      historicalVolatility90: null,
      theoreticalValue: { value: null, missing: "no_historical_volatility" },
      differenceFromMarket: { value: null, missing: "no_historical_volatility" },
      impliedToHistorical: { value: null, missing: "no_historical_volatility" },
      greeks: null,
      greeksMissing: "no_historical_volatility",
      effectiveLeverage: { value: null, missing: "no_historical_volatility" },
      thetaToPrice: { value: null, missing: "no_historical_volatility" },
      flags: ["historical_window_incomplete"],
    }),
    14: screenRow(14, {
      relativeSpread: { value: 0.1834 },
      flags: ["wide_spread", "underlying_at_upper_limit"],
    }),
  };
}

export function screenRows(count: number): OptionScreenRow[] {
  const special = specialRows();
  return Array.from({ length: count }, (_, index) => special[index] ?? screenRow(index));
}

/** Rows in the server's default order (open interest, high to low; missing last; symbol breaks ties). */
function byOpenInterest(rows: OptionScreenRow[]): OptionScreenRow[] {
  return [...rows].sort((a, b) => {
    if (a.openInterest == null && b.openInterest == null)
      return a.contractSymbol < b.contractSymbol ? -1 : 1;
    if (a.openInterest == null) return 1;
    if (b.openInterest == null) return -1;
    if (a.openInterest !== b.openInterest) return b.openInterest - a.openInterest;
    return a.contractSymbol < b.contractSymbol ? -1 : 1;
  });
}

export function screenAnalysis(
  overrides: Partial<OptionScreenAnalysis> = {},
): OptionScreenAnalysis {
  return {
    underlyingSymbol: null,
    filters: [
      { field: "side", values: ["call", "put"] },
      { field: "days_to_expiry", minimum: 5, maximum: 180 },
      { field: "relative_spread", maximum: 0.2 },
      { field: "open_interest", minimum: 1000 },
      { field: "difference", minimum: -0.25, maximum: 0.25 },
    ],
    sortKey: "open_interest",
    sortDirection: "descending",
    sortIsDefault: true,
    limit: 50,
    totalMatches: 137,
    universeSize: 1_864,
    rows: byOpenInterest(screenRows(50)),
    snapshotDate: "2026-11-29",
    snapshotComputedAt: "2026-11-29T14:05:00Z",
    asOfDate: "2026-11-30",
    orderBookIsCurrent: true,
    orderBookObservedAt: "2026-11-30T08:41:00Z",
    openInterestObservedAt: "2026-11-30T08:30:00Z",
    model: "black_scholes_merton_q0",
    modelVersion: 1,
    ...overrides,
  };
}

/** The four screen fixtures the browser check draws. */
export const SCREEN_FIXTURES = {
  full: () => screenAnalysis(),
  stale: () =>
    screenAnalysis({
      underlyingSymbol: "خودرو",
      filters: [{ field: "moneyness", values: ["at_the_money", "out_of_the_money"] }],
      sortKey: "difference",
      sortDirection: "descending",
      sortIsDefault: false,
      totalMatches: 9,
      universeSize: 64,
      orderBookIsCurrent: false,
      orderBookObservedAt: null,
      rows: screenRows(9).map((row) => ({
        ...row,
        underlyingSymbol: "خودرو",
        book: "not_current",
        bid: null,
        ask: null,
        bidDepth: null,
        askDepth: null,
        relativeSpread: { value: null, missing: "no_two_sided_book" },
        flags: [...new Set([...row.flags, "order_book_not_current"])],
      })),
    }),
  partial: () =>
    screenAnalysis({
      filters: [],
      totalMatches: 6,
      universeSize: 1_864,
      sortKey: "relative_spread",
      sortDirection: "ascending",
      sortIsDefault: false,
      openInterestObservedAt: null,
      rows: [1, 3, 5, 8, 11, 14].map((index) => screenRows(15)[index]),
    }),
  empty: () =>
    screenAnalysis({
      filters: [
        { field: "implied_to_historical", maximum: 0.5 },
        { field: "delta", minimum: 0.4, maximum: 0.6 },
      ],
      totalMatches: 0,
      rows: [],
    }),
} as const;

export type ScreenFixtureName = keyof typeof SCREEN_FIXTURES;

// ── IV history ───────────────────────────────────────────────────────────────────────────────────────────────────

export function ivHistory(
  side: "Call" | "Put",
  overrides: Partial<OptionImpliedVolatilityHistoryView> = {},
): OptionImpliedVolatilityHistoryView {
  return {
    side,
    latest: side === "Call" ? 0.4412 : 0.5236,
    latestDate: "2026-11-29",
    latestContractSymbol: side === "Call" ? "ضخابر9020" : "طخابر9020",
    minimum: side === "Call" ? 0.3105 : 0.3381,
    maximum: side === "Call" ? 0.6874 : 0.7122,
    rank: { value: side === "Call" ? 0.35 : 0.5 },
    percentile: { value: side === "Call" ? 0.42 : 0.61 },
    observations: 238,
    minimumObservations: 60,
    windowTradingDays: 240,
    windowFrom: "2025-12-03",
    windowTo: "2026-11-29",
    backfilledObservations: 0,
    backfilledThrough: null,
    ...overrides,
  };
}

export const IV_HISTORY_FIXTURES = {
  full: () => [ivHistory("Call"), ivHistory("Put")],
  backfilled: () => [
    ivHistory("Call", { backfilledObservations: 212, backfilledThrough: "2026-10-28" }),
    ivHistory("Put", {
      rank: { value: null, missing: "flat_range" },
      minimum: 0.45,
      maximum: 0.45,
      latest: 0.45,
      percentile: { value: 0 },
      backfilledObservations: 212,
      backfilledThrough: "2026-10-28",
    }),
  ],
  insufficient: () => [
    ivHistory("Call", {
      observations: 37,
      rank: { value: null, missing: "insufficient_history" },
      percentile: { value: null, missing: "insufficient_history" },
      windowFrom: "2026-10-05",
    }),
    ivHistory("Put", {
      observations: 0,
      latest: null,
      latestDate: null,
      latestContractSymbol: null,
      minimum: null,
      maximum: null,
      rank: { value: null, missing: "no_history" },
      percentile: { value: null, missing: "no_history" },
      windowFrom: null,
      windowTo: null,
    }),
  ],
} as const;

export type IvHistoryFixtureName = keyof typeof IV_HISTORY_FIXTURES;
