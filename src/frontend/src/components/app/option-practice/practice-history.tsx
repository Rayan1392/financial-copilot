import { useInfiniteQuery } from "@tanstack/react-query";
import { useServerFn } from "@tanstack/react-start";
import { useState } from "react";
import { formatNumber } from "@/lib/format/persian";
import {
  getPracticeHistory,
  type PracticeEvent,
  type PracticeHistoryKind,
  type PracticeHistoryPage,
} from "@/lib/option-practice.functions";
import { day, rial, sideText } from "@/lib/option-practice/format";
import { PRACTICE_TEXT, eventText, ledgerText } from "@/lib/option-practice/wording";
import { OrderLines } from "./practice-orders";
import { ROW, SECONDARY, Section, Signed } from "./practice-ui";

const KINDS: readonly { kind: PracticeHistoryKind; label: string }[] = [
  { kind: "orders", label: "سفارش‌ها" },
  { kind: "events", label: "قراردادها" },
  { kind: "ledger", label: "گردش موجودی" },
  { kind: "records", label: "روزها" },
];

type PracticeKey = readonly unknown[];

export function History({ practiceKey, cycle }: { practiceKey: PracticeKey; cycle: number }) {
  const [kind, setKind] = useState<PracticeHistoryKind | null>(null);
  return (
    <Section title="تاریخچه">
      <div role="group" aria-label="بخش تاریخچه" className="flex flex-wrap gap-2">
        {KINDS.map((item) => (
          <button
            key={item.kind}
            type="button"
            aria-pressed={kind === item.kind}
            className={`${SECONDARY} aria-pressed:border-emerald aria-pressed:bg-emerald-soft`}
            onClick={() => setKind(item.kind)}
          >
            {item.label}
          </button>
        ))}
      </div>
      {kind && <HistoryList key={`${kind}:${cycle}`} practiceKey={practiceKey} kind={kind} />}
    </Section>
  );
}

function HistoryList({
  practiceKey,
  kind,
}: {
  practiceKey: PracticeKey;
  kind: PracticeHistoryKind;
}) {
  const load = useServerFn(getPracticeHistory);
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

  if (history.isPending)
    return (
      <p role="status" className="text-sm text-muted-foreground">
        {PRACTICE_TEXT.loading}
      </p>
    );
  const pages = history.data?.pages ?? [];
  const items = pages.flatMap((page) => rows(kind, page));
  return (
    <>
      {items.length > 0 ? (
        <ul className="space-y-2">{items}</ul>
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
    </>
  );
}

function rows(kind: PracticeHistoryKind, page: PracticeHistoryPage) {
  switch (kind) {
    case "orders":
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
