import { useInfiniteQuery } from "@tanstack/react-query";
import { useServerFn } from "@tanstack/react-start";
import { useRef, type ReactNode } from "react";
import { formatNumber } from "@/lib/format/persian";
import {
  getPracticeHistory,
  type PracticeEvent,
  type PracticeHistoryKind,
  type PracticeHistoryPage,
} from "@/lib/option-practice.functions";
import { day, rial, sideText } from "@/lib/option-practice/format";
import { PANEL_TEXT, PRACTICE_TEXT, eventText, ledgerText } from "@/lib/option-practice/wording";
import { OrderLines } from "./practice-orders";
import { ROW, SECONDARY, Signed } from "./practice-ui";
import { CARD_WIDTH, below, useWidth } from "./practice-width";

type PracticeKey = readonly unknown[];

/**
 * One kind of history, page by page from its cursor; it loads when it is first shown. `table` (Change 174
 * broker-style-terminal): the ledger, the trades and the days as tables while there is room (D4: below 640px of content
 * width they are lists of cards); orders and events stay lists.
 */
export function HistoryList({
  practiceKey,
  kind,
  table = false,
}: {
  practiceKey: PracticeKey;
  kind: PracticeHistoryKind;
  table?: boolean;
}) {
  const load = useServerFn(getPracticeHistory);
  const box = useRef<HTMLDivElement>(null);
  const width = useWidth(box);
  const history = useInfiniteQuery({
    queryKey: [...practiceKey, "history", kind],
    queryFn: async ({ pageParam }) => {
      const result = await load({ data: { kind, cursor: pageParam ?? undefined } });
      if (!result.ok) throw new Error(result.code);
      return result.value;
    },
    initialPageParam: null as string | null,
    getNextPageParam: (page) => page.next,
    retry: false,
    throwOnError: false,
    refetchOnWindowFocus: false,
  });

  const pages = history.data?.pages ?? [];
  const count = pages.reduce((sum, page) => sum + itemsOf(kind, page).length, 0);
  const tabular =
    table &&
    !below(width, CARD_WIDTH) &&
    (kind === "ledger" || kind === "trades" || kind === "records");
  return (
    <div ref={box} className="space-y-2">
      {history.isPending ? (
        <p role="status" className="text-sm text-muted-foreground">
          {PRACTICE_TEXT.loading}
        </p>
      ) : count > 0 ? (
        tabular ? (
          <HistoryTable kind={kind} pages={pages} />
        ) : (
          <ul className="space-y-2">{pages.flatMap((page) => rows(kind, page))}</ul>
        )
      ) : (
        !history.isError && (
          <p className="text-sm text-muted-foreground">{PRACTICE_TEXT.noHistory}</p>
        )
      )}
      {history.isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p>{PRACTICE_TEXT.loadFailed}</p>
          <button
            type="button"
            className={SECONDARY}
            onClick={() => void (pages.length > 0 ? history.fetchNextPage() : history.refetch())}
          >
            {PRACTICE_TEXT.retry}
          </button>
        </div>
      )}
      {history.hasNextPage && !history.isError && (
        <button
          type="button"
          className={SECONDARY}
          disabled={history.isFetchingNextPage}
          onClick={() => void history.fetchNextPage()}
        >
          نمایش بیشتر
        </button>
      )}
    </div>
  );
}

function itemsOf(kind: PracticeHistoryKind, page: PracticeHistoryPage): readonly unknown[] {
  switch (kind) {
    case "orders":
    case "trades":
      return page.orders;
    case "events":
      return page.events;
    case "ledger":
      return page.ledger;
    case "records":
      return page.records;
  }
}

function rows(kind: PracticeHistoryKind, page: PracticeHistoryPage) {
  switch (kind) {
    case "orders":
    case "trades":
      return page.orders.map((order) => (
        <li key={order.id} className={ROW}>
          <Cycle cycle={order.cycle} />
          <OrderLines order={order} />
        </li>
      ));
    case "events":
      return page.events.map((event) => (
        <li key={event.id} className={ROW}>
          <EventLines event={event} />
        </li>
      ));
    case "ledger":
      return page.ledger.map((entry) => (
        <li key={entry.sequence} className={ROW}>
          <Cycle cycle={entry.cycle} />
          <h3 className="font-semibold">
            {ledgerText(entry.kind)}: <Signed amount={entry.amount} />
          </h3>
          <p className="text-muted-foreground">
            {day(entry.date)}؛ موجودی پس از آن {rial(entry.balanceAfter)}
          </p>
        </li>
      ));
    case "records":
      return page.records.map((record) => (
        <li key={`${record.cycle}:${record.date}`} className={ROW}>
          <Cycle cycle={record.cycle} />
          <h3 className="font-semibold">
            {day(record.date)}: {rial(record.cash + record.positionsValue)}
          </h3>
          <p className="text-muted-foreground">
            نقد {rial(record.cash)}، ارزش قراردادها {rial(record.positionsValue)}
          </p>
          <NotCurrent count={record.positionsNotCurrent} />
        </li>
      ));
  }
}

const TH = "px-2 py-2 text-start font-normal";
const TD = "px-2 py-2 text-start tabular-nums";

/** Change 174 broker-style-terminal (D3): a real table with row and column headers, one row per item. */
function HistoryTable({
  kind,
  pages,
}: {
  kind: PracticeHistoryKind;
  pages: PracticeHistoryPage[];
}) {
  switch (kind) {
    case "ledger":
      return (
        <Table
          caption={PANEL_TEXT.ledger}
          headers={[
            PANEL_TEXT.date,
            PANEL_TEXT.kind,
            PANEL_TEXT.amount,
            PANEL_TEXT.balanceAfter,
            PANEL_TEXT.cycle,
          ]}
        >
          {pages
            .flatMap((page) => page.ledger)
            .map((entry) => (
              <tr key={entry.sequence} className="border-t border-border">
                <th scope="row" className={`${TD} font-normal`}>
                  {day(entry.date)}
                </th>
                <td className={TD}>{ledgerText(entry.kind)}</td>
                <td className={TD}>
                  <Signed amount={entry.amount} />
                </td>
                <td className={TD}>{rial(entry.balanceAfter)}</td>
                <td className={TD}>{formatNumber(entry.cycle)}</td>
              </tr>
            ))}
        </Table>
      );
    case "trades":
      return (
        <Table
          caption={PANEL_TEXT.trades}
          headers={[
            PANEL_TEXT.date,
            PANEL_TEXT.contract,
            PANEL_TEXT.action,
            PANEL_TEXT.contracts,
            PANEL_TEXT.price,
            PANEL_TEXT.fee,
            PANEL_TEXT.cycle,
          ]}
        >
          {pages
            .flatMap((page) => page.orders)
            .map((order) => (
              <tr key={order.id} className="border-t border-border">
                <th scope="row" className={`${TD} font-normal`}>
                  {day(order.decidedOn ?? order.tradingDate)}
                </th>
                <td className={TD}>
                  {order.contractSymbol}
                  <span className="block text-xs text-muted-foreground">
                    {sideText(order.side)} {order.underlyingSymbol}
                  </span>
                </td>
                <td className={TD}>{order.action === "buy" ? "خرید" : "فروش"}</td>
                <td className={TD}>{formatNumber(order.quantity)}</td>
                <td className={TD}>{order.fillPrice === null ? "—" : rial(order.fillPrice)}</td>
                <td className={TD}>{order.fee === null ? "—" : rial(order.fee)}</td>
                <td className={TD}>{formatNumber(order.cycle)}</td>
              </tr>
            ))}
        </Table>
      );
    default:
      return (
        <Table
          caption={PANEL_TEXT.records}
          headers={[
            PANEL_TEXT.date,
            PANEL_TEXT.cash,
            PANEL_TEXT.positionsValue,
            PANEL_TEXT.total,
            PANEL_TEXT.notCurrent,
            PANEL_TEXT.cycle,
          ]}
        >
          {pages
            .flatMap((page) => page.records)
            .map((record) => (
              <tr key={`${record.cycle}:${record.date}`} className="border-t border-border">
                <th scope="row" className={`${TD} font-normal`}>
                  {day(record.date)}
                </th>
                <td className={TD}>{rial(record.cash)}</td>
                <td className={TD}>{rial(record.positionsValue)}</td>
                <td className={TD}>{rial(record.cash + record.positionsValue)}</td>
                <td className={TD}>
                  {record.positionsNotCurrent > 0 ? formatNumber(record.positionsNotCurrent) : "—"}
                </td>
                <td className={TD}>{formatNumber(record.cycle)}</td>
              </tr>
            ))}
        </Table>
      );
  }
}

function Table({
  caption,
  headers,
  children,
}: {
  caption: string;
  headers: readonly string[];
  children: ReactNode;
}) {
  return (
    <table className="w-full border-collapse text-sm">
      <caption className="sr-only">{caption}</caption>
      <thead>
        <tr className="text-xs text-muted-foreground">
          {headers.map((header) => (
            <th key={header} scope="col" className={TH}>
              {header}
            </th>
          ))}
        </tr>
      </thead>
      <tbody>{children}</tbody>
    </table>
  );
}

function Cycle({ cycle }: { cycle: number }) {
  return <p className="text-xs text-muted-foreground">دورهٔ {formatNumber(cycle)}</p>;
}

/** How many positions a total carries at an older price (AC-07). */
export function NotCurrent({ count }: { count: number }) {
  return count > 0 ? (
    <p className="text-sm text-muted-foreground">
      {formatNumber(count)} {PRACTICE_TEXT.partlyNotCurrent}
    </p>
  ) : null;
}

function EventLines({ event }: { event: PracticeEvent }) {
  return (
    <>
      <h3 className="font-semibold">
        {event.contractSymbol}: {eventText(event.kind)}
      </h3>
      <p className="text-muted-foreground">
        {day(event.date)}؛ {sideText(event.side)} {event.underlyingSymbol}
        {event.quantity !== null && `، ${formatNumber(event.quantity)} قرارداد`}
      </p>
      {event.cost !== null && <p>بهای پرداخت‌شده: {rial(event.cost)}</p>}
      {event.amount !== null && (
        <p>
          اثر بر موجودی: <Signed amount={event.amount} />
        </p>
      )}
      {event.underlyingPrice !== null && <p>قیمت دارایی پایه: {rial(event.underlyingPrice)}</p>}
      {event.before && event.after && (
        <>
          <p>پیش از تعدیل: {terms(event.before)}</p>
          <p>پس از تعدیل: {terms(event.after)}</p>
        </>
      )}
    </>
  );
}

const terms = (value: NonNullable<PracticeEvent["before"]>) =>
  `قیمت اعمال ${rial(value.strike)}، اندازه ${formatNumber(value.contractSize)}، سررسید ${day(value.expiry)}`;
