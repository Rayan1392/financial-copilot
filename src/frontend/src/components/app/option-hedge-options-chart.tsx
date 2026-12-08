import { useEffect, useId, useRef, useState, type KeyboardEvent } from "react";
import { useUnitText } from "@/components/app/hedge-unit";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import { fillWording } from "@/lib/chat/option-analytics";
import {
  formatPercentTick,
  formatTomanTick,
  linearScale,
  niceTicks,
} from "@/lib/chat/option-hedge-frontier-chart";
import {
  HEDGE_INSIGHT,
  HEDGE_VERDICT,
  formatPercentShort,
  formatTomanShort,
  type OptionHedgePlanView,
} from "@/lib/chat/option-hedge-insight";
import { cn } from "@/lib/utils";

/*
 * Change «investor-centric-hedge-answer» D6 (OQ-430): the meaningful choices of one expiry, drawn only when the server
 * sends them (at least three points with real steps). x = cost if the price stays unchanged (toman), y = loss reduction
 * in the stress drop. The plan shown above is ringed. Choosing a point shows its contracts through `onChoose`.
 */

const HEIGHT = 220;
const MARGIN = { top: 14, right: 14, bottom: 42, left: 52 };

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

const samePlan = (a: OptionHedgePlanView, b: OptionHedgePlanView | null | undefined) =>
  !!b &&
  a.legs.length === b.legs.length &&
  a.legs.every(
    (leg, index) =>
      leg.contractSymbol === b.legs[index].contractSymbol &&
      leg.level === b.legs[index].level &&
      leg.contracts === b.legs[index].contracts,
  );

export function OptionHedgeOptionsChart({
  points,
  shown,
  stressDrop,
  chosen,
  onChoose,
}: {
  points: OptionHedgePlanView[];
  shown: OptionHedgePlanView | null | undefined;
  stressDrop: number;
  chosen: number | null;
  onChoose: (index: number | null) => void;
}) {
  const picture = useIsAnswerPicture();
  const titleId = useId();
  const { ref, width } = useWidth();
  const [hovered, setHovered] = useState<number | null>(null);
  const unit = useUnitText();
  if (points.length === 0) return null;

  const costs = points.map((point) => point.costIfUnchangedRial / 10);
  const reductions = points.map((point) => point.stressReduction * 100);
  const xTicks = niceTicks(0, Math.max(...costs));
  const yTicks = niceTicks(Math.min(0, ...reductions), Math.max(...reductions, 10));
  const plotRight = width - MARGIN.right;
  const plotBottom = HEIGHT - MARGIN.bottom;
  const x = linearScale([0, xTicks[xTicks.length - 1]], [MARGIN.left, plotRight]);
  const y = linearScale([yTicks[0], yTicks[yTicks.length - 1]], [plotBottom, MARGIN.top]);
  const active = hovered ?? chosen;
  const drop = formatPercentShort(stressDrop);
  const choose = (index: number) => onChoose(chosen === index ? null : index);
  const onKey = (event: KeyboardEvent, index: number) => {
    if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      choose(index);
    }
  };

  return (
    <div className="mt-2" data-testid="hedge-options">
      <p id={titleId} className="text-[11px] leading-5 text-muted-foreground">
        {fillWording(HEDGE_INSIGHT.optionsNote, drop)}
      </p>
      <div ref={ref} className="relative mt-1 w-full" dir="ltr">
        <svg
          width={width}
          height={HEIGHT}
          viewBox={`0 0 ${width} ${HEIGHT}`}
          className="block w-full overflow-visible"
          role="group"
          aria-labelledby={titleId}
          data-testid="hedge-options-chart"
        >
          {yTicks.map((tick) => (
            <g key={`y${tick}`}>
              <line
                x1={MARGIN.left}
                x2={plotRight}
                y1={y(tick)}
                y2={y(tick)}
                className="stroke-border"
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
          {xTicks.map((tick, index) => (
            <text
              key={`x${tick}`}
              x={x(tick)}
              y={plotBottom + 14}
              direction="rtl"
              textAnchor={index === 0 ? "end" : index === xTicks.length - 1 ? "start" : "middle"}
              className="fill-muted-foreground text-[10px] tabular-nums"
            >
              {formatTomanTick(tick)}
            </text>
          ))}
          <text
            x={(MARGIN.left + plotRight) / 2}
            y={HEIGHT - 6}
            textAnchor="middle"
            direction="rtl"
            className="fill-foreground text-[11px]"
          >
            {HEDGE_INSIGHT.optionsAxisX}
          </text>
          <text
            transform={`translate(12 ${(MARGIN.top + plotBottom) / 2}) rotate(-90)`}
            textAnchor="middle"
            direction="rtl"
            className="fill-foreground text-[11px]"
          >
            {fillWording(HEDGE_INSIGHT.optionsAxisY, drop)}
          </text>
          {points.map((point, index) => {
            const isShown = samePlan(point, shown);
            const cx = x(point.costIfUnchangedRial / 10);
            const cy = y(point.stressReduction * 100);
            return (
              <g key={index}>
                {(isShown || index === chosen) && (
                  <circle
                    cx={cx}
                    cy={cy}
                    r={9}
                    className="fill-none stroke-foreground"
                    strokeWidth={1.5}
                  />
                )}
                {!picture && (
                  <circle
                    cx={cx}
                    cy={cy}
                    r={14}
                    className="fill-transparent"
                    aria-hidden="true"
                    onMouseEnter={() => setHovered(index)}
                    onMouseLeave={() => setHovered(null)}
                    onClick={() => choose(index)}
                  />
                )}
                <circle
                  cx={cx}
                  cy={cy}
                  r={5}
                  data-verdict={point.verdict}
                  className={cn(
                    point.verdict === "effective"
                      ? "fill-emerald stroke-emerald"
                      : point.verdict === "limited"
                        ? "fill-gold stroke-gold"
                        : "fill-card stroke-muted-foreground",
                    !picture && "cursor-pointer outline-none focus-visible:stroke-foreground",
                  )}
                  strokeWidth={2}
                  {...(picture
                    ? {}
                    : {
                        role: "button",
                        tabIndex: 0,
                        "aria-pressed": index === chosen,
                        "aria-label": tooltip(point, drop, unit).join("؛ "),
                        onMouseEnter: () => setHovered(index),
                        onMouseLeave: () => setHovered(null),
                        onFocus: () => setHovered(index),
                        onBlur: () => setHovered(null),
                        onClick: () => choose(index),
                        onKeyDown: (event: KeyboardEvent) => onKey(event, index),
                      })}
                />
              </g>
            );
          })}
        </svg>
        {!picture && active !== null && points[active] && (
          <div
            role="tooltip"
            dir="rtl"
            data-testid="hedge-options-tooltip"
            className="pointer-events-none absolute top-1 z-10 rounded-lg border border-border bg-popover p-2 text-[11px] leading-5 text-popover-foreground shadow-md"
            style={{
              left: Math.min(
                Math.max(
                  0,
                  x(points[active].costIfUnchangedRial / 10) > width / 2
                    ? x(points[active].costIfUnchangedRial / 10) - 210
                    : x(points[active].costIfUnchangedRial / 10) + 12,
                ),
                width - Math.min(200, width),
              ),
              width: Math.min(200, width),
            }}
          >
            {tooltip(points[active], drop, unit).map((line) => (
              <p key={line}>{line}</p>
            ))}
          </div>
        )}
      </div>
      <ul className="mt-1.5 flex flex-wrap gap-x-4 gap-y-1 text-[11px] leading-5 text-muted-foreground">
        {(["effective", "limited", "not_effective"] as const)
          .filter((verdict) => points.some((point) => point.verdict === verdict))
          .map((verdict) => (
            <li key={verdict} className="flex items-center gap-1.5">
              <span
                className={cn(
                  "inline-block size-2.5 rounded-full border-2",
                  verdict === "effective"
                    ? "border-emerald bg-emerald"
                    : verdict === "limited"
                      ? "border-gold bg-gold"
                      : "border-muted-foreground bg-card",
                )}
              />
              {HEDGE_VERDICT[verdict]}
            </li>
          ))}
      </ul>
    </div>
  );
}

function tooltip(
  point: OptionHedgePlanView,
  drop: string,
  unit: (text: string) => string,
): string[] {
  return [
    `${HEDGE_INSIGHT.costIfUnchanged}: ${formatTomanShort(point.costIfUnchangedRial)}`,
    `${fillWording(HEDGE_INSIGHT.optionsAxisY, drop)}: ${formatPercentShort(point.stressReduction)}`,
    `${unit(HEDGE_INSIGHT.coverage)}: ${formatPercentShort(point.coverage)}`,
    `${HEDGE_VERDICT[point.verdict] ?? point.verdict}`,
  ];
}
