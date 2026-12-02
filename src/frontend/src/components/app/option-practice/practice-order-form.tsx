import { formatNumber } from "@/lib/format/persian";
import type { PracticeQuote } from "@/lib/option-practice.functions";
import { day, moment, rial } from "@/lib/option-practice/format";
import { PRACTICE_TEXT, TICKET_TEXT } from "@/lib/option-practice/wording";
import { Figure } from "./practice-ui";

/**
 * The book and figures of a contract. With `onPrice` (the ticket of Change 174 broker-style-terminal) a price of the book
 * is a button that makes it the order's limit; the text stays the same.
 */
export function QuoteFigures({
  quote,
  onPrice,
}: {
  quote: PracticeQuote;
  onPrice?: (price: number) => void;
}) {
  const level = (price: number | null, depth: number | null, missing: string) => {
    if (price === null) return missing;
    const text = `${rial(price)} (${formatNumber(depth ?? 0)} قرارداد)`;
    return onPrice ? (
      <button
        type="button"
        className="rounded text-start underline decoration-dotted underline-offset-4 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
        aria-label={`${text}، ${TICKET_TEXT.usePrice}`}
        onClick={() => onPrice(price)}
      >
        {text}
      </button>
    ) : (
      text
    );
  };
  return (
    <>
      <dl className="grid gap-3 text-sm sm:grid-cols-2">
        <Figure label="کمترین قیمت فروشنده">
          {level(quote.ask, quote.askDepth, PRACTICE_TEXT.noSeller)}
        </Figure>
        <Figure label="بیشترین قیمت خریدار">
          {level(quote.bid, quote.bidDepth, PRACTICE_TEXT.noBuyer)}
        </Figure>
        <Figure label="قیمت دارایی پایه">
          {quote.underlyingPrice === null || quote.underlyingTradingDate === null
            ? "—"
            : `${rial(quote.underlyingPrice)} (${day(quote.underlyingTradingDate)})`}
        </Figure>
        {quote.theoreticalValue !== null && (
          <Figure label="ارزش نظری (رقم مدل)">{rial(Math.round(quote.theoreticalValue))}</Figure>
        )}
        {quote.impliedVolatility !== null && (
          <Figure label="نوسان ضمنی سالانه">
            {`${formatNumber(quote.impliedVolatility * 100, { maximumFractionDigits: 1 })}٪`}
          </Figure>
        )}
        {quote.delta !== null && (
          <Figure label="دلتا">
            <bdi dir="ltr">
              {formatNumber(quote.delta, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
            </bdi>
          </Figure>
        )}
      </dl>
      <p className="text-xs leading-6 text-muted-foreground">
        {quote.orderBookObservedAt &&
          `زمان آخرین دفتر سفارش: ${moment(quote.orderBookObservedAt)}. `}
        {PRACTICE_TEXT.bookIsPast}
      </p>
    </>
  );
}
