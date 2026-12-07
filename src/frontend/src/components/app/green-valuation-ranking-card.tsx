import { Gauge, TrendingDown } from "lucide-react";
import { useId, useMemo, useState, type KeyboardEvent } from "react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  GREEN_VALUE_DEFINITION,
  GREEN_VALUE_NOT_ADVICE,
  gaugesQuestion,
  priceText,
  ratioText,
} from "@/lib/chat/green-value-buyers";
import {
  GREEN_RANKING_ORDERS,
  GREEN_RANKING_TITLE,
  ORDER_LABELS,
  ORDER_SORT_LINES,
  coverageLine,
  discountOf,
  discountText,
  moreRowsLine,
  sortRows,
  type GreenRankingOrder,
  type GreenValuationRankingCard as RankingCardData,
  type GreenValuationRankingRow,
} from "@/lib/chat/green-valuation-ranking";
import { jalaliDayText } from "@/lib/chat/major-shareholders";
import { persianCount } from "@/lib/format/fund-portfolio";
import { cn } from "@/lib/utils";

/*
 * Feature 190: today's all-green shares, ordered by how far each gauge sits below its middle. Header with the sort line,
 * a five-way sort selector (client side: no request, no credit), rows with the three discounts (each with its value
 * and middle), the coverage, definition and no-advice lines. The first rows the question asked for («سه سهم اول») are
 * marked. Rows wrap; nothing scrolls sideways at 360 px. The answer picture shows the first ten rows without controls.
 * Neutral wording: «مرتب‌شده بر اساس», never «بهترین» (OQ-193).
 */

const focusRing = "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40";
const PICTURE_ROWS = 10;

export function GreenValuationRankingCard({
  data,
  order: controlledOrder,
  onOrderChange,
  onAsk,
}: {
  data: RankingCardData;
  /** The order shown; without it the card keeps its own, starting with the server's. */
  order?: GreenRankingOrder;
  onOrderChange?: (order: GreenRankingOrder) => void;
  /** Sends a follow-up question (a share's gauges); without it the symbols are plain text. */
  onAsk?: (question: string) => void;
}) {
  const picture = useIsAnswerPicture();
  const [ownOrder, setOwnOrder] = useState<GreenRankingOrder>(data.order);
  const order = picture ? data.order : (controlledOrder ?? ownOrder);
  const choose = (next: GreenRankingOrder) => {
    setOwnOrder(next);
    onOrderChange?.(next);
  };
  const sorted = useMemo(() => sortRows(data.rows, order), [data.rows, order]);
  const rows = picture ? sorted.slice(0, PICTURE_ROWS) : sorted;
  const more = moreRowsLine(data.moreRows + (sorted.length - rows.length));
  const coverage = coverageLine(data.coverage);
  const ask = picture ? undefined : onAsk;
  const selectorId = useId();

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

      {!picture && <OrderSelector id={selectorId} order={order} onChange={choose} />}

      <ol className="divide-y divide-hairline" data-testid="green-ranking-rows">
        {rows.map((row, index) => (
          <Row
            key={row.isin}
            row={row}
            position={index + 1}
            order={order}
            asked={index < data.count}
            onAsk={ask}
          />
        ))}
      </ol>
      {more && (
        <p className="text-[11px] leading-5 text-muted-foreground" data-testid="green-ranking-more">
          {more}
        </p>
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

function OrderSelector({
  id,
  order,
  onChange,
}: {
  id: string;
  order: GreenRankingOrder;
  onChange: (order: GreenRankingOrder) => void;
}) {
  const onKeyDown = (event: KeyboardEvent<HTMLButtonElement>) => {
    if (!["ArrowLeft", "ArrowRight"].includes(event.key)) return;
    event.preventDefault();
    const index = GREEN_RANKING_ORDERS.indexOf(order);
    // RTL: the left arrow moves to the next option.
    const step = event.key === "ArrowLeft" ? 1 : -1;
    const next =
      GREEN_RANKING_ORDERS[
        (index + step + GREEN_RANKING_ORDERS.length) % GREEN_RANKING_ORDERS.length
      ];
    onChange(next);
    document.getElementById(`${id}-${next}`)?.focus();
  };
  return (
    <div role="radiogroup" aria-label="مرتب‌سازی بر اساس" className="flex flex-wrap gap-1.5">
      {GREEN_RANKING_ORDERS.map((option) => {
        const active = option === order;
        return (
          <button
            key={option}
            id={`${id}-${option}`}
            type="button"
            role="radio"
            aria-checked={active}
            tabIndex={active ? 0 : -1}
            onClick={() => onChange(option)}
            onKeyDown={onKeyDown}
            className={cn(
              "min-h-9 rounded-lg px-2.5 py-1 text-xs leading-5 ring-1",
              active
                ? "bg-emerald/10 text-foreground ring-emerald/40"
                : "text-muted-foreground ring-hairline hover:text-foreground",
              focusRing,
            )}
          >
            {ORDER_LABELS[option]}
          </button>
        );
      })}
    </div>
  );
}

function Row({
  row,
  position,
  order,
  asked,
  onAsk,
}: {
  row: GreenValuationRankingRow;
  position: number;
  order: GreenRankingOrder;
  asked: boolean;
  onAsk?: (question: string) => void;
}) {
  const items: {
    key: GreenRankingOrder;
    label: string;
    now: string;
    middle: string;
    value: number;
  }[] = [
    {
      key: "pe",
      label: "P/E",
      now: ratioText(row.gauges.pe),
      middle: ratioText(row.gauges.peMean),
      value: row.peDiscount,
    },
    {
      key: "ps",
      label: "P/S",
      now: ratioText(row.gauges.ps),
      middle: ratioText(row.gauges.psMean),
      value: row.psDiscount,
    },
    {
      key: "equilibrium",
      label: "قیمت",
      now: priceText(row.gauges.price),
      middle: priceText(row.gauges.equilibriumMedian),
      value: row.equilibriumDiscount,
    },
  ];
  // The figure the row is ordered by, with its name.
  const headline =
    order === "average" ? "میانگین" : order === "weakest" ? "ضعیف‌ترین" : ORDER_LABELS[order];
  return (
    <li className="min-w-0 py-2" data-testid="green-ranking-row" data-asked={asked || undefined}>
      <div className="flex min-w-0 items-start gap-2">
        <span
          className={cn(
            "mt-0.5 w-6 shrink-0 text-center text-xs tabular-nums font-fanum",
            asked ? "font-semibold text-emerald" : "text-muted-foreground",
          )}
        >
          {persianCount(position)}
        </span>
        <div className="min-w-0 flex-1 space-y-1">
          <div className="flex min-w-0 flex-wrap items-baseline gap-x-2">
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
            <span className="truncate text-[11px] text-muted-foreground">{row.companyName}</span>
          </div>
          <ul className="flex flex-wrap gap-1" aria-label={`فاصلهٔ عقربه‌های ${row.symbol}`}>
            {items.map((item) => (
              <li
                key={item.key}
                className={cn(
                  "rounded-md px-1.5 py-0.5 text-[10px] leading-4 text-muted-foreground ring-1",
                  order === item.key
                    ? "bg-emerald/10 ring-emerald/40"
                    : "bg-emerald/5 ring-emerald/20",
                )}
              >
                <span className="text-foreground">{item.label}</span>{" "}
                <span className="tabular-nums font-fanum">{item.now}</span>
                <span className="mx-0.5">از</span>
                <span className="tabular-nums font-fanum">{item.middle}</span>
                <span className="ms-1 tabular-nums font-fanum font-semibold text-emerald">
                  {discountText(item.value)} زیر
                </span>
              </li>
            ))}
          </ul>
        </div>
        <div className="shrink-0 text-end">
          <div className="text-sm font-semibold tabular-nums font-fanum text-emerald">
            {discountText(discountOf(row, order))}
          </div>
          <div className="text-[11px] text-muted-foreground">{headline}</div>
        </div>
      </div>
    </li>
  );
}
