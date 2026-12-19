import {
  shoulderLabels,
  shoulderPath,
  trianglePoints,
  wedgeLevels,
  type Triangle,
} from "./triangles";
import { fibLabel, labelLayout, labelStyle, liveTag } from "./overlay-labels";
import {
  advancedTools,
  isAdvanced,
  daysBetween,
  priceMove,
  riskReward,
  extension,
  extensionLevels,
  snapPrice,
} from "./advanced-drawings";
import {
  tools,
  levels,
  retracement,
  validDrawing,
  type DrawingSession,
  type Drawing,
} from "./drawings";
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
  registerOverlay,
  type Overlay,
  type OverlayCreate,
  registerIndicator,
  type OverlayFigure,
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
  fallbackDates?: string[] | null;
  closeFallback?: boolean;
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
    fallbackDates: bar.fallbackDates,
    closeFallback: bar.closeFallback,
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
  registerOverlay({
    name: "sapioAnchor",
    totalStep: 2,
    createPointFigures({ coordinates }) {
      return coordinates.map((p) => ({
        type: "circle",
        attrs: { ...p, r: 5 },
        styles: { style: "fill", color: "#2785e8" },
        ignoreEvent: true,
      }));
    },
  });
  registerOverlay({
    name: "sapioRetracement",
    totalStep: 3,
    needDefaultPointFigure: true,
    createPointFigures({ coordinates, overlay, bounding }) {
      if (coordinates.length < 2) return [];
      const [a, b] = coordinates;
      const start = overlay.points[0]?.value,
        end = overlay.points[1]?.value;
      if (start == null || end == null) return [];
      const left = Math.max(0, Math.min(a.x, b.x));
      const label = labelLayout(bounding, current);
      const lines: OverlayFigure[] = [],
        captions: OverlayFigure[] = [];
      for (const percent of levels) {
        const y = retracement(a.y, b.y, percent);
        if (y < 0 || y > bounding.height) continue;
        lines.push({
          type: "line",
          attrs: {
            coordinates: [
              { x: left, y },
              { x: bounding.width, y },
            ],
          },
        });
        captions.push({
          ...label(left + 5, y, fibLabel(percent, retracement(start, end, percent))),
          ignoreEvent: true,
        });
      }
      return [...lines, ...captions];
    },
  });
  for (const tool of Object.keys(advancedTools) as (keyof typeof advancedTools)[]) {
    registerOverlay({
      name: "sapio_" + tool,
      totalStep: advancedTools[tool][1] + 1,
      needDefaultPointFigure: true,
      createPointFigures({ overlay, coordinates, bounding, chart, yAxis }) {
        const item = overlay.extendData as Drawing;
        const out: OverlayFigure[] = [];
        if (!item || coordinates.length < advancedTools[tool][1]) return out;
        const [a, b, c] = coordinates;
        const [e, s, t] = overlay.points.map((p) => p.value ?? NaN);
        const number = (n: number) => n.toLocaleString("fa-IR", { maximumFractionDigits: 2 });
        const signed = (n: number) => (n > 0 ? "+" : "") + number(n);
        const caption = labelLayout(bounding, current);
        const captions: OverlayFigure[] = [];
        function label(x: number, y: number, text: string) {
          captions.push(caption(x, y, text));
        }
        function line(x: number, y: number, end: number, last = y) {
          out.push({
            type: "line",
            attrs: {
              coordinates: [
                { x, y },
                { x: end, y: last },
              ],
            },
          });
        }
        function box(
          x: number,
          y: number,
          right: number,
          bottom: number,
          color: string,
          opacity: number,
        ) {
          out.push({
            type: "rect",
            attrs: { x, y, width: right - x, height: bottom - y },
            styles: {
              style: "stroke_fill",
              color:
                color +
                Math.round(opacity * 255)
                  .toString(16)
                  .padStart(2, "0"),
              borderColor: color,
              borderSize: item.width,
              borderStyle: item.dashed ? "dashed" : "solid",
            },
          });
        }
        if (tool === "note") {
          const lines = (item.text || "یادداشت")
            .split("\n")
            .flatMap((row) => row.match(/.{1,28}/gu) ?? [""]);
          lines.forEach((v, i) => label(a.x, a.y + i * 22, v));
          return captions;
        }
        const left = Math.min(a.x, b.x),
          right = Math.max(a.x, b.x);
        switch (tool) {
          case "rectangle":
            box(
              left,
              Math.min(a.y, b.y),
              right,
              Math.max(a.y, b.y),
              item.color,
              item.opacity ?? 0.18,
            );
            break;
          case "priceRange": {
            if (e <= 0) break;
            const move = priceMove(e, s);
            line(a.x, a.y, b.x);
            line(b.x, a.y, b.x, b.y);
            label(left, b.y, signed(move.delta) + "  (" + signed(move.percent) + "٪)");
            break;
          }
          case "dateRange": {
            const bars = chart.getDataList() as SapioBar[];
            const [i, j] = overlay.points.map((p) =>
              p.timestamp != null
                ? bars.findIndex((bar) => bar.timestamp === p.timestamp)
                : (p.dataIndex ?? -1),
            );
            line(left, a.y, right);
            line(b.x, a.y, b.x, b.y);
            label(
              left,
              a.y,
              bars[i] && bars[j]
                ? number(Math.abs(j - i)) +
                    " فاصلهٔ کندل · " +
                    number(daysBetween(bars[i].date, bars[j].date)) +
                    " روز"
                : "در انتظار داده",
            );
            break;
          }
          case "fibExtension":
            for (const r of extensionLevels) {
              const value = extension(e, s, r);
              if (value <= 0 || !yAxis) continue;
              const y = yAxis.convertToPixel(value);
              line(left, y, bounding.width);
              if (y >= 0 && y <= bounding.height) label(left, y, fibLabel(100 * r, value));
            }
            break;
          default: {
            if (e <= 0 || s === e || !c) break;
            const end = Math.max(right, c.x),
              m = riskReward(e, s, t);
            box(a.x, Math.min(a.y, b.y), end, Math.max(a.y, b.y), "#dc2626", 0.16);
            box(a.x, Math.min(a.y, c.y), end, Math.max(a.y, c.y), "#059669", 0.16);
            line(a.x, a.y, end);
            label(
              a.x,
              a.y,
              (tool === "longPosition" ? "خرید" : "فروش فرضی") +
                " · ورود " +
                number(e) +
                " · " +
                number(m.ratio) +
                ":۱",
            );
            label(
              a.x,
              b.y,
              "حد ضرر " + number(s) + " · " + number(m.risk) + " (" + number(m.riskPercent) + "٪)",
            );
            label(
              a.x,
              c.y,
              "هدف " + number(t) + " · " + number(m.reward) + " (" + number(m.rewardPercent) + "٪)",
            );
          }
        }
        return [...out, ...captions];
      },
    });
  }
  registerIndicator<{ value?: number }, number, Record<number, number>>({
    name: "sapioEvidence",
    shortName: "واگرایی",
    series: "normal",
    precision: 4,
    figures: [
      { key: "value", title: "", type: "line", styles: () => ({ color: "#548bea", size: 2 }) },
    ],
    calc: (bars, indicator) =>
      bars.map((bar) => ({ value: indicator.extendData?.[bar.timestamp] })),
  });
  registerOverlay({
    name: "sapioTriangle",
    totalStep: 5,
    needDefaultPointFigure: false,
    createPointFigures({ coordinates, overlay, bounding, chart, yAxis }) {
      if (coordinates.length < 4 || !yAxis) return [];
      const t = overlay.extendData as Triangle;
      const [a, b, c, d] = coordinates;
      const bars = chart.getDataList();
      const left = bars.findIndex((x) => x.timestamp === timestampOf(t.contacts[0].date));
      const right = bars.findIndex((x) => x.timestamp === timestampOf(t.end));
      if (left < 0 || right <= left) return [];
      const step = (b.x - a.x) / Math.min(right - left, Math.floor(t.apexOffset));
      const x = (date: string) =>
        a.x + (bars.findIndex((z) => z.timestamp === timestampOf(date)) - left) * step;
      const figures: OverlayFigure[] = [];
      const label = labelLayout(bounding, current);
      if (t.range) {
        figures.push({
          type: "rect",
          attrs: { x: a.x, y: Math.min(a.y, c.y), width: b.x - a.x, height: Math.abs(c.y - a.y) },
          styles: { style: "fill", color: "#548bea20" },
        });
        const guide = (price: number, title: string) => {
          const y = yAxis.convertToPixel(price);
          figures.push({
            type: "line",
            attrs: {
              coordinates: [
                { x: a.x, y },
                { x: b.x, y },
              ],
            },
            styles: { color: "#548bea", style: "dashed" },
          });
          if (title && y >= 0 && y < bounding.height)
            figures.push(label(b.x, y, title + " " + price.toLocaleString("fa-IR")));
        };
        if (t.midpoint) guide((t.upper.start + t.lower.start) / 2, "");
        if (!t.breakout) {
          guide(t.upper.start + t.range.margin, "آستانهٔ بالا");
          guide(t.lower.start - t.range.margin, "آستانهٔ پایین");
        }
        figures.push(
          label(
            x(t.available),
            a.y,
            "تشخیص " + new Date(t.available).toLocaleDateString("fa-IR", { timeZone: "UTC" }),
          ),
        );
      }
      const levels = wedgeLevels(t);
      if (levels?.above != null && levels.below != null) {
        for (const [price, title] of [
          [levels.above, "آستانهٔ بالا"],
          [levels.below, "آستانهٔ پایین"],
        ] as const) {
          const y = yAxis.convertToPixel(price);
          if (y >= 0 && y < bounding.height)
            figures.push(label(b.x, y, title + " " + price.toLocaleString("fa-IR")));
        }
      }
      const apex = a.x + t.apexOffset * step;
      const peak = {
        x: apex,
        y: yAxis.convertToPixel(t.upper.start + t.apexOffset * t.upper.slope),
      };
      if (t.shoulders) {
        const path = t.contacts.map((p) => ({ x: x(p.date), y: yAxis.convertToPixel(p.price) }));
        figures.push({
          type: "line",
          attrs: { coordinates: path },
          styles: { color: "#548bea", size: 2 },
        });
        figures.push({
          type: "line",
          attrs: { coordinates: [{ x: path[1].x, y: path[1].y }, b] },
          styles: { color: "#d97706", size: 2, style: "dashed" },
        });
        path.forEach((point, index) =>
          figures.push(label(point.x, point.y, shoulderLabels[index])),
        );
        figures.push(
          label(
            x(t.available),
            a.y,
            "تشخیص " + new Date(t.available).toLocaleDateString("fa-IR", { timeZone: "UTC" }),
          ),
        );
        if (t.shoulders.trigger != null)
          figures.push(
            label(
              b.x,
              yAxis.convertToPixel(t.shoulders.trigger),
              "آستانه " + t.shoulders.trigger.toLocaleString("fa-IR"),
            ),
          );
      } else {
        for (const [from, to] of [
          [a, b],
          [c, d],
        ]) {
          figures.push({
            type: "line",
            attrs: { coordinates: [from, to] },
            styles: { color: "#548bea", size: 2 },
          });
          if (!t.range && t.kind !== "Flag" && peak.x > to.x)
            figures.push({
              type: "line",
              attrs: { coordinates: [to, peak] },
              styles: { color: "#548bea", style: "dashed" },
            });
        }
        if (!t.range && t.kind !== "Flag" && apex >= 0 && apex < bounding.width)
          figures.push(label(apex, peak.y, "رأس نظری"));
      }
      if (t.pole) {
        const from = t.pole.start,
          to = t.contacts[0];
        const start = { x: x(from.date), y: yAxis.convertToPixel(from.price) };
        figures.push({
          type: "line",
          attrs: { coordinates: [start, { x: x(to.date), y: yAxis.convertToPixel(to.price) }] },
          styles: { size: 3, color: t.direction === "Up" ? "#059669" : "#dc2626" },
        });
        figures.push(label(start.x, start.y, "میله " + from.price.toLocaleString("fa-IR")));
      }
      for (const p of [...t.contacts, ...(t.range?.laterTouches ?? [])])
        figures.push({
          type: "circle",
          attrs: { x: x(p.date), y: yAxis.convertToPixel(p.price), r: 4 },
          styles: { style: "fill", color: "#548bea" },
        });
      if (t.breakout) {
        const bx = x(t.breakout.date),
          by = yAxis.convertToPixel(t.breakout.price);
        figures.push({
          type: "circle",
          attrs: { x: bx, y: by, r: 5 },
          styles: { style: "fill", color: t.direction === "Up" ? "#059669" : "#dc2626" },
        });
        figures.push(
          label(
            bx,
            by,
            "شکست " +
              (t.direction === "Up" ? "صعودی" : "نزولی") +
              (t.volumeRatio == null
                ? " · حجم نامشخص"
                : " · حجم ×" + t.volumeRatio.toLocaleString("fa-IR", { maximumFractionDigits: 2 })),
          ),
        );
        for (const [price, title, color] of [
          [t.target, "هدف", "#059669"],
          [t.invalidation, "ابطال", "#dc2626"],
        ] as const) {
          if (price == null) continue;
          const y = yAxis.convertToPixel(price);
          if (y >= 0 && y < bounding.height)
            figures.push({
              type: "line",
              attrs: {
                coordinates: [
                  { x: bx, y },
                  { x: Math.max(bx + 24, x(t.end)), y },
                ],
              },
              styles: { color, style: "dashed" },
            });
          figures.push(
            label(
              bx,
              y,
              (y < 0 ? "↑ " : y > bounding.height ? "↓ " : "") +
                title +
                " " +
                price.toLocaleString("fa-IR"),
            ),
          );
        }
        if (t.retest && t.boundary != null)
          figures.push(label(x(t.retest), yAxis.convertToPixel(t.boundary), "پولبک"));
      }
      return figures;
    },
  });
  registerOverlay({
    name: "sapioDoublePattern",
    totalStep: 6,
    needDefaultPointFigure: false,
    createPointFigures({ coordinates, overlay, bounding }) {
      if (coordinates.length < 5) return [];
      const [a, n, b, end, stop] = coordinates;
      const pattern = overlay.extendData as import("./patterns").Pattern;
      const color = pattern.kind === "Top" ? "#dc2626" : "#059669";
      const figures: OverlayFigure[] = [];
      function segment(
        start: { x: number; y: number },
        finish: { x: number; y: number },
        ink: string,
        dash = false,
      ) {
        figures.push({
          type: "line",
          attrs: { coordinates: [start, finish] },
          styles: { color: ink, size: 2, style: dash ? "dashed" : "solid" },
        });
      }
      const caption = labelLayout(bounding, current);
      function label(x: number, y: number, text: string) {
        figures.push(caption(x, y, text));
      }
      segment(a, n, color);
      segment(n, b, color);
      segment({ x: a.x, y: n.y }, { x: end.x, y: n.y }, "#548bea", true);
      const sy = Math.min(bounding.height - 2, Math.max(2, stop.y));
      if (stop.y === sy) segment({ x: a.x, y: sy }, { x: end.x, y: sy }, "#e18a21", true);
      label(a.x, n.y - 3, "گردن " + pattern.neck.price.toLocaleString("fa-IR"));
      label(
        a.x,
        sy - 3,
        (sy === stop.y ? "" : stop.y < 0 ? "↑ " : "↓ ") +
          "ابطال " +
          pattern.invalidation.toLocaleString("fa-IR"),
      );
      for (const p of [a, n, b])
        figures.push({ type: "circle", attrs: { ...p, r: 4 }, styles: { style: "fill", color } });
      if (pattern.breakout) {
        figures.push({ type: "circle", attrs: { ...end, r: 6 }, styles: { style: "fill", color } });
        label(end.x + 6, end.y + (pattern.kind === "Top" ? 19 : -6), "تأیید");
      }
      return figures;
    },
  });
  const locale = {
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
  };
  registerLocale("fa", locale);
  registerLocale("fa-last", { ...locale, close: "آخرین معامله: " });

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
      const badge = labelStyle(theme);
      ctx.font = "600 13px " + badge.family;
      const paint = (text: string, left: number, top: number) => {
        const width = ctx.measureText(text).width + 10;
        const x = Math.max(0, Math.min(left, bounding.width - width));
        const y = Math.max(0, Math.min(top, bounding.height - 19));
        ctx.save();
        ctx.globalAlpha = 1;
        ctx.textAlign = "left";
        ctx.fillStyle = badge.backgroundColor;
        ctx.fillRect(x, y, width, 19);
        ctx.fillStyle = badge.color;
        ctx.fillText(text, x + 5, y + 9.5);
        ctx.restore();
      };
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
          paint("توقف", gx - 19, 4);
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
          const tag = liveTag(
            bounding.width,
            y,
            formatNumber(live),
            (text) => ctx.measureText(text).width,
          );
          if (tag) paint(tag.text, tag.left, tag.top);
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
    overlay: { text: labelStyle(theme) },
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
    return toPersianDigits(
      (timeframe === "M" ? year + "/" + month : bar.shamsiDate) +
        (bar.fallbackDates?.length
          ? (bar.closeFallback ? " · پایانی جایگزین شد " : " · روزهای فاقد آخرین معامله ") +
            bar.fallbackDates.join("، ")
          : ""),
    );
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
  let refocus: (() => void) | undefined;
  let more = false;
  let loading = false;
  let source: ChartSeriesSource | null = null;
  let redraw: (() => void) | undefined;
  let detach: (() => void) | undefined;
  let session: DrawingSession | undefined;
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
    bindDrawings(model, touch) {
      detach?.();
      session = model;
      const groupId = "sapio-manual";
      const invalidMessage = (item: Drawing) =>
        item.tool === "longPosition"
          ? "حد ضرر پایین‌تر و هدف بالاتر از ورود باشد. یک نقطه را بعد از ورود بگذارید."
          : item.tool === "shortPosition"
            ? "حد ضرر بالاتر و هدف پایین‌تر از ورود باشد. یک نقطه را بعد از ورود بگذارید."
            : "نقاط متمایز روی کندل‌های نمودار قیمت انتخاب کنید.";
      const known = new Map<string, Drawing>();
      let active = true;
      const snap = (item: Drawing, bar: SapioBar, value: number) => {
        if (!model.magnet || item.tool === "dateRange") return value;
        return snapPrice(
          value,
          bar,
          (price) => {
            const pixel = chart.convertToPixel([{ timestamp: bar.timestamp, value: price }], {
              paneId: CANDLE_PANE,
            });
            return (Array.isArray(pixel) ? pixel[0] : pixel)?.y ?? NaN;
          },
          chart.getDom(CANDLE_PANE, "main")?.clientHeight ?? 0,
          touch,
        );
      };
      const save = (item: Drawing, overlay: Overlay, draft: boolean) => {
        if (!active) return;
        const bars = chart.getDataList() as SapioBar[];
        const points = overlay.points.map((p) => {
          const bar = p.timestamp != null ? byTimestamp.get(p.timestamp) : bars[p.dataIndex ?? -1];
          return { date: bar?.date ?? "", price: p.value ?? NaN };
        });
        const before = model.snapshot().items.find((d) => d.id === item.id)?.points;
        const original = points.map((p) => ({ ...p }));
        const moved = points.filter(
          (p, i) => p.date !== before?.[i]?.date || p.price !== before[i].price,
        );
        if (draft || moved.length === 1)
          for (const p of moved) {
            const bar = bars.find((x) => x.date === p.date);
            if (bar) p.price = snap(item, bar, p.price);
          }
        if (
          overlay.paneId !== CANDLE_PANE ||
          !validDrawing(item.tool, points, (date) => bars.findIndex((b) => b.date === date))
        ) {
          known.delete(item.id);
          chart.removeOverlay({ id: item.id });
          model.cancel(invalidMessage(item));
          return;
        }
        // The native overlay already holds the moved anchors. Do not replace it during its own callback.
        const current = model.snapshot().items.find((d) => d.id === item.id) ?? item;
        known.set(item.id, { ...current, points: original });
        if (draft) model.complete(item.id, points, touch);
        else model.edit(item.id, { points });
      };
      const add = (item: Drawing, draft: boolean) => {
        const id = item.id;
        const config: OverlayCreate = {
          id,
          groupId,
          paneId: CANDLE_PANE,
          extendData: item,
          name: isAdvanced(item.tool)
            ? "sapio_" + item.tool
            : item.tool === "fibonacciLine"
              ? "sapioRetracement"
              : item.tool,
          lock:
            item.locked ||
            (!model.advanced && isAdvanced(item.tool)) ||
            model.snapshot().pending?.id === id,
          styles: {
            line: { color: item.color, size: item.width, style: item.dashed ? "dashed" : "solid" },
          },
          onRightClick: (e) => e.preventDefault?.(),
          onSelected: () => {
            if (active) model.select(id);
          },
          onClick: () => {
            if (active) model.select(id);
          },
          onDeselected: () => {
            if (active && model.snapshot().selected === id) model.select();
          },
          onDrawing: ({ overlay }) => {
            if (!active) return;
            const point = overlay.points[overlay.currentStep - 1];
            if (model.magnet && point?.value != null) {
              const bar =
                point.timestamp != null
                  ? byTimestamp.get(point.timestamp)
                  : (chart.getDataList() as SapioBar[])[point.dataIndex ?? -1];
              if (bar) point.value = snap(item, bar, point.value);
            }
            model.progress(id, overlay.currentStep);
          },
          onDrawEnd: ({ overlay }) => {
            if (draft && model.snapshot().draft?.id === id) save(item, overlay, true);
          },
          onPressedMoveEnd: ({ overlay }) => save(item, overlay, false),
        };
        if (!draft)
          config.points = item.points.map((p) => ({
            timestamp: timestampOf(p.date),
            value: p.price,
          }));
        known.set(id, item);
        chart.createOverlay(config);
      };
      // Touch taps on an existing handle can be consumed by native selection.
      // During placement only, resolve taps against the candle pane ourselves.
      let touchDraft: Drawing | undefined;
      const anchors: Drawing["points"] = [];
      const previewGroup = "manual-preview";
      let tap: Touch | undefined;
      const start = (e: TouchEvent) => {
        if (!touchDraft) return;
        tap = e.touches.length === 1 ? e.touches[0] : undefined;
        e.stopPropagation();
        if (e.cancelable) e.preventDefault();
      };
      const end = (e: TouchEvent) => {
        const item = touchDraft;
        if (!item || !tap) return;
        e.stopPropagation();
        if (e.cancelable) e.preventDefault();
        const t = e.changedTouches[0],
          origin = tap;
        tap = undefined;
        if (!t || Math.hypot(t.clientX - origin.clientX, t.clientY - origin.clientY) > 14) return;
        const rect = chart.getDom(CANDLE_PANE, "main")?.getBoundingClientRect();
        if (
          !rect ||
          t.clientX < rect.left ||
          t.clientX >= rect.right ||
          t.clientY < rect.top ||
          t.clientY >= rect.bottom
        )
          return;
        const raw = chart.convertFromPixel(
          [{ x: t.clientX - rect.left, y: t.clientY - rect.top }],
          { paneId: CANDLE_PANE },
        );
        const point = Array.isArray(raw) ? raw[0] : raw;
        const bars = chart.getDataList() as SapioBar[];
        const bar = bars[point?.dataIndex ?? -1];
        if (!bar || point.value == null) return;
        const snapped = snap(item, bar, point.value);
        anchors.push({ date: bar.date, price: snapped });
        if (anchors.length === tools[item.tool][1]) {
          if (validDrawing(item.tool, anchors, (d) => bars.findIndex((b) => b.date === d)))
            model.complete(item.id, [...anchors], true);
          else model.cancel(invalidMessage(item));
        } else {
          chart.createOverlay({
            name: "sapioAnchor",
            groupId: previewGroup,
            paneId: CANDLE_PANE,
            lock: true,
            points: [{ timestamp: bar.timestamp, value: snapped }],
          });
          model.progress(item.id, anchors.length + 1);
        }
      };
      if (touch) {
        container.addEventListener("touchstart", start, { capture: true, passive: false });
        container.addEventListener("touchend", end, { capture: true, passive: false });
      }
      let enabled = model.advanced;
      const sync = () => {
        const changed = enabled !== model.advanced;
        enabled = model.advanced;
        if (!active) return;
        const { items, hidden, draft, pending } = model.snapshot();
        if (touch && draft !== touchDraft) {
          chart.removeOverlay({ groupId: previewGroup });
          anchors.length = 0;
          tap = undefined;
          touchDraft = draft;
        }
        const desired = hidden
          ? []
          : [...items, ...(pending ? [pending] : []), ...(!touch && draft ? [draft] : [])];
        const ids = new Set(desired.map((d) => d.id));
        for (const id of known.keys())
          if (!ids.has(id)) {
            known.delete(id);
            chart.removeOverlay({ id });
          }
        for (const item of desired) {
          const old = known.get(item.id);
          if (!old) {
            if (item.points.every((p) => byTimestamp.has(timestampOf(p.date))))
              add(item, item === draft);
          } else if (item !== draft) {
            if (JSON.stringify(old.points) !== JSON.stringify(item.points)) {
              chart.removeOverlay({ id: item.id });
              add(item, false);
            } else if (old !== item || changed) {
              chart.overrideOverlay({
                id: item.id,
                extendData: item,
                lock: item.locked || (!model.advanced && isAdvanced(item.tool)) || item === pending,
                styles: {
                  line: {
                    color: item.color,
                    size: item.width,
                    style: item.dashed ? "dashed" : "solid",
                  },
                },
              });
              known.set(item.id, item);
            }
          }
        }
      };
      const unsubscribe = model.subscribe(() => queueMicrotask(sync));
      redraw = sync;
      if (source) model.observe(source.bars, source.priceSource);
      sync();
      detach = () => {
        if (!active) return;
        active = false;
        unsubscribe();
        session = undefined;
        redraw = undefined;
        container.removeEventListener("touchstart", start, true);
        container.removeEventListener("touchend", end, true);
        chart.removeOverlay({ groupId: previewGroup });
        chart.removeOverlay({ groupId });
        known.clear();
        if (model.snapshot().draft || model.snapshot().pending || model.snapshot().selected)
          model.cancel();
      };
      return detach;
    },
    load(next) {
      chart.setLocale(next.priceSource === "Last" ? "fa-last" : "fa");
      more = next.hasMore;
      loading = false;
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
            const view = active.session?.viewport;
            if (view) {
              requestAnimationFrame(() => {
                if (source !== active) return;
                chart.setBarSpace(view.space);
                const index = chart.getDataList().findIndex((b) => b.timestamp === view.timestamp);
                if (index >= 0)
                  chart.scrollByDistance(
                    (chart.getVisibleRange().realTo - index - view.offset) * view.space,
                  );
              });
            }
            return;
          }
          if (type !== "forward") return callback([], false);
          const oldest = chart.getDataList()[0] as SapioBar | undefined;
          if (!oldest) return callback([], { forward: false });
          try {
            loading = true;
            const page = await active.loadOlder(oldest.date);
            if (source !== active) return;
            const bars = page.bars.map(toKLine);
            remember(bars);
            loading = false;
            more = page.hasMore && bars.length > 0 && bars[0].timestamp < oldest.timestamp;
            callback(bars, { forward: more });
            refocus?.();
            session?.observe(page.bars, active.priceSource);
            redraw?.();
          } catch {
            if (source !== active) return;
            loading = false;
            more = false;
            callback([], { forward: false });
            refocus?.();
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
      redraw?.();
    },
    focusDivergence(focus, details, failed) {
      const initial = source;
      const triangle = "triangle" in focus ? focus.triangle : undefined;
      const pattern = "pattern" in focus ? focus.pattern : undefined;
      const event = "event" in focus ? focus.event : undefined;
      const data = "data" in focus ? focus.data : focus.result.data;
      const result = "data" in focus ? focus.data : focus.result;
      const values =
        "event" in focus ? focus.result.data?.values[focus.event.indicator] : undefined;
      let drawn = false;
      const paneId = "sapio_divergence_pane";
      const groupId = triangle ? "sapio_triangle" : pattern ? "sapio_pattern" : "sapio_divergence";
      const original = chart.getBarSpace().bar;
      const bars = chart.getDataList();
      const offset = chart.getVisibleRange().realTo - bars.length;
      const last = bars.at(-1)?.timestamp;
      let frame = 0,
        stopped = false,
        indicator: string | null = null;
      let requested: number | undefined;
      const firstDate =
        "triangle" in focus
          ? (focus.triangle.pole?.start.date ?? focus.triangle.contacts[0].date)
          : "pattern" in focus
            ? focus.pattern.first.date
            : focus.event.first.date;
      const start = timestampOf(firstDate);
      const endDate = triangle
        ? triangle.end
        : pattern
          ? (pattern.breakout?.date ?? pattern.changes.at(-1)?.date ?? pattern.available)
          : event!.second.date;
      const end = timestampOf(endDate);
      const schedule = () => {
        cancelAnimationFrame(frame);
        frame = requestAnimationFrame(show);
      };
      function show() {
        if (stopped || source !== initial) return;
        if (!data || (!triangle && !pattern && !values)) return failed();
        const list = chart.getDataList();
        const oldest = list[0]?.timestamp;
        if (oldest == null) return failed();
        if (start < oldest) {
          if (loading) return;
          if (!more || requested === oldest) return failed();
          requested = oldest;
          chart.scrollToDataIndex(0);
          schedule();
          return;
        }
        const left = list.findIndex((b) => b.timestamp === start),
          right = list.findIndex((b) => b.timestamp === end);
        if (left < 0 || right <= left) return failed();
        const first = data.dates.indexOf(firstDate);
        if (first < 0 || data.dates.indexOf(endDate) - first !== right - left) return failed();
        for (let i = left; i <= right; i++) {
          const j = first + i - left;
          if (
            list[i].timestamp !== timestampOf(data.dates[j]) ||
            Math.abs(list[i].close - result.close[j]) > 0.0001 ||
            Math.abs(list[i].high - result.high[j]) > 0.0001 ||
            Math.abs(list[i].low - result.low[j]) > 0.0001
          )
            return failed();
        }
        if (triangle && !drawn) {
          if (triangle.shoulders && shoulderPath(triangle, data.dates).length !== 5)
            return failed();
          const coords = trianglePoints(triangle, data.dates);
          if (
            coords.length !== 4 ||
            (triangle.pole && !byTimestamp.has(timestampOf(triangle.pole.start.date)))
          )
            return failed();
          const id = chart.createOverlay({
            name: "sapioTriangle",
            paneId: CANDLE_PANE,
            groupId,
            lock: true,
            extendData: triangle,
            points: coords.map((p) => ({ timestamp: timestampOf(p.date), value: p.price })),
            onClick: () => details(),
            onRightClick: (e) => e.preventDefault?.(),
          });
          if (!id) return failed();
          drawn = true;
        }
        if (pattern && !drawn) {
          const coords = [
            pattern.first,
            pattern.neck,
            pattern.second,
            pattern.breakout ?? { date: endDate, price: pattern.neck.price },
            { date: endDate, price: pattern.invalidation },
          ];
          if (coords.some((p) => !byTimestamp.has(timestampOf(p.date)))) return failed();
          const id = chart.createOverlay({
            name: "sapioDoublePattern",
            paneId: CANDLE_PANE,
            groupId,
            lock: true,
            extendData: pattern,
            points: coords.map((p) => ({ timestamp: timestampOf(p.date), value: p.price })),
            onClick: () => details(),
            onRightClick: (e) => e.preventDefault?.(),
          });
          if (!id) return failed();
          drawn = true;
        }
        if (event && values && !indicator) {
          const series: Record<number, number> = {};
          values.forEach((v, i) => {
            if (v != null) series[timestampOf(data.dates[i])] = v;
          });
          indicator = chart.createIndicator(
            { name: "sapioEvidence", shortName: event.indicator, paneId, extendData: series },
            false,
          );
          if (!indicator) return failed();
          const color = event.kind.endsWith("+") ? "#059669" : "#dc2626";
          for (const [pane, key] of [
            [CANDLE_PANE, "price"],
            [paneId, "value"],
          ] as const) {
            const id = chart.createOverlay({
              name: "segment",
              paneId: pane,
              groupId,
              lock: true,
              points: [
                { timestamp: start, value: event.first[key] },
                { timestamp: end, value: event.second[key] },
              ],
              styles: {
                line: { color, size: 3, style: event.kind.startsWith("HD") ? "dashed" : "solid" },
              },
              onClick: () => details(),
              onRightClick: (e) => e.preventDefault?.(),
            });
            if (!id) return failed();
          }
          schedule();
          return;
        }
        const width = chart.getDom(CANDLE_PANE, "main")?.clientWidth ?? container.clientWidth;
        chart.setBarSpace(Math.max(1, Math.min(50, width / (right - left + 14))));
        chart.scrollToDataIndex((left + right) / 2 + width / (2 * chart.getBarSpace().bar) - 0.5);
        refocus = undefined;
      }
      refocus = schedule;
      schedule();
      return () => {
        stopped = true;
        cancelAnimationFrame(frame);
        if (refocus === schedule) refocus = undefined;
        if (!source) return;
        chart.removeOverlay({ groupId });
        if (indicator) chart.removeIndicator({ id: indicator });
        if (initial === source) {
          chart.setBarSpace(original);
          const endIndex = chart.getDataList().findIndex((bar) => bar.timestamp === last);
          if (endIndex >= 0) {
            const target = endIndex + 1 + offset;
            chart.scrollByDistance((chart.getVisibleRange().realTo - target) * original);
          }
        }
      };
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
      if (source?.session) {
        const { realTo } = chart.getVisibleRange();
        const data = chart.getDataList();
        const index = Math.min(data.length - 1, Math.max(0, Math.ceil(realTo) - 1));
        if (data[index])
          source.session.viewport = {
            timestamp: data[index].timestamp,
            offset: realTo - index,
            space: chart.getBarSpace().bar,
          };
      }
      refocus = undefined;
      detach?.();
      dispose(container);
      applied.clear();
      source = null;
    },
  };
}
