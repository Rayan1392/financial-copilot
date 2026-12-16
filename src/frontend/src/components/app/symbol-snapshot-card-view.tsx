import type { ReactNode } from "react";
import { ArrowDown, ArrowUp } from "lucide-react";
import type { SymbolSnapshotRatio, SymbolSnapshotResult } from "@/lib/chat.functions";
import { GaugeDial, LABEL_INDEX, SECTOR_COLORS } from "@/components/app/technical-overview-card";
import { LABEL_FA, type TechnicalGauge } from "@/lib/chat/technical-overview";
import { marketValueBillionToman } from "@/lib/chat/symbol-snapshot";
import {
  availableValuation,
  distanceToAverage,
  equilibriumLine,
  ratioText,
} from "@/lib/chat/symbol-valuation";
import { formatNumber, formatPercent, toPersianDigits } from "@/lib/format/persian";
import { cn } from "@/lib/utils";

const YEAR_OVER_YEAR_LABEL = "نسبت به فصل مشابه سال قبل";

function Change({
  label,
  value,
  labelHidden = false,
}: {
  label: string;
  value?: number | null;
  labelHidden?: boolean;
}) {
  if (value === undefined || value === null) return null;
  const Icon = value > 0 ? ArrowUp : value < 0 ? ArrowDown : null;
  return (
    <span className="inline-flex items-center gap-1 text-xs text-muted-foreground">
      <span className={labelHidden ? "sr-only" : undefined}>{label}</span>
      <span
        className={cn(
          "inline-flex items-center gap-0.5 font-medium tabular-nums font-fanum",
          value > 0 && "text-emerald-600 dark:text-emerald-400",
          value < 0 && "text-rose-600 dark:text-rose-400",
        )}
      >
        {Icon && <Icon aria-hidden className="size-3" />}
        <bdi dir="ltr">{formatPercent(value)}</bdi>
      </span>
    </span>
  );
}

function Section({
  title,
  period,
  notice,
  children,
}: {
  title: string;
  period?: string | null;
  notice?: string | null;
  children?: ReactNode;
}) {
  return (
    <div className="space-y-1.5 p-3 sm:p-4">
      <h3 className="flex flex-wrap items-baseline gap-x-2 text-xs font-medium text-muted-foreground">
        <span>{title}</span>
        {period && <span className="font-normal">{toPersianDigits(period)}</span>}
      </h3>
      {notice ? <p className="text-xs leading-6 text-muted-foreground">{notice}</p> : children}
    </div>
  );
}

/** Change «symbol-card-enrich»: one of the three daily gauges, smaller than on the full technical card. */
function SnapshotGauge({
  title,
  gauge,
  main,
}: {
  title: string;
  gauge: TechnicalGauge;
  main?: boolean;
}) {
  const label = gauge.showNeedle && gauge.label && gauge.label in LABEL_INDEX ? gauge.label : null;
  return (
    <div className="min-w-0 text-center">
      <h4
        className={
          main ? "text-xs font-semibold text-foreground" : "text-[11px] text-muted-foreground"
        }
      >
        {title}
      </h4>
      <GaugeDial gauge={gauge} size={main ? 168 : 136} />
      <p
        className={
          label
            ? "-mt-1 text-xs font-semibold sm:text-sm"
            : "-mt-1 text-[11px] text-muted-foreground"
        }
        style={label ? { color: SECTOR_COLORS[LABEL_INDEX[label]] } : undefined}
        data-testid="snapshot-gauge-label"
      >
        {label ? LABEL_FA[label] : "پوشش ناکافی"}
      </p>
    </div>
  );
}

/**
 * Change «symbol-card-enrich» (owner, 2026-12-16): the three daily gauges of the newest technical snapshot, the same
 * values as «تحلیل تکنیکال X». With `onAsk` the whole section is one button that sends that question.
 */
function TechnicalSection({
  symbol,
  technical,
  onAsk,
}: {
  symbol: string;
  technical: NonNullable<SymbolSnapshotResult["technical"]>;
  onAsk?: (question: string) => void;
}) {
  const { summary, oscillators, movingAverages } = technical;
  if (technical.status !== "Available" || !summary || !oscillators || !movingAverages) return null;
  const question = `تحلیل تکنیکال ${symbol}`;
  const body = (
    <>
      <h3 className="flex flex-wrap items-baseline gap-x-2 text-xs font-medium text-muted-foreground">
        <span>تحلیل تکنیکال</span>
        {technical.tradingDateJalali && (
          <span className="font-normal">
            روزانه · {toPersianDigits(technical.tradingDateJalali)}
          </span>
        )}
      </h3>
      <div
        className="grid grid-cols-[1fr_1.2fr_1fr] items-end gap-1.5 pt-1"
        data-testid="snapshot-technical-gauges"
      >
        <SnapshotGauge title="اسیلاتورها" gauge={oscillators} />
        <SnapshotGauge title="خلاصه" gauge={summary} main />
        <SnapshotGauge title="میانگین‌های متحرک" gauge={movingAverages} />
      </div>
      {onAsk && (
        <p className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1 pt-1 text-[11px] text-muted-foreground">
          <span>برای خلاصهٔ کامل تکنیکال بزنید</span>
          <span className="font-medium text-emerald">
            <bdi>{question}</bdi> ←
          </span>
        </p>
      )}
    </>
  );
  return onAsk ? (
    <button
      type="button"
      onClick={() => onAsk(question)}
      aria-label={question}
      data-testid="snapshot-technical"
      className="block w-full space-y-1.5 p-3 text-start transition-colors hover:bg-muted/40 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-emerald/40 sm:p-4"
    >
      {body}
    </button>
  ) : (
    <div className="space-y-1.5 p-3 sm:p-4" data-testid="snapshot-technical">
      {body}
    </div>
  );
}

/** Change «card-v2»: «P/E ۵٫۹ · ۱۸٪ زیر میانگین»; nothing without the ratio. */
function RatioLine({ label, ratio }: { label: string; ratio?: SymbolSnapshotRatio | null }) {
  const value = ratioText(ratio);
  if (value === null) return null;
  const distance = distanceToAverage(ratio);
  return (
    <div className="flex flex-wrap items-baseline gap-x-3 gap-y-0.5" data-testid={`symbol-snapshot-${label === "P/E" ? "pe" : "ps"}`}>
      <span className="w-9 text-xs text-muted-foreground" dir="ltr">{label}</span>
      <span className="text-sm font-semibold tabular-nums font-fanum">
        <bdi dir="ltr">{value}</bdi>
      </span>
      {distance && (
        <span
          className={cn(
            "text-[11px]",
            distance.below ? "text-emerald-600 dark:text-emerald-400" : "text-rose-600 dark:text-rose-400",
          )}
        >
          {distance.text}
        </span>
      )}
    </div>
  );
}

function auditLabel(isAudited?: boolean | null): string | null {
  if (isAudited === undefined || isAudited === null) return null;
  return isAudited ? "حسابرسی‌شده" : "حسابرسی‌نشده";
}

/**
 * The default answer to a message that is only a ticker: latest price with the equilibrium range, P/E and P/S (change
 * «card-v2»), technical gauges (change «symbol-card-enrich»), monthly sales and quarterly report.
 */
export function SymbolSnapshotCardView({
  data,
  follow,
  onAskTechnical,
  picture = false,
}: {
  data: SymbolSnapshotResult;
  /** The follow button. Passed in, so this view (used by the Telegram picture bundle) imports no server function. */
  follow?: ReactNode;
  /** Sends «تحلیل تکنیکال X» when the gauges are pressed; absent in read-only views and pictures. */
  onAskTechnical?: (question: string) => void;
  /** The share/Telegram picture: no intro sentence, no follow button, gauges not a button. */
  picture?: boolean;
}) {
  const { price, monthlySales: monthly, quarterlyReport: quarterly } = data;
  const marketValue = marketValueBillionToman(price);
  const valuation = availableValuation(data);
  const equilibrium = equilibriumLine(data);
  const hasRatios = ratioText(valuation?.pe) !== null || ratioText(valuation?.ps) !== null;
  const details = [data.marketName, data.groupName].filter(Boolean).join(" · ");
  const audit = auditLabel(quarterly.isAudited);
  const quarterPeriod =
    quarterly.status === "Available"
      ? [quarterly.periodLabelFa, audit && `(${audit})`].filter(Boolean).join(" ")
      : null;

  return (
    <div className="space-y-3" dir="rtl">
      {!picture && <p className="text-sm leading-7">{data.introFa}</p>}
      <section
        aria-label={`خلاصهٔ نماد ${data.symbol}`}
        data-testid="symbol-snapshot-card"
        className="min-w-0 divide-y divide-hairline overflow-hidden rounded-xl bg-surface/60 ring-1 ring-hairline"
      >
        <header className="flex items-start justify-between gap-3 p-3 sm:p-4">
          <div className="min-w-0">
            <h2 className="text-sm font-semibold leading-6 break-words">
              {data.symbol}
              <span className="font-normal text-muted-foreground"> · {data.companyName}</span>
            </h2>
            {details && <p className="text-[11px] leading-5 text-muted-foreground">{details}</p>}
          </div>
          {!picture && follow}
        </header>

        <Section title="آخرین قیمت" notice={price.status === "Available" ? null : price.noticeFa}>
          <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
            <span className="text-lg font-semibold tabular-nums font-fanum">
              {formatNumber(price.latestPrice ?? 0)}{" "}
              <span className="text-[11px] font-normal text-muted-foreground">ریال</span>
            </span>
            <Change label="تغییر روزانه" value={price.dailyChangePercent} />
          </div>
          {equilibrium && (
            <p className="text-xs leading-5" data-testid="symbol-snapshot-equilibrium">
              <span className="text-muted-foreground">قیمت تعادلی: </span>
              <span className="font-semibold tabular-nums font-fanum">{equilibrium.range}</span>{" "}
              <span className="text-[11px] text-muted-foreground">
                ریال (میانه <bdi className="tabular-nums font-fanum">{equilibrium.midpoint}</bdi>)
              </span>
              {equilibrium.position && (
                <span className="text-[11px] text-muted-foreground"> — {equilibrium.position}</span>
              )}
            </p>
          )}
          {price.tradingDateJalali && (
            <p className="text-[11px] leading-5 text-muted-foreground">
              تاریخ معامله: <bdi>{toPersianDigits(price.tradingDateJalali)}</bdi>
            </p>
          )}
          {marketValue !== null && (
            <p className="text-xs leading-5" data-testid="symbol-snapshot-market-value">
              <span className="text-muted-foreground">ارزش بازار: </span>
              <span className="font-semibold tabular-nums font-fanum">{formatNumber(marketValue)}</span>{" "}
              <span className="text-[11px] text-muted-foreground">میلیارد تومان</span>
            </p>
          )}
        </Section>

        {hasRatios && (
          <Section title="ارزش‌گذاری">
            <div className="space-y-1" data-testid="symbol-snapshot-valuation">
              <RatioLine label="P/E" ratio={valuation?.pe} />
              <RatioLine label="P/S" ratio={valuation?.ps} />
            </div>
          </Section>
        )}

        {data.technical && (
          <TechnicalSection
            symbol={data.symbol}
            technical={data.technical}
            onAsk={picture ? undefined : onAskTechnical}
          />
        )}

        <Section
          title="فروش ماهانه"
          period={monthly.status === "Available" ? monthly.periodLabelFa : null}
          notice={monthly.status === "Available" ? null : monthly.noticeFa}
        >
          <span className="text-lg font-semibold tabular-nums font-fanum">
            {formatNumber(monthly.salesAmount ?? 0)}{" "}
            <span className="text-[11px] font-normal text-muted-foreground">
              {monthly.unitLabelFa}
            </span>
          </span>
          <div className="flex flex-wrap gap-x-4 gap-y-1">
            <Change label="نسبت به ماه قبل" value={monthly.monthOverMonthPercent} />
            <Change label="نسبت به ماه مشابه سال قبل" value={monthly.yearOverYearPercent} />
          </div>
        </Section>

        <Section
          title="گزارش فصلی"
          period={quarterPeriod}
          notice={quarterly.status === "Available" ? null : quarterly.noticeFa}
        >
          <dl className="space-y-2 sm:grid sm:grid-cols-[minmax(0,1fr)_auto_auto] sm:gap-x-5 sm:gap-y-2 sm:space-y-0">
            {(quarterly.rows ?? []).map((row) => (
              <div
                key={row.labelFa}
                className="grid gap-0.5 sm:col-span-3 sm:grid-cols-subgrid sm:items-baseline"
              >
                <dt className="min-w-0 text-xs text-muted-foreground">{row.labelFa}</dt>
                <dd className="text-sm font-medium tabular-nums font-fanum">
                  {row.value === undefined || row.value === null ? (
                    "—"
                  ) : (
                    <>
                      <bdi dir="ltr">{formatNumber(row.value)}</bdi>{" "}
                      <span className="text-[11px] font-normal text-muted-foreground">
                        {row.unitLabelFa}
                      </span>
                    </>
                  )}
                </dd>
                <dd>
                  <Change
                    label={YEAR_OVER_YEAR_LABEL}
                    value={row.yearOverYearPercent}
                    labelHidden
                  />
                </dd>
              </div>
            ))}
          </dl>
          {(quarterly.rows ?? []).some((row) => typeof row.yearOverYearPercent === "number") && (
            <p className="text-[11px] leading-5 text-muted-foreground">
              درصدها {YEAR_OVER_YEAR_LABEL} است.
            </p>
          )}
        </Section>
      </section>
    </div>
  );
}
