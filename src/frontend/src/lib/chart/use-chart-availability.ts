import { useEffect, useState } from "react";
import { getChartStatus } from "./chart.functions";

const TTL_MS = 5 * 60_000;
let cache: { at: number; value: Promise<boolean> } | null = null;
let known: boolean | undefined;

function chartStatus(): Promise<boolean> {
  if (!cache || Date.now() - cache.at > TTL_MS) {
    const value = getChartStatus()
      .then((status) => status.enabled === true)
      .catch(() => false);
    cache = { at: Date.now(), value };
    void value.then((enabled) => (known = enabled));
  }
  return cache.value;
}

/**
 * Feature 215 C1: whether the chart's entry points are shown to this user (switch `TechnicalChart:Audience`, decided by
 * the API). Hidden while loading and on failure, so a closed chart never shows a link. One request per 5 minutes for
 * the whole page; no query client needed, so answer cards can use it anywhere.
 */
export function useChartAvailable(): boolean {
  const [available, setAvailable] = useState(known === true);
  useEffect(() => {
    let active = true;
    void chartStatus().then((enabled) => {
      if (active) setAvailable(enabled);
    });
    return () => {
      active = false;
    };
  }, []);
  return available;
}

/** The chart page for a symbol on the current experience (phone pages live under /m). */
export function chartPath(symbol: string, mobile: boolean): string {
  return `${mobile ? "/m/chart" : "/chart"}/${encodeURIComponent(symbol.trim())}`;
}
