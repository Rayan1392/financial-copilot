import { useQuery } from "@tanstack/react-query";
import { useServerFn } from "@tanstack/react-start";
import { useState, type FormEvent } from "react";
import { formatNumber } from "@/lib/format/persian";
import {
  getPracticeQuote,
  placePracticeOrder,
  requestPracticeExercise,
  withdrawPracticeExercise,
  type PracticeAccount,
  type PracticeExercise,
  type PracticeOrder,
  type PracticePosition,
  type PracticeResult,
} from "@/lib/option-practice.functions";
import { tradeFee } from "@/lib/option-practice/cost";
import { day, daysBetween, rial, sideText } from "@/lib/option-practice/format";
import { readWholeNumber } from "@/lib/option-practice/input";
import { PRACTICE_TEXT, failureText } from "@/lib/option-practice/wording";
import { QuoteFigures } from "./practice-order-form";
import { PRACTICE_QUERY_KEY, useOrderKey, usePracticeWrite } from "./practice-queries";
import {
  BUTTON,
  Field,
  Figure,
  INPUT,
  Notice,
  ROW,
  SECONDARY,
  Section,
  Signed,
} from "./practice-ui";

const REMINDER_DAYS = 7;

export function Positions({ account }: { account: PracticeAccount }) {
  return (
    <Section title="قراردادهای شما">
      {account.positions.length === 0 ? (
        <p className="text-sm text-muted-foreground">{PRACTICE_TEXT.noPositions}</p>
      ) : (
        <ul className="space-y-3">
          {account.positions.map((position) => (
            <Position key={position.id} position={position} account={account} />
          ))}
        </ul>
      )}
    </Section>
  );
}

function Position({ position, account }: { position: PracticePosition; account: PracticeAccount }) {
  const change = position.value === null ? null : position.value - position.cost;
  const daysLeft = daysBetween(account.today, position.expiry);
  const expired = daysLeft < 0;
  return (
    <li className={ROW}>
      <h3 className="font-semibold">
        {position.contractSymbol}، {sideText(position.side)} {position.underlyingSymbol}
      </h3>
      <dl className="grid grid-cols-1 gap-x-3 gap-y-1 min-[360px]:grid-cols-2 sm:grid-cols-3">
        <Figure label="تعداد قرارداد">{formatNumber(position.quantity)}</Figure>
        <Figure label="قیمت اعمال">{rial(position.strike)}</Figure>
        <Figure label="سررسید">{day(position.expiry)}</Figure>
        <Figure label="تاریخ خرید">{day(position.openedOn)}</Figure>
        <Figure label="بهای پرداخت‌شده">{rial(position.cost)}</Figure>
        <Figure label="ارزش">{position.value === null ? "—" : rial(position.value)}</Figure>
        {change !== null && (
          <Figure label="سود یا زیان">
            <Signed amount={change} />
          </Figure>
        )}
      </dl>
      {position.lastPriceDate === null ? (
        <p className="text-muted-foreground">{PRACTICE_TEXT.noPrice}</p>
      ) : (
        position.lastPriceDate !== account.lastProcessedDate && (
          <p className="text-muted-foreground">
            {PRACTICE_TEXT.notCurrent} ({day(position.lastPriceDate)})
          </p>
        )
      )}
      {expired ? (
        <p role="note">{PRACTICE_TEXT.awaitingExpiry}</p>
      ) : (
        <>
          <Exercise position={position} soon={daysLeft <= REMINDER_DAYS} />
          <Sell position={position} account={account} />
        </>
      )}
    </li>
  );
}

function Exercise({ position, soon }: { position: PracticePosition; soon: boolean }) {
  const request = useServerFn(requestPracticeExercise);
  const withdraw = useServerFn(withdrawPracticeExercise);
  const [loss, setLoss] = useState<number | null | undefined>(undefined);
  const { mutation, notice } = usePracticeWrite<
    { action: "request" | "withdraw"; acceptLoss: boolean },
    PracticeExercise
  >(
    async ({ action, acceptLoss }): Promise<PracticeResult<PracticeExercise>> => {
      if (action === "withdraw") return withdraw({ data: { positionId: position.id } });
      const result = await request({ data: { positionId: position.id, acceptLoss } });
      setLoss(
        !result.ok && result.code === "loss_not_accepted" ? (result.estimate ?? null) : undefined,
      );
      return result;
    },
    (value) => (value.exerciseRequested ? null : "درخواست اعمال پس گرفته شد."),
  );

  if (position.exerciseClosed)
    return (
      <p role="note">
        {position.exerciseRequested && `${PRACTICE_TEXT.exerciseRequested} `}
        {PRACTICE_TEXT.exerciseClosed}
      </p>
    );
  return (
    <div className="space-y-2">
      {position.exerciseRequested ? (
        <p role="note">{PRACTICE_TEXT.exerciseRequested}</p>
      ) : (
        soon && (
          <p role="note" className="rounded-lg border border-gold/50 px-3 py-2">
            {PRACTICE_TEXT.lapses}
          </p>
        )
      )}
      {loss !== undefined && !position.exerciseRequested ? (
        <div role="group" aria-label="نتیجهٔ برآوردی اعمال" className="space-y-2">
          <p role="alert">
            {loss === null ? (
              PRACTICE_TEXT.lossUnknown
            ) : (
              <>
                {failureText("loss_not_accepted")} نتیجهٔ برآوردی اعمال: <Signed amount={loss} />
              </>
            )}
          </p>
          <div className="flex flex-wrap gap-2">
            <button
              type="button"
              className={BUTTON}
              disabled={mutation.isPending}
              onClick={() => mutation.mutate({ action: "request", acceptLoss: true })}
            >
              با این حال ثبت شود
            </button>
            <button type="button" className={SECONDARY} onClick={() => setLoss(undefined)}>
              انصراف
            </button>
          </div>
          <Notice notice={mutation.isError ? notice : null} />
        </div>
      ) : (
        <>
          <button
            type="button"
            className={SECONDARY}
            disabled={mutation.isPending}
            onClick={() =>
              mutation.mutate({
                action: position.exerciseRequested ? "withdraw" : "request",
                acceptLoss: false,
              })
            }
          >
            {position.exerciseRequested ? "پس گرفتن درخواست اعمال" : "ثبت درخواست اعمال"}
          </button>
          <Notice notice={notice} />
        </>
      )}
    </div>
  );
}

interface SellOrder {
  action: "sell";
  contractSymbol: string;
  quantity: number;
  limitPrice: number;
  reason?: string;
}

function Sell({ position, account }: { position: PracticePosition; account: PracticeAccount }) {
  const place = useServerFn(placePracticeOrder);
  const [opened, setOpened] = useState(false);
  const [quantity, setQuantity] = useState("");
  const [limit, setLimit] = useState("");
  const [reason, setReason] = useState("");
  const key = useOrderKey();
  const { mutation, notice, setNotice } = usePracticeWrite<SellOrder, PracticeOrder>(
    (order) => place({ data: { ...order, idempotencyKey: key.of(JSON.stringify(order)) } }),
    (order) => {
      key.done();
      setOpened(false);
      return `سفارش فروش ثبت شد. روز بررسی: ${day(order.tradingDate)}`;
    },
  );

  function submit(event: FormEvent) {
    event.preventDefault();
    const contracts = readWholeNumber(quantity);
    const price = readWholeNumber(limit);
    if (contracts === null || contracts < 1 || contracts > position.sellableQuantity)
      setNotice({ text: failureText("not_sellable"), failed: true });
    else if (price === null || price < 1)
      setNotice({ text: failureText("price_out_of_range"), failed: true });
    else
      mutation.mutate({
        action: "sell",
        contractSymbol: position.contractSymbol,
        quantity: contracts,
        limitPrice: price,
        reason: reason.trim() || undefined,
      });
  }

  if (position.sellableQuantity === 0 && !opened)
    return (
      <>
        <p className="text-muted-foreground">{PRACTICE_TEXT.nothingSellable}</p>
        <Notice notice={notice} />
      </>
    );
  if (!opened)
    return (
      <>
        <button
          type="button"
          className={SECONDARY}
          onClick={() => {
            setQuantity(String(position.sellableQuantity));
            setLimit("");
            setReason("");
            setNotice(null);
            setOpened(true);
          }}
        >
          فروش
        </button>
        <Notice notice={notice} />
      </>
    );
  return (
    <form
      onSubmit={submit}
      aria-label={`فروش ${position.contractSymbol}`}
      className="space-y-3 border-t border-border pt-3"
    >
      <p className="text-muted-foreground">
        قابل فروش: {formatNumber(position.sellableQuantity)} قرارداد
      </p>
      <div className="flex flex-wrap gap-2">
        <Field label="تعداد برای فروش">
          <input
            className={INPUT}
            inputMode="numeric"
            value={quantity}
            onChange={(event) => setQuantity(event.target.value)}
          />
        </Field>
        <Field label="کف قیمت هر سهم (ریال)">
          <input
            className={INPUT}
            inputMode="numeric"
            value={limit}
            onChange={(event) => setLimit(event.target.value)}
          />
        </Field>
      </div>
      <Field label="دلیل فروش (اختیاری)">
        <textarea
          className={`${INPUT} min-h-20 py-2`}
          maxLength={500}
          value={reason}
          onChange={(event) => setReason(event.target.value)}
        />
      </Field>
      <SellFigures
        position={position}
        contracts={readWholeNumber(quantity)}
        price={readWholeNumber(limit)}
      />
      <p className="text-muted-foreground">روز بررسی: {day(account.orderTradingDate)}</p>
      <p className="text-muted-foreground">
        {account.sessionCheckOn ? PRACTICE_TEXT.mayNotFill : PRACTICE_TEXT.mayNotFillCloseOnly}
      </p>
      <div className="flex flex-wrap gap-2">
        <button type="submit" className={BUTTON} disabled={mutation.isPending}>
          ثبت سفارش فروش مجازی
        </button>
        <button type="button" className={SECONDARY} onClick={() => setOpened(false)}>
          انصراف
        </button>
      </div>
      <Notice notice={notice} />
    </form>
  );
}

/** The last book and the least the sale brings. Without the quote the order can still be placed. */
function SellFigures({
  position,
  contracts,
  price,
}: {
  position: PracticePosition;
  contracts: number | null;
  price: number | null;
}) {
  const fetchQuote = useServerFn(getPracticeQuote);
  const { data } = useQuery({
    queryKey: [...PRACTICE_QUERY_KEY, "quote", position.contractSymbol],
    queryFn: () => fetchQuote({ data: { contract: position.contractSymbol } }),
    retry: false,
    throwOnError: false,
    refetchOnWindowFocus: false,
  });
  if (!data?.ok) return null;
  const received =
    contracts !== null && price !== null ? contracts * price * data.value.contractSize : 0;
  return (
    <>
      <QuoteFigures quote={data.value} />
      {received > 0 && (
        <dl>
          <Figure label="کمترین دریافتی در صورت انجام (پس از کارمزد)">
            {rial(received - tradeFee(received, data.value.tradeFeeRate))}
          </Figure>
        </dl>
      )}
    </>
  );
}
