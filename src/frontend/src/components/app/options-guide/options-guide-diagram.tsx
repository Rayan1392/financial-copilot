import { useId } from "react";
import { toPersianNumerals } from "@/lib/format/persian";
import { OPTIONS_GUIDE_DIAGRAMS, type OptionsGuideDiagramKind } from "@/lib/options-guide/content";

/*
 * Feature 173: the guide's small static diagrams. Hand-drawn SVG from made-up round numbers (strike 1,000 rial,
 * premium 100 rial); they show shapes, not real contracts. The text alternative is the visible caption, which the SVG
 * names as its label and description. The price axis runs left to right in every locale.
 */

const WIDTH = 320;
const HEIGHT = 196;
const PLOT = { left: 46, right: 306, top: 14, bottom: 156 };

interface Series {
  xs: readonly [number, number];
  ys: readonly [number, number];
  xTicks: readonly number[];
  yTicks: readonly number[];
  xLabel: string;
  yLabel: string;
  value: (x: number) => number;
  /** Vertical guide lines (strike) and labelled points (break-even). */
  marks?: readonly { x: number; label: string }[];
  points?: readonly { x: number; label: string }[];
  zeroLine?: boolean;
  format?: (value: number) => string;
}

const money = (value: number) =>
  toPersianNumerals(Math.round(value).toLocaleString("en-US")).replace("-", "−");
const decimal = (value: number) => toPersianNumerals(String(value));
const plus = (value: number) => Math.max(value, 0);

function normal(x: number) {
  // Abramowitz–Stegun 7.1.26, ample for a drawing.
  const t = 1 / (1 + 0.3275911 * Math.abs(x / Math.SQRT2));
  const poly =
    t *
    (0.254829592 + t * (-0.284496736 + t * (1.421413741 + t * (-1.453152027 + t * 1.061405429))));
  const erf = 1 - poly * Math.exp(-(x * x) / 2);
  return x >= 0 ? (1 + erf) / 2 : (1 - erf) / 2;
}

const PAYOFF = {
  xs: [700, 1400],
  ys: [-300, 300],
  xTicks: [800, 1000, 1200, 1400],
  yTicks: [-200, 0, 200],
  xLabel: "قیمت سهم در سررسید (ریال)",
  yLabel: "سود و زیان هر سهم",
  zeroLine: true,
  format: money,
} as const;

const SERIES: Record<OptionsGuideDiagramKind, Series> = {
  "long-call": {
    ...PAYOFF,
    value: (s) => plus(s - 1000) - 100,
    marks: [{ x: 1000, label: "قیمت اعمال" }],
    points: [{ x: 1100, label: "سربه‌سر" }],
  },
  "long-put": {
    ...PAYOFF,
    value: (s) => plus(1000 - s) - 100,
    marks: [{ x: 1000, label: "قیمت اعمال" }],
    points: [{ x: 900, label: "سربه‌سر" }],
  },
  "short-call": {
    ...PAYOFF,
    value: (s) => 100 - plus(s - 1000),
    marks: [{ x: 1000, label: "قیمت اعمال" }],
    points: [{ x: 1100, label: "سربه‌سر" }],
  },
  "short-put": {
    ...PAYOFF,
    value: (s) => 100 - plus(1000 - s),
    marks: [{ x: 1000, label: "قیمت اعمال" }],
    points: [{ x: 900, label: "سربه‌سر" }],
  },
  "covered-call": {
    ...PAYOFF,
    value: (s) => s - 1000 + 50 - plus(s - 1100),
    marks: [{ x: 1100, label: "قیمت اعمال" }],
    points: [{ x: 950, label: "سربه‌سر" }],
  },
  "time-decay": {
    xs: [90, 0],
    ys: [0, 90],
    xTicks: [90, 60, 30, 0],
    yTicks: [0, 40, 80],
    xLabel: "روز تا سررسید",
    yLabel: "ارزش زمانی (ریال)",
    value: (days) => 80 * Math.sqrt(days / 90),
    format: money,
  },
  "delta-curve": {
    xs: [600, 1400],
    ys: [0, 1],
    xTicks: [600, 800, 1000, 1200, 1400],
    yTicks: [0, 0.5, 1],
    xLabel: "قیمت سهم (ریال)",
    yLabel: "دلتا",
    value: (s) => {
      const sigma = 0.4;
      const years = 90 / 365;
      return normal(
        (Math.log(s / 1000) + (sigma * sigma * years) / 2) / (sigma * Math.sqrt(years)),
      );
    },
    marks: [{ x: 1000, label: "قیمت اعمال" }],
    format: decimal,
  },
};

/**
 * Where a point's label goes so it crosses neither the curve nor the strike line: on the side where the curve is
 * steeper (the strike and the flat part lie on the other side), below the point when that steep part rises and above
 * it when it falls.
 */
function pointLabel(
  series: Series,
  at: number,
  px: (x: number) => number,
  py: (y: number) => number,
): { x: number; y: number; anchor: "start" | "end" } {
  const value = series.value(at);
  const left = series.value(at - 200);
  const right = series.value(at + 200);
  const steepLeft = Math.abs(left - value) > Math.abs(right - value);
  const above = (steepLeft ? left : right) < value;
  return {
    // RTL text: «start» is its right end (text runs leftwards), «end» its left end (text runs rightwards).
    x: px(at) + (steepLeft ? -7 : 7),
    y: py(value) + (above ? -7 : 15),
    anchor: steepLeft ? "start" : "end",
  };
}

export function OptionsGuideDiagram({ kind }: { kind: OptionsGuideDiagramKind }) {
  const id = useId();
  const text = OPTIONS_GUIDE_DIAGRAMS[kind];
  const series = SERIES[kind];
  const [x0, x1] = series.xs;
  const [y0, y1] = series.ys;
  const format = series.format ?? money;
  const px = (x: number) => PLOT.left + ((x - x0) / (x1 - x0)) * (PLOT.right - PLOT.left);
  const py = (y: number) => PLOT.bottom - ((y - y0) / (y1 - y0)) * (PLOT.bottom - PLOT.top);
  const clampY = (y: number) => Math.min(Math.max(y, y0), y1);
  const steps = 140;
  const path = Array.from({ length: steps + 1 }, (_, index) => {
    const x = x0 + ((x1 - x0) * index) / steps;
    return `${index === 0 ? "M" : "L"}${px(x).toFixed(1)},${py(clampY(series.value(x))).toFixed(1)}`;
  }).join(" ");

  return (
    <figure
      className="min-w-0 rounded-xl border border-border bg-surface p-3"
      data-testid={`options-guide-diagram-${kind}`}
    >
      <svg
        viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
        role="img"
        aria-labelledby={`${id}-title`}
        aria-describedby={`${id}-description`}
        className="block h-auto w-full"
        direction="ltr"
      >
        <g className="text-muted-foreground" fill="currentColor" fontSize="10">
          {series.yTicks.map((tick) => (
            <g key={`y${tick}`}>
              <line
                x1={PLOT.left}
                x2={PLOT.right}
                y1={py(tick)}
                y2={py(tick)}
                stroke="currentColor"
                strokeOpacity={tick === 0 && series.zeroLine ? 0.7 : 0.18}
                strokeDasharray={tick === 0 && series.zeroLine ? "4 3" : undefined}
              />
              <text x={PLOT.left - 6} y={py(tick) + 3.5} textAnchor="end">
                {format(tick)}
              </text>
            </g>
          ))}
          {series.xTicks.map((tick) => (
            <text key={`x${tick}`} x={px(tick)} y={PLOT.bottom + 14} textAnchor="middle">
              {money(tick)}
            </text>
          ))}
          <text x={(PLOT.left + PLOT.right) / 2} y={HEIGHT - 6} textAnchor="middle" direction="rtl">
            {series.xLabel}
          </text>
          <text
            x={12}
            y={(PLOT.top + PLOT.bottom) / 2}
            textAnchor="middle"
            direction="rtl"
            transform={`rotate(-90 12 ${(PLOT.top + PLOT.bottom) / 2})`}
          >
            {series.yLabel}
          </text>
          {series.marks?.map((mark) => (
            <g key={`m${mark.x}`}>
              <line
                x1={px(mark.x)}
                x2={px(mark.x)}
                y1={PLOT.top}
                y2={PLOT.bottom}
                stroke="currentColor"
                strokeOpacity={0.55}
                strokeDasharray="2 3"
              />
              {/* RTL text: «start» is its right end, so it sits left of the line, clear of every curve's top. */}
              <text x={px(mark.x) - 4} y={PLOT.top + 9} textAnchor="start" direction="rtl">
                {mark.label}
              </text>
            </g>
          ))}
        </g>
        <path
          d={path}
          className="text-foreground"
          fill="none"
          stroke="currentColor"
          strokeWidth={2.25}
          strokeLinejoin="round"
        />
        {series.points?.map((point) => {
          const { x, y, anchor } = pointLabel(series, point.x, px, py);
          return (
            <g key={`p${point.x}`} className="text-foreground" fill="currentColor" fontSize="10">
              <circle cx={px(point.x)} cy={py(series.value(point.x))} r={3.5} />
              <text x={x} y={y} textAnchor={anchor} direction="rtl">
                {point.label} {money(point.x)}
              </text>
            </g>
          );
        })}
      </svg>
      <figcaption className="mt-2 text-sm leading-7">
        <span id={`${id}-title`} className="block font-semibold">
          {text.title}
        </span>
        <span id={`${id}-description`} className="block text-muted-foreground">
          {text.description}
        </span>
      </figcaption>
    </figure>
  );
}
