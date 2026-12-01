import { useMutation } from "@tanstack/react-query";
import { useServerFn } from "@tanstack/react-start";
import { useState, type FormEvent } from "react";
import { formatNumber } from "@/lib/format/persian";
import {
  getPracticeQuote,
  placePracticeOrder,
  type PracticeOrder,
  type PracticeQuote,
} from "@/lib/option-practice.functions";
import { tradeFee } from "@/lib/option-practice/cost";
import { day, moment, rial, sideText } from "@/lib/option-practice/format";
import { readWholeNumber } from "@/lib/option-practice/input";
import { PRACTICE_TEXT, failureText } from "@/lib/option-practice/wording";
import { useOrderKey, usePracticeWrite } from "./practice-queries";
import { BUTTON, Field, Figure, INPUT, Notice, Section } from "./practice-ui";

interface BuyOrder {
  action: "buy";
  contractSymbol: string;
  quantity: number;
  limitPrice: number;
  reason?: string;
}

/** The order to buy: the contract, its last book and figures, then the order with its largest possible loss. */
export function OrderForm({ sessionCheckOn }: { sessionCheckOn: boolean }) {
  const fetchQuote = useServerFn(getPracticeQuote);
  const place = useServerFn(placePracticeOrder);
  const [symbol, setSymbol] = useState("");
  const [quantity, setQuantity] = useState("1");
  const [limit, setLimit] = useState("");
  const [reason, setReason] = useState("");
  const [quote, setQuote] = useState<PracticeQuote | null>(null);
  const key = useOrderKey();

  const {
    mutation: placing,
    notice,
    setNotice,
  } = usePracticeWrite<BuyOrder, PracticeOrder>(
    (order) => place({ data: { ...order, idempotencyKey: key.of(JSON.stringify(order)) } }),
    (order) => {
      key.done();
      setQuote(null);
      setSymbol("");
      setLimit("");
      setReason("");
      return `سفارش ثبت شد. روز بررسی: ${day(order.tradingDate)}`;
    },
  );
  const looking = useMutation({
    mutationFn: (contract: string) => fetchQuote({ data: { contract } }),
    onSuccess: (result) => {
      setQuote(result.ok ? result.value : null);
      setNotice(result.ok ? null : { text: failureText(result.code), failed: true });
    },
    onError: () => setNotice({ text: PRACTICE_TEXT.loadFailed, failed: true }),
  });

  const contracts = readWholeNumber(quantity);
  const price = readWholeNumber(limit);

  function find(event: FormEvent) {
    event.preventDefault();
    if (symbol.trim()) looking.mutate(symbol.trim());
  }

  function submit(event: FormEvent) {
    event.preventDefault();
    if (!quote) return;
    if (contracts === null || contracts < 1 || contracts > 1_000)
      setNotice({ text: failureText("quantity_out_of_range"), failed: true });
    else if (price === null || price < 1)
      setNotice({ text: failureText("price_out_of_range"), failed: true });
    else
      placing.mutate({
        action: "buy",
        contractSymbol: quote.contractSymbol,
        quantity: contracts,
        limitPrice: price,
        reason: reason.trim() || undefined,
      });
  }

  return (
    <Section title="سفارش خرید">
      <form onSubmit={find} className="flex flex-wrap items-end gap-2">
        <Field label="نماد قرارداد">
          <input
            className={INPUT}
            value={symbol}
            maxLength={64}
            autoComplete="off"
            onChange={(event) => {
              setSymbol(event.target.value);
              setQuote(null);
            }}
          />
        </Field>
        <button type="submit" className={BUTTON} disabled={looking.isPending || !symbol.trim()}>
          نمایش قرارداد
        </button>
      </form>
      {quote && (
        <form onSubmit={submit} className="space-y-3 border-t border-border pt-3">
          <p className="text-sm leading-7">
            {quote.contractSymbol}: {sideText(quote.side)} {quote.underlyingSymbol}، قیمت اعمال{" "}
            {rial(quote.strike)}، سررسید {day(quote.expiry)}، اندازهٔ قرارداد{" "}
            {formatNumber(quote.contractSize)}
          </p>
          <QuoteFigures quote={quote} />
          {!quote.underlyingRecentlyQuoted && (
            <p role="note" className="text-sm leading-7">
              {PRACTICE_TEXT.notRecentlyQuoted}
            </p>
          )}
          <div className="flex flex-wrap gap-2">
            <Field label="تعداد قرارداد">
              <input
                className={INPUT}
                inputMode="numeric"
                value={quantity}
                onChange={(event) => setQuantity(event.target.value)}
              />
            </Field>
            <Field label="سقف قیمت هر سهم (ریال)">
              <input
                className={INPUT}
                inputMode="numeric"
                value={limit}
                onChange={(event) => setLimit(event.target.value)}
              />
            </Field>
          </div>
          <Field label="دلیل خرید (اختیاری)">
            <textarea
              className={`${INPUT} min-h-20 py-2`}
              maxLength={500}
              value={reason}
              onChange={(event) => setReason(event.target.value)}
            />
          </Field>
          {contracts !== null && price !== null && price > 0 && (
            <dl className="grid gap-3 text-sm sm:grid-cols-2">
              <Figure label="بیشترین زیان ممکن (با کارمزد)">
                {rial(buyCost(quote, contracts, price))}
              </Figure>
              <Figure
                label={
                  quote.side === "call"
                    ? "سربه‌سر در سررسید (دارایی پایه بالاتر از)"
                    : "سربه‌سر در سررسید (دارایی پایه پایین‌تر از)"
                }
              >
                {rial(Math.round(quote.breakEvenAtZero + quote.breakEvenPerRial * price))}
              </Figure>
            </dl>
          )}
          <p className="text-sm leading-7 text-muted-foreground">
            روز بررسی: {day(quote.orderTradingDate)}
          </p>
          <p className="text-sm leading-7 text-muted-foreground">
            {sessionCheckOn ? PRACTICE_TEXT.mayNotFill : PRACTICE_TEXT.mayNotFillCloseOnly}
          </p>
          <button type="submit" className={BUTTON} disabled={placing.isPending}>
            ثبت سفارش مجازی
          </button>
        </form>
      )}
      <Notice notice={notice} />
    </Section>
  );
}

/** As the reserve: price × size × contracts and the trade fee, rounded up to whole rial. */
function buyCost(quote: PracticeQuote, contracts: number, price: number) {
  const paid = contracts * price * quote.contractSize;
  return paid + tradeFee(paid, quote.tradeFeeRate);
}

export function QuoteFigures({ quote }: { quote: PracticeQuote }) {
  return (
    <>
      <dl className="grid gap-3 text-sm sm:grid-cols-2">
        <Figure label="کمترین قیمت فروشنده">
          {quote.ask === null
            ? PRACTICE_TEXT.noSeller
            : `${rial(quote.ask)} (${formatNumber(quote.askDepth ?? 0)} قرارداد)`}
        </Figure>
        <Figure label="بیشترین قیمت خریدار">
          {quote.bid === null
            ? PRACTICE_TEXT.noBuyer
            : `${rial(quote.bid)} (${formatNumber(quote.bidDepth ?? 0)} قرارداد)`}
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
