/**
 * Feature 215 C1 task 4.2: loads a symbol's bars for the chart, pages backward on demand, and refreshes the newest
 * bar and the live price every 60 s while the page is visible.
 */
import { documentKey, type DrawingSession } from "./drawings";
import { useCallback, useEffect, useRef, useState } from "react";
import { getChartBars } from "./chart.functions";
import type { ChartBar, ChartBarsPage, ChartBasis, ChartTimeframe } from "./types";

export const REFRESH_MS = 60_000;

export type ChartSeriesState =
  | { status: "loading" }
  | { status: "error"; message: string }
  | { status: "notFound"; reason: "closed" | "unknownSymbol" | "noBars" }
  | { status: "ready"; page: ChartBarsPage };

export interface ChartSeriesHandle {
  state: ChartSeriesState;
  /** Bars strictly before `before`, for the chart's backward paging. */
  loadOlder: (before: string) => Promise<{ bars: ChartBar[]; hasMore: boolean }>;
  /** Latest refreshed newest bar and live price (null until the first refresh). */
  latest: { bar: ChartBar | null; livePrice: number | null; changePercent: number | null } | null;
  reload: () => void;
}

export function useChartSeries(
  symbol: string,
  timeframe: ChartTimeframe,
  basis: ChartBasis,
  sessions: Map<string, DrawingSession>,
): ChartSeriesHandle {
  const [state, setState] = useState<ChartSeriesState>({ status: "loading" });
  const [latest, setLatest] = useState<ChartSeriesHandle["latest"]>(null);
  const [attempt, setAttempt] = useState(0);
  const insCode = useRef<string | number | null>(null);

  useEffect(() => {
    let active = true;
    setState({ status: "loading" });
    setLatest(null);
    insCode.current = null;
    getChartBars({ data: { symbol, tf: timeframe, basis } })
      .then((outcome) => {
        if (!active) return;
        if (outcome.kind === "notFound") {
          setState({ status: "notFound", reason: outcome.reason });
          return;
        }
        insCode.current = outcome.page.instrument.insCodeKey ?? outcome.page.instrument.insCode;
        setState({ status: "ready", page: outcome.page });
        const live = outcome.page.live;
        setLatest({
          bar: null,
          livePrice: live?.live ? live.price : null,
          changePercent: live?.changePercent ?? null,
        });
      })
      .catch((error: unknown) => {
        if (active)
          setState({
            status: "error",
            message: error instanceof Error ? error.message : "خطا در دریافت داده",
          });
      });
    return () => {
      active = false;
    };
  }, [symbol, timeframe, basis, attempt]);

  const loadOlder = useCallback(
    async (before: string) => {
      const outcome = await getChartBars({
        data: insCode.current
          ? { insCode: insCode.current, tf: timeframe, basis, before }
          : { symbol, tf: timeframe, basis, before },
      });
      if (outcome.kind !== "ok") return { bars: [], hasMore: false };
      return { bars: outcome.page.bars, hasMore: outcome.page.hasMore };
    },
    [symbol, timeframe, basis],
  );

  const ready = state.status === "ready" ? state.page : undefined;
  useEffect(() => {
    if (!ready) return;
    let active = true;
    let revision = ready.version;
    let inFlight = false;
    const refresh = async () => {
      if (document.visibilityState !== "visible" || !insCode.current) return;
      if (inFlight) return;
      inFlight = true;
      try {
        const outcome = await getChartBars({
          data: { insCode: insCode.current, tf: timeframe, basis, limit: 1 },
        });
        if (!active || outcome.kind !== "ok") return;
        const model = sessions.get(documentKey(ready));
        if (model?.hasHistory && outcome.page.version !== revision) {
          // A new quote changes the version too. Compare closed bars before invalidating.
          const check = await getChartBars({
            data: {
              insCode: ready.instrument.insCodeKey ?? ready.instrument.insCode,
              tf: timeframe,
              basis,
            },
          });
          if (!active || check.kind !== "ok" || documentKey(check.page) !== documentKey(ready))
            return;
          revision = check.page.version;
          if (model.observe(check.page.bars)) {
            setLatest(null);
            setState({ status: "ready", page: check.page });
            return;
          }
        }
        const bar = outcome.page.bars.at(-1) ?? null;
        const live = outcome.page.live;
        setLatest({
          bar,
          livePrice: live?.live ? live.price : null,
          changePercent: live?.changePercent ?? null,
        });
      } catch {
        // A failed refresh keeps what is on screen; the next tick tries again.
      } finally {
        inFlight = false;
      }
    };
    const timer = window.setInterval(refresh, REFRESH_MS);
    const onVisible = () => {
      if (document.visibilityState === "visible") void refresh();
    };
    document.addEventListener("visibilitychange", onVisible);
    return () => {
      active = false;
      window.clearInterval(timer);
      document.removeEventListener("visibilitychange", onVisible);
    };
  }, [ready, timeframe, basis, sessions]);

  return { state, loadOlder, latest, reload: () => setAttempt((n) => n + 1) };
}
