import { useServerFn } from "@tanstack/react-start";
import { formatNumber } from "@/lib/format/persian";
import { cancelPracticeOrder, type PracticeOrder } from "@/lib/option-practice.functions";
import { day, moment, rial, sideText } from "@/lib/option-practice/format";
import { PRACTICE_TEXT, outcomeText } from "@/lib/option-practice/wording";
import { usePracticeWrite } from "./practice-queries";
import { Notice, ROW, SECONDARY } from "./practice-ui";

/** The pending orders with their reserve and cancel buttons (the orders tab, requirement 24). */
export function PendingOrderList({ orders }: { orders: PracticeOrder[] }) {
  const cancel = useServerFn(cancelPracticeOrder);
  const { mutation, notice } = usePracticeWrite<string, PracticeOrder>(
    (orderId) => cancel({ data: { orderId } }),
    () => "سفارش لغو شد.",
  );
  return (
    <>
      {orders.length === 0 ? (
        <p className="text-sm text-muted-foreground">{PRACTICE_TEXT.noPending}</p>
      ) : (
        <ul className="space-y-2">
          {orders.map((order) => (
            <li key={order.id} className={ROW}>
              <OrderLines order={order} />
              {order.cancellable === false ? (
                <p className="text-muted-foreground">{PRACTICE_TEXT.cancelClosed}</p>
              ) : (
                <button
                  type="button"
                  className={SECONDARY}
                  disabled={mutation.isPending}
                  aria-label={`لغو سفارش ${order.action === "buy" ? "خرید" : "فروش"} ${order.contractSymbol}`}
                  onClick={() => mutation.mutate(order.id)}
                >
                  لغو سفارش
                </button>
              )}
            </li>
          ))}
        </ul>
      )}
      <Notice notice={notice} />
    </>
  );
}

/** One order as written, what each check saw and how it ended. */
export function OrderLines({ order }: { order: PracticeOrder }) {
  const buying = order.action === "buy";
  return (
    <>
      <h3 className="font-semibold">
        {buying ? "خرید" : "فروش"} {formatNumber(order.quantity)} قرارداد {order.contractSymbol}
      </h3>
      <p className="text-muted-foreground">
        {sideText(order.side)} {order.underlyingSymbol}، قیمت اعمال {rial(order.strike)}، سررسید{" "}
        {day(order.expiry)}
      </p>
      <p>
        {buying ? "سقف" : "کف"} {rial(order.limitPrice)}؛ روز بررسی: {day(order.tradingDate)}
      </p>
      {order.status === "pending" && order.reserve > 0 && (
        <p className="text-muted-foreground">کنار گذاشته برای این سفارش: {rial(order.reserve)}</p>
      )}
      {order.sessionCheckedAt && (
        <p className="text-muted-foreground">
          بررسی در ساعت بازار ({moment(order.sessionCheckedAt)}):{" "}
          {outcomeText(order.sessionOutcome, order.action)}
        </p>
      )}
      {order.status !== "pending" && (
        <p>
          {outcomeText(order.outcome, order.action)}
          {order.decidedOn ? ` (${day(order.decidedOn)})` : ""}
        </p>
      )}
      {order.fillPrice !== null && (
        <p className="text-muted-foreground">
          قیمت {buying ? "خرید" : "فروش"} {rial(order.fillPrice)}، کارمزد {rial(order.fee ?? 0)}
        </p>
      )}
      {order.reason && <p className="whitespace-pre-wrap break-words">دلیل شما: {order.reason}</p>}
    </>
  );
}
