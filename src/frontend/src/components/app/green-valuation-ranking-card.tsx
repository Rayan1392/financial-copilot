import { ChevronLeft, Gauge, TrendingDown } from "lucide-react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  GREEN_VALUE_DEFINITION,
  GREEN_VALUE_NOT_ADVICE,
  gaugesQuestion,
  priceText,
} from "@/lib/chat/green-value-buyers";
import {
  GREEN_RANKING_TITLE,
  ORDER_LABELS,
  ORDER_SORT_LINES,
  coverageLine,
  discountOf,
  discountText,
  gaugeRatioText,
  nextButtonLabel,
  weakestGauge,
  type GaugeKey,
  pageLine,
  type GreenRankingOrder,
  type GreenValuationRankingCard as RankingCardData,
  type GreenValuationRankingRow,
} from "@/lib/chat/green-valuation-ranking";
import { jalaliDayText } from "@/lib/chat/major-shareholders";
import { persianCount } from "@/lib/format/fund-portfolio";
import { toPersianNumerals } from "@/lib/format/persian";
import { cn } from "@/lib/utils";

/*
 * Feature 190, change «paged-paid-list»: one page (≤ 5 rows) of today's all-green shares, ranked in the whole list.
 * Header with the sort line and «ردیف ۶ تا ۱۰ از ۲۳», order chips (each asks page 1 in that order, a new paid question,
 * OQ-423), rows with the three discounts (each with its value and middle), the next button «۵ سهم بعدی (۳ اعتبار)»
 * (OQ-424), and the coverage, definition and no-advice lines. Questions and prices come from the server. Rows wrap;
 * nothing scrolls sideways at 360 px. The answer picture shows the page without buttons. Neutral wording: «مرتب‌شده بر
 * اساس», never «بهترین» (OQ-193).
 */

const focusRing = "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40";

export function GreenValuationRankingCard({
  data,
  onAsk,
}: {
  data: RankingCardData;
  /** Sends a question (a share's gauges, the next page, another order); without it there are no buttons. */
  onAsk?: (question: string) => void;
}) {
  const picture = useIsAnswerPicture();
  const order = data.order;
  const coverage = coverageLine(data.coverage);
  const ask = picture ? undefined : onAsk;
  const price = `${toPersianNumerals(data.creditsPerPage)} اعتبار`;

  return (
    <section
      className="min-w-0 space-y-3 rounded-xl bg-surface p-3 ring-1 ring-hairline"
      aria-label={GREEN_RANKING_TITLE}
      data-testid="green-valuation-ranking-card"
    >
      <header className="min-w-0 space-y-1">
        <h3 className="text-sm font-semibold text-foreground">
          {GREEN_RANKING_TITLE}
          <span className="ms-1 text-xs font-normal text-muted-foreground">
            ({persianCount(data.greenShares)} سهم)
          </span>
        </h3>
        <p
          className="text-[11px] leading-5 text-muted-foreground"
          data-testid="green-ranking-sort-line"
        >
          مرتب‌شده بر اساس: <span className="text-foreground">{ORDER_SORT_LINES[order]}</span> ·
          ارزش‌گذاری:{" "}
          <span className="whitespace-nowrap">امروز، {jalaliDayText(data.valuedOnJalali)}</span>
        </p>
        <ul className="flex flex-wrap gap-1.5 pt-1" aria-label="شرط سه‌سبز">
          {["P/E زیر میانگین", "P/S زیر میانگین", "قیمت زیر میانهٔ بازهٔ تعادلی"].map((label) => (
            <li
              key={label}
              className="inline-flex items-center gap-1 rounded-full bg-emerald/10 px-2 py-0.5 text-[11px] leading-5 text-emerald ring-1 ring-emerald/30"
            >
              <TrendingDown className="size-3" aria-hidden />
              {label}
            </li>
          ))}
        </ul>
      </header>

      {ask && (
        <div className="space-y-1">
          <p className="text-[11px] leading-5 text-muted-foreground">
            مرتب‌سازی دیگر (پرسش تازه، {price}):
          </p>
          <ul className="flex flex-wrap gap-1.5" aria-label="مرتب‌سازی بر اساس">
            {data.orderChoices.map((choice) => {
              const current = choice.order === order;
              return (
                <li key={choice.order}>
                  <button
                    type="button"
                    disabled={current}
                    aria-current={current || undefined}
                    onClick={() => ask(choice.question)}
                    title={current ? undefined : `${choice.question} (${price})`}
                    data-testid={`green-ranking-order-${choice.order}`}
                    className={cn(
                      "min-h-9 rounded-lg px-2.5 py-1 text-xs leading-5 ring-1",
                      current
                        ? "bg-emerald/10 text-foreground ring-emerald/40"
                        : "text-muted-foreground ring-hairline hover:text-foreground",
                      focusRing,
                    )}
                  >
                    {ORDER_LABELS[choice.order]}
                  </button>
                </li>
              );
            })}
          </ul>
        </div>
      )}

      <p className="text-[11px] leading-5 text-muted-foreground" data-testid="green-ranking-page">
        {pageLine(data)}
      </p>
      <ol className="divide-y divide-hairline" data-testid="green-ranking-rows">
        {data.rows.map((row) => (
          <Row key={row.isin} row={row} order={order} onAsk={ask} />
        ))}
      </ol>
      {ask && data.nextQuestion && (
        <button
          type="button"
          onClick={() => ask(data.nextQuestion!)}
          title={data.nextQuestion}
          data-testid="green-ranking-next"
          className={cn(
            "inline-flex min-h-9 w-full items-center justify-center gap-1 rounded-lg px-3 py-1.5 text-xs font-medium text-foreground ring-1 ring-emerald/40 hover:bg-emerald/10",
            focusRing,
          )}
        >
          {nextButtonLabel(data)}
          <ChevronLeft className="size-3.5" aria-hidden />
        </button>
      )}

      <footer className="space-y-1 text-[11px] leading-5 text-muted-foreground">
        <p>{GREEN_VALUE_DEFINITION}</p>
        <p>فاصله یعنی چند درصد زیر میانگین تاریخی (یا زیر میانهٔ بازهٔ تعادلی) است.</p>
        {coverage && <p data-testid="green-ranking-coverage">{coverage}</p>}
        <p>{GREEN_VALUE_NOT_ADVICE}</p>
      </footer>
    </section>
  );
}

/*
 * One share: rank, symbol and company on the first line with the figure the list is ordered by; under it three equal
 * gauge cells (P/E, P/S, price), each with its distance in large type and two small labelled lines, «امروز» and
 * «میانگین» (or «میانه» for the price). Every number
 * sits in its own <bdi> with words between, so right-to-left text never runs two numbers together. The cell the order
 * reads is outlined: the named gauge, or for «ضعیف‌ترین عقربه» the gauge with the smallest distance.
 */
function Row({
  row,
  order,
  onAsk,
}: {
  row: GreenValuationRankingRow;
  order: GreenRankingOrder;
  onAsk?: (question: string) => void;
}) {
  const weakest = weakestGauge(row);
  const cells: {
    key: GaugeKey;
    label: string;
    middleLabel: string;
    middleShort: string;
    now: string;
    middle: string;
    value: number;
  }[] = [
    {
      key: "pe",
      label: "P/E",
      middleLabel: "میانگین",
      middleShort: "میانگین",
      now: gaugeRatioText(row.gauges.pe),
      middle: gaugeRatioText(row.gauges.peMean),
      value: row.peDiscount,
    },
    {
      key: "ps",
      label: "P/S",
      middleLabel: "میانگین",
      middleShort: "میانگین",
      now: gaugeRatioText(row.gauges.ps),
      middle: gaugeRatioText(row.gauges.psMean),
      value: row.psDiscount,
    },
    {
      key: "equilibrium",
      label: "قیمت",
      middleLabel: "میانهٔ تعادلی",
      middleShort: "میانه",
      now: priceText(row.gauges.price),
      middle: priceText(row.gauges.equilibriumMedian),
      value: row.equilibriumDiscount,
    },
  ];
  const marked: GaugeKey | null =
    order === "average" ? null : order === "weakest" ? weakest : order;
  const weakestLabel = cells.find((cell) => cell.key === weakest)!.label;
  // The figure the row is ordered by, with its name.
  const headline =
    order === "average"
      ? "میانگین سه فاصله"
      : order === "weakest"
        ? `کمترین: ${weakestLabel}`
        : `فاصلهٔ ${ORDER_LABELS[order]}`;
  return (
    <li className="min-w-0 space-y-2 py-2.5" data-testid="green-ranking-row">
      <div className="flex min-w-0 items-start gap-2">
        <span className="mt-1 w-6 shrink-0 text-center text-xs tabular-nums font-fanum text-muted-foreground">
          {persianCount(row.rank)}
        </span>
        <div className="flex min-w-0 flex-1 flex-wrap items-baseline gap-x-2">
          {onAsk ? (
            <button
              type="button"
              onClick={() => onAsk(gaugesQuestion(row.symbol))}
              title={gaugesQuestion(row.symbol)}
              className={cn(
                "inline-flex items-center gap-1 rounded-md text-[17px] font-bold leading-6 text-foreground hover:text-emerald",
                focusRing,
              )}
            >
              {row.symbol}
              <Gauge className="size-3.5 text-muted-foreground" aria-hidden />
            </button>
          ) : (
            <span className="text-[17px] font-bold leading-6 text-foreground">{row.symbol}</span>
          )}
          <span className="min-w-0 truncate text-[11px] text-muted-foreground">
            {row.companyName}
          </span>
        </div>
        <div className="shrink-0 text-end" data-testid="green-ranking-headline">
          <div className="text-base font-semibold leading-6 tabular-nums font-fanum text-emerald">
            <bdi>{discountText(discountOf(row, order))}</bdi>
          </div>
          <div className="text-[10px] leading-4 text-muted-foreground">{headline}</div>
        </div>
      </div>
      <ul
        className="grid max-w-xl grid-cols-3 gap-1.5 sm:ps-8"
        aria-label={`فاصلهٔ عقربه‌های ${row.symbol}`}
      >
        {cells.map((cell) => {
          const isMarked = marked === cell.key;
          return (
            <li
              key={cell.key}
              data-testid={`green-ranking-gauge-${cell.key}`}
              data-marked={isMarked || undefined}
              aria-label={`${cell.label}: ${discountText(cell.value)} زیر ${cell.middleLabel}؛ امروز ${cell.now}، ${cell.middleLabel} ${cell.middle}`}
              className={cn(
                "min-w-0 rounded-lg px-2 py-1.5 ring-1",
                isMarked ? "bg-emerald/10 ring-emerald/50" : "bg-emerald/5 ring-emerald/15",
              )}
            >
              <div className="flex items-baseline justify-between gap-1">
                <span className="text-[10px] leading-4 text-muted-foreground">{cell.label}</span>
                <span className="text-[10px] leading-4 text-muted-foreground">زیر</span>
              </div>
              <div className="text-sm font-semibold leading-5 tabular-nums font-fanum text-emerald">
                <bdi>{discountText(cell.value)}</bdi>
              </div>
              <dl
                className="space-y-0.5 text-[10px] leading-4 tabular-nums font-fanum text-muted-foreground"
                data-testid="green-ranking-gauge-values"
                aria-hidden
              >
                <div className="flex justify-between gap-1">
                  <dt>امروز</dt>
                  <dd className="text-foreground">
                    <bdi>{cell.now}</bdi>
                  </dd>
                </div>
                <div className="flex justify-between gap-1">
                  <dt className="truncate">{cell.middleShort}</dt>
                  <dd>
                    <bdi>{cell.middle}</bdi>
                  </dd>
                </div>
              </dl>
            </li>
          );
        })}
      </ul>
    </li>
  );
}
