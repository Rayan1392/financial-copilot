import { useId, useMemo, useRef, useState, type PointerEvent, type ReactNode } from "react";
import { AlertTriangle } from "lucide-react";
import {
  CartesianGrid,
  Line,
  LineChart,
  ReferenceArea,
  ReferenceDot,
  ReferenceLine,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";
import { useAnswerDensity } from "@/components/app/answer-density";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  OptionAnswerRefreshBoundary,
  OptionAnswerRefreshControl,
  OptionAnswerRefreshStatus,
  type OptionAnswerRefreshView,
} from "@/components/app/option-answer-refresh";
import { OptionGuideLink } from "@/components/app/option-guide-link";
import { ChartContainer, type ChartConfig } from "@/components/ui/chart";
import {
  OPTION_ANALYTICS_DISCLAIMER,
  OPTION_ANALYTICS_LABEL,
  OPTION_ANALYTICS_SIDE_TEXT,
  OPTION_SCENARIO_BAND_UNKNOWN,
  OPTION_SCENARIO_ENTRY_SOURCE_TEXT,
  OPTION_SCENARIO_HEADLINE,
  OPTION_SCENARIO_LABEL,
  OPTION_SCENARIO_EXERCISE_NOTE,
  OPTION_SCENARIO_NOTE,
  OPTION_SCENARIO_POSITION_TEXT,
  OPTION_SCENARIO_SHARE_LEG_NOTE,
  OPTION_SCENARIO_THRESHOLD_LABEL,
  OPTION_SCENARIO_THRESHOLD_OUTCOME,
  OPTION_SCENARIO_THRESHOLD_SHORT,
  OPTION_SCENARIO_TITLE,
  OPTION_SCENARIO_VOLATILITY_SOURCE_TEXT,
  fillWording,
  floorPercent,
  formatAnalyticsDate,
  formatAnalyticsMoney,
  formatAnalyticsPercent,
  formatScenarioMove,
  formatScenarioShift,
  formatSignedMoney,
  formatSignedPercent,
  interpolateScenario,
  optionAnalyticsInputsText,
  optionScenarioDataTime,
  optionFlagText,
  profitLossTone,
  scenarioBeyondThreshold,
  scenarioChartRows,
  scenarioChartSummary,
  scenarioColumnLabel,
  scenarioCurveRows,
  scenarioExtremes,
  scenarioFeasibilityKnown,
  scenarioFeesText,
  scenarioHeadline,
  scenarioInputsText,
  scenarioNodeIndex,
  scenarioReachRows,
  scenarioReachable,
  scenarioSeriesKey,
  scenarioThresholdDistance,
  scenarioThresholdPrice,
  type OptionScenarioAnalysis,
  type OptionScenarioNodeView,
  type ScenarioCurveRow,
} from "@/lib/chat/option-analytics";
import { formatOptionDateTime } from "@/lib/chat/option-comparison";
import { toPersianDigits, toPersianNumerals } from "@/lib/format/persian";
import { cn } from "@/lib/utils";

/*
 * Feature 171 scenario card: the P&L grid of one option position over underlying price, valuation date and volatility
 * shift. The server computes and rounds every figure; this component lays them out. Profit and loss are told by sign
 * and text as well as colour; the chart has a text summary and the table is its full text alternative. Nothing scrolls
 * sideways: below the container breakpoint the table becomes one card per price (container queries).
 *
 * Change 171 scenario-direct-answer-and-feasibility (payload version 3): a direct answer on top, the full-loss
 * threshold, cells the daily band makes unreachable dimmed and starred, extremes that follow the volatility tab, a
 * rial/percent switch, and an interactive chart whose readout interpolates the server's dense curves (no request on
 * move). A version-2 payload renders as before.
 */

/*
 * Line colours per valuation date (today first, expiry last, the requested days between) and the gain/loss ink are
 * theme variables in styles.css: the app themes with `.light` on <html>, which Tailwind's `dark:` does not follow.
 */
const SERIES_COLORS = [
  "var(--scenario-series-1)",
  "var(--scenario-series-2)",
  "var(--scenario-series-3)",
  "var(--scenario-series-4)",
];
const EXPIRY_COLOR = "var(--scenario-series-expiry)";

/* Plot-area insets of the chart (LTR): the overlay that turns pointer x into a price must match them. */
const CHART_MARGIN = { top: 22, right: 12, left: 0, bottom: 4 } as const;
const Y_AXIS_WIDTH = 44;

const seriesColor = (offset: number, index: number, expiryOffset: number) =>
  offset === expiryOffset ? EXPIRY_COLOR : SERIES_COLORS[Math.min(index, SERIES_COLORS.length - 1)];

const toneClass: Record<ReturnType<typeof profitLossTone>, string> = {
  gain: "text-[var(--scenario-gain)]",
  loss: "text-[var(--scenario-loss)]",
  flat: "text-foreground",
};

type Unit = "rial" | "percent";

function SignedMoney({ value, className }: { value: number; className?: string }) {
  return (
    <span dir="ltr" className={cn("tabular-nums", toneClass[profitLossTone(value)], className)}>
      {formatSignedMoney(value)}
    </span>
  );
}

function SignedPercent({ value, className }: { value: number; className?: string }) {
  return (
    <span dir="ltr" className={cn("tabular-nums", toneClass[profitLossTone(value)], className)}>
      {formatSignedPercent(value)}
    </span>
  );
}

function Flags({ flags }: { flags: string[] }) {
  if (flags.length === 0) return null;
  return (
    <ul
      role="status"
      aria-label="هشدارهای داده"
      data-testid="option-scenario-flags"
      className="mt-3 space-y-1 rounded-lg border border-border bg-muted/40 px-3 py-2 text-xs leading-6 text-foreground"
    >
      {flags.map((flag) => (
        <li key={flag} data-flag={flag} className="flex items-start gap-1.5">
          <AlertTriangle
            aria-hidden="true"
            className="mt-1 size-3.5 shrink-0 text-muted-foreground"
          />
          <span>{optionFlagText(flag)}</span>
        </li>
      ))}
    </ul>
  );
}

function Tile({
  label,
  children,
  note,
  testId,
}: {
  label: string;
  children: ReactNode;
  note?: ReactNode;
  testId?: string;
}) {
  return (
    <div className="min-w-0 rounded-md bg-muted/50 px-2.5 py-2" data-testid={testId}>
      <dt className="text-[11px] leading-5 text-foreground/75">{label}</dt>
      <dd className="text-sm font-medium tabular-nums text-foreground">{children}</dd>
      {note && <dd className="text-[11px] leading-5 text-muted-foreground">{note}</dd>}
    </div>
  );
}

function ShiftTabs({
  shifts,
  selected,
  onSelect,
}: {
  shifts: number[];
  selected: number;
  onSelect: (shift: number) => void;
}) {
  if (shifts.length <= 1) return null;
  return (
    <div
      role="tablist"
      aria-label={OPTION_SCENARIO_LABEL.volatilityTabs}
      className="mt-3 flex flex-wrap items-center gap-1.5"
      data-testid="scenario-shift-tabs"
    >
      <span className="text-xs text-muted-foreground">{OPTION_SCENARIO_LABEL.volatilityTabs}:</span>
      {shifts.map((shift) => (
        <button
          key={shift}
          type="button"
          role="tab"
          aria-selected={shift === selected}
          onClick={() => onSelect(shift)}
          className={cn(
            "min-h-8 rounded-full border px-3 py-1 text-xs transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
            shift === selected
              ? "border-foreground/30 bg-foreground/10 font-medium text-foreground"
              : "border-border text-muted-foreground hover:text-foreground",
          )}
        >
          {formatScenarioShift(shift)}
        </button>
      ))}
    </div>
  );
}

function nodeLabel(node: OptionScenarioNodeView, expiryOffset: number): string {
  const parts = [formatScenarioMove(node.move), scenarioColumnLabel(node.dayOffset, expiryOffset)];
  if (node.volatilityShift !== 0 && node.dayOffset !== expiryOffset)
    parts.push(`نوسان ${formatScenarioShift(node.volatilityShift)}`);
  return parts.join("، ");
}

/** The direct answer (change 171 D5): the server picked the lines; this only lays them out. */
function Headline({ data }: { data: OptionScenarioAnalysis }) {
  const lines = scenarioHeadline(data);
  if (lines.length === 0) return null;
  return (
    <div
      className="mt-3 space-y-2 rounded-lg border border-foreground/15 bg-muted/40 px-3 py-2.5"
      data-testid="scenario-headline"
    >
      {lines.map((line) => (
        <div key={line.key} className="space-y-1">
          <p className="text-sm font-medium leading-7 text-foreground">{line.condition}</p>
          <ul className="space-y-0.5 text-sm leading-7">
            {line.entries.map((entry) => (
              <li key={entry.key} data-feasible={entry.feasible} className="text-foreground">
                <span className="text-muted-foreground">{entry.when}: </span>
                <span
                  className={cn(
                    "font-medium tabular-nums",
                    toneClass[profitLossTone(entry.profitLoss)],
                  )}
                >
                  {entry.words}
                </span>
                {!entry.feasible && (
                  <span className="text-xs text-muted-foreground">
                    {" "}
                    ({OPTION_SCENARIO_HEADLINE.notFeasible})
                  </span>
                )}
              </li>
            ))}
          </ul>
          {line.sessionsText && (
            <p className="text-xs leading-6 text-muted-foreground">{line.sessionsText}</p>
          )}
        </div>
      ))}
    </div>
  );
}

function ChartTooltipBody({
  active,
  payload,
  expiryOffset,
}: {
  active?: boolean;
  payload?: {
    dataKey?: string | number;
    value?: number;
    color?: string;
    payload?: { price: number };
  }[];
  expiryOffset: number;
}) {
  if (!active || !payload || payload.length === 0) return null;
  const price = payload[0].payload?.price;
  return (
    <div
      dir="rtl"
      className="rounded-md border border-border bg-popover px-2.5 py-1.5 text-[11px] text-popover-foreground shadow-sm"
    >
      {price !== undefined && (
        <p className="font-medium">
          {OPTION_SCENARIO_LABEL.underlyingPrice} {formatAnalyticsMoney(price)}
        </p>
      )}
      {payload.map((item) => {
        const offset = Number(String(item.dataKey).slice(1));
        return (
          <p key={String(item.dataKey)} className="flex items-center gap-1.5">
            <span
              aria-hidden="true"
              className="inline-block size-2 rounded-full"
              style={{ background: item.color }}
            />
            {scenarioColumnLabel(offset, expiryOffset)}: <SignedMoney value={item.value ?? 0} />
          </p>
        );
      })}
    </div>
  );
}

/** Live readout under the chart (design D7): every date at the cursor price, from the interpolated curves. */
function Readout({
  data,
  rows,
  price,
}: {
  data: OptionScenarioAnalysis;
  rows: ScenarioCurveRow[];
  price: number;
}) {
  const expiryOffset = data.dayOffsets[data.dayOffsets.length - 1];
  const capital = data.capital?.amount ?? 0;
  const move = price / data.underlyingPrice - 1;
  const threshold = data.threshold;
  const nearBreakEven = data.breakEvens.some((breakEven) => Math.abs(breakEven - price) < 0.5);
  return (
    <div
      className="mt-1.5 rounded-md border border-border/70 px-2.5 py-2 text-xs"
      data-testid="scenario-readout"
      aria-live="polite"
      aria-atomic="true"
    >
      <p className="font-medium text-foreground">
        {OPTION_SCENARIO_LABEL.readoutTitle}:{" "}
        <span className="tabular-nums">{formatAnalyticsMoney(price)}</span>{" "}
        {OPTION_SCENARIO_LABEL.rial} ({formatScenarioMove(Math.abs(move) < 0.0005 ? 0 : move)})
      </p>
      <dl className="mt-1 space-y-0.5">
        {data.dayOffsets.map((offset) => {
          const value = interpolateScenario(rows, price, scenarioSeriesKey(offset));
          if (value === null) return null;
          const reachable = scenarioReachable(data, offset, price);
          const lapsed =
            offset === expiryOffset && threshold && scenarioBeyondThreshold(threshold, price);
          return (
            <div
              key={offset}
              className="flex min-w-0 flex-wrap justify-between gap-x-2"
              data-testid={`readout-${offset}`}
              data-reachable={reachable}
            >
              <dt className="text-muted-foreground">{scenarioColumnLabel(offset, expiryOffset)}</dt>
              <dd className={cn(!reachable && "text-muted-foreground")}>
                <SignedMoney value={value} /> {OPTION_SCENARIO_LABEL.rial}
                {capital > 0 && (
                  <>
                    {" "}
                    (<SignedPercent value={floorPercent(value, capital)} />)
                  </>
                )}
                {!reachable && <span> · {OPTION_SCENARIO_LABEL.notFeasibleShort}</span>}
                {lapsed && threshold && (
                  <span> · {OPTION_SCENARIO_THRESHOLD_SHORT[threshold.outcome]}</span>
                )}
                {offset === expiryOffset && nearBreakEven && (
                  <span> · {OPTION_SCENARIO_LABEL.breakEvenHere}</span>
                )}
              </dd>
            </div>
          );
        })}
      </dl>
    </div>
  );
}

function PayoffChart({
  data,
  shift,
  compact,
  cursor: chosenCursor,
  onCursor,
}: {
  data: OptionScenarioAnalysis;
  shift: number;
  compact: boolean;
  cursor: number | null;
  onCursor: (price: number) => void;
}) {
  const sliderId = useId();
  const curveRows = useMemo(() => scenarioCurveRows(data, shift), [data, shift]);
  const gridRows = useMemo(() => scenarioChartRows(data, shift), [data, shift]);
  const rows: ScenarioCurveRow[] = curveRows ?? gridRows;
  const interactive = curveRows !== null && chosenCursor !== null;
  const expiryOffset = data.dayOffsets[data.dayOffsets.length - 1];
  const maxAbs = Math.max(...data.nodes.map((node) => Math.abs(node.profitLoss)), 1);
  const scale = maxAbs >= 1_000_000 ? 1_000_000 : 1;
  const colorOf = (offset: number, index: number) => seriesColor(offset, index, expiryOffset);
  const config = useMemo<ChartConfig>(() => {
    const entries: ChartConfig = {};
    data.dayOffsets.forEach((offset, index) => {
      entries[scenarioSeriesKey(offset)] = {
        label: scenarioColumnLabel(offset, expiryOffset),
        color: seriesColor(offset, index, expiryOffset),
      };
    });
    return entries;
  }, [data.dayOffsets, expiryOffset]);

  const minPrice = rows[0]?.price ?? data.underlyingPrice;
  const maxPrice = rows[rows.length - 1]?.price ?? data.underlyingPrice;
  // A price chosen before a refresh (change 168 «option-answer-refresh») stays, inside the range of the new curves.
  const cursor =
    chosenCursor === null ? null : Math.min(maxPrice, Math.max(minPrice, chosenCursor));
  const sliderMin = Math.ceil(minPrice);
  const sliderMax = Math.floor(maxPrice);
  const sliderStep = Math.max(1, Math.round((sliderMax - sliderMin) / 300));
  const threshold = data.threshold;
  const thresholdInside =
    threshold != null && threshold.price > minPrice && threshold.price < maxPrice;

  const dragging = useRef(false);
  const priceAt = (event: PointerEvent<HTMLDivElement>) => {
    const rect = event.currentTarget.getBoundingClientRect();
    const ratio = Math.min(1, Math.max(0, (event.clientX - rect.left) / Math.max(rect.width, 1)));
    return Math.round(minPrice + ratio * (maxPrice - minPrice));
  };
  const onPointerDown = (event: PointerEvent<HTMLDivElement>) => {
    dragging.current = true;
    event.currentTarget.setPointerCapture?.(event.pointerId);
    onCursor(priceAt(event));
  };
  const onPointerMove = (event: PointerEvent<HTMLDivElement>) => {
    if (event.pointerType === "mouse" || dragging.current) onCursor(priceAt(event));
  };
  const onPointerEnd = () => {
    dragging.current = false;
  };

  const formatTick = (value: number) =>
    toPersianNumerals(
      (value / scale).toLocaleString("en-US", { maximumFractionDigits: scale > 1 ? 1 : 0 }),
    );

  return (
    <figure className="mt-3 min-w-0" data-testid="scenario-chart">
      <figcaption className="text-xs font-medium text-foreground">
        {OPTION_SCENARIO_LABEL.chartTitle}
      </figcaption>
      <p className="sr-only" data-testid="scenario-chart-summary">
        {scenarioChartSummary(data, shift)}
      </p>
      <ul
        aria-hidden="true"
        className="mt-1.5 flex flex-wrap gap-x-3 gap-y-1 text-[11px] text-muted-foreground"
      >
        {data.dayOffsets.map((offset, index) => (
          <li key={offset} className="inline-flex items-center gap-1.5">
            <span
              className={cn(
                "inline-block w-4 border-t-2",
                offset !== 0 && offset !== expiryOffset && "border-dashed",
              )}
              style={{ borderColor: colorOf(offset, index) }}
            />
            {scenarioColumnLabel(offset, expiryOffset)}
          </li>
        ))}
      </ul>
      <div aria-hidden="true" dir="ltr" className="relative mt-1 min-w-0">
        <ChartContainer
          config={config}
          className={cn("aspect-auto w-full", compact ? "h-48" : "h-56 @min-[34rem]:h-64")}
        >
          <LineChart data={rows} margin={CHART_MARGIN}>
            <CartesianGrid strokeDasharray="3 3" stroke="var(--border)" vertical={false} />
            <XAxis
              dataKey="price"
              type="number"
              domain={["dataMin", "dataMax"]}
              tickFormatter={(value: number) => formatAnalyticsMoney(value)}
              tickLine={false}
              axisLine={false}
              tick={{ fontSize: 10 }}
              minTickGap={24}
            />
            <YAxis
              tickFormatter={formatTick}
              tickLine={false}
              axisLine={false}
              tick={{ fontSize: 10 }}
              width={Y_AXIS_WIDTH}
            />
            {thresholdInside && threshold && (
              <ReferenceArea
                x1={threshold.direction === "at_or_above" ? threshold.price : minPrice}
                x2={threshold.direction === "at_or_above" ? maxPrice : threshold.price}
                fill={
                  threshold.outcome === "full_loss"
                    ? "var(--scenario-loss)"
                    : "var(--muted-foreground)"
                }
                fillOpacity={0.08}
                stroke="none"
                label={{
                  value: OPTION_SCENARIO_THRESHOLD_SHORT[threshold.outcome] ?? "",
                  position: "insideBottom",
                  fontSize: 10,
                  fill: "var(--muted-foreground)",
                }}
              />
            )}
            {thresholdInside && threshold && (
              <ReferenceLine
                x={threshold.price}
                stroke={
                  threshold.outcome === "full_loss"
                    ? "var(--scenario-loss)"
                    : "var(--muted-foreground)"
                }
                strokeDasharray="2 3"
              />
            )}
            <ReferenceLine y={0} stroke="var(--muted-foreground)" strokeOpacity={0.6} />
            <ReferenceLine
              x={data.underlyingPrice}
              stroke="var(--muted-foreground)"
              strokeDasharray="4 3"
              label={{
                value: OPTION_SCENARIO_LABEL.todayPrice,
                position: "top",
                fontSize: 10,
                fill: "var(--muted-foreground)",
              }}
            />
            {!interactive && <Tooltip content={<ChartTooltipBody expiryOffset={expiryOffset} />} />}
            {data.dayOffsets.map((offset) => (
              <Line
                key={offset}
                type="linear"
                dataKey={scenarioSeriesKey(offset)}
                stroke={`var(--color-${scenarioSeriesKey(offset)})`}
                strokeWidth={offset === expiryOffset ? 2.25 : 1.75}
                strokeDasharray={offset === 0 || offset === expiryOffset ? undefined : "5 3"}
                dot={false}
                isAnimationActive={false}
              />
            ))}
            {data.breakEvens.map((price) => (
              <ReferenceDot
                key={`be-${price}`}
                x={price}
                y={0}
                r={4}
                fill="var(--card)"
                stroke={EXPIRY_COLOR}
                strokeWidth={2}
              />
            ))}
            {interactive && cursor !== null && (
              <ReferenceLine x={cursor} stroke="var(--foreground)" strokeWidth={1.5} />
            )}
            {interactive &&
              cursor !== null &&
              data.dayOffsets.map((offset, index) => {
                const value = interpolateScenario(rows, cursor, scenarioSeriesKey(offset));
                return value === null ? null : (
                  <ReferenceDot
                    key={`cursor-${offset}`}
                    x={cursor}
                    y={value}
                    r={3.5}
                    fill={colorOf(offset, index)}
                    stroke="var(--card)"
                    strokeWidth={1.5}
                  />
                );
              })}
          </LineChart>
        </ChartContainer>
        {interactive && (
          <div
            data-testid="scenario-chart-overlay"
            className="absolute inset-y-0 cursor-ew-resize"
            style={{
              left: CHART_MARGIN.left + Y_AXIS_WIDTH,
              right: CHART_MARGIN.right,
              touchAction: "pan-y",
            }}
            onPointerDown={onPointerDown}
            onPointerMove={onPointerMove}
            onPointerUp={onPointerEnd}
            onPointerCancel={onPointerEnd}
            onPointerLeave={onPointerEnd}
          />
        )}
      </div>
      <p className="mt-1 text-[11px] text-muted-foreground">
        {scale > 1 ? OPTION_SCENARIO_LABEL.chartUnitMillion : OPTION_SCENARIO_LABEL.chartUnitRial}؛
        ○ {OPTION_SCENARIO_LABEL.breakEven}
      </p>
      {interactive && cursor !== null && (
        <div className="mt-2" data-testid="scenario-interactive">
          <label htmlFor={sliderId} className="block text-xs text-foreground">
            {OPTION_SCENARIO_LABEL.slider}
            <span className="ms-1 text-[11px] text-muted-foreground">
              {OPTION_SCENARIO_LABEL.readoutHint}
            </span>
          </label>
          <input
            id={sliderId}
            type="range"
            dir="ltr"
            min={sliderMin}
            max={sliderMax}
            step={sliderStep}
            value={Math.min(sliderMax, Math.max(sliderMin, cursor))}
            onChange={(event) => onCursor(Number(event.target.value))}
            aria-valuetext={`${formatAnalyticsMoney(cursor)} ${OPTION_SCENARIO_LABEL.rial}، ${formatScenarioMove(
              Math.abs(cursor / data.underlyingPrice - 1) < 0.0005
                ? 0
                : cursor / data.underlyingPrice - 1,
            )}`}
            data-testid="scenario-slider"
            className="h-11 w-full cursor-pointer accent-[var(--scenario-series-1)]"
          />
          <Readout data={data} rows={rows} price={cursor} />
        </div>
      )}
    </figure>
  );
}

function UnitToggle({ unit, onUnit }: { unit: Unit; onUnit: (unit: Unit) => void }) {
  return (
    <div
      role="group"
      aria-label={OPTION_SCENARIO_LABEL.unitToggle}
      className="inline-flex overflow-hidden rounded-full border border-border text-xs"
      data-testid="scenario-unit-toggle"
    >
      {(["rial", "percent"] as const).map((value) => (
        <button
          key={value}
          type="button"
          aria-pressed={unit === value}
          onClick={() => onUnit(value)}
          className={cn(
            "min-h-8 px-3 py-1 transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
            unit === value
              ? "bg-foreground/10 font-medium text-foreground"
              : "text-muted-foreground hover:text-foreground",
          )}
        >
          {value === "rial" ? OPTION_SCENARIO_LABEL.unitRial : OPTION_SCENARIO_LABEL.unitPercent}
        </button>
      ))}
    </div>
  );
}

function GridTable({
  data,
  shift,
  unit,
  onUnit,
}: {
  data: OptionScenarioAnalysis;
  shift: number;
  unit: Unit;
  onUnit: (unit: Unit) => void;
}) {
  const nodeAt = useMemo(() => scenarioNodeIndex(data), [data]);
  const expiryOffset = data.dayOffsets[data.dayOffsets.length - 1];
  const requested = new Set(data.requestedMoves.map((move) => Math.round(move * 10_000)));
  const threshold = data.threshold;
  const hasPercent = data.nodes.some((node) => node.profitLossPercent != null);
  const showPercent = unit === "percent" && hasPercent;
  const rows = data.moves.map((move) => ({
    move,
    price: nodeAt(move, 0, 0)?.underlyingPrice ?? 0,
    isToday: move === 0,
    isRequested: requested.has(Math.round(move * 10_000)),
    cells: data.dayOffsets.map((offset) => nodeAt(move, offset, shift) ?? nodeAt(move, offset, 0)),
  }));
  const anyInfeasible = rows.some((row) => row.cells.some((cell) => cell?.feasible === false));
  // Rows ascend by price: the marker sits after the last lapsing row of a call, before the first lapsing row of a put.
  const markerIndex = threshold
    ? threshold.direction === "at_or_above"
      ? rows.filter((row) => row.price < threshold.price).length
      : rows.filter((row) => row.price <= threshold.price).length
    : -1;
  const markerText = threshold
    ? `${OPTION_SCENARIO_THRESHOLD_LABEL[threshold.outcome] ?? ""}: ${scenarioThresholdPrice(threshold)} (${scenarioThresholdDistance(threshold)})`
    : "";

  const rowLabel = (row: (typeof rows)[number]) => (
    <>
      <span className="tabular-nums text-foreground">{formatAnalyticsMoney(row.price)}</span>{" "}
      <span className="text-muted-foreground">({formatScenarioMove(row.move)})</span>
      {row.isRequested && (
        <span className="ms-1 rounded border border-foreground/30 px-1 text-[10px] font-medium text-foreground">
          {OPTION_SCENARIO_LABEL.requested}
        </span>
      )}
    </>
  );

  const cellValue = (cell: OptionScenarioNodeView | undefined, offset: number) => {
    if (!cell) return "—";
    const infeasible = cell.feasible === false;
    const lapsed =
      offset === expiryOffset &&
      threshold &&
      scenarioBeyondThreshold(threshold, cell.underlyingPrice);
    // An unreachable cell keeps its sign and figure but drops the gain/loss ink, and carries «*» (not colour alone).
    const ink = infeasible ? "text-muted-foreground" : undefined;
    return (
      <span
        data-feasible={!infeasible}
        title={infeasible ? OPTION_SCENARIO_HEADLINE.notFeasible : undefined}
      >
        {showPercent && cell.profitLossPercent != null ? (
          <SignedPercent value={cell.profitLossPercent} className={ink} />
        ) : (
          <SignedMoney value={cell.profitLoss} className={ink} />
        )}
        {infeasible && (
          <span aria-label={OPTION_SCENARIO_HEADLINE.notFeasible} className="text-muted-foreground">
            *
          </span>
        )}
        {lapsed && threshold && (
          <span className="ms-1 text-[10px] text-muted-foreground">
            ({OPTION_SCENARIO_THRESHOLD_SHORT[threshold.outcome]})
          </span>
        )}
      </span>
    );
  };

  const marker = (as: "row" | "item") =>
    as === "row" ? (
      <tr
        key="threshold"
        data-testid="scenario-threshold-row"
        className="border-b border-border/60"
      >
        <td
          colSpan={data.dayOffsets.length + 1}
          className="px-1 py-1 text-[11px] font-medium text-[var(--scenario-loss)]"
        >
          {markerText}
        </td>
      </tr>
    ) : (
      <li
        key="threshold"
        data-testid="scenario-threshold-item"
        className="rounded-md border border-dashed border-[var(--scenario-loss)]/50 px-2.5 py-1 text-[11px] font-medium text-[var(--scenario-loss)]"
      >
        {markerText}
      </li>
    );

  return (
    <div className="mt-3 min-w-0" data-testid="scenario-grid">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h4 className="text-xs font-medium text-foreground">
          {showPercent ? OPTION_SCENARIO_LABEL.tablePercentTitle : OPTION_SCENARIO_LABEL.tableTitle}
        </h4>
        {hasPercent && <UnitToggle unit={unit} onUnit={onUnit} />}
      </div>
      {shift !== 0 && (
        <p className="mt-0.5 text-[11px] text-muted-foreground">
          {OPTION_SCENARIO_LABEL.volatility} {formatScenarioShift(shift)}؛{" "}
          {OPTION_SCENARIO_LABEL.expiryUnchanged}
        </p>
      )}

      {/* Wide: one table. */}
      <table
        className="mt-1.5 hidden w-full table-fixed border-collapse text-xs @min-[36rem]:table"
        data-testid="scenario-table"
      >
        <thead>
          <tr className="border-b border-border text-muted-foreground">
            <th scope="col" className="w-[32%] px-1 py-1.5 text-start font-medium">
              {OPTION_SCENARIO_LABEL.underlyingPrice}
            </th>
            {data.dayOffsets.map((offset, index) => (
              <th key={offset} scope="col" className="px-1 py-1.5 text-start font-medium">
                {scenarioColumnLabel(offset, expiryOffset)}
                <span className="block text-[10px] font-normal">
                  {formatAnalyticsDate(data.valuationDates[index])}
                </span>
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.flatMap((row, rowIndex) => {
            const line = (
              <tr
                key={row.move}
                className={cn(
                  "border-b border-border/60 last:border-b-0",
                  row.isToday && "bg-muted/50",
                )}
              >
                <th scope="row" className="px-1 py-1.5 text-start font-normal">
                  {rowLabel(row)}
                </th>
                {row.cells.map((cell, index) => (
                  <td key={data.dayOffsets[index]} className="px-1 py-1.5 text-start">
                    {cellValue(cell, data.dayOffsets[index])}
                  </td>
                ))}
              </tr>
            );
            return rowIndex === markerIndex ? [marker("row"), line] : [line];
          })}
          {markerIndex === rows.length && marker("row")}
        </tbody>
      </table>

      {/* Narrow: one card per price. */}
      <ul className="mt-1.5 space-y-1.5 @min-[36rem]:hidden" data-testid="scenario-row-cards">
        {rows.flatMap((row, rowIndex) => {
          const item = (
            <li
              key={row.move}
              className={cn(
                "rounded-md border border-border/70 px-2.5 py-1.5 text-xs",
                row.isToday && "bg-muted/50",
              )}
            >
              <p>{rowLabel(row)}</p>
              <dl className="mt-1 space-y-0.5">
                {row.cells.map((cell, index) => (
                  <div
                    key={data.dayOffsets[index]}
                    className="flex min-w-0 flex-wrap justify-between gap-x-2"
                  >
                    <dt className="text-muted-foreground">
                      {scenarioColumnLabel(data.dayOffsets[index], expiryOffset)}
                    </dt>
                    <dd>{cellValue(cell, data.dayOffsets[index])}</dd>
                  </div>
                ))}
              </dl>
            </li>
          );
          return rowIndex === markerIndex ? [marker("item"), item] : [item];
        })}
        {markerIndex === rows.length && marker("item")}
      </ul>

      {anyInfeasible && (
        <p
          className="mt-1.5 text-[11px] leading-5 text-muted-foreground"
          data-testid="scenario-infeasible-note"
        >
          {OPTION_SCENARIO_LABEL.infeasibleNote}
        </p>
      )}
      {data.bandStatus === "earlier_day" && (
        <p className="mt-1 text-[11px] leading-5 text-muted-foreground">
          {OPTION_SCENARIO_LABEL.bandEarlierDay}
        </p>
      )}
    </div>
  );
}

/** The cursor starts at the first requested price, else at today's price. */
function initialCursor(data: OptionScenarioAnalysis): number | null {
  if (!data.curveMoves?.length || !data.curves?.length) return null;
  const requested = data.headline?.find((line) => line.kind === "requested");
  return Math.round(requested?.underlyingPrice ?? data.underlyingPrice);
}

/**
 * Change «option-answer-refresh»: in a conversation of the viewer the scenario can be valued again without a charge,
 * for the same position (side, quantity, the entry price the person gave) and the same asked changes, target prices,
 * days and volatility shifts. The volatility tab, percent or amount, and the price under the cursor stay as chosen.
 * The time beside the button is that of the order book.
 */
export function OptionScenarioCard({ data }: { data: OptionScenarioAnalysis }) {
  return (
    <OptionAnswerRefreshBoundary
      saved={data}
      capability="optionScenario"
      pick={(payload) =>
        payload.optionAnalytics?.kind === "Scenario" ? payload.optionAnalytics.scenario : null
      }
      dataTimeOf={optionScenarioDataTime}
    >
      {(shown, refresh) => <OptionScenarioCardView data={shown} refresh={refresh} />}
    </OptionAnswerRefreshBoundary>
  );
}

function OptionScenarioCardView({
  data,
  refresh: offeredRefresh,
}: {
  data: OptionScenarioAnalysis;
  refresh: OptionAnswerRefreshView | null;
}) {
  const compact = useAnswerDensity() === "compact";
  // A picture of the answer is a record of what is on screen; it carries no control.
  const refresh = useIsAnswerPicture() ? null : offeredRefresh;
  const titleId = useId();
  const [chosenShift, setShift] = useState(0);
  // The owner's choice (2026-11-29): the table opens in percent; a version-2 payload has no percent and stays in rial.
  const [unit, setUnit] = useState<Unit>("percent");
  const [chosenCursor, setCursor] = useState<number | null>(() => initialCursor(data));
  // After a refresh the chosen tab and price stay; a tab the new answer lacks falls back to the current volatility.
  const shift = data.volatilityShifts.some((value) => Math.abs(value - chosenShift) < 1e-9)
    ? chosenShift
    : 0;
  const cursor = chosenCursor ?? initialCursor(data);
  const expiryOffset = data.dayOffsets[data.dayOffsets.length - 1];
  const reach = scenarioReachRows(data);
  const dataTime = formatOptionDateTime(data.inputs.orderBookObservedAt);
  const version3 = data.bandStatus != null;
  const feasibilityKnown = scenarioFeasibilityKnown(data);
  const { minimum, maximum } = scenarioExtremes(data, shift);
  const threshold = data.threshold;

  const extremeValue = (node: OptionScenarioNodeView) => (
    <>
      <SignedMoney value={node.profitLoss} /> {OPTION_SCENARIO_LABEL.rial}
      {node.profitLossPercent != null && (
        <span className="ms-1 text-xs font-normal">
          (<SignedPercent value={node.profitLossPercent} />)
        </span>
      )}
    </>
  );

  return (
    <section
      aria-labelledby={titleId}
      data-testid="option-scenario-card"
      className="@container w-full rounded-2xl border border-border bg-card p-4 text-card-foreground sm:p-5"
    >
      <header className="flex flex-col gap-1">
        <h3 id={titleId} className="text-sm font-semibold text-foreground">
          {OPTION_SCENARIO_TITLE} {toPersianDigits(data.contractSymbol)}
        </h3>
        <p className="text-xs leading-6 text-muted-foreground">
          {OPTION_SCENARIO_POSITION_TEXT[data.position] ?? data.position}{" "}
          <span className="text-foreground">{toPersianDigits(data.quantity)}</span>{" "}
          {OPTION_SCENARIO_LABEL.contracts}، {OPTION_ANALYTICS_SIDE_TEXT[data.side]}{" "}
          {data.underlyingSymbol}، {OPTION_ANALYTICS_LABEL.strike}{" "}
          <span className="tabular-nums text-foreground">
            {formatAnalyticsMoney(data.strikePrice)}
          </span>
          ، {OPTION_ANALYTICS_LABEL.expiry} {formatAnalyticsDate(data.expiryDate)} (
          {toPersianDigits(data.daysToExpiry)} {OPTION_ANALYTICS_LABEL.days})
        </p>
        <p className="text-xs leading-6 text-muted-foreground">
          {OPTION_ANALYTICS_LABEL.underlyingPrice}:{" "}
          <span className="tabular-nums text-foreground">
            {formatAnalyticsMoney(data.underlyingPrice)}
          </span>{" "}
          ریال (
          {formatOptionDateTime(data.underlyingObservedAt) ??
            formatAnalyticsDate(data.underlyingTradingDate)}
          ){" | "}
          {OPTION_SCENARIO_LABEL.entryPrice}:{" "}
          <span className="tabular-nums text-foreground">
            {formatAnalyticsMoney(data.entryPrice)}
          </span>{" "}
          ({OPTION_SCENARIO_ENTRY_SOURCE_TEXT[data.entryPriceSource] ?? data.entryPriceSource})
          {data.shareEntryPrice != null && (
            <>
              {" | "}
              {OPTION_SCENARIO_LABEL.shareEntryPrice}:{" "}
              <span className="tabular-nums text-foreground">
                {formatAnalyticsMoney(data.shareEntryPrice)}
              </span>
            </>
          )}
        </p>
      </header>

      {refresh && (
        <div className="mt-2">
          <OptionAnswerRefreshControl refresh={refresh} dataTime={dataTime} />
          <OptionAnswerRefreshStatus refresh={refresh} />
        </div>
      )}

      <Headline data={data} />
      <Flags flags={data.flags} />

      <dl
        className={cn(
          "mt-3 grid grid-cols-2 gap-1.5",
          !compact &&
            (version3
              ? "@min-[34rem]:grid-cols-3 @min-[52rem]:grid-cols-5"
              : "@min-[34rem]:grid-cols-4"),
        )}
        data-testid="scenario-summary"
      >
        <Tile label={OPTION_SCENARIO_LABEL.breakEven}>
          {data.breakEvens.length === 0
            ? "—"
            : data.breakEvens.map(formatAnalyticsMoney).join(" و ")}
        </Tile>
        {threshold && (
          <Tile
            label={OPTION_SCENARIO_THRESHOLD_LABEL[threshold.outcome] ?? ""}
            note={
              <>
                {scenarioThresholdDistance(threshold)}؛{" "}
                {fillWording(
                  OPTION_SCENARIO_THRESHOLD_OUTCOME[threshold.outcome] ?? "",
                  formatAnalyticsMoney(data.capital?.amount ?? 0),
                )}
              </>
            }
            testId="scenario-threshold"
          >
            {scenarioThresholdPrice(threshold)}
          </Tile>
        )}
        <Tile
          label={
            feasibilityKnown ? OPTION_SCENARIO_LABEL.minimumFeasible : OPTION_SCENARIO_LABEL.minimum
          }
          note={nodeLabel(minimum, expiryOffset)}
          testId="scenario-minimum"
        >
          {extremeValue(minimum)}
        </Tile>
        <Tile
          label={
            feasibilityKnown ? OPTION_SCENARIO_LABEL.maximumFeasible : OPTION_SCENARIO_LABEL.maximum
          }
          note={nodeLabel(maximum, expiryOffset)}
          testId="scenario-maximum"
        >
          {extremeValue(maximum)}
        </Tile>
        <Tile
          label={
            version3 ? OPTION_SCENARIO_LABEL.sessionsToReach : OPTION_SCENARIO_LABEL.daysToReach
          }
        >
          {data.daysToReachMissing ? (
            <span
              className="block text-[11px] font-normal leading-5 text-muted-foreground"
              data-testid="band-unknown"
            >
              {OPTION_SCENARIO_BAND_UNKNOWN}
            </span>
          ) : reach.length === 0 ? (
            "—"
          ) : (
            <ul className="space-y-0.5 text-xs font-normal" data-testid="days-to-reach">
              {reach.map((item) => (
                <li key={item.move}>
                  {formatScenarioMove(item.move)}:{" "}
                  {version3 && item.tradingDays === 0 ? (
                    <span className="font-medium">{OPTION_SCENARIO_LABEL.reachableToday}</span>
                  ) : (
                    <>
                      <span className="font-medium">{toPersianDigits(item.tradingDays)}</span>{" "}
                      {version3 ? OPTION_SCENARIO_LABEL.sessions : OPTION_ANALYTICS_LABEL.days}
                    </>
                  )}
                </li>
              ))}
            </ul>
          )}
        </Tile>
      </dl>

      <ShiftTabs shifts={data.volatilityShifts} selected={shift} onSelect={setShift} />
      <PayoffChart
        data={data}
        shift={shift}
        compact={compact}
        cursor={cursor}
        onCursor={setCursor}
      />
      <GridTable data={data} shift={shift} unit={unit} onUnit={setUnit} />

      <footer className="mt-4 space-y-1.5 border-t border-border pt-3 text-xs leading-6 text-muted-foreground">
        <p>
          {OPTION_SCENARIO_LABEL.volatility}: {formatAnalyticsPercent(data.volatility)} (
          {OPTION_SCENARIO_VOLATILITY_SOURCE_TEXT[data.volatilitySource] ?? data.volatilitySource})،{" "}
          {scenarioFeesText(data.inputs)}
        </p>
        {data.stance === "covered" && <p>{OPTION_SCENARIO_SHARE_LEG_NOTE}</p>}
        <p data-testid="scenario-inputs">
          {version3 ? scenarioInputsText(data.inputs) : optionAnalyticsInputsText(data.inputs)}
        </p>
        {dataTime && !refresh && (
          <p>
            {OPTION_ANALYTICS_LABEL.dataTime}: {dataTime}
          </p>
        )}
        <p>{OPTION_SCENARIO_EXERCISE_NOTE}</p>
        <p>{OPTION_SCENARIO_NOTE}</p>
        <p>{OPTION_ANALYTICS_DISCLAIMER}</p>
        <OptionGuideLink kind="scenario" />
      </footer>
    </section>
  );
}
