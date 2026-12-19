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
  const current = state?.page === page ? state : undefined;
  useEffect(() => {
    setState((s) => (s?.page === page ? s : undefined));
  }, [page]);
  const focus = current?.focus;
  const panes = indicators.filter((x) => indicatorSpec(x.id).placement === "pane");
  const full = paneCount(indicators) >= limit;
  const available = focus && (!full || panes.some((p) => p.uid === focus.swap)) ? focus : undefined;
  return {
    focus: available,
    close: () => setState((s) => s && { ...s, focus: undefined }),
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
      setState({ page, result, filters, focus: { event, result, swap: last?.uid } });
      return true;
    },
  };
}
