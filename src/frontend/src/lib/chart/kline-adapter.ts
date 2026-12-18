import { drawStructure } from "./structure";
import type { StructureLayer } from "@/lib/chart/structure";
/**
 * Feature 215 C1: `ChartAdapter` implemented with KLineChart 10 (Apache-2.0). Loaded only through `createChartAdapter`.
 *
 * Indicators are registered as KLineChart custom indicators whose `calc` runs Sapio's own TypeScript indicators
 * (`indicators/`), so the values on the chart are the golden-checked ones, not the library's built-ins.
 */
import {
  init,
  dispose,
  registerIndicator,
  registerLocale,
  type Chart,
  type DeepPartial,
  type KLineData,
  type Styles,
} from "klinecharts";
import { toPersianDigits, toPersianNumerals } from "@/lib/format/persian";
import type { ActiveIndicator, ChartAdapter, ChartSeriesSource } from "./adapter";
import {
  INDICATORS,
  indicatorSpec,
  normalizeParams,
  type IndicatorSpec,
} from "./indicators/catalog";
import type { IndicatorInput } from "./indicators/indicators";
import type { ChartTheme } from "./theme";
import type { ChartBar, ChartTimeframe } from "./types";

const CANDLE_PANE = "candle_pane";
// KLineChart recursively merges arrays in extendData. Replace the accessor atomically
// so a shorter or empty selection cannot retain old layers or their touch points.
interface MarkerState {
  livePrice: number | null;
  showLimits: boolean;
  getLayers: () => StructureLayer[];
}

const MARKS = "sapio_marks";

/** The theme the registered figure callbacks read (registration is global; one theme per page). */
let current: ChartTheme | null = null;
let registered = false;

interface SapioBar extends KLineData {
  date: string;
  shamsiDate: string;
  flags: string[];
}

const timestampOf = (date: string) => Date.parse(`${date}T00:00:00Z`);

function toKLine(bar: ChartBar): SapioBar {
  return {
    timestamp: timestampOf(bar.date),
    open: bar.open,
    high: bar.high,
    low: bar.low,
    close: bar.close,
    volume: bar.volume ?? undefined,
    date: bar.date,
    shamsiDate: bar.shamsiDate,
    flags: bar.flags,
  };
}

function inputOf(dataList: KLineData[]): IndicatorInput {
  const bars = dataList as SapioBar[];
  const hasVolume = bars.length > 0 && bars.every((bar) => typeof bar.volume === "number");
  return {
    dates: bars.map((bar) => bar.date),
    shamsiDates: bars.map((bar) => bar.shamsiDate),
    open: bars.map((bar) => bar.open),
    high: bars.map((bar) => bar.high),
    low: bars.map((bar) => bar.low),
    close: bars.map((bar) => bar.close),
    volume: hasVolume ? bars.map((bar) => bar.volume as number) : null,
  };
}

const formatNumber = (value: number, digits = 0) =>
  toPersianNumerals(
    value.toLocaleString("en-US", { maximumFractionDigits: digits, minimumFractionDigits: 0 }),
  );

const PERSIAN_ZERO = "۰".charCodeAt(0);

/** Reads back a number the library already formatted with Persian digits and separators. */
function parseLocalized(value: string | number): number {
  if (typeof value === "number") return value;
  const latin = value
    .replace(/[۰-۹]/g, (digit) => String(digit.charCodeAt(0) - PERSIAN_ZERO))
    .replace(/٫/g, ".")
    .replace(/[^0-9.-]/g, "");
  return Number(latin);
}

interface Extend {
  spec: IndicatorSpec;
  params: Record<string, number>;
  /** Line colours of this instance (a second SMA gets the next palette colour). */
  colors: Record<string, string>;
}

/** Colours for repeated moving averages, after the catalog's default. */
const INSTANCE_PALETTE = [
  "#1e88e5",
  "#fb8c00",
  "#8e24aa",
  "#00897b",
  "#e53935",
  "#6d4c41",
  "#3949ab",
  "#c0ca33",
];

function registerOnce() {
  if (registered) return;
  registered = true;
  registerLocale("fa", {
    time: "زمان: ",
    open: "باز: ",
    high: "بیشینه: ",
    low: "کمینه: ",
    close: "پایانی: ",
    volume: "حجم: ",
    change: "تغییر: ",
    turnover: "ارزش: ",
    second: "ثانیه",
    minute: "دقیقه",
    hour: "ساعت",
    day: "روز",
    week: "هفته",
    month: "ماه",
    year: "سال",
  });

  for (const spec of INDICATORS) {
    registerIndicator<Record<string, number | boolean | undefined>, number, Extend>({
      name: `sapio_${spec.id}`,
      shortName: spec.nameFa,
      series: spec.id === "volume" ? "volume" : spec.placement === "overlay" ? "price" : "normal",
      precision: spec.placement === "overlay" || spec.id === "volume" || spec.id === "obv" ? 0 : 2,
      shouldFormatBigNumber: spec.id === "volume" || spec.id === "obv",
      figures: spec.lines
        .filter((line) => !line.hidden)
        .map((line) => ({
          key: line.key,
          title: spec.lines.length === 1 ? "" : `${line.labelFa}: `,
          type: line.style === "histogram" ? "bar" : "line",
          baseValue:
            line.style === "histogram" && spec.id !== "volume" && spec.id !== "rvol"
              ? 0
              : undefined,
          styles: ({ data, indicator }) => {
            if (line.style === "histogram") {
              const value = data.current?.[line.key];
              const up =
                spec.id === "volume"
                  ? data.current?._up === true
                  : typeof value === "number" && value >= 0;
              const theme = current;
              const color = theme ? (up ? theme.up : theme.down) : line.color;
              return { color, style: "fill", borderColor: color };
            }
            const colors = (indicator.extendData as Extend | undefined)?.colors;
            return {
              color: colors?.[line.key] ?? line.color,
              style: line.style === "dashed" ? "dashed" : "solid",
              size: 1,
            };
          },
        })),
      calc: (dataList, indicator) => {
        const extend = indicator.extendData;
        const input = inputOf(dataList);
        if (spec.needsVolume && !input.volume) return dataList.map(() => ({}));
        const lines = spec.compute(input, extend.params);
        const keys = Object.keys(lines);
        return dataList.map((bar, i) => {
          const row: Record<string, number | boolean | undefined> = {};
          for (const key of keys) {
            const value = lines[key][i];
            if (value !== null && Number.isFinite(value)) row[key] = value;
          }
          if (spec.id === "volume") row._up = bar.close >= bar.open;
          return row;
        });
      },
      draw: ({ ctx, chart, indicator, bounding, xAxis, yAxis }) => {
        // Guide levels (RSI 30/50/70 …) and the Ichimoku cloud; returning false keeps the library's own lines.
        const theme = current;
        if (!theme) return false;
        if (spec.id === "ichimoku") {
          fillCloud(ctx, chart, indicator.result as CloudRow[], xAxis, yAxis, theme);
          return false;
        }
        if (!spec.levels) return false;
        ctx.save();
        ctx.strokeStyle = theme.muted;
        ctx.globalAlpha = 0.45;
        ctx.setLineDash([4, 4]);
        ctx.lineWidth = 1;
        for (const level of spec.levels) {
          const y = Math.round(yAxis.convertToPixel(level)) + 0.5;
          if (y < 0 || y > bounding.height) continue;
          ctx.beginPath();
          ctx.moveTo(0, y);
          ctx.lineTo(bounding.width, y);
          ctx.stroke();
        }
        ctx.restore();
        return false;
      },
    });
  }

  // Markers on the price pane: halts (a gap marker before the first bar after a halt), closes at the band limit, and
  // the live price line. Drawn by hand; the indicator has no figures of its own.
  registerIndicator<unknown, number, MarkerState>({
    name: MARKS,
    shortName: "",
    series: "price",
    figures: [],
    calc: (dataList) => dataList.map(() => ({})),
    createTooltipDataSource: () => ({ name: "", calcParamsText: "", features: [], legends: [] }),
    draw: ({ ctx, chart, indicator, bounding, xAxis, yAxis }) => {
      const theme = current;
      if (!theme) return true;
      const data = chart.getDataList() as SapioBar[];
      const { from, to } = chart.getVisibleRange();
      ctx.save();
      drawStructure(
        ctx,
        data,
        indicator.extendData?.getLayers() ?? [],
        (i) => xAxis.convertToPixel(i),
        (price) => yAxis.convertToPixel(price),
        theme,
      );
      ctx.font = `11px ${theme.fontFamily}`;
      ctx.textAlign = "center";
      ctx.textBaseline = "middle";
      ctx.direction = "rtl";
      for (let i = Math.max(from, 1); i < Math.min(to, data.length); i++) {
        const bar = data[i];
        const x = xAxis.convertToPixel(i);
        if (bar.flags.includes("PostHalt")) {
          const previous = xAxis.convertToPixel(i - 1);
          const gx = Math.round((x + previous) / 2) + 0.5;
          ctx.strokeStyle = theme.muted;
          ctx.globalAlpha = 0.7;
          ctx.setLineDash([3, 3]);
          ctx.beginPath();
          ctx.moveTo(gx, 0);
          ctx.lineTo(gx, bounding.height);
          ctx.stroke();
          ctx.setLineDash([]);
          ctx.fillStyle = theme.muted;
          ctx.fillText("توقف", gx, 14);
          ctx.globalAlpha = 1;
        }
        if (indicator.extendData?.showLimits !== false && bar.flags.includes("LimitClose")) {
          const up = bar.close >= data[i - 1].close;
          const y = yAxis.convertToPixel(up ? bar.high : bar.low) + (up ? -6 : 6);
          ctx.fillStyle = up ? theme.up : theme.down;
          ctx.beginPath();
          ctx.moveTo(x, y + (up ? -4 : 4));
          ctx.lineTo(x - 3.5, y + (up ? 2 : -2));
          ctx.lineTo(x + 3.5, y + (up ? 2 : -2));
          ctx.closePath();
          ctx.fill();
        }
      }
      const live = indicator.extendData?.livePrice;
      if (typeof live === "number") {
        const y = Math.round(yAxis.convertToPixel(live)) + 0.5;
        if (y >= 0 && y <= bounding.height) {
          ctx.strokeStyle = theme.accent;
          ctx.setLineDash([2, 3]);
          ctx.beginPath();
          ctx.moveTo(0, y);
          ctx.lineTo(bounding.width, y);
          ctx.stroke();
          ctx.setLineDash([]);
          ctx.textAlign = "left";
          ctx.direction = "ltr";
          const label = `${formatNumber(live)} آخرین`;
          const width = ctx.measureText(label).width + 8;
          ctx.fillStyle = theme.accent;
          ctx.fillRect(4, y - 9, width, 18);
          ctx.fillStyle = theme.background;
          ctx.fillText(label, 8, y);
        }
      }
      ctx.restore();
      return true;
    },
  });
}

type CloudRow = { spanAShifted?: number; spanBShifted?: number };
type Axis = { convertToPixel: (value: number) => number };

/** Fills the Ichimoku cloud between the displaced spans: green where span A is above span B, red below. */
function fillCloud(
  ctx: CanvasRenderingContext2D,
  chart: Chart,
  rows: CloudRow[],
  xAxis: Axis,
  yAxis: Axis,
  theme: ChartTheme,
) {
  const { from, to } = chart.getVisibleRange();
  ctx.save();
  ctx.globalAlpha = 0.12;
  for (let i = Math.max(from, 1); i < Math.min(to, rows.length); i++) {
    const a0 = rows[i - 1]?.spanAShifted;
    const b0 = rows[i - 1]?.spanBShifted;
    const a1 = rows[i]?.spanAShifted;
    const b1 = rows[i]?.spanBShifted;
    if (a0 === undefined || b0 === undefined || a1 === undefined || b1 === undefined) continue;
    const x0 = xAxis.convertToPixel(i - 1);
    const x1 = xAxis.convertToPixel(i);
    ctx.fillStyle = a1 >= b1 ? theme.up : theme.down;
    ctx.beginPath();
    ctx.moveTo(x0, yAxis.convertToPixel(a0));
    ctx.lineTo(x1, yAxis.convertToPixel(a1));
    ctx.lineTo(x1, yAxis.convertToPixel(b1));
    ctx.lineTo(x0, yAxis.convertToPixel(b0));
    ctx.closePath();
    ctx.fill();
  }
  ctx.restore();
}

function styles(theme: ChartTheme): DeepPartial<Styles> {
  const text = { color: theme.muted, family: theme.fontFamily, size: 11 };
  const tooltipText = { color: theme.text, family: theme.fontFamily, size: 11 };
  return {
    grid: { horizontal: { color: theme.grid }, vertical: { color: theme.grid } },
    candle: {
      type: "candle_solid",
      bar: {
        compareRule: "current_open",
        upColor: theme.up,
        downColor: theme.down,
        noChangeColor: theme.muted,
        upBorderColor: theme.up,
        downBorderColor: theme.down,
        noChangeBorderColor: theme.muted,
        upWickColor: theme.up,
        downWickColor: theme.down,
        noChangeWickColor: theme.muted,
      },
      priceMark: {
        high: { color: theme.muted, textFamily: theme.fontFamily },
        low: { color: theme.muted, textFamily: theme.fontFamily },
        last: {
          upColor: theme.up,
          downColor: theme.down,
          noChangeColor: theme.muted,
          text: { family: theme.fontFamily },
        },
      },
      tooltip: { showRule: "follow_cross", title: { show: false }, legend: tooltipText },
    },
    indicator: {
      tooltip: { title: { ...tooltipText, showParams: true }, legend: tooltipText },
      lastValueMark: { show: false },
    },
    xAxis: { axisLine: { color: theme.border }, tickLine: { color: theme.border }, tickText: text },
    yAxis: { axisLine: { color: theme.border }, tickLine: { color: theme.border }, tickText: text },
    separator: { color: theme.border, activeBackgroundColor: theme.grid },
    crosshair: {
      horizontal: {
        line: { color: theme.muted },
        text: {
          backgroundColor: theme.text,
          color: theme.background,
          family: theme.fontFamily,
          borderColor: theme.text,
        },
      },
      vertical: {
        line: { color: theme.muted },
        text: {
          backgroundColor: theme.text,
          color: theme.background,
          family: theme.fontFamily,
          borderColor: theme.text,
        },
      },
    },
  };
}

function dateLabel(bar: SapioBar | undefined, timeframe: ChartTimeframe, type: string): string {
  if (!bar) return "";
  const [year, month, day] = bar.shamsiDate.split("/");
  if (type !== "xAxis")
    return toPersianDigits(timeframe === "M" ? `${year}/${month}` : bar.shamsiDate);
  return toPersianDigits(
    timeframe === "M" ? `${year}/${month}` : `${year.slice(2)}/${month}/${day}`,
  );
}

export function createKLineAdapter(container: HTMLElement, theme: ChartTheme): ChartAdapter {
  registerOnce();
  current = theme;
  const chart = init(container, {
    locale: "fa",
    timezone: "UTC",
    styles: styles(theme),
    // The library also passes strings it has already formatted (big numbers such as «۸۲٫۷M»); those only get Persian digits.
    thousandsSeparator: {
      sign: "٬",
      format: (value) =>
        typeof value === "number" || /^-?\d+(\.\d+)?$/.test(value)
          ? formatNumber(Number(value), 4)
          : toPersianNumerals(String(value)),
    },
    decimalFold: { threshold: 100 },
  }) as Chart;
  if (!chart) throw new Error("chart init failed");

  let byTimestamp = new Map<number, SapioBar>();
  let timeframe: ChartTimeframe = "D";
  let source: ChartSeriesSource | null = null;
  const applied = new Map<string, { key: string; indicatorId: string }>();
  let marksId: string | null = null;
  let markers: MarkerState = {
    livePrice: null,
    showLimits: true,
    getLayers: () => [],
  };
  /** KLineChart's subscribe callback: replaces the newest bar when the timestamp matches, appends a newer one. */
  let pushBar: ((bar: KLineData) => void) | null = null;

  chart.setFormatter({
    formatDate: ({ timestamp, type }) => dateLabel(byTimestamp.get(timestamp), timeframe, type),
    formatBigNumber: (value) => {
      const n = parseLocalized(value);
      const abs = Math.abs(n);
      if (abs >= 1e9) return `${formatNumber(n / 1e9, 2)}B`;
      if (abs >= 1e6) return `${formatNumber(n / 1e6, 2)}M`;
      if (abs >= 1e3) return `${formatNumber(n / 1e3, 1)}K`;
      return formatNumber(n, 2);
    },
  });

  const remember = (bars: SapioBar[]) => bars.forEach((bar) => byTimestamp.set(bar.timestamp, bar));

  const ensureMarks = () => {
    if (marksId) chart.removeIndicator({ id: marksId });
    marksId = chart.createIndicator(
      { name: MARKS, paneId: CANDLE_PANE, extendData: markers },
      true,
    );
  };

  return {
    load(next) {
      source = next;
      timeframe = next.timeframe;
      byTimestamp = new Map();
      chart.setSymbol({ ticker: next.symbol, pricePrecision: 0, volumePrecision: 0 });
      chart.setPeriod(
        next.timeframe === "M"
          ? { span: 1, type: "month" }
          : next.timeframe === "W"
            ? { span: 1, type: "week" }
            : { span: 1, type: "day" },
      );
      chart.setDataLoader({
        getBars: async ({ type, callback }) => {
          const active = source;
          if (!active) return callback([], false);
          if (type === "init") {
            const bars = active.bars.map(toKLine);
            remember(bars);
            callback(bars, { forward: active.hasMore, backward: false });
            return;
          }
          if (type !== "forward") return callback([], false);
          const oldest = chart.getDataList()[0] as SapioBar | undefined;
          if (!oldest) return callback([], { forward: false });
          try {
            const page = await active.loadOlder(oldest.date);
            if (source !== active) return;
            const bars = page.bars.map(toKLine);
            remember(bars);
            callback(bars, { forward: page.hasMore });
          } catch {
            callback([], { forward: false });
          }
        },
        subscribeBar: ({ callback }) => {
          pushBar = callback;
        },
        unsubscribeBar: () => {
          pushBar = null;
        },
      });
      ensureMarks();
    },
    upsertBar(bar) {
      const kline = toKLine(bar);
      byTimestamp.set(kline.timestamp, kline);
      pushBar?.(kline);
    },
    setMarkers(livePrice, showLimits, layers) {
      markers = { livePrice, showLimits, getLayers: () => layers };
      if (marksId) chart.overrideIndicator({ id: marksId, name: MARKS, extendData: markers });
    },
    setIndicators(list: ActiveIndicator[]) {
      const wanted = new Map(list.map((item) => [item.uid, item]));
      for (const [uid, entry] of applied) {
        if (!wanted.has(uid)) {
          chart.removeIndicator({ id: entry.indicatorId });
          applied.delete(uid);
        }
      }
      const seen = new Map<string, number>();
      for (const item of list) {
        const spec = indicatorSpec(item.id);
        const params = normalizeParams(spec, item.params);
        const nth = seen.get(item.id) ?? 0;
        seen.set(item.id, nth + 1);
        const colors = Object.fromEntries(
          spec.lines.map((line) => [
            line.key,
            nth === 0
              ? line.color
              : INSTANCE_PALETTE[
                  (nth + INSTANCE_PALETTE.indexOf(line.color) + 1) % INSTANCE_PALETTE.length
                ],
          ]),
        );
        const key = JSON.stringify([item.id, params, item.visible, colors]);
        const existing = applied.get(item.uid);
        if (existing?.key === key) continue;
        const create = {
          id: `ind_${item.uid}`,
          name: `sapio_${item.id}`,
          calcParams: spec.params.map((param) => params[param.key]),
          extendData: { spec, params, colors },
          visible: item.visible,
        };
        if (existing) {
          chart.overrideIndicator(create);
          applied.set(item.uid, { key, indicatorId: existing.indicatorId });
          continue;
        }
        const indicatorId =
          spec.placement === "overlay"
            ? chart.createIndicator({ ...create, paneId: CANDLE_PANE }, true)
            : chart.createIndicator({ ...create, paneId: `pane_${item.uid}` }, false);
        if (indicatorId) applied.set(item.uid, { key, indicatorId });
      }
    },
    setTheme(next) {
      current = next;
      chart.setStyles(styles(next));
    },
    resize() {
      chart.resize();
    },
    destroy() {
      dispose(container);
      applied.clear();
      source = null;
    },
  };
}
