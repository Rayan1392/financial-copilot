import { useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { useUnitText } from "@/components/app/hedge-unit";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import { fillWording } from "@/lib/chat/option-analytics";
import { formatOptionCount, formatOptionPercent } from "@/lib/chat/option-comparison";
import {
  OPTION_HEDGE,
  baselineText,
  costText,
  coverageText,
  formatToman,
  frontierCertificationText,
  frontierSampleLabel,
  listedFrontierPoints,
  marginalCostPerPercent,
  outcomeText,
  type OptionHedgeAnalysis,
  type OptionHedgeExpiryView,
  type OptionHedgeResultView,
} from "@/lib/chat/option-hedge";
import {
  formatPercentTick,
  formatTomanTick,
  frontierChartData,
  linearScale,
  pointKey,
  type FrontierChartPoint,
} from "@/lib/chat/option-hedge-frontier-chart";
import { cn } from "@/lib/utils";

/*
 * Feature 188 change «frontier-chart-redesign»: insurance cost against maximum capital loss for the open expiry. The
 * x-axis is the point's required budget in toman, the y-axis its maximum net loss at expiry in percent of today's
 * value; both are linear and start from the server's values. Certified points are solid, approximate points hollow,
 * the dashed line only joins neighbours in cost order. The unhedged loss is a baseline at cost 0, pinned to the top
 * edge when it lies above the scale (OQ-426). Nothing is selected at first (OQ-427). Solver terms live under
 * «جزئیات فنی». The figures are the engine's; this component only draws them.
 */

const NARROW_HEIGHT = 240;
const WIDE_HEIGHT = 300;
const WIDE_FROM = 520;
const TOOLTIP_WIDTH = 224;
const MARGIN = { top: 22, right: 16, bottom: 46, left: 56 };

function useWidth() {
  const ref = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(360);
  useEffect(() => {
    const element = ref.current;
    if (!element || typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(([entry]) => {
      const next = Math.round(entry.contentRect.width);
      if (next > 0) setWidth(next);
    });
    observer.observe(element);
    return () => observer.disconnect();
  }, []);
  return { ref, width };
}

export function OptionHedgeFrontierChart({
  analysis,
  expiry,
  renderSelected,
}: {
  analysis: Pick<OptionHedgeAnalysis, "holding" | "underlyingPrice" | "unhedged">;
  expiry: OptionHedgeExpiryView;
  renderSelected: (title: string, statement: string, result: OptionHedgeResultView) => ReactNode;
}) {
  const picture = useIsAnswerPicture();
  const titleId = useId();
  const { ref, width } = useWidth();
  const [hovered, setHovered] = useState<string | null>(null);
  const [selected, setSelected] = useState<string | null>(null);
  const data = frontierChartData(analysis, expiry);
  if (data.points.length === 0) return null;

  const wide = width >= WIDE_FROM;
  const height = wide ? WIDE_HEIGHT : NARROW_HEIGHT;
  const radius = wide ? 5 : 4;
  const plotRight = width - MARGIN.right;
  const plotBottom = height - MARGIN.bottom;
  const x = linearScale([0, data.xMax], [MARGIN.left, plotRight]);
  const y = linearScale([data.yMin, data.yMax], [plotBottom, MARGIN.top]);
  const byKey = new Map(data.points.map((point) => [point.key, point]));
  const active = (hovered && byKey.get(hovered)) || (selected && byKey.get(selected)) || null;
  const chosen = selected ? (byKey.get(selected) ?? null) : null;
  const listed = listedFrontierPoints(expiry);
  const unhedged = data.unhedged;
  const unhedgedY = unhedged
    ? data.unhedgedAboveScale
      ? MARGIN.top - 10
      : y(unhedged.lossPercent)
    : 0;

  const choose = (key: string) => setSelected((current) => (current === key ? null : key));
  const onKey = (event: KeyboardEvent, key: string) => {
    if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      choose(key);
    }
  };

  return (
    <div className="mt-4" data-testid="hedge-frontier">
      <h5 id={titleId} className="text-xs font-medium text-foreground">
        {OPTION_HEDGE.chartTitle}
      </h5>
      <div ref={ref} className="relative mt-2 w-full" dir="ltr">
        <svg
          width={width}
          height={height}
          viewBox={`0 0 ${width} ${height}`}
          className="block w-full overflow-visible"
          role="group"
          aria-labelledby={titleId}
          aria-description={fillWording(
            OPTION_HEDGE.chartPointsAria,
            formatOptionCount(data.points.length),
          )}
          data-testid="hedge-frontier-chart"
        >
          {data.yTicks.map((tick) => (
            <g key={`y${tick}`} data-testid="hedge-chart-ytick">
              <line
                x1={MARGIN.left}
                x2={plotRight}
                y1={y(tick)}
                y2={y(tick)}
                className={tick === 0 ? "stroke-muted-foreground/60" : "stroke-border"}
                strokeWidth={1}
              />
              <text
                x={MARGIN.left - 6}
                y={y(tick)}
                dy="0.32em"
                textAnchor="end"
                className="fill-muted-foreground text-[10px] tabular-nums"
              >
                {formatPercentTick(tick)}
              </text>
            </g>
          ))}
          {data.xTicks.map((tick, index) => (
            <g key={`x${tick}`} data-testid="hedge-chart-xtick">
              <line
                x1={x(tick)}
                x2={x(tick)}
                y1={MARGIN.top}
                y2={plotBottom}
                className="stroke-border"
                strokeWidth={1}
              />
              <text
                x={x(tick)}
                y={plotBottom + 14}
                // Right-to-left text: «end» is the left edge, «start» the right edge. The first and last
                // labels stay inside the chart's width.
                direction="rtl"
                textAnchor={
                  index === 0 ? "end" : index === data.xTicks.length - 1 ? "start" : "middle"
                }
                className="fill-muted-foreground text-[10px] tabular-nums"
              >
                {formatTomanTick(tick)}
              </text>
            </g>
          ))}
          <text
            x={(MARGIN.left + plotRight) / 2}
            y={height - 8}
            textAnchor="middle"
            className="fill-foreground text-[11px]"
            data-testid="hedge-chart-axis-x"
          >
            {OPTION_HEDGE.chartAxisX}
          </text>
          <text
            transform={`translate(12 ${(MARGIN.top + plotBottom) / 2}) rotate(-90)`}
            textAnchor="middle"
            className="fill-foreground text-[11px]"
            data-testid="hedge-chart-axis-y"
          >
            {OPTION_HEDGE.chartAxisY}
          </text>

          {unhedged && (
            <g data-testid="hedge-chart-unhedged">
              <title>
                {`${OPTION_HEDGE.chartUnhedged}: ${OPTION_HEDGE.chartCost} ${formatToman(0)}؛ ${OPTION_HEDGE.chartMaxLoss} ${formatToman(unhedged.lossRial)} (${formatOptionPercent(unhedged.lossPercent / 100)})`}
              </title>
              <line
                x1={MARGIN.left}
                x2={plotRight}
                y1={unhedgedY}
                y2={unhedgedY}
                className="stroke-muted-foreground/50"
                strokeDasharray="2 4"
                strokeWidth={1}
              />
              <rect
                x={x(0) - 4.5}
                y={unhedgedY - 4.5}
                width={9}
                height={9}
                transform={`rotate(45 ${x(0)} ${unhedgedY})`}
                className="fill-muted-foreground"
              />
              {data.unhedgedAboveScale && (
                <path
                  d={`M ${x(0) + 12} ${unhedgedY + 4} l 4 -7 l 4 7`}
                  className="fill-none stroke-muted-foreground"
                  strokeWidth={1.5}
                />
              )}
              <text
                x={x(0) + 26}
                y={unhedgedY}
                dy="0.32em"
                direction="rtl"
                textAnchor="end"
                paintOrder="stroke"
                strokeWidth={4}
                className="fill-muted-foreground stroke-card text-[10px]"
              >
                {fillWording(
                  OPTION_HEDGE.chartUnhedgedMarker,
                  formatPercentTick(unhedged.lossPercent),
                )}
              </text>
            </g>
          )}

          <polyline
            points={data.points
              .map((point) => `${x(point.costToman)},${y(point.lossPercent)}`)
              .join(" ")}
            className="fill-none stroke-emerald/70"
            strokeDasharray="4 4"
            strokeWidth={1.5}
            data-testid="hedge-chart-connector"
          />

          {/* Larger transparent targets for touch, under the visible points so each point keeps its own. */}
          {!picture &&
            data.points.map((point) => (
              <circle
                key={`hit-${point.key}`}
                cx={x(point.costToman)}
                cy={y(point.lossPercent)}
                r={14}
                className="fill-transparent"
                aria-hidden="true"
                onMouseEnter={() => setHovered(point.key)}
                onMouseLeave={() => setHovered(null)}
                onClick={() => choose(point.key)}
              />
            ))}

          {data.points.map((point) => {
            const isChosen = point.key === selected;
            const label = `${frontierSampleLabel(point.source)}: ${tooltipLines(
              point,
              data.todayValueRial,
            )
              .map(([name, value]) => `${name} ${value}`)
              .join("؛ ")}`;
            return (
              <g key={point.key}>
                {isChosen && (
                  <circle
                    cx={x(point.costToman)}
                    cy={y(point.lossPercent)}
                    r={radius + 4}
                    className="fill-none stroke-foreground"
                    strokeWidth={1.5}
                  />
                )}
                <circle
                  cx={x(point.costToman)}
                  cy={y(point.lossPercent)}
                  r={radius}
                  data-certified={point.certified}
                  data-key={point.key}
                  className={cn(
                    "stroke-emerald",
                    point.certified ? "fill-emerald" : "fill-card",
                    !picture && "cursor-pointer outline-none focus-visible:stroke-foreground",
                  )}
                  strokeWidth={2}
                  {...(picture
                    ? {}
                    : {
                        role: "button",
                        tabIndex: 0,
                        "aria-label": label,
                        "aria-pressed": isChosen,
                        onMouseEnter: () => setHovered(point.key),
                        onMouseLeave: () => setHovered(null),
                        onFocus: () => setHovered(point.key),
                        onBlur: () => setHovered(null),
                        onClick: () => choose(point.key),
                        onKeyDown: (event: KeyboardEvent) => onKey(event, point.key),
                      })}
                />
              </g>
            );
          })}
        </svg>

        {!picture && active && (
          <Tooltip
            point={active}
            todayValueRial={data.todayValueRial}
            left={x(active.costToman)}
            top={y(active.lossPercent)}
            width={width}
            height={height}
          />
        )}
      </div>

      <ul className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-[11px] leading-5 text-muted-foreground">
        <li className="flex items-center gap-1.5">
          <span className="inline-block size-2.5 rounded-full border-2 border-emerald bg-emerald" />
          {OPTION_HEDGE.chartLegendSolid}
        </li>
        <li className="flex items-center gap-1.5">
          <span className="inline-block size-2.5 rounded-full border-2 border-emerald bg-card" />
          {OPTION_HEDGE.chartLegendHollow}
        </li>
        {unhedged && (
          <li className="flex items-center gap-1.5">
            <span className="inline-block size-2 rotate-45 bg-muted-foreground" />
            {OPTION_HEDGE.chartUnhedged}
          </li>
        )}
        <li className="basis-full">{OPTION_HEDGE.chartLegendDashed}</li>
      </ul>

      {!picture && (
        <>
          {listed.length > 0 && (
            <div className="mt-2" data-testid="hedge-chart-chips">
              <p className="text-[11px] text-muted-foreground">{OPTION_HEDGE.chartQuickSelect}</p>
              <div className="mt-1 flex flex-wrap gap-1.5">
                {listed.map((point) => {
                  const key = pointKey(point);
                  return (
                    <button
                      key={key}
                      type="button"
                      aria-pressed={selected === key}
                      onClick={() => choose(key)}
                      className={cn(
                        "rounded-full border px-2.5 py-0.5 text-[11px]",
                        selected === key
                          ? "border-emerald bg-emerald-soft text-foreground"
                          : "border-border text-muted-foreground hover:text-foreground",
                      )}
                    >
                      {frontierSampleLabel(point)}
                    </button>
                  );
                })}
              </div>
            </div>
          )}
          <div className="mt-2" data-testid="hedge-chart-selection" aria-live="polite">
            {chosen ? (
              renderSelected(
                `${OPTION_HEDGE.chartSelected} (${frontierSampleLabel(chosen.source)})`,
                chosen.certified
                  ? OPTION_HEDGE.chartPointCertified
                  : frontierCertificationText(chosen.source),
                chosen.source.result,
              )
            ) : (
              <p className="text-[11px] text-muted-foreground">{OPTION_HEDGE.chartSelectHint}</p>
            )}
          </div>
        </>
      )}

      <TechnicalDetails
        expiry={expiry}
        certified={data.certifiedCount}
        approximate={data.approximateCount}
      />
    </div>
  );
}

function tooltipLines(point: FrontierChartPoint, todayValueRial: number): [string, string][] {
  const lines: [string, string][] = [[OPTION_HEDGE.chartCost, formatToman(point.costRial)]];
  if (point.lossRial >= 0) {
    lines.push([
      OPTION_HEDGE.chartMaxLoss,
      `${formatToman(point.lossRial)} (${formatOptionPercent(point.lossPercent / 100)})`,
    ]);
  } else {
    lines.push([
      OPTION_HEDGE.chartMaxGain,
      `${formatToman(-point.lossRial)} (${formatOptionPercent(-point.lossPercent / 100)})`,
    ]);
  }

  if (point.entry) lines.push([OPTION_HEDGE.chartMaxLossEntry, outcomeText(point.entry)]);
  if (todayValueRial > 0)
    lines.push([OPTION_HEDGE.chartMinimumNetValue, formatToman(point.minimumNetValueRial)]);
  lines.push([OPTION_HEDGE.chartCoverage, formatOptionPercent(point.coverage)]);
  return lines;
}

function Tooltip({
  point,
  todayValueRial,
  left,
  top,
  width,
  height,
}: {
  point: FrontierChartPoint;
  todayValueRial: number;
  left: number;
  top: number;
  width: number;
  height: number;
}) {
  // Next to the point, kept inside the chart's width.
  const tooltipWidth = Math.min(TOOLTIP_WIDTH, width);
  const preferred = left > width / 2 ? left - tooltipWidth + 8 : left - 8;
  const x = Math.min(Math.max(0, preferred), width - tooltipWidth);
  return (
    <div
      role="tooltip"
      dir="rtl"
      data-testid="hedge-chart-tooltip"
      className="pointer-events-none absolute z-10 rounded-lg border border-border bg-popover p-2 text-[11px] leading-5 text-popover-foreground shadow-md"
      style={{
        // Below a point in the upper half, above one in the lower half, so the point stays visible.
        ...(top > height / 2 ? { bottom: height - top + 12 } : { top: top + 12 }),
        left: x,
        width: tooltipWidth,
      }}
    >
      <p className="font-medium text-foreground">
        {frontierSampleLabel(point.source)}
        {!point.certified && (
          <span className="ms-1 text-muted-foreground">({OPTION_HEDGE.chartLegendHollow})</span>
        )}
      </p>
      <dl>
        {tooltipLines(point, todayValueRial).map(([name, value]) => (
          <div key={name} className="flex flex-wrap justify-between gap-x-2">
            <dt className="text-muted-foreground">{name}</dt>
            <dd className="ms-auto whitespace-nowrap tabular-nums">{value}</dd>
          </div>
        ))}
      </dl>
    </div>
  );
}

/** The solver terms, certification and gaps, and the six listed points with marginal cost (moved from the old chart). */
function TechnicalDetails({
  expiry,
  certified,
  approximate,
}: {
  expiry: OptionHedgeExpiryView;
  certified: number;
  approximate: number;
}) {
  const unit = useUnitText();
  const picture = useIsAnswerPicture();
  const points = listedFrontierPoints(expiry);
  return (
    <details
      className="mt-3 rounded-xl border border-border p-2 text-xs"
      open={picture}
      data-testid="hedge-technical"
    >
      <summary className="cursor-pointer font-medium text-foreground">
        {OPTION_HEDGE.technicalDetails}
      </summary>
      <div className="mt-2 space-y-1 leading-6">
        <p className="font-medium text-foreground">{OPTION_HEDGE.frontierTitle}</p>
        <p className="text-muted-foreground">{OPTION_HEDGE.technicalSampling}</p>
        <p className="text-muted-foreground">
          {OPTION_HEDGE.frontierLegend}{" "}
          {fillWording(
            OPTION_HEDGE.technicalCounts,
            formatOptionCount(certified),
            formatOptionCount(approximate),
          )}
        </p>
        <ul className="space-y-1">
          {points.map((point, index) => {
            const marginal = marginalCostPerPercent(points, index);
            return (
              <li key={pointKey(point)} data-testid="hedge-frontier-point">
                <span className="font-medium text-foreground">{frontierSampleLabel(point)}: </span>
                {costText(point.result)}؛{" "}
                {point.result.outcomes
                  .map((outcome) => `${baselineText(outcome.baseline)}: ${outcomeText(outcome)}`)
                  .join("؛ ")}
                ؛ {unit(coverageText(point.result))}
                {marginal != null &&
                  `؛ ${fillWording(OPTION_HEDGE.marginalCost, formatToman(marginal))}`}
                <span className="block text-[11px] text-muted-foreground">
                  {frontierCertificationText(point)}
                </span>
              </li>
            );
          })}
        </ul>
        {expiry.undeterminedSamples > 0 && (
          <p className="text-[11px] text-muted-foreground">
            {fillWording(
              OPTION_HEDGE.undeterminedSamples,
              formatOptionCount(expiry.undeterminedSamples),
            )}
          </p>
        )}
      </div>
    </details>
  );
}
