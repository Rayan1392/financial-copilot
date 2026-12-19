/** Feature 215 C1: the chart API's shapes (`ChartBarsPage` in `Application/FinancialData/Technical/Chart/ChartBars.cs`). */
export type ChartTimeframe = "D" | "W" | "M";
export type PriceSource = "Close" | "Last";
export type ChartBasis = "adjusted" | "raw";

export interface ChartInstrument {
  insCode: number;
  insCodeKey?: string;
  symbol: string;
  name: string;
  isIndex: boolean;
}

export interface ChartBar {
  date: string;
  shamsiDate: string;
  open: number;
  high: number;
  low: number;
  close: number;
  volume: number | null;
  flags: string[];
  fallbackDates?: string[] | null;
  closeFallback?: boolean;
}

export interface ChartLivePrice {
  price: number;
  changePercent: number;
  tradingDate: string;
  asOf: string;
  live: boolean;
}

export interface ChartBarsPage {
  priceSource?: PriceSource;
  lastUnavailable?: boolean;
  instrument: ChartInstrument;
  timeframe: "Daily" | "Weekly" | "Monthly";
  basis: "Adjusted" | "Raw";
  bars: ChartBar[];
  hasMore: boolean;
  newestDate: string;
  version: string;
  live: ChartLivePrice | null;
}

export type ChartBarsOutcome =
  | { kind: "ok"; page: ChartBarsPage }
  /** closed: the chart is not open to this user (switch); unknownSymbol; noBars: no adjusted bars for it. */
  | { kind: "notFound"; reason: "closed" | "unknownSymbol" | "noBars" };
