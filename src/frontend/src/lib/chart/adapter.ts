import type { StructureLayer } from "@/lib/chart/structure";
/**
 * Feature 215 C1: the boundary between Sapio's chart and the charting library (design §4: the library is a detail).
 * Pages talk to `ChartAdapter`; `kline-adapter.ts` implements it with KLineChart and is loaded lazily, so the library
 * stays out of the main bundle and the Telegram picture bundles (bundle guard test).
 */
import type { IndicatorId, Params } from "./indicators/catalog";
import type { ChartTheme } from "./theme";
import type { ChartBar, ChartTimeframe } from "./types";

export interface ActiveIndicator {
  /** Stable per added indicator, so two SMAs can live side by side. */
  uid: string;
  id: IndicatorId;
  params: Params;
  visible: boolean;
}

export interface ChartSeriesSource {
  priceSource?: "Close" | "Last";
  session?: import("./drawings").DrawingSession;
  symbol: string;
  timeframe: ChartTimeframe;
  hasVolume: boolean;
  bars: ChartBar[];
  hasMore: boolean;
  /** Older bars before `beforeDate` (yyyy-MM-dd); called when the user pans past the oldest bar. */
  loadOlder: (beforeDate: string) => Promise<{ bars: ChartBar[]; hasMore: boolean }>;
}

export interface ChartAdapter {
  /** Replaces the series (new symbol, timeframe or basis). */
  bindDrawings(session: import("./drawings").DrawingSession, touch: boolean): () => void;
  load(source: ChartSeriesSource): void;
  /** Replaces or appends the newest bar (today's refresh). */
  upsertBar(bar: ChartBar): void;
  /** Refresh the marker layer without resetting the viewport. */
  focusDivergence(
    focus:
      | import("./divergences").ChartFocus
      | import("./patterns").PatternFocus
      | import("./triangles").TriangleFocus,
    details: () => void,
    failed: () => void,
  ): () => void;
  setMarkers(price: number | null, showLimits: boolean, layers: StructureLayer[]): void;
  setIndicators(indicators: ActiveIndicator[]): void;
  setTheme(theme: ChartTheme): void;
  resize(): void;
  destroy(): void;
}

export async function createChartAdapter(
  container: HTMLElement,
  theme: ChartTheme,
): Promise<ChartAdapter> {
  const { createKLineAdapter } = await import("./kline-adapter");
  return createKLineAdapter(container, theme);
}
