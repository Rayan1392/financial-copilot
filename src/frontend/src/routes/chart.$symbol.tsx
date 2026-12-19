import { PriceNotice, PriceSelector } from "@/components/chart/price-source";
import { useDivergenceFocus } from "@/components/chart/use-divergence-focus";
import { TrianglePanel } from "@/components/chart/triangle-panel";
import { PatternPanel } from "@/components/chart/pattern-panel";
import { DivergencePanel } from "@/components/chart/divergence-panel";
import { LayoutPanel } from "@/components/chart/layout-panel";
import { documentKey } from "@/lib/chart/drawings";
import { StructurePanel, useStructure } from "@/components/chart/structure-panel";
import { createFileRoute, Link, redirect, useNavigate } from "@tanstack/react-router";
import { useEffect, useState, type FormEvent } from "react";
import { ArrowRight, Maximize2, Minimize2, PanelLeftClose, PanelLeftOpen } from "lucide-react";
import { isAuthenticated } from "@/integrations/financial-copilot/auth";
import { clientMobileRedirectTarget } from "@/lib/experience/client";
import { ChartCanvas } from "@/components/chart/chart-canvas";
import { ChartSegment } from "@/components/chart/chart-segment";
import { IndicatorPanel } from "@/components/chart/indicator-panel";
import { PriceSummary } from "@/components/chart/price-summary";
import { useChartPage } from "@/components/chart/use-chart-page";
import { Skeleton } from "@/components/ui/skeleton";
import { BASES, NOT_FOUND_TEXT, TIMEFRAMES, validateChartSearch } from "@/lib/chart/chart-search";
import { MAX_PANES } from "@/lib/chart/indicators/catalog";

/** Feature 215 C1: «نمودار ساپیو» on the web (signed-in users; the API decides who sees it). */
export const Route = createFileRoute("/chart/$symbol")({
  beforeLoad: async ({ location }) => {
    if (typeof window === "undefined") return;
    if (!(await isAuthenticated()))
      throw redirect({ to: "/auth", search: { redirect: location.href } });
    const mobileTarget = clientMobileRedirectTarget(location.href);
    if (mobileTarget) throw redirect({ href: mobileTarget, replace: true });
  },
  validateSearch: validateChartSearch,
  head: ({ params }) => ({
    meta: [{ title: `نمودار ${params.symbol} — ساپیو` }, { name: "robots", content: "noindex" }],
  }),
  component: ChartPage,
});

const ICON_BUTTON =
  "grid size-9 place-items-center rounded-md text-muted-foreground hover:bg-muted hover:text-foreground";

function ChartPage() {
  const { symbol } = Route.useParams();
  const search = Route.useSearch();
  const navigate = useNavigate({ from: Route.fullPath });
  const timeframe = search.tf ?? "D";
  const basis = search.basis ?? "adjusted";
  const {
    priceSource,
    setPriceSource,
    drawingSessions,
    series,
    indicators,
    setIndicatorsState,
    setIndicators,
    showLimits,
    setShowLimits,
  } = useChartPage(symbol, timeframe, basis);
  const [panelOpen, setPanelOpen] = useState(true);
  const [fullScreen, setFullScreen] = useState(false);
  const [query, setQuery] = useState(symbol);
  useEffect(() => setQuery(symbol), [symbol]);

  useEffect(() => {
    const onChange = () => setFullScreen(Boolean(document.fullscreenElement));
    document.addEventListener("fullscreenchange", onChange);
    return () => document.removeEventListener("fullscreenchange", onChange);
  }, []);

  const go = (event: FormEvent) => {
    event.preventDefault();
    const next = query.trim();
    if (next && next !== symbol)
      void navigate({ to: "/chart/$symbol", params: { symbol: next }, search });
  };
  const page = series.state.status === "ready" ? series.state.page : null;
  const structure = useStructure(page);
  const viewer = useDivergenceFocus(page, indicators, MAX_PANES.desktop);

  return (
    <div dir="rtl" className="flex h-screen flex-col bg-background text-foreground">
      <header className="flex h-14 shrink-0 items-center gap-2 overflow-x-auto border-b border-hairline px-3">
        <Link to="/chat" aria-label="بازگشت به ساپیو" className={ICON_BUTTON}>
          <ArrowRight className="size-5" />
        </Link>
        <form onSubmit={go} className="flex items-center">
          <input
            value={query}
            onChange={(event) => setQuery(event.target.value)}
            aria-label="نماد"
            className="h-9 w-28 rounded-md border border-hairline bg-background px-2 font-bold outline-none focus-visible:ring-2 focus-visible:ring-primary/40"
          />
        </form>
        {page && (
          <span className="hidden max-w-56 truncate text-sm text-muted-foreground lg:inline">
            {page.instrument.name}
          </span>
        )}
        <ChartSegment
          label="بازهٔ زمانی"
          value={timeframe}
          options={TIMEFRAMES}
          onChange={(tf) => void navigate({ search: { ...search, tf } })}
        />
        <ChartSegment
          label="تعدیل قیمت"
          value={basis}
          options={BASES}
          onChange={(value) =>
            void navigate({
              search: { ...search, basis: value },
            })
          }
        />
        <PriceSelector value={priceSource} onChange={setPriceSource} />
        <div className="flex-1" />
        {page && (
          <PriceSummary
            page={page}
            livePrice={series.latest?.livePrice ?? null}
            changePercent={series.latest?.changePercent ?? null}
          />
        )}
        <button
          type="button"
          className={ICON_BUTTON}
          aria-label={panelOpen ? "بستن پنل اندیکاتورها" : "باز کردن پنل اندیکاتورها"}
          aria-pressed={panelOpen}
          onClick={() => setPanelOpen((open) => !open)}
        >
          {panelOpen ? <PanelLeftClose className="size-5" /> : <PanelLeftOpen className="size-5" />}
        </button>
        <button
          type="button"
          className={ICON_BUTTON}
          aria-label={fullScreen ? "خروج از تمام‌صفحه" : "تمام‌صفحه"}
          onClick={() => {
            if (document.fullscreenElement) void document.exitFullscreen();
            else void document.documentElement.requestFullscreen?.();
          }}
        >
          {fullScreen ? <Minimize2 className="size-5" /> : <Maximize2 className="size-5" />}
        </button>
      </header>
      <PriceNotice page={page} olderDates={series.olderFallbackDates} />
      {series.layoutPage && (
        <LayoutPanel
          key={documentKey(series.layoutPage)}
          context={documentKey(series.layoutPage)}
          sessions={drawingSessions}
          indicators={indicators}
          hiddenLayers={structure.hidden}
          setLayers={structure.setHidden}
          apply={setIndicatorsState}
          jump={(symbol, key) => {
            const [, tf, mode] = key.split("/");
            void navigate({
              params: { symbol },
              search: {
                tf: tf === "Monthly" ? "M" : tf === "Weekly" ? "W" : "D",
                basis: mode === "Raw" ? "raw" : "adjusted",
              },
            });
          }}
          resume={
            search.tf || search.basis
              ? undefined
              : (last) => {
                  const [, tf, mode] = last.split("/");
                  void navigate({
                    replace: true,
                    search: {
                      tf: tf === "Monthly" ? "M" : tf === "Weekly" ? "W" : "D",
                      basis: mode === "Raw" ? "raw" : "adjusted",
                    },
                  });
                }
          }
        />
      )}

      <div className="flex min-h-0 flex-1">
        {panelOpen && (
          <aside
            aria-label="اندیکاتورها"
            className="flex w-72 shrink-0 flex-col border-e border-hairline"
          >
            <h2 className="border-b border-hairline px-3 py-2.5 text-sm font-bold text-primary">
              اندیکاتورها
            </h2>
            <StructurePanel model={structure} />
            {page && (
              <PatternPanel
                key={[page.instrument.symbol, page.version, page.timeframe, page.basis].join("/")}
                page={page}
                viewer={viewer}
              />
            )}
            {page && (
              <TrianglePanel
                key={[page.instrument.symbol, page.version, page.timeframe, page.basis].join("/")}
                page={page}
                viewer={viewer}
              />
            )}
            {page && (
              <DivergencePanel
                viewer={viewer}
                key={[
                  page.instrument.insCodeKey ?? page.instrument.symbol,
                  page.version,
                  page.timeframe,
                  page.basis,
                ].join("/")}
                page={page}
              />
            )}
            <IndicatorPanel
              showLimits={showLimits}
              setShowLimits={setShowLimits}
              className="min-h-0 flex-1"
              indicators={indicators}
              onChange={setIndicators}
              hasVolume={!page?.instrument.isIndex}
              maxPanes={MAX_PANES.desktop}
            />
          </aside>
        )}
        <main className="relative min-w-0 flex-1">
          {series.state.status === "loading" && <Skeleton className="absolute inset-4" />}
          {series.state.status === "error" && (
            <div className="grid h-full place-items-center text-center">
              <div className="space-y-3">
                <p className="text-muted-foreground">دریافت دادهٔ نمودار ناموفق بود.</p>
                <button
                  type="button"
                  className="rounded-md border border-hairline px-3 py-1.5 text-sm"
                  onClick={series.reload}
                >
                  تلاش دوباره
                </button>
              </div>
            </div>
          )}
          {series.state.status === "notFound" && (
            <p className="grid h-full place-items-center text-muted-foreground">
              {NOT_FOUND_TEXT[series.state.reason]}
            </p>
          )}
          {page && (
            <ChartCanvas
              focus={viewer.focus}
              onExitFocus={viewer.close}
              drawingSessions={drawingSessions}
              touch={false}
              layers={structure.layers}
              showLimits={showLimits}
              className="absolute inset-0"
              page={page}
              timeframe={timeframe}
              loadOlder={series.loadOlder}
              indicators={indicators}
              latestBar={series.latest?.bar ?? null}
              livePrice={series.latest?.livePrice ?? null}
            />
          )}
        </main>
      </div>
    </div>
  );
}
