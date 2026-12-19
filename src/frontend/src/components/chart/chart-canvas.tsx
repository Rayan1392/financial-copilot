import { DrawingSession, documentKey } from "@/lib/chart/drawings";
import { DrawingTools } from "./drawing-tools";
import type { StructureLayer } from "@/lib/chart/structure";
import { useEffect, useRef, useState } from "react";
import { createChartAdapter, type ActiveIndicator, type ChartAdapter } from "@/lib/chart/adapter";
import { readChartTheme, watchTheme } from "@/lib/chart/theme";
import type { ChartBar, ChartBarsPage, ChartTimeframe } from "@/lib/chart/types";

import type { ChartFocus as DivergenceFocus } from "@/lib/chart/divergences";
import { kinds, type PatternFocus } from "@/lib/chart/patterns";
import { PatternDetails } from "./pattern-panel";
import { triangleNames, type TriangleFocus } from "@/lib/chart/triangles";
import { TriangleDetails } from "./triangle-panel";
type ChartFocus = DivergenceFocus | PatternFocus | TriangleFocus;
import { Focus } from "./divergence-panel";
interface ChartCanvasProps {
  focus?: ChartFocus;
  onExitFocus?: () => void;
  drawingSessions: Map<string, DrawingSession>;
  touch: boolean;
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
  focus,
  onExitFocus,
  drawingSessions,
  touch,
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
  const key = documentKey(page);
  const [detail, setDetail] = useState<ChartFocus>();
  const [unavailable, setUnavailable] = useState<ChartFocus>();
  const active = focus !== unavailable ? focus : undefined;
  useEffect(() => {
    if (!focus) {
      setDetail(undefined);
      setUnavailable(undefined);
    }
  }, [focus]);
  const [binding, setBinding] = useState<{ key: string; model: DrawingSession }>();
  useEffect(() => {
    const model = drawingSessions.get(key) ?? new DrawingSession();
    drawingSessions.set(key, model);
    setBinding({ key, model });
  }, [drawingSessions, key]);
  const model = binding?.key === key ? binding.model : undefined;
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
    if (!model) return;
    adapter?.load({
      session: model,
      priceSource: page.priceSource,
      symbol: page.instrument.symbol,
      timeframe,
      hasVolume: !page.instrument.isIndex,
      bars: page.bars,
      hasMore: page.hasMore,
      loadOlder: (before) => loadOlderRef.current(before),
    });
  }, [adapter, page, timeframe, model]);

  useEffect(() => {
    if (adapter && model) return adapter.bindDrawings(model, touch);
  }, [adapter, model, touch, page]);

  useEffect(() => {
    adapter?.setIndicators(
      active?.swap ? indicators.filter((i) => i.uid !== active.swap) : indicators,
    );
  }, [adapter, indicators, page, active]);
  useEffect(() => {
    if (!adapter || !active) return;
    return adapter.focusDivergence(
      active,
      () => setDetail(active),
      () => setUnavailable(active),
    );
  }, [adapter, page, active]);

  useEffect(() => {
    if (adapter && latestBar) adapter.upsertBar(latestBar);
  }, [adapter, latestBar]);

  useEffect(() => {
    adapter?.setMarkers(livePrice, showLimits, layers);
  }, [adapter, livePrice, showLimits, layers, page]);

  return (
    <div className={className + " flex min-h-0 " + (touch ? "flex-col-reverse" : "")} dir="ltr">
      {adapter && model && <DrawingTools key={key} model={model} touch={touch} />}
      <div ref={container} className="min-w-0 min-h-0 flex-1" data-testid="sapio-chart" />
      {focus && (
        <div
          dir="rtl"
          className="absolute bottom-10 right-2 z-20 flex max-w-[85%] items-center gap-2 rounded-lg border border-hairline bg-background p-1 text-xs shadow"
        >
          {unavailable === focus && <span role="alert">تاریخچهٔ سازگار در دسترس نیست.</span>}
          <button
            type="button"
            className="min-h-9 px-2 text-primary"
            onClick={() => setDetail(focus)}
          >
            جزئیات{" "}
            <b dir="ltr">
              {"triangle" in focus
                ? triangleNames[focus.triangle.kind]
                : "pattern" in focus
                  ? kinds[focus.pattern.kind]
                  : focus.event.indicator + " " + focus.event.kind}
            </b>
          </button>
          <button type="button" className="min-h-9 px-2" onClick={onExitFocus}>
            بازگشت به نمودار
          </button>
          {detail === focus &&
            ("triangle" in focus ? (
              <TriangleDetails item={focus.triangle} close={() => setDetail(undefined)} />
            ) : "pattern" in focus ? (
              <PatternDetails pattern={focus.pattern} onClose={() => setDetail(undefined)} />
            ) : (
              <Focus
                event={focus.event}
                result={focus.result}
                onClose={() => setDetail(undefined)}
              />
            ))}
        </div>
      )}
      {failed && (
        <p dir="rtl" className="p-4 text-sm text-muted-foreground">
          نمودار بارگذاری نشد. صفحه را دوباره باز کنید.
        </p>
      )}
    </div>
  );
}
