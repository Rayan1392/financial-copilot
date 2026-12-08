import {
  useEffect,
  useId,
  useRef,
  useState,
  type KeyboardEvent,
  type MouseEvent as ReactMouseEvent,
} from "react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import { useUnitText } from "@/components/app/hedge-unit";
import { formatTomanTick, linearScale, niceTicks } from "@/lib/chat/option-hedge-frontier-chart";
import {
  HEDGE_INSIGHT,
  formatCount,
  formatPercentShort,
  formatRialPrice,
  formatTomanShort,
  lossOrGainText,
  type OptionHedgePayoffPoint,
} from "@/lib/chat/option-hedge-insight";

/*
 * Change «investor-centric-hedge-answer» D7: profit and loss at expiry against today's value, without and with the
 * selected plan, over −60% … +40% of today's price. The points are the server's (exact at expiry, with the kinks at the
 * put floors), so straight segments between them are exact. Today's price, the entry price and the floor are marked.
 * Hover, tap or the arrow keys show price, change, both results and the hedge's effect. Static in answer pictures.
 */

const HEIGHT = 240;
const MARGIN = { top: 16, right: 14, bottom: 42, left: 76 };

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

export function OptionHedgePayoffChart({
  points,
  todayPriceRial,
  entryPriceRial,
  floorRial,
}: {
  points: OptionHedgePayoffPoint[];
  todayPriceRial: number;
  entryPriceRial?: number | null;
  floorRial?: number | null;
}) {
  const picture = useIsAnswerPicture();
  const titleId = useId();
  const { ref, width } = useWidth();
  const [active, setActive] = useState<number | null>(null);
  const unit = useUnitText();
  if (points.length < 2) return null;

  const prices = points.map((point) => point.priceRial);
  const values = points.flatMap((point) => [
    point.unhedgedProfitLossRial / 10,
    point.hedgedProfitLossRial / 10,
  ]);
  const xMin = prices[0];
  const xMax = prices[prices.length - 1];
  const yTicks = niceTicks(Math.min(0, ...values), Math.max(0, ...values));
  const plotRight = width - MARGIN.right;
  const plotBottom = HEIGHT - MARGIN.bottom;
  const x = linearScale([xMin, xMax], [MARGIN.left, plotRight]);
  const y = linearScale([yTicks[0], yTicks[yTicks.length - 1]], [plotBottom, MARGIN.top]);
  const xTicks = niceTicks(xMin, xMax, width < 420 ? 4 : 6).filter(
    (tick) => tick >= xMin && tick <= xMax,
  );
  const line = (pick: (point: OptionHedgePayoffPoint) => number) =>
    points.map((point) => `${x(point.priceRial)},${y(pick(point) / 10)}`).join(" ");

  const marks: { key: string; price: number; label: string }[] = [
    { key: "today", price: todayPriceRial, label: HEDGE_INSIGHT.payoffToday },
  ];
  if (entryPriceRial != null && entryPriceRial >= xMin && entryPriceRial <= xMax)
    marks.push({ key: "entry", price: entryPriceRial, label: HEDGE_INSIGHT.payoffEntry });
  if (floorRial != null && floorRial >= xMin && floorRial <= xMax)
    marks.push({ key: "floor", price: floorRial, label: HEDGE_INSIGHT.payoffFloor });

  const nearest = (pixel: number) => {
    let best = 0;
    for (let index = 1; index < points.length; index++) {
      if (
        Math.abs(x(points[index].priceRial) - pixel) < Math.abs(x(points[best].priceRial) - pixel)
      )
        best = index;
    }
    return best;
  };
  const todayIndex = nearest(x(todayPriceRial));
  const onKey = (event: KeyboardEvent) => {
    // The chart is drawn left to right (dir="ltr"): the left arrow moves to a lower price.
    if (event.key !== "ArrowLeft" && event.key !== "ArrowRight") return;
    event.preventDefault();
    const step = event.key === "ArrowRight" ? 1 : -1;
    setActive((current) =>
      Math.min(points.length - 1, Math.max(0, (current ?? todayIndex) + step)),
    );
  };
  const shown = active === null ? null : points[active];

  return (
    <div className="mt-3" data-testid="hedge-payoff">
      <h5 id={titleId} className="text-xs font-medium text-foreground">
        {HEDGE_INSIGHT.payoffTitle}
      </h5>
      <div ref={ref} className="relative mt-2 w-full" dir="ltr">
        <svg
          width={width}
          height={HEIGHT}
          viewBox={`0 0 ${width} ${HEIGHT}`}
          className="block w-full overflow-visible outline-none focus-visible:ring-2 focus-visible:ring-emerald/60"
          role="img"
          aria-labelledby={titleId}
          aria-description={HEDGE_INSIGHT.payoffAria}
          data-testid="hedge-payoff-chart"
          {...(picture
            ? {}
            : {
                tabIndex: 0,
                onKeyDown: onKey,
                onBlur: () => setActive(null),
                onMouseMove: (event: ReactMouseEvent<SVGSVGElement>) => {
                  const box = event.currentTarget.getBoundingClientRect();
                  setActive(nearest(((event.clientX - box.left) / box.width) * width));
                },
                onMouseLeave: () => setActive(null),
                onClick: (event: ReactMouseEvent<SVGSVGElement>) => {
                  const box = event.currentTarget.getBoundingClientRect();
                  setActive(nearest(((event.clientX - box.left) / box.width) * width));
                },
              })}
        >
          {yTicks.map((tick) => (
            <g key={`y${tick}`}>
              <line
                x1={MARGIN.left}
                x2={plotRight}
                y1={y(tick)}
                y2={y(tick)}
                className={tick === 0 ? "stroke-muted-foreground/70" : "stroke-border"}
                strokeWidth={1}
              />
              <text
                x={MARGIN.left - 6}
                y={y(tick)}
                dy="0.32em"
                textAnchor="end"
                className="fill-muted-foreground text-[10px] tabular-nums"
              >
                {formatTomanTick(tick)}
              </text>
            </g>
          ))}
          {xTicks.map((tick) => (
            <text
              key={`x${tick}`}
              x={x(tick)}
              y={plotBottom + 14}
              textAnchor="middle"
              className="fill-muted-foreground text-[10px] tabular-nums"
            >
              {formatCount(tick)}
            </text>
          ))}
          <text
            x={(MARGIN.left + plotRight) / 2}
            y={HEIGHT - 6}
            textAnchor="middle"
            direction="rtl"
            className="fill-foreground text-[11px]"
          >
            {unit(HEDGE_INSIGHT.payoffAxisX)}
          </text>
          <text
            transform={`translate(12 ${(MARGIN.top + plotBottom) / 2}) rotate(-90)`}
            textAnchor="middle"
            direction="rtl"
            className="fill-foreground text-[11px]"
          >
            {HEDGE_INSIGHT.payoffAxisY}
          </text>

          {marks.map((mark) => (
            <g key={mark.key} data-testid={`hedge-payoff-mark-${mark.key}`}>
              <line
                x1={x(mark.price)}
                x2={x(mark.price)}
                y1={MARGIN.top}
                y2={plotBottom}
                className="stroke-muted-foreground/60"
                strokeDasharray="3 3"
                strokeWidth={1}
              />
              <text
                x={x(mark.price)}
                y={MARGIN.top - 4}
                textAnchor="middle"
                paintOrder="stroke"
                strokeWidth={3}
                className="fill-muted-foreground stroke-card text-[10px]"
              >
                {mark.label}
              </text>
            </g>
          ))}

          <polyline
            points={line((point) => point.unhedgedProfitLossRial)}
            className="fill-none stroke-muted-foreground"
            strokeWidth={1.5}
            strokeDasharray="5 4"
            data-testid="hedge-payoff-unhedged"
          />
          <polyline
            points={line((point) => point.hedgedProfitLossRial)}
            className="fill-none stroke-emerald"
            strokeWidth={2.5}
            strokeLinejoin="round"
            data-testid="hedge-payoff-hedged"
          />

          {shown && (
            <g pointerEvents="none">
              <line
                x1={x(shown.priceRial)}
                x2={x(shown.priceRial)}
                y1={MARGIN.top}
                y2={plotBottom}
                className="stroke-foreground/50"
                strokeWidth={1}
              />
              <circle
                cx={x(shown.priceRial)}
                cy={y(shown.unhedgedProfitLossRial / 10)}
                r={3.5}
                className="fill-muted-foreground"
              />
              <circle
                cx={x(shown.priceRial)}
                cy={y(shown.hedgedProfitLossRial / 10)}
                r={4}
                className="fill-emerald"
              />
            </g>
          )}
        </svg>
        {shown && !picture && (
          <PayoffTooltip
            point={shown}
            todayPriceRial={todayPriceRial}
            left={x(shown.priceRial)}
            width={width}
          />
        )}
      </div>
      <ul className="mt-1.5 flex flex-wrap gap-x-4 gap-y-1 text-[11px] leading-5 text-muted-foreground">
        <li className="flex items-center gap-1.5">
          <span className="inline-block h-0.5 w-4 bg-emerald" />
          {HEDGE_INSIGHT.payoffHedged}
        </li>
        <li className="flex items-center gap-1.5">
          <span className="inline-block w-4 border-t-2 border-dashed border-muted-foreground" />
          {HEDGE_INSIGHT.payoffUnhedged}
        </li>
      </ul>
    </div>
  );
}

function PayoffTooltip({
  point,
  todayPriceRial,
  left,
  width,
}: {
  point: OptionHedgePayoffPoint;
  todayPriceRial: number;
  left: number;
  width: number;
}) {
  const unit = useUnitText();
  const narrow = width < 460;
  const tooltipWidth = Math.min(208, width);
  const preferred = left > width / 2 ? left - tooltipWidth - 10 : left + 10;
  const change = point.priceRial / todayPriceRial - 1;
  const difference = point.hedgedProfitLossRial - point.unhedgedProfitLossRial;
  const rows: [string, string][] = [
    [unit(HEDGE_INSIGHT.priceColumn), formatRialPrice(point.priceRial)],
    [
      HEDGE_INSIGHT.payoffChange,
      `${change < 0 ? "−" : change > 0 ? "+" : ""}${formatPercentShort(change)}`,
    ],
    [HEDGE_INSIGHT.payoffUnhedged, lossOrGainText(point.unhedgedProfitLossRial)],
    [HEDGE_INSIGHT.payoffHedged, lossOrGainText(point.hedgedProfitLossRial)],
    [
      HEDGE_INSIGHT.payoffDifference,
      `${difference < 0 ? "−" : "+"}${formatTomanShort(Math.abs(difference))}`,
    ],
  ];
  return (
    <div
      role="tooltip"
      dir="rtl"
      data-testid="hedge-payoff-tooltip"
      className="pointer-events-none absolute z-10 rounded-lg border border-border bg-popover p-2 text-[11px] leading-5 text-popover-foreground shadow-md"
      // Narrow charts keep the curve visible: the tooltip goes under the plot instead of over it.
      style={{
        left: narrow ? 0 : Math.min(Math.max(0, preferred), width - tooltipWidth),
        width: narrow ? width : tooltipWidth,
        top: narrow ? HEIGHT + 4 : 8,
      }}
    >
      <dl>
        {rows.map(([name, value]) => (
          <div key={name} className="flex flex-wrap justify-between gap-x-2">
            <dt className="text-muted-foreground">{name}</dt>
            <dd className="ms-auto whitespace-nowrap tabular-nums">{value}</dd>
          </div>
        ))}
      </dl>
    </div>
  );
}
