import { useState, type ReactNode } from "react";
import { Activity } from "lucide-react";
import {
  CROSSING_STATE_FA,
  LABEL_FA,
  TIMEFRAME_FA,
  crossingText,
  indicatorChip,
  shamsiDate,
  signedPercentText,
  type TechnicalCrossing,
  type TechnicalGauge,
  type TechnicalLabel,
  type TechnicalOverviewCard as CardData,
} from "@/lib/chat/technical-overview";
import { formatNumber, toPersianDigits } from "@/lib/format/persian";

/*
 * Feature 199 phase 1 D2: the technical overview card, as in the approved mockups
 * (specs/199-technical-analysis/phase-1-overview-screener/mockups/card.html). Three gauges (oscillators, summary,
 * moving averages) per timeframe with their vote counts, a daily/weekly switch, supplementary indicators outside the
 * vote, recent crossings, the Classic pivots (monthly/weekly/daily tabs, monthly by default; the picture shows monthly
 * only), data notes and the disclaimer. A gauge whose coverage rule is not
 * met shows no needle (OQ-487). The server owns every number; this card only lays them out. Nothing scrolls sideways
 * at 360 px.
 */

const TITLE = "خلاصهٔ تکنیکال";
export const SECTOR_COLORS = ["#dc2626", "#f87171", "#94a3b8", "#4ade80", "#16a34a"] as const;
export const LABEL_INDEX: Record<TechnicalLabel, number> = {
  StrongNegative: 0,
  Negative: 1,
  Neutral: 2,
  Positive: 3,
  StrongPositive: 4,
};

/** The gauge dial; also drawn on the symbol-only summary card (change «symbol-card-enrich»). */
export function GaugeDial({ gauge, size }: { gauge: TechnicalGauge; size: number }) {
  const cx = 100;
  const cy = 100;
  const outer = 86;
  const inner = 60;
  const point = (angle: number, radius: number) => {
    const theta = Math.PI * (1 - angle / 180);
    return `${(cx + radius * Math.cos(theta)).toFixed(1)} ${(cy - radius * Math.sin(theta)).toFixed(1)}`;
  };
  const active = gauge.showNeedle && gauge.label ? LABEL_INDEX[gauge.label] : -1;
  const bounds = [0, 36, 72, 108, 144, 180];
  const needleAngle =
    gauge.showNeedle && gauge.value !== null
      ? (Math.max(-1, Math.min(1, gauge.value)) + 1) * 90
      : null;
  return (
    <svg
      viewBox="-14 0 228 124"
      width={size}
      className="mx-auto max-w-full"
      direction="ltr"
      aria-hidden
    >
      {SECTOR_COLORS.map((color, index) => {
        const a1 = bounds[index] + 1;
        const a2 = bounds[index + 1] - 1;
        return (
          <path
            key={color}
            d={`M${point(a1, outer)}A${outer} ${outer} 0 0 1 ${point(a2, outer)}L${point(a2, inner)}A${inner} ${inner} 0 0 0 ${point(a1, inner)}Z`}
            fill={active < 0 ? "currentColor" : color}
            className={active < 0 ? "text-muted" : undefined}
            opacity={active < 0 ? 0.35 : index === active ? 1 : 0.35}
          />
        );
      })}
      {needleAngle !== null ? (
        <g className="text-foreground">
          <line
            x1={cx}
            y1={cy}
            x2={point(needleAngle, outer - 8).split(" ")[0]}
            y2={point(needleAngle, outer - 8).split(" ")[1]}
            stroke="currentColor"
            strokeWidth={3}
            strokeLinecap="round"
          />
          <circle cx={cx} cy={cy} r={5} fill="currentColor" />
        </g>
      ) : (
        <text x={100} y={92} textAnchor="middle" fontSize={12} className="fill-muted-foreground">
          بدون عقربه
        </text>
      )}
    </svg>
  );
}

function GaugeBlock({
  title,
  gauge,
  main,
}: {
  title: string;
  gauge: TechnicalGauge;
  main?: boolean;
}) {
  const label = gauge.showNeedle && gauge.label ? gauge.label : null;
  return (
    <div className="min-w-0 text-center" data-testid={main ? "technical-gauge-summary" : undefined}>
      <h4
        className={main ? "text-sm font-semibold text-foreground" : "text-xs text-muted-foreground"}
      >
        {title}
      </h4>
      <GaugeDial gauge={gauge} size={main ? 220 : 170} />
      <p
        className={label ? "-mt-1 text-sm font-semibold" : "-mt-1 text-xs text-muted-foreground"}
        style={label ? { color: SECTOR_COLORS[LABEL_INDEX[label]] } : undefined}
        data-testid="technical-gauge-label"
      >
        {label ? LABEL_FA[label] : "پوشش ناکافی اندیکاتورها"}
      </p>
      <p className="mt-0.5 flex justify-center gap-2 text-[11px] text-muted-foreground">
        <span>
          منفی <b className="text-foreground">{toPersianDigits(gauge.negative)}</b>
        </span>
        <span>
          خنثی <b className="text-foreground">{toPersianDigits(gauge.neutral)}</b>
        </span>
        <span>
          مثبت <b className="text-foreground">{toPersianDigits(gauge.positive)}</b>
        </span>
      </p>
      <p className="text-[11px] text-muted-foreground" data-testid="technical-gauge-votes">
        {toPersianDigits(gauge.present)} از {toPersianDigits(gauge.applicable)} رأی
      </p>
    </div>
  );
}

/** Pivot tabs, monthly first (the default, OQ-493); the owner added weekly and daily on 2026-12-15. */
const PIVOT_ORDER: Record<string, number> = { Monthly: 0, Weekly: 1, Daily: 2 };

/** Crossings shown in the share picture; the rest are counted (the picture cannot fold a section). */
const PICTURE_CROSSINGS = 3;

function CrossingList({ crossings }: { crossings: TechnicalCrossing[] }) {
  return (
    <ul className="space-y-1 text-xs" data-testid="technical-crossings">
      {crossings.map((crossing) => (
        <li
          key={`${crossing.signalType}-${crossing.direction}-${crossing.occurredOn}`}
          className="flex flex-wrap justify-between gap-1 border-b border-dashed border-hairline pb-1"
        >
          <span>
            {crossingText(crossing)}
            <span className="ms-1 rounded-full bg-background px-2 text-[10px] text-muted-foreground ring-1 ring-hairline">
              {CROSSING_STATE_FA[crossing.state]}
            </span>
          </span>
          <span className="text-muted-foreground">{shamsiDate(crossing.occurredOn)}</span>
        </li>
      ))}
    </ul>
  );
}

/**
 * @param picture The share/Telegram picture: daily timeframe without the switch (the share frame adds the brand).
 */
export function TechnicalOverviewCard({
  data,
  picture = false,
  chartLink,
}: {
  data: CardData;
  picture?: boolean;
  /** Feature 215: the «نمودار» link, passed in so this view (also drawn by the picture bundle) imports no server function. */
  chartLink?: ReactNode;
}) {
  const [timeframeIndex, setTimeframeIndex] = useState(0);
  const frame = data.timeframes[Math.min(timeframeIndex, data.timeframes.length - 1)];
  const chips = frame.indicators
    .map(indicatorChip)
    .filter((chip): chip is NonNullable<typeof chip> => chip !== null);
  const [pivotIndex, setPivotIndex] = useState(0);
  const pivotSets = data.pivots
    .filter((set) => set.kind === "Classic" && set.levels.length > 0)
    .sort((a, b) => (PIVOT_ORDER[a.period] ?? 9) - (PIVOT_ORDER[b.period] ?? 9))
    .slice(0, picture ? 1 : undefined);
  const pivots = pivotSets[Math.min(pivotIndex, pivotSets.length - 1)];
  const crossings = data.recentCrossings.filter(
    (crossing) => crossing.timeframe === frame.timeframe,
  );

  return (
    <section
      className="min-w-0 space-y-3 rounded-xl bg-surface p-3 ring-1 ring-hairline"
      aria-label={TITLE}
      data-testid="technical-overview-card"
    >
      <header className="flex min-w-0 flex-wrap items-start justify-between gap-2">
        <div className="min-w-0">
          <h3 className="flex flex-wrap items-center gap-1 text-sm font-semibold text-foreground">
            <Activity className="size-4 text-emerald" aria-hidden />
            {TITLE} · {data.symbol}
            {data.name !== data.symbol && (
              <span className="text-xs font-normal text-muted-foreground">({data.name})</span>
            )}
          </h3>
          <p className="text-[11px] leading-5 text-muted-foreground" data-testid="technical-asof">
            پس از معاملات {shamsiDate(data.tradingDate)} · مبنای پایانی، تعدیل‌شده
          </p>
          {!picture && chartLink && <div className="mt-1.5">{chartLink}</div>}
        </div>
        {data.livePrice ? (
          <div className="text-end" data-testid="technical-live">
            <p className="flex items-baseline justify-end gap-1.5 text-base font-semibold text-foreground">
              <span className="rounded-full bg-emerald/10 px-1.5 text-[10px] font-normal text-emerald">
                {data.livePrice.live ? "لحظه‌ای" : "آخرین قیمت"}
              </span>
              {formatNumber(data.livePrice.price)}
              <span
                className={`text-xs ${data.livePrice.changePercent >= 0 ? "text-emerald" : "text-destructive"}`}
                dir="ltr"
              >
                {signedPercentText(data.livePrice.changePercent)}
              </span>
            </p>
            {data.close !== null && (
              <p className="text-[11px] text-muted-foreground" data-testid="technical-close">
                پایانی {shamsiDate(data.tradingDate)}: {formatNumber(data.close)}
              </p>
            )}
          </div>
        ) : (
          data.close !== null && (
            <p
              className="flex items-baseline gap-1.5 text-base font-semibold text-foreground"
              data-testid="technical-close"
            >
              {formatNumber(data.close)}
              {data.changePercent !== null && (
                <span
                  className={`text-xs ${data.changePercent >= 0 ? "text-emerald" : "text-destructive"}`}
                  dir="ltr"
                >
                  {signedPercentText(data.changePercent)}
                </span>
              )}
            </p>
          )
        )}
      </header>

      {!picture && data.timeframes.length > 1 && (
        <div
          className="inline-flex overflow-hidden rounded-lg text-xs ring-1 ring-hairline"
          role="tablist"
          aria-label="بازهٔ زمانی"
        >
          {data.timeframes.map((item, index) => (
            <button
              key={item.timeframe}
              type="button"
              role="tab"
              aria-selected={index === timeframeIndex}
              className={`px-3 py-1 ${index === timeframeIndex ? "bg-background font-semibold text-foreground" : "text-muted-foreground"}`}
              onClick={() => setTimeframeIndex(index)}
            >
              {TIMEFRAME_FA[item.timeframe]}
            </button>
          ))}
        </div>
      )}

      <div
        className="grid grid-cols-2 items-end gap-2 sm:grid-cols-[1fr_1.25fr_1fr]"
        data-testid="technical-gauges"
      >
        <GaugeBlock title="اسیلاتورها" gauge={frame.oscillators} />
        <div className="order-first col-span-2 sm:order-none sm:col-span-1">
          <GaugeBlock title="خلاصه" gauge={frame.summary} main />
        </div>
        <GaugeBlock title="میانگین‌های متحرک" gauge={frame.movingAverages} />
      </div>

      {chips.length > 0 && (
        <div className="space-y-1 border-t border-hairline pt-2">
          <h5 className="text-xs font-semibold text-foreground">شاخص‌های تکمیلی (خارج از رأی)</h5>
          <ul className="grid grid-cols-2 gap-2 sm:grid-cols-3" data-testid="technical-indicators">
            {chips.map((chip) => (
              <li
                key={chip.title}
                className="rounded-lg bg-background/60 p-2 text-[11px] text-muted-foreground"
              >
                {chip.title}
                <b
                  className={`block text-sm ${chip.tone === "pos" ? "text-emerald" : chip.tone === "neg" ? "text-destructive" : "text-foreground"}`}
                >
                  {chip.value}
                </b>
              </li>
            ))}
          </ul>
        </div>
      )}

      {crossings.length > 0 &&
        (picture ? (
          <div className="space-y-1 border-t border-hairline pt-2">
            <h5 className="text-xs font-semibold text-foreground">عبورهای اخیر از میانگین</h5>
            <CrossingList crossings={crossings.slice(0, PICTURE_CROSSINGS)} />
            {crossings.length > PICTURE_CROSSINGS && (
              <p className="text-[11px] text-muted-foreground">
                و {(crossings.length - PICTURE_CROSSINGS).toLocaleString("fa-IR")} عبور دیگر
              </p>
            )}
          </div>
        ) : (
          <details
            className="group border-t border-hairline pt-2"
            data-testid="technical-crossings-drawer"
          >
            <summary className="flex cursor-pointer list-none items-center justify-between text-xs font-semibold text-foreground">
              <span>
                عبورهای اخیر از میانگین
                <span className="ms-1 font-normal text-muted-foreground">
                  ({crossings.length.toLocaleString("fa-IR")})
                </span>
              </span>
              <span
                aria-hidden
                className="text-muted-foreground transition-transform group-open:rotate-180"
              >
                ▾
              </span>
            </summary>
            <div className="mt-1">
              <CrossingList crossings={crossings} />
            </div>
          </details>
        ))}

      {frame.distanceToSma200Percent !== null && (
        <div
          className="flex justify-between gap-1 border-t border-hairline pt-2 text-xs"
          data-testid="technical-sma200-distance"
        >
          <span>فاصله تا SMA ۲۰۰</span>
          <span dir="ltr">{signedPercentText(frame.distanceToSma200Percent)}</span>
        </div>
      )}

      {pivots && (
        <div className="space-y-1 border-t border-hairline pt-2">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h5 className="text-xs font-semibold text-foreground">
              {pivotSets.length > 1
                ? "نقاط پیوت (کلاسیک)"
                : `نقاط پیوت (کلاسیک، ${TIMEFRAME_FA[pivots.period] ?? pivots.period})`}
            </h5>
            {pivotSets.length > 1 && (
              <div
                className="inline-flex overflow-hidden rounded-lg text-[11px] ring-1 ring-hairline"
                role="tablist"
                aria-label="دورهٔ پیوت"
                data-testid="technical-pivot-tabs"
              >
                {pivotSets.map((set, index) => (
                  <button
                    key={set.period}
                    type="button"
                    role="tab"
                    aria-selected={set === pivots}
                    className={`px-2 py-0.5 ${set === pivots ? "bg-background font-semibold text-foreground" : "text-muted-foreground"}`}
                    onClick={() => setPivotIndex(index)}
                  >
                    {TIMEFRAME_FA[set.period] ?? set.period}
                  </button>
                ))}
              </div>
            )}
          </div>
          <dl
            className="grid grid-cols-4 gap-1 text-center text-[11px] sm:grid-cols-7"
            data-testid="technical-pivots"
          >
            {pivots.levels.map((level) => (
              <div key={level.name} className="rounded bg-background/60 p-1">
                <dt className="text-muted-foreground">{level.name}</dt>
                <dd
                  className={
                    level.name.startsWith("S")
                      ? "text-destructive"
                      : level.name.startsWith("R")
                        ? "text-emerald"
                        : "text-foreground"
                  }
                >
                  {formatNumber(Math.round(level.value))}
                </dd>
              </div>
            ))}
          </dl>
        </div>
      )}

      {data.notes.length > 0 && (
        <ul className="space-y-1 border-t border-hairline pt-2" data-testid="technical-notes">
          {data.notes.map((note) => (
            <li
              key={note.code + note.textFa}
              className="rounded-lg bg-amber-50 px-2 py-1 text-[11px] leading-5 text-amber-800 dark:bg-amber-950/40 dark:text-amber-200"
            >
              {note.textFa}
            </li>
          ))}
        </ul>
      )}

      <p className="text-[11px] leading-5 text-muted-foreground" data-testid="technical-disclaimer">
        {data.disclaimer}
        {!picture && (
          <>
            {" "}
            <a href="/technical-guide" className="text-emerald underline-offset-2 hover:underline">
              روش محاسبه و محدودیت‌ها
            </a>
          </>
        )}
      </p>
    </section>
  );
}
