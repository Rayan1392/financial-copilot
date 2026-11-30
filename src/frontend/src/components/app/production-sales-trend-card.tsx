import { useId, useState, type KeyboardEvent, type PointerEvent } from "react";
import { useAnswerDensity } from "@/components/app/answer-density";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import { productionSalesPalettes, yearComparisonPalettes } from "@/components/app/chart-palettes";
import { useInteractiveChartTheme } from "@/components/app/use-chart-theme";
import { useMediaQuery } from "@/hooks/use-media-query";
import {
  PHONE_MONTHS,
  PRODUCTION_SALES_VIEWS,
  barGeometry,
  changeDirection,
  companyLabel,
  detailText,
  formatChange,
  formatQuantity,
  monthDetail,
  monthName,
  monthTitle,
  pairDetail,
  panelLegend,
  productionSalesTiles,
  ratioLine,
  tickPosition,
  valueScale,
  type MonthDetail,
  type ProductionSalesSeries,
  type ProductionSalesTile,
  type ProductionSalesTrend,
  type ProductionSalesView,
  type ValueScale,
} from "@/lib/chat/production-sales-trend";
import { toPersianDigits } from "@/lib/format/persian";
import { cn } from "@/lib/utils";

/*
 * Change 077 «production-sales-quantity-chart»: monthly production and sales quantities of one company. The plots are
 * plain elements sized in percent, so the same markup fits every width without sideways scrolling and draws the shared
 * picture. A missing value is a gap with a dash in the table, never a zero bar.
 */

interface Props {
  data: ProductionSalesTrend;
  view: ProductionSalesView;
  onViewChange?: (view: ProductionSalesView) => void;
}

interface Column {
  key: string;
  label: string;
  bars: Array<{ value: number | null; color: string }>;
}

interface Panel {
  key: string;
  title: string;
  legend: Array<{ key: string; label: string; total: string | null; color: string }>;
  columns: Column[];
}

/** Rough width of a 12 px digit, used to size the value axis to its longest tick. */
const AXIS_DIGIT_WIDTH = 7;

export function ProductionSalesTrendCard({ data, view, onViewChange }: Props) {
  const theme = useInteractiveChartTheme();
  const compact = useAnswerDensity() === "compact";
  const picture = useIsAnswerPicture();
  const narrowScreen = useMediaQuery("(max-width: 639px)");
  const titleId = useId();
  // The panels of a view share the active month, so one tooltip reads both.
  const [active, setActive] = useState<number | null>(null);
  const years = yearComparisonPalettes[theme];
  const pair = productionSalesPalettes[theme];
  const toneColor: Record<string, string> = {
    current: years.currentYear,
    previous: years.previousYear,
    production: pair.production,
    sales: pair.sales,
  };

  const phone = (compact || narrowScreen) && !picture;
  const isYearView = view === "year-comparison";
  const months = phone ? data.months.slice(-PHONE_MONTHS) : data.months;
  const scale = isYearView
    ? valueScale(
        data.pairs.flatMap(({ current, previous }) => [
          current.production,
          current.sales,
          previous.production,
          previous.sales,
        ]),
      )
    : valueScale(months.flatMap((item) => [item.production, item.sales]));
  const details = isYearView ? data.pairs.map(pairDetail) : months.map(monthDetail);

  const yearPanel = (series: ProductionSalesSeries, title: string): Panel => ({
    key: series,
    title,
    legend: panelLegend(data, series).map((entry) => ({ ...entry, color: toneColor[entry.key] })),
    columns: data.pairs.map((item) => ({
      key: `${item.current.year}-${item.current.month}`,
      label: monthName(item.current.month),
      bars: [
        { value: item.previous[series], color: years.previousYear },
        { value: item.current[series], color: years.currentYear },
      ],
    })),
  });
  const panels: Panel[] = isYearView
    ? [yearPanel("production", "تولید"), yearPanel("sales", "فروش")]
    : [
        {
          key: "both",
          title:
            phone && data.months.length > months.length
              ? `${toPersianDigits(months.length)} ماه اخیر`
              : `${monthTitle(months[0])} تا ${monthTitle(months[months.length - 1])}`,
          legend: [
            { key: "production", label: "تولید", total: null, color: pair.production },
            { key: "sales", label: "فروش", total: null, color: pair.sales },
          ],
          columns: months.map((item) => ({
            key: `${item.year}-${item.month}`,
            label: `${monthName(item.month)} ${toPersianDigits(String(item.year % 100).padStart(2, "0"))}`,
            bars: [
              { value: item.production, color: pair.production },
              { value: item.sales, color: pair.sales },
            ],
          })),
        },
      ];
  const ratio = ratioLine(data);

  function changeView(next: ProductionSalesView) {
    setActive(null);
    onViewChange?.(next);
  }

  return (
    <section
      dir="rtl"
      aria-labelledby={titleId}
      data-testid="production-sales-trend-card"
      className={cn(
        "@container w-full min-w-0 space-y-4 rounded-2xl bg-surface/40 ring-1 ring-hairline",
        compact && !picture ? "p-3" : "p-4",
      )}
    >
      <header className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0 space-y-0.5">
          <h3
            id={titleId}
            className={cn(
              "break-words font-semibold text-foreground",
              compact ? "text-m-body leading-7" : "text-sm leading-6",
            )}
          >
            روند تولید و فروش {companyLabel(data)}
          </h3>
          <p className={cn("text-muted-foreground", compact ? "text-m-sub" : "text-xs")}>
            واحد: {data.unit}
          </p>
        </div>
        {onViewChange && (
          <div
            data-share-hide
            role="group"
            aria-label="نمای نمودار"
            className="grid w-full grid-cols-2 gap-1 rounded-xl bg-surface p-1 ring-1 ring-hairline @lg:w-auto"
          >
            {PRODUCTION_SALES_VIEWS.map((item) => (
              <button
                key={item.id}
                type="button"
                aria-pressed={view === item.id}
                onClick={() => changeView(item.id)}
                className={cn(
                  "min-h-10 rounded-lg px-3 text-xs transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40",
                  compact && "min-h-11 text-m-sub",
                  view === item.id
                    ? "bg-emerald-soft font-semibold text-foreground"
                    : "text-muted-foreground hover:text-foreground",
                )}
              >
                {item.label}
              </button>
            ))}
          </div>
        )}
      </header>

      {data.notice && (
        <p
          role="note"
          className="rounded-xl bg-gold/10 px-3 py-2 text-xs leading-6 text-foreground ring-1 ring-gold/30"
        >
          {data.notice}
        </p>
      )}

      <ul aria-label="خلاصه تولید و فروش" className="grid grid-cols-2 gap-2 @2xl:grid-cols-4">
        {productionSalesTiles(data).map((tile) => (
          <Tile key={tile.id} tile={tile} unit={data.unit} compact={compact} colors={years} />
        ))}
      </ul>

      <Plots
        key={view}
        panels={panels}
        scale={scale}
        details={details}
        unit={data.unit}
        active={picture ? null : active}
        onActiveChange={setActive}
        label={`نمودار تولید و فروش ${companyLabel(data)}`}
        phone={phone}
        rotateLabels={!isYearView}
        gridColor={years.grid}
        toneColor={toneColor}
        tall={!isYearView}
      />

      {ratio && (
        <p className={cn("leading-6", compact ? "text-m-sub" : "text-xs")}>
          <span className="font-semibold text-foreground">{ratio.main}</span>
          {ratio.note && <span className="text-muted-foreground"> {ratio.note}</span>}
        </p>
      )}

      {data.notes.length > 0 && (
        <ul className="space-y-1 text-xs leading-6 text-muted-foreground">
          {data.notes.map((note) => (
            <li key={note}>{note}</li>
          ))}
        </ul>
      )}

      <details data-share-hide className="text-xs text-muted-foreground">
        <summary className="inline-flex min-h-10 cursor-pointer items-center rounded-md focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40">
          جدول اعداد
        </summary>
        <table className="mt-1 w-full text-start">
          <caption className="sr-only">
            مقدار تولید و فروش ماهانهٔ {companyLabel(data)}، واحد {data.unit}
          </caption>
          <thead>
            <tr className="border-b border-hairline">
              <th scope="col" className="py-1.5 text-start font-medium">
                ماه
              </th>
              <th scope="col" className="py-1.5 text-start font-medium">
                تولید
              </th>
              <th scope="col" className="py-1.5 text-start font-medium">
                فروش
              </th>
            </tr>
          </thead>
          <tbody>
            {data.months.map((item) => (
              <tr key={`${item.year}-${item.month}`} className="border-b border-hairline/60">
                <th scope="row" className="py-1.5 text-start font-normal">
                  {monthTitle(item)}
                </th>
                <td className="py-1.5 tabular-nums font-fanum text-foreground">
                  {formatQuantity(item.production)}
                </td>
                <td className="py-1.5 tabular-nums font-fanum text-foreground">
                  {formatQuantity(item.sales)}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </details>
    </section>
  );
}

const DIRECTION_WORD = { up: "افزایش", down: "کاهش", flat: "بدون تغییر" } as const;
const DIRECTION_GLYPH = { up: "▲", down: "▼", flat: "" } as const;

function Tile({
  tile,
  unit,
  compact,
  colors,
}: {
  tile: ProductionSalesTile;
  unit: string;
  compact: boolean;
  colors: { positive: string; negative: string };
}) {
  const direction = tile.changePercent === null ? null : changeDirection(tile.changePercent);
  return (
    <li
      data-tile={tile.id}
      className="flex min-w-0 flex-col gap-0.5 rounded-xl bg-surface/60 p-3 ring-1 ring-hairline"
    >
      <span className="text-[11px] leading-5 text-muted-foreground">{tile.label}</span>
      <span className="flex flex-wrap items-baseline gap-x-1.5 text-foreground">
        <bdi
          className={cn(
            "break-words font-semibold leading-7 tabular-nums font-fanum",
            tile.value.length > 9 ? "text-sm" : compact ? "text-base" : "text-lg",
          )}
        >
          {tile.value}
        </bdi>
        <span className="text-[11px] text-muted-foreground">{unit}</span>
      </span>
      <span className="text-[11px] leading-5 text-muted-foreground">
        {direction === null ? (
          "درصد تغییر نسبت به سال قبل در دسترس نیست"
        ) : direction === "flat" ? (
          `${DIRECTION_WORD.flat} ${tile.basis}`
        ) : (
          <>
            <span
              className="font-semibold"
              style={{ color: direction === "up" ? colors.positive : colors.negative }}
            >
              <span aria-hidden="true">{DIRECTION_GLYPH[direction]} </span>
              <span className="sr-only">{DIRECTION_WORD[direction]} </span>
              <bdi className="tabular-nums font-fanum">{formatChange(tile.changePercent!)}</bdi>
            </span>{" "}
            {tile.basis}
          </>
        )}
      </span>
    </li>
  );
}

function Plots({
  panels,
  scale,
  details,
  unit,
  active,
  onActiveChange,
  label,
  phone,
  rotateLabels,
  gridColor,
  toneColor,
  tall,
}: {
  panels: Panel[];
  scale: ValueScale;
  details: MonthDetail[];
  unit: string;
  active: number | null;
  onActiveChange: (index: number | null) => void;
  label: string;
  phone: boolean;
  rotateLabels: boolean;
  gridColor: string;
  toneColor: Record<string, string>;
  tall: boolean;
}) {
  const count = details.length;
  const lastReported = panels[0].columns.reduce(
    (last, column, index) => (column.bars[1].value === null ? last : index),
    0,
  );
  const current = active ?? lastReported;
  const axisWidth =
    Math.max(...scale.ticks.map((tick) => formatQuantity(tick).length)) * AXIS_DIGIT_WIDTH + 10;

  function columnAt(event: PointerEvent<HTMLElement>) {
    const column = (event.target as Element).closest("[data-month-index]");
    return column ? Number(column.getAttribute("data-month-index")) : null;
  }

  function onKeyDown(event: KeyboardEvent<HTMLElement>) {
    const next =
      event.key === "ArrowRight" || event.key === "ArrowUp"
        ? Math.min(count - 1, active === null ? current : current + 1)
        : event.key === "ArrowLeft" || event.key === "ArrowDown"
          ? Math.max(0, active === null ? current : current - 1)
          : event.key === "Home"
            ? 0
            : event.key === "End"
              ? count - 1
              : null;
    if (event.key === "Escape") onActiveChange(null);
    if (next === null) return;
    event.preventDefault();
    onActiveChange(next);
  }

  return (
    <div className="space-y-2">
      <div
        role="slider"
        tabIndex={0}
        aria-label={`${label}؛ با کلیدهای جهت‌نما ماه را عوض کنید`}
        aria-valuemin={1}
        aria-valuemax={count}
        aria-valuenow={current + 1}
        aria-valuetext={detailText(details[current], unit)}
        onKeyDown={onKeyDown}
        onPointerMove={(event) => {
          if (event.pointerType === "mouse") onActiveChange(columnAt(event));
        }}
        onPointerLeave={(event) => {
          if (event.pointerType === "mouse") onActiveChange(null);
        }}
        onPointerUp={(event) => {
          const index = event.pointerType === "mouse" ? null : columnAt(event);
          if (index !== null) onActiveChange(index);
        }}
        className="relative cursor-pointer touch-pan-y space-y-3 rounded-lg focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
      >
        {panels.map((panel, panelIndex) => (
          <div key={panel.key} data-panel={panel.key} className="space-y-3">
            <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1">
              <h4 className="text-xs font-semibold text-foreground">{panel.title}</h4>
              <ul
                aria-label={`راهنمای ${panel.title}`}
                className="flex flex-wrap gap-x-4 gap-y-1 text-[11px] leading-5 text-muted-foreground"
              >
                {panel.legend.map((entry) => (
                  <li key={entry.key} className="inline-flex items-center gap-1.5">
                    <Swatch color={entry.color} />
                    <bdi>{entry.label}</bdi>
                    {entry.total !== null && (
                      <bdi className="tabular-nums font-fanum text-foreground">{entry.total}</bdi>
                    )}
                  </li>
                ))}
              </ul>
            </div>
            <Plot
              panel={panel}
              scale={scale}
              axisWidth={axisWidth}
              active={active}
              gridColor={gridColor}
              showLabels={panelIndex === panels.length - 1}
              rotateLabels={rotateLabels}
              height={tall ? (phone ? 200 : 264) : phone ? 120 : 152}
            />
          </div>
        ))}

        {/* Mouse and keyboard on a wide card: one tooltip for both panels. A finger reads the panel below instead. */}
        {active !== null && !phone && (
          <div
            aria-hidden="true"
            data-share-hide
            data-testid="production-sales-tooltip"
            className="pointer-events-none absolute top-7 z-10 rounded-xl bg-surface px-3 py-2 shadow-lg ring-1 ring-hairline"
            style={tooltipPosition(active, count, axisWidth)}
          >
            <Detail detail={details[active]} unit={unit} toneColor={toneColor} />
          </div>
        )}
      </div>

      {phone && (
        <div
          data-share-hide
          data-testid="production-sales-detail"
          aria-hidden="true"
          className="rounded-xl bg-surface p-3 ring-1 ring-hairline"
        >
          <Detail detail={details[current]} unit={unit} toneColor={toneColor} />
        </div>
      )}
    </div>
  );
}

/** Beside the active month: right of it in the left half of the chart, left of it in the right half. */
function tooltipPosition(index: number, count: number, axisWidth: number) {
  const center = `(${axisWidth}px + (100% - ${axisWidth}px) * ${(index + 0.5) / count})`;
  return index < count / 2
    ? { left: `calc(${center} + 28px)` }
    : { right: `calc(100% - ${center} + 28px)` };
}

function Swatch({ color }: { color: string }) {
  return (
    <span
      aria-hidden="true"
      className="size-2.5 shrink-0 rounded-sm"
      style={{ backgroundColor: color }}
    />
  );
}

function Detail({
  detail,
  unit,
  toneColor,
}: {
  detail: MonthDetail;
  unit: string;
  toneColor: Record<string, string>;
}) {
  return (
    <div dir="rtl" className="space-y-1 text-xs leading-5">
      <p className="font-semibold text-foreground">
        {detail.title} <span className="font-normal text-muted-foreground">({unit})</span>
      </p>
      <dl className="space-y-0.5">
        {detail.rows.map((row) => (
          <div key={row.key} className="flex items-baseline justify-between gap-6">
            <dt className="inline-flex items-center gap-1.5 text-muted-foreground">
              <Swatch color={toneColor[row.tone]} />
              {row.label}
            </dt>
            <dd className="font-semibold tabular-nums font-fanum text-foreground">
              <bdi>{row.value}</bdi>
            </dd>
          </div>
        ))}
      </dl>
    </div>
  );
}

function Plot({
  panel,
  scale,
  axisWidth,
  active,
  gridColor,
  showLabels,
  rotateLabels,
  height,
}: {
  panel: Panel;
  scale: ValueScale;
  axisWidth: number;
  active: number | null;
  gridColor: string;
  showLabels: boolean;
  rotateLabels: boolean;
  height: number;
}) {
  return (
    <div dir="ltr" aria-hidden="true">
      <div className="relative" style={{ height }}>
        {scale.ticks.map((tick) => (
          <div
            key={tick}
            className="absolute inset-x-0 flex items-center"
            style={{ bottom: `${tickPosition(tick, scale)}%`, height: 0 }}
          >
            <span
              className="pe-2 text-end text-[11px] leading-none tabular-nums font-fanum text-muted-foreground"
              style={{ width: axisWidth }}
            >
              {formatQuantity(tick)}
            </span>
            <span className="h-px flex-1" style={{ backgroundColor: gridColor }} />
          </div>
        ))}
        <div className="absolute inset-y-0 end-0 flex" style={{ left: axisWidth }}>
          {panel.columns.map((column, index) => (
            <div
              key={column.key}
              data-month-index={index}
              className={cn(
                "relative h-full min-w-0 flex-1 rounded-sm",
                active === index && "bg-foreground/8",
              )}
            >
              <div className="absolute inset-y-0 inset-x-[14%] flex justify-center gap-0.5">
                {column.bars.map((bar, barIndex) => {
                  const geometry = barGeometry(bar.value, scale);
                  return (
                    <div key={barIndex} className="relative h-full w-full max-w-5">
                      {geometry && (
                        <span
                          data-bar
                          className={cn(
                            "absolute inset-x-0",
                            (bar.value ?? 0) < 0 ? "rounded-b-[3px]" : "rounded-t-[3px]",
                          )}
                          style={{
                            bottom: `${geometry.bottom}%`,
                            height: `${geometry.height}%`,
                            backgroundColor: bar.color,
                          }}
                        />
                      )}
                    </div>
                  );
                })}
              </div>
            </div>
          ))}
        </div>
      </div>
      {showLabels && (
        <div
          className={cn("flex pt-1.5", rotateLabels ? "h-[72px]" : "h-[58px] @2xl:h-6")}
          style={{ paddingLeft: axisWidth }}
        >
          {panel.columns.map((column, index) => (
            <div key={column.key} data-month-index={index} className="relative min-w-0 flex-1">
              <span
                dir="rtl"
                className={cn(
                  "absolute right-[calc(50%+5px)] top-0 origin-top-right -rotate-60 whitespace-nowrap text-[11px] leading-4 text-muted-foreground",
                  !rotateLabels &&
                    "@2xl:static @2xl:block @2xl:rotate-0 @2xl:text-center @2xl:text-xs",
                )}
              >
                {column.label}
              </span>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
