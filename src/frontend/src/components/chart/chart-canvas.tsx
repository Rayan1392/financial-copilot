import type { StructureLayer } from "@/lib/chart/structure";
import { useEffect, useRef, useState } from "react";
import { createChartAdapter, type ActiveIndicator, type ChartAdapter } from "@/lib/chart/adapter";
import { readChartTheme, watchTheme } from "@/lib/chart/theme";
import type { ChartBar, ChartBarsPage, ChartTimeframe } from "@/lib/chart/types";

interface ChartCanvasProps {
  page: ChartBarsPage;
  timeframe: ChartTimeframe;
  loadOlder: (before: string) => Promise<{ bars: ChartBar[]; hasMore: boolean }>;
  indicators: ActiveIndicator[];
  latestBar: ChartBar | null;
  livePrice: number | null;
  showLimits: boolean;
  layers: StructureLayer[];
  className?: string;
}

/**
 * Feature 215 C1: the chart surface. Owns the adapter (the library loads lazily on first mount), feeds it the page,
 * the indicators and today's refreshes, and follows the theme and the container's size.
 */
export function ChartCanvas({
  page,
  timeframe,
  loadOlder,
  indicators,
  latestBar,
  livePrice,
  showLimits,
  layers,
  className,
}: ChartCanvasProps) {
  const container = useRef<HTMLDivElement>(null);
  const [adapter, setAdapter] = useState<ChartAdapter | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    const element = container.current;
    if (!element) return;
    let disposed = false;
    let created: ChartAdapter | null = null;
    createChartAdapter(element, readChartTheme())
      .then((instance) => {
        if (disposed) {
          instance.destroy();
          return;
        }
        created = instance;
        setAdapter(instance);
      })
      .catch(() => setFailed(true));
    const stopTheme = watchTheme((theme) => created?.setTheme(theme));
    const observer = new ResizeObserver(() => created?.resize());
    observer.observe(element);
    return () => {
      disposed = true;
      stopTheme();
      observer.disconnect();
      created?.destroy();
      setAdapter(null);
    };
  }, []);

  const loadOlderRef = useRef(loadOlder);
  loadOlderRef.current = loadOlder;

  useEffect(() => {
    adapter?.load({
      symbol: page.instrument.symbol,
      timeframe,
      hasVolume: !page.instrument.isIndex,
      bars: page.bars,
      hasMore: page.hasMore,
      loadOlder: (before) => loadOlderRef.current(before),
    });
  }, [adapter, page, timeframe]);

  useEffect(() => {
    adapter?.setIndicators(indicators);
  }, [adapter, indicators, page]);

  useEffect(() => {
    if (adapter && latestBar) adapter.upsertBar(latestBar);
  }, [adapter, latestBar]);

  useEffect(() => {
    adapter?.setMarkers(livePrice, showLimits, layers);
  }, [adapter, livePrice, showLimits, layers, page]);

  return (
    <div className={className} dir="ltr">
      <div ref={container} className="size-full" data-testid="sapio-chart" />
      {failed && (
        <p dir="rtl" className="p-4 text-sm text-muted-foreground">
          نمودار بارگذاری نشد. صفحه را دوباره باز کنید.
        </p>
      )}
    </div>
  );
}
