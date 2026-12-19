import { useEffect, useState } from "react";
import type { ChartBarsPage } from "@/lib/chart/types";
import type { ChartFocus, Divergence, ScanResult } from "@/lib/chart/divergences";
import { paneCount } from "@/lib/chart/indicator-memory";
import { indicatorSpec } from "@/lib/chart/indicators/catalog";
import type { ActiveIndicator } from "@/lib/chart/adapter";

export function useDivergenceFocus(
  page: ChartBarsPage | null,
  indicators: ActiveIndicator[],
  limit: number,
) {
  const [state, setState] = useState<{
    page: ChartBarsPage;
    focus?: ChartFocus;
    result?: ScanResult;
    filters?: string[];
  }>();
  const [pattern, setPattern] = useState<{
    page: ChartBarsPage;
    focus:
      | import("@/lib/chart/patterns").PatternFocus
      | import("@/lib/chart/triangles").TriangleFocus;
  }>();
  const [snapshot, cache] = useState<{
    page: ChartBarsPage;
    data: import("@/lib/chart/patterns").PatternData;
  }>();
  const [triangles, setTriangles] = useState<{
    page: ChartBarsPage;
    data: import("@/lib/chart/triangles").TriangleData;
  }>();
  const [flags, setFlags] = useState<{
    page: ChartBarsPage;
    data: import("@/lib/chart/triangles").TriangleData;
  }>();
  const [rectangles, setRectangles] = useState<{
    page: ChartBarsPage;
    data: import("@/lib/chart/triangles").TriangleData;
  }>();
  const [shoulders, setShoulders] = useState<{
    page: ChartBarsPage;
    data: import("@/lib/chart/triangles").TriangleData;
  }>();
  const [wedges, setWedges] = useState<{
    page: ChartBarsPage;
    data: import("@/lib/chart/triangles").TriangleData;
  }>();
  const current = state?.page === page ? state : undefined;
  useEffect(() => {
    setTriangles((x) => (x?.page === page ? x : undefined));
    setFlags((x) => (x?.page === page ? x : undefined));
    setRectangles((x) => (x?.page === page ? x : undefined));
    setShoulders((x) => (x?.page === page ? x : undefined));
    setWedges((x) => (x?.page === page ? x : undefined));
    setPattern((x) => (x?.page === page ? x : undefined));
    cache((x) => (x?.page === page ? x : undefined));
    setState((s) => (s?.page === page ? s : undefined));
  }, [page]);
  const focus = current?.focus;
  const panes = indicators.filter((x) => indicatorSpec(x.id).placement === "pane");
  const full = paneCount(indicators) >= limit;
  const available = focus && (!full || panes.some((p) => p.uid === focus.swap)) ? focus : undefined;
  return {
    focus: pattern?.page === page ? pattern?.focus : available,
    triangles: triangles?.page === page ? triangles?.data : undefined,
    storeTriangles: (data: import("@/lib/chart/triangles").TriangleData) => {
      if (page) setTriangles({ page, data });
    },
    flags: flags?.page === page ? flags?.data : undefined,
    storeFlags: (data: import("@/lib/chart/triangles").TriangleData) => {
      if (page) setFlags({ page, data });
    },
    rectangles: rectangles?.page === page ? rectangles?.data : undefined,
    storeRectangles: (data: import("@/lib/chart/triangles").TriangleData) => {
      if (page) setRectangles({ page, data });
    },
    shoulders: shoulders?.page === page ? shoulders?.data : undefined,
    storeShoulders: (data: import("@/lib/chart/triangles").TriangleData) => {
      if (page) setShoulders({ page, data });
    },
    wedges: wedges?.page === page ? wedges?.data : undefined,
    storeWedges: (data: import("@/lib/chart/triangles").TriangleData) => {
      if (page) setWedges({ page, data });
    },
    patterns: snapshot?.page === page ? snapshot?.data : undefined,
    storePatterns: (data: import("@/lib/chart/patterns").PatternData) => {
      if (page) cache({ page, data });
    },
    showPattern: (
      value:
        | import("@/lib/chart/patterns").PatternFocus
        | import("@/lib/chart/triangles").TriangleFocus,
    ) => {
      if (page) {
        setState((s) => s && { ...s, focus: undefined });
        setPattern({ page, focus: value });
      }
    },
    close: () => {
      setPattern(undefined);
      setState((s) => s && { ...s, focus: undefined });
    },
    cache: current,
    save: (result: ScanResult | undefined, filters: string[]) => {
      if (page) setState({ page, result, filters });
    },
    show: (event: Divergence, result: ScanResult, filters: string[]) => {
      if (!page || page.version !== result.version) return false;
      const last = full ? panes.at(-1) : undefined;
      if (
        last &&
        !window.confirm(
          "پنل‌ها پر هستند. پنل «" +
            indicatorSpec(last.id).nameFa +
            "» تا پایان مشاهدهٔ واگرایی موقتاً جایگزین شود؟",
        )
      )
        return false;
      setPattern(undefined);
      setState({ page, result, filters, focus: { event, result, swap: last?.uid } });
      return true;
    },
  };
}
