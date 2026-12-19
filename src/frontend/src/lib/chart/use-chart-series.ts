/**
 * Feature 215 C1 task 4.2: loads a symbol's bars for the chart, pages backward on demand, and refreshes the newest
 * bar and the live price every 60 s while the page is visible.
 */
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
  layoutPage?: ChartBarsPage;
  olderFallbackDates: string[];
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
  priceSource: "Close" | "Last" = "Close",
): ChartSeriesHandle {
  const [state, setState] = useState<ChartSeriesState>({ status: "loading" });
  const [latest, setLatest] = useState<ChartSeriesHandle["latest"]>(null);
  const [attempt, setAttempt] = useState(0);
  const history = useRef<{ key: string; oldest: string } | null>(null);
  const requestId = useRef(0);
  const [olderFallbackDates, setOlderFallbackDates] = useState<string[]>([]);
  const [layout, setLayout] = useState<{ key: string; page: ChartBarsPage }>();
  const context = JSON.stringify([symbol, timeframe, basis]);
  const insCode = useRef<string | number | null>(null);

  useEffect(() => {
    let active = true;
    const id = ++requestId.current;
    setOlderFallbackDates([]);
    setState({ status: "loading" });
    setLatest(null);
    insCode.current = null;
    getChartBars({ data: { symbol, tf: timeframe, priceSource, basis } })
      .then(async (outcome) => {
        if (!active) return;
        if (outcome.kind === "notFound") {
          setState({ status: "notFound", reason: outcome.reason });
          return;
        }
        insCode.current = outcome.page.instrument.insCodeKey ?? outcome.page.instrument.insCode;
        // Restore previously loaded history before restoring a viewport outside the latest page.
        const earliest = history.current?.key === context ? history.current.oldest : undefined;
        let page = outcome.page;
        while (earliest && page.hasMore && page.bars.length && page.bars[0].date > earliest) {
          const before = page.bars[0].date;
          const older = await getChartBars({
            data: {
              insCode: insCode.current,
              tf: timeframe,
              priceSource,
              basis,
              before,
              limit: 1500,
            },
          });
          if (!active || id !== requestId.current) return;
          if (older.kind !== "ok" || older.page.version !== page.version)
            throw new Error("Historical revision changed");
          if (!older.page.bars.length || older.page.bars[0].date >= before) break;
          page = { ...page, bars: [...older.page.bars, ...page.bars], hasMore: older.page.hasMore };
        }
        setLayout({ key: context, page });
        setState({ status: "ready", page });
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
  }, [symbol, timeframe, basis, attempt, priceSource, context]);

  const ready = state.status === "ready" ? state.page : undefined;
  const loadOlder = useCallback(
    async (before: string) => {
      const id = requestId.current;
      const outcome = await getChartBars({
        data: insCode.current
          ? { insCode: insCode.current, tf: timeframe, priceSource, basis, before }
          : { symbol, tf: timeframe, priceSource, basis, before },
      });
      if (id !== requestId.current || outcome.kind !== "ok") return { bars: [], hasMore: false };
      if (ready?.version !== outcome.page.version) {
        setAttempt((n) => n + 1);
        return { bars: [], hasMore: false };
      }
      const gaps = outcome.page.bars.flatMap((b) => b.fallbackDates ?? []);
      if (gaps.length) setOlderFallbackDates((dates) => [...new Set([...gaps, ...dates])]);
      if (outcome.page.bars.length)
        history.current = { key: context, oldest: outcome.page.bars[0].date };
      return { bars: outcome.page.bars, hasMore: outcome.page.hasMore };
    },
    [symbol, timeframe, basis, priceSource, context, ready],
  );

  useEffect(() => {
    if (!ready || (ready.priceSource ?? "Close") !== priceSource) return;
    let active = true;
    const revision = ready.version;
    let inFlight = false;
    const refresh = async () => {
      if (document.visibilityState !== "visible" || !insCode.current) return;
      if (inFlight) return;
      inFlight = true;
      try {
        const outcome = await getChartBars({
          data: { insCode: insCode.current, tf: timeframe, priceSource, basis, limit: 1 },
        });
        if (!active || outcome.kind !== "ok") return;
        if (outcome.page.version !== revision) {
          setAttempt((n) => n + 1);
          return;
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
  }, [ready, timeframe, basis, priceSource]);

  return {
    state,
    olderFallbackDates,
    layoutPage: layout?.key === context ? layout.page : undefined,
    loadOlder,
    latest,
    reload: () => setAttempt((n) => n + 1),
  };
}
