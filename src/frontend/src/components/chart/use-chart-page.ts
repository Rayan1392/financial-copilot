import { usePriceSource } from "./price-source";
import { DrawingSession } from "@/lib/chart/drawings";
import { useCallback, useEffect, useState } from "react";
import type { ActiveIndicator } from "@/lib/chart/adapter";
import { loadIndicators, saveIndicators } from "@/lib/chart/indicator-memory";
import { useChartSeries } from "@/lib/chart/use-chart-series";
import type { ChartBasis, ChartTimeframe } from "@/lib/chart/types";
import { useLimitMarkers } from "./use-limit-markers";

/** Feature 215 C1: state shared by the web and mobile chart pages (series + remembered indicators). */
export function useChartPage(symbol: string, timeframe: ChartTimeframe, basis: ChartBasis) {
  const [drawingSessions] = useState(() => new Map<string, DrawingSession>());
  const source = usePriceSource();
  const series = useChartSeries(symbol, timeframe, basis, source.priceSource);
  const [indicators, setIndicatorsState] = useState<ActiveIndicator[]>([]);
  useEffect(() => setIndicatorsState(loadIndicators()), []);
  const setIndicators = useCallback((next: ActiveIndicator[]) => {
    setIndicatorsState(next);
    saveIndicators(next);
  }, []);
  const limits = useLimitMarkers();

  return {
    ...source,
    setIndicatorsState,
    drawingSessions,
    series,
    indicators,
    setIndicators,
    ...limits,
  };
}
