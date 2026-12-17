import { useCallback, useEffect, useState } from "react";
import type { ActiveIndicator } from "@/lib/chart/adapter";
import { loadIndicators, saveIndicators } from "@/lib/chart/indicator-memory";
import { useChartSeries } from "@/lib/chart/use-chart-series";
import type { ChartBasis, ChartTimeframe } from "@/lib/chart/types";
import { useLimitMarkers } from "./use-limit-markers";

/** Feature 215 C1: state shared by the web and mobile chart pages (series + remembered indicators). */
export function useChartPage(symbol: string, timeframe: ChartTimeframe, basis: ChartBasis) {
  const series = useChartSeries(symbol, timeframe, basis);
  const [indicators, setIndicatorsState] = useState<ActiveIndicator[]>([]);
  useEffect(() => setIndicatorsState(loadIndicators()), []);
  const setIndicators = useCallback((next: ActiveIndicator[]) => {
    setIndicatorsState(next);
    saveIndicators(next);
  }, []);
  const limits = useLimitMarkers();
  return { series, indicators, setIndicators, ...limits };
}
