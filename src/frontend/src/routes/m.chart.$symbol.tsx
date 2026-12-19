import { PriceNotice, PriceSelector } from "@/components/chart/price-source";
import { useDivergenceFocus } from "@/components/chart/use-divergence-focus";
import { TrianglePanel } from "@/components/chart/triangle-panel";
import { PatternPanel } from "@/components/chart/pattern-panel";
import { DivergencePanel } from "@/components/chart/divergence-panel";
import { LayoutPanel } from "@/components/chart/layout-panel";
import { documentKey } from "@/lib/chart/drawings";
import { StructurePanel, useStructure } from "@/components/chart/structure-panel";
import { createFileRoute, useNavigate, useRouter } from "@tanstack/react-router";
import { useCallback, useEffect, useState } from "react";
import { ChartCanvas } from "@/components/chart/chart-canvas";
import { ChartSegment } from "@/components/chart/chart-segment";
import { IndicatorPanel } from "@/components/chart/indicator-panel";
import { PriceSummary } from "@/components/chart/price-summary";
import { useChartPage } from "@/components/chart/use-chart-page";
import { BottomSheet } from "@/components/mobile/bottom-sheet";
import {
  BackIcon,
  ChartIndicatorsIcon,
  ExitFullScreenIcon,
  FullScreenIcon,
} from "@/components/mobile/icons";
import { Skeleton } from "@/components/ui/skeleton";
import { BASES, NOT_FOUND_TEXT, TIMEFRAMES, validateChartSearch } from "@/lib/chart/chart-search";
import { MAX_PANES } from "@/lib/chart/indicators/catalog";

/**
 * Feature 215 C1: «نمودار ساپیو» on the phone, the PWA and the Telegram/Bale Mini Apps. The chart fills the screen;
 * indicators live in a bottom sheet. The sheet adds a history entry, so the system or Mini App back button closes it
 * before it leaves the page.
 */
export const Route = createFileRoute("/m/chart/$symbol")({
  validateSearch: validateChartSearch,
  head: ({ params }) => ({ meta: [{ title: `نمودار ${params.symbol} — ساپیو` }] }),
  component: MobileChart,
});

const BAR_BUTTON =
  "flex min-h-11 flex-1 flex-col items-center justify-center gap-0.5 text-[11px] text-muted-foreground active:bg-muted/60";

function MobileChart() {
  const { symbol } = Route.useParams();
  const search = Route.useSearch();
  const navigate = useNavigate({ from: Route.fullPath });
  const router = useRouter();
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
  const [sheetOpen, setSheetOpen] = useState(false);
  const [fullScreen, setFullScreen] = useState(false);
  const page = series.state.status === "ready" ? series.state.page : null;
  const structure = useStructure(page);
  const viewer = useDivergenceFocus(page, indicators, MAX_PANES.phone);

  const openSheet = useCallback(() => {
    window.history.pushState({ ...window.history.state, chartSheet: true }, "");
    setSheetOpen(true);
  }, []);
  const closeSheet = useCallback(() => {
    if (window.history.state?.chartSheet) window.history.back();
    else setSheetOpen(false);
  }, []);
  useEffect(() => {
    const onPop = () => {
      if (!window.history.state?.chartSheet) setSheetOpen(false);
    };
    window.addEventListener("popstate", onPop);
    return () => window.removeEventListener("popstate", onPop);
  }, []);

  return (
    <div dir="rtl" className="flex h-screen h-dvh flex-col bg-background text-foreground">
      {!fullScreen && (
        <header className="shrink-0 border-b border-hairline pt-[env(safe-area-inset-top)]">
          <div className="flex h-12 items-center gap-1 px-1.5">
            <button
              type="button"
              aria-label="بازگشت"
              className="grid size-11 place-items-center"
              onClick={() => {
                if (router.history.canGoBack()) router.history.back();
                else void router.navigate({ to: "/m/watchlist", replace: true });
              }}
            >
              <BackIcon weight="bold" className="size-5" aria-hidden="true" />
            </button>
            <h1 className="min-w-0 truncate font-bold">{page?.instrument.symbol ?? symbol}</h1>
            <div className="flex-1" />
            {page && (
              <PriceSummary
                page={page}
                livePrice={series.latest?.livePrice ?? null}
                changePercent={series.latest?.changePercent ?? null}
                className="px-2"
              />
            )}
          </div>
          <div className="flex items-center gap-2 overflow-x-auto px-2 pb-2 scrollbar-none">
            <ChartSegment
              label="بازهٔ زمانی"
              value={timeframe}
              options={TIMEFRAMES}
              onChange={(tf) =>
                void navigate({
                  search: { ...search, tf },
                  replace: true,
                })
              }
            />
            <ChartSegment
              label="تعدیل قیمت"
              value={basis}
              options={BASES}
              onChange={(value) =>
                void navigate({
                  search: { ...search, basis: value },
                  replace: true,
                })
              }
            />
            <PriceSelector value={priceSource} onChange={setPriceSource} />
          </div>
        </header>
      )}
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

      <main className="relative min-h-0 flex-1">
        {series.state.status === "loading" && <Skeleton className="absolute inset-3" />}
        {series.state.status === "error" && (
          <div className="grid h-full place-items-center p-6 text-center">
            <div className="space-y-3">
              <p className="text-muted-foreground">دریافت دادهٔ نمودار ناموفق بود.</p>
              <button
                type="button"
                className="min-h-11 rounded-lg border border-hairline px-4"
                onClick={series.reload}
              >
                تلاش دوباره
              </button>
            </div>
          </div>
        )}
        {series.state.status === "notFound" && (
          <p className="grid h-full place-items-center p-6 text-center text-muted-foreground">
            {NOT_FOUND_TEXT[series.state.reason]}
          </p>
        )}
        {page && (
          <ChartCanvas
            focus={viewer.focus}
            onExitFocus={viewer.close}
            drawingSessions={drawingSessions}
            touch={true}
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
      <nav
        aria-label="ابزارهای نمودار"
        className="flex shrink-0 border-t border-hairline pb-[env(safe-area-inset-bottom)]"
      >
        <button type="button" className={BAR_BUTTON} onClick={openSheet}>
          <ChartIndicatorsIcon className="size-5" aria-hidden="true" />
          اندیکاتورها
        </button>
        <button
          type="button"
          className={BAR_BUTTON}
          aria-pressed={fullScreen}
          onClick={() => setFullScreen((value) => !value)}
        >
          {fullScreen ? (
            <ExitFullScreenIcon className="size-5" aria-hidden="true" />
          ) : (
            <FullScreenIcon className="size-5" aria-hidden="true" />
          )}
          {fullScreen ? "خروج از تمام‌صفحه" : "تمام‌صفحه"}
        </button>
      </nav>
      <BottomSheet
        open={sheetOpen}
        onOpenChange={(open) => (open ? openSheet() : closeSheet())}
        title="اندیکاتورها"
        fullHeight
      >
        <StructurePanel model={structure} />
        {page && (
          <PatternPanel
            key={[page.instrument.symbol, page.version, page.timeframe, page.basis].join("/")}
            page={page}
            viewer={viewer}
            onShow={closeSheet}
          />
        )}
        {page && (
          <TrianglePanel
            key={[page.instrument.symbol, page.version, page.timeframe, page.basis].join("/")}
            page={page}
            viewer={viewer}
            onShow={closeSheet}
          />
        )}
        {page && (
          <DivergencePanel
            viewer={viewer}
            onShow={closeSheet}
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
          maxPanes={MAX_PANES.phone}
        />
      </BottomSheet>
    </div>
  );
}
