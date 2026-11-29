import { useId, useMemo, useState, type ReactNode } from "react";
import { AlertTriangle } from "lucide-react";
import {
  CartesianGrid,
  Line,
  LineChart,
  ReferenceDot,
  ReferenceLine,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";
import { useAnswerDensity } from "@/components/app/answer-density";
import { ChartContainer, type ChartConfig } from "@/components/ui/chart";
import {
  OPTION_ANALYTICS_DISCLAIMER,
  OPTION_ANALYTICS_LABEL,
  OPTION_ANALYTICS_SIDE_TEXT,
  OPTION_SCENARIO_BAND_UNKNOWN,
  OPTION_SCENARIO_ENTRY_SOURCE_TEXT,
  OPTION_SCENARIO_LABEL,
  OPTION_SCENARIO_NOTE,
  OPTION_SCENARIO_POSITION_TEXT,
  OPTION_SCENARIO_SHARE_LEG_NOTE,
  OPTION_SCENARIO_TITLE,
  OPTION_SCENARIO_VOLATILITY_SOURCE_TEXT,
  formatAnalyticsDate,
  formatAnalyticsMoney,
  formatAnalyticsPercent,
  formatScenarioMove,
  formatScenarioShift,
  formatSignedMoney,
  optionAnalyticsInputsText,
  optionFlagText,
  profitLossTone,
  scenarioChartRows,
  scenarioChartSummary,
  scenarioColumnLabel,
  scenarioFeesText,
  scenarioNodeIndex,
  scenarioReachRows,
  scenarioSeriesKey,
  type OptionScenarioAnalysis,
  type OptionScenarioNodeView,
} from "@/lib/chat/option-analytics";
import { formatOptionDateTime } from "@/lib/chat/option-comparison";
import { toPersianDigits, toPersianNumerals } from "@/lib/format/persian";
import { cn } from "@/lib/utils";

/*
 * Feature 171 scenario card: the P&L grid of one option position over underlying price, valuation date and volatility
 * shift. The server computes and rounds every figure; this component lays them out. Profit and loss are told by sign
 * and text as well as colour; the chart has a text summary and the table is its full text alternative. Nothing scrolls
 * sideways: below the container breakpoint the table becomes one card per price (container queries).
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

const seriesColor = (offset: number, index: number, expiryOffset: number) =>
  offset === expiryOffset ? EXPIRY_COLOR : SERIES_COLORS[Math.min(index, SERIES_COLORS.length - 1)];

const toneClass: Record<ReturnType<typeof profitLossTone>, string> = {
  gain: "text-[var(--scenario-gain)]",
  loss: "text-[var(--scenario-loss)]",
  flat: "text-foreground",
};

function SignedMoney({ value, className }: { value: number; className?: string }) {
  return (
    <span dir="ltr" className={cn("tabular-nums", toneClass[profitLossTone(value)], className)}>
      {formatSignedMoney(value)}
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

function Tile({ label, children, note }: { label: string; children: ReactNode; note?: ReactNode }) {
  return (
    <div className="min-w-0 rounded-md bg-muted/50 px-2.5 py-2">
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

function PayoffChart({
  data,
  shift,
  compact,
}: {
  data: OptionScenarioAnalysis;
  shift: number;
  compact: boolean;
}) {
  const rows = useMemo(() => scenarioChartRows(data, shift), [data, shift]);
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
      <div aria-hidden="true" dir="ltr" className="mt-1 min-w-0">
        <ChartContainer
          config={config}
          className={cn("aspect-auto w-full", compact ? "h-48" : "h-56 @min-[34rem]:h-64")}
        >
          <LineChart data={rows} margin={{ top: 22, right: 12, left: 0, bottom: 4 }}>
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
              width={44}
            />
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
            <Tooltip content={<ChartTooltipBody expiryOffset={expiryOffset} />} />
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
          </LineChart>
        </ChartContainer>
      </div>
      <p className="mt-1 text-[11px] text-muted-foreground">
        {scale > 1 ? OPTION_SCENARIO_LABEL.chartUnitMillion : OPTION_SCENARIO_LABEL.chartUnitRial}؛
        ○ {OPTION_SCENARIO_LABEL.breakEven}
      </p>
    </figure>
  );
}

function GridTable({ data, shift }: { data: OptionScenarioAnalysis; shift: number }) {
  const nodeAt = useMemo(() => scenarioNodeIndex(data), [data]);
  const expiryOffset = data.dayOffsets[data.dayOffsets.length - 1];
  const requested = new Set(data.requestedMoves.map((move) => Math.round(move * 10_000)));
  const rows = data.moves.map((move) => ({
    move,
    price: nodeAt(move, 0, 0)?.underlyingPrice ?? 0,
    isToday: move === 0,
    isRequested: requested.has(Math.round(move * 10_000)),
    cells: data.dayOffsets.map((offset) => nodeAt(move, offset, shift) ?? nodeAt(move, offset, 0)),
  }));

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

  return (
    <div className="mt-3 min-w-0" data-testid="scenario-grid">
      <h4 className="text-xs font-medium text-foreground">{OPTION_SCENARIO_LABEL.tableTitle}</h4>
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
          {rows.map((row) => (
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
                  {cell ? <SignedMoney value={cell.profitLoss} /> : "—"}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>

      {/* Narrow: one card per price. */}
      <ul className="mt-1.5 space-y-1.5 @min-[36rem]:hidden" data-testid="scenario-row-cards">
        {rows.map((row) => (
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
                  <dd>{cell ? <SignedMoney value={cell.profitLoss} /> : "—"}</dd>
                </div>
              ))}
            </dl>
          </li>
        ))}
      </ul>
    </div>
  );
}

export function OptionScenarioCard({ data }: { data: OptionScenarioAnalysis }) {
  const compact = useAnswerDensity() === "compact";
  const titleId = useId();
  const [shift, setShift] = useState(0);
  const expiryOffset = data.dayOffsets[data.dayOffsets.length - 1];
  const reach = scenarioReachRows(data);
  const dataTime = formatOptionDateTime(data.inputs.orderBookObservedAt);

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

      <Flags flags={data.flags} />

      <dl
        className={cn("mt-3 grid grid-cols-2 gap-1.5", !compact && "@min-[34rem]:grid-cols-4")}
        data-testid="scenario-summary"
      >
        <Tile label={OPTION_SCENARIO_LABEL.breakEven}>
          {data.breakEvens.length === 0
            ? "—"
            : data.breakEvens.map(formatAnalyticsMoney).join(" و ")}
        </Tile>
        <Tile label={OPTION_SCENARIO_LABEL.minimum} note={nodeLabel(data.minimum, expiryOffset)}>
          <SignedMoney value={data.minimum.profitLoss} /> {OPTION_SCENARIO_LABEL.rial}
        </Tile>
        <Tile label={OPTION_SCENARIO_LABEL.maximum} note={nodeLabel(data.maximum, expiryOffset)}>
          <SignedMoney value={data.maximum.profitLoss} /> {OPTION_SCENARIO_LABEL.rial}
        </Tile>
        <Tile label={OPTION_SCENARIO_LABEL.daysToReach}>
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
                  <span className="font-medium">{toPersianDigits(item.tradingDays)}</span>{" "}
                  {OPTION_ANALYTICS_LABEL.days}
                </li>
              ))}
            </ul>
          )}
        </Tile>
      </dl>

      <ShiftTabs shifts={data.volatilityShifts} selected={shift} onSelect={setShift} />
      <PayoffChart data={data} shift={shift} compact={compact} />
      <GridTable data={data} shift={shift} />

      <footer className="mt-4 space-y-1.5 border-t border-border pt-3 text-xs leading-6 text-muted-foreground">
        <p>
          {OPTION_SCENARIO_LABEL.volatility}: {formatAnalyticsPercent(data.volatility)} (
          {OPTION_SCENARIO_VOLATILITY_SOURCE_TEXT[data.volatilitySource] ?? data.volatilitySource})،{" "}
          {scenarioFeesText(data.inputs)}
        </p>
        {data.stance === "covered" && <p>{OPTION_SCENARIO_SHARE_LEG_NOTE}</p>}
        <p>{optionAnalyticsInputsText(data.inputs)}</p>
        {dataTime && (
          <p>
            {OPTION_ANALYTICS_LABEL.dataTime}: {dataTime}
          </p>
        )}
        <p>{OPTION_SCENARIO_NOTE}</p>
        <p>{OPTION_ANALYTICS_DISCLAIMER}</p>
      </footer>
    </section>
  );
}
