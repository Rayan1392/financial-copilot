import { Factory } from "lucide-react";
import {
  billionTomanText,
  comparisonText,
  periodText,
  type ImeMonthlyPreviewRow,
  type ImeSalesPreviewCard as ImeCardData,
} from "@/lib/chat/ime-sales-preview";
import { formatNumber, toPersianNumerals } from "@/lib/format/persian";

/*
 * Feature 205 Slice C (FR-9): one company's month on the commodity exchange. Header with the month and the period
 * («۱۲ روز معاملاتی تا امروز» or «ماه کامل»), the sales figure (domestic + export), its comparisons, the month-end
 * estimate band or the reason it is withheld, the past months next to Codal sales, and the disclaimer. Everything
 * wraps; nothing scrolls sideways at 360 px. The server owns every number; this card only lays them out.
 */

const TITLE = "فروش در بورس کالا";

export function ImeSalesPreviewCard({ data }: { data: ImeCardData }) {
  // BUG-168: every market and contract type, سلف included (the server's SalesValue).
  const salesValue = data.spotValue + data.exportValue + data.forwardValue;
  const parts = [
    data.spotValue > 0 && `نقدی و نسیه ${billionTomanText(data.spotValue)}`,
    data.forwardValue > 0 && `سلف ${billionTomanText(data.forwardValue)}`,
    data.exportValue > 0 && `صادراتی ${billionTomanText(data.exportValue)}`,
  ].filter((part): part is string => Boolean(part));
  const comparisons = [
    data.versusPreviousMonth && comparisonText(data.versusPreviousMonth, data.previousMonthLabelFa),
    data.versusSameMonthLastYear &&
      comparisonText(data.versusSameMonthLastYear, data.sameMonthLastYearLabelFa),
  ].filter((line): line is string => Boolean(line));
  const maxHistory = Math.max(
    1,
    ...data.history.map((point) => Math.max(point.imeValue, point.codalSales ?? 0)),
  );

  return (
    <section
      className="min-w-0 space-y-3 rounded-xl bg-surface p-3 ring-1 ring-hairline"
      aria-label={TITLE}
      data-testid="ime-sales-preview-card"
    >
      <header className="min-w-0 space-y-1">
        <h3 className="flex flex-wrap items-center gap-1 text-sm font-semibold text-foreground">
          <Factory className="size-4 text-emerald" aria-hidden />
          {TITLE} · {data.symbol}
          <span className="text-xs font-normal text-muted-foreground">({data.companyName})</span>
        </h3>
        <p className="text-[11px] leading-5 text-muted-foreground" data-testid="ime-period">
          {data.monthLabelFa} · {periodText(data)}
        </p>
      </header>

      <dl className="grid grid-cols-1 gap-2 sm:grid-cols-2">
        <div className="rounded-lg bg-background/60 p-2 ring-1 ring-hairline">
          <dt className="text-[11px] text-muted-foreground">فروش در بورس کالا</dt>
          <dd className="text-base font-semibold text-foreground" data-testid="ime-sales-value">
            {billionTomanText(salesValue)}
          </dd>
          {parts.length > 1 && (
            <dd
              className="text-[11px] leading-5 text-muted-foreground"
              data-testid="ime-sales-parts"
            >
              {parts.join(" · ")}
            </dd>
          )}
          {data.spotQuantity > 0 && (
            <dd className="text-[11px] leading-5 text-muted-foreground">
              مقدار: {formatNumber(Math.round(data.spotQuantity))} {data.unit ?? ""}
            </dd>
          )}
        </div>

        <div className="rounded-lg bg-background/60 p-2 ring-1 ring-hairline">
          <dt className="text-[11px] text-muted-foreground">تخمین فروش گزارش ماهانه</dt>
          {data.estimate ? (
            <dd className="text-sm font-semibold text-foreground" data-testid="ime-estimate">
              {billionTomanText(data.estimate.mid)}
              <span className="block text-[11px] font-normal leading-5 text-muted-foreground">
                بازه: {billionTomanText(data.estimate.low)} تا{" "}
                {billionTomanText(data.estimate.high)}
              </span>
            </dd>
          ) : (
            <dd
              className="text-[11px] leading-5 text-muted-foreground"
              data-testid="ime-estimate-block"
            >
              {data.estimateBlockFa ?? "تخمین برای این ماه در دسترس نیست."}
            </dd>
          )}
          {data.codalSales !== null && (
            <dd
              className="text-[11px] leading-5 text-muted-foreground"
              data-testid="ime-codal-sales"
            >
              گزارش‌شده در کدال: {billionTomanText(data.codalSales)}
            </dd>
          )}
          {data.coverageLineFa && (
            <dd className="text-[11px] leading-5 text-muted-foreground">{data.coverageLineFa}</dd>
          )}
        </div>
      </dl>

      {comparisons.length > 0 && (
        <ul className="space-y-0.5 text-xs leading-5 text-foreground" data-testid="ime-comparisons">
          {comparisons.map((line) => (
            <li key={line}>{line}</li>
          ))}
        </ul>
      )}

      {data.history.length > 0 && (
        <div className="space-y-1">
          <p className="text-[11px] text-muted-foreground">
            ماه‌های گذشته (بورس کالا در برابر فروش کدال)
          </p>
          <ol className="space-y-1" data-testid="ime-history">
            {data.history.map((point) => (
              <li key={point.yearMonth} className="grid grid-cols-[4.5rem_1fr] items-center gap-2">
                <span className="text-[11px] text-muted-foreground">{point.monthLabelFa}</span>
                <div className="min-w-0 space-y-0.5">
                  <Bar value={point.imeValue} max={maxHistory} className="bg-emerald/70" />
                  {point.codalSales !== null && (
                    <Bar
                      value={point.codalSales}
                      max={maxHistory}
                      className="bg-muted-foreground/40"
                    />
                  )}
                  <p className="text-[10px] leading-4 text-muted-foreground">
                    {billionTomanText(point.imeValue)}
                    {point.codalSales !== null && ` از ${billionTomanText(point.codalSales)} کدال`}
                    {point.sharePercent !== null &&
                      ` (${toPersianNumerals(Math.round(point.sharePercent))}٪)`}
                  </p>
                </div>
              </li>
            ))}
          </ol>
        </div>
      )}

      <p className="text-[11px] leading-5 text-muted-foreground" data-testid="ime-disclaimer">
        {data.disclaimerFa}
      </p>
    </section>
  );
}

function Bar({ value, max, className }: { value: number; max: number; className: string }) {
  const width = `${Math.max(2, Math.round((value / max) * 100))}%`;
  return (
    <div className="h-1.5 w-full rounded-full bg-hairline/40" aria-hidden>
      <div className={`h-1.5 rounded-full ${className}`} style={{ width }} />
    </div>
  );
}

/** FR-10: the commodity-exchange line under the monthly sales chart for the month Codal has not reported yet. */
export function ImeMonthlyPreviewLine({ row }: { row: ImeMonthlyPreviewRow }) {
  return (
    <aside
      className="space-y-0.5 rounded-lg bg-emerald/5 p-2 text-xs leading-5 ring-1 ring-emerald/20"
      data-testid="ime-monthly-preview-row"
    >
      <p className="text-foreground">{toPersianNumerals(row.textFa)}</p>
      {row.coverageLineFa && (
        <p className="text-[11px] text-muted-foreground">{row.coverageLineFa}</p>
      )}
      <p className="text-[11px] italic text-muted-foreground">{row.disclaimerFa}</p>
    </aside>
  );
}
