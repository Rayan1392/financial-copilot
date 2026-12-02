import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useServerFn } from "@tanstack/react-start";
import { getPractice, startPractice, type PracticeAccount } from "@/lib/option-practice.functions";
import { day, rial } from "@/lib/option-practice/format";
import {
  PRACTICE_LABEL,
  PRACTICE_TEXT,
  PRACTICE_TITLE,
  failureText,
} from "@/lib/option-practice/wording";
import { PracticeChainSection } from "./practice-chain";
import { History, NotCurrent } from "./practice-history";
import { OrderForm } from "./practice-order-form";
import { DecidedOrders, PendingOrders } from "./practice-orders";
import { Positions } from "./practice-positions";
import { usePracticeKey } from "./practice-queries";
import { Limits, Settings } from "./practice-settings";
import { BUTTON, Figure, Section, Signed } from "./practice-ui";

/** Feature 174: the option practice. The label is above every state of the page. */
export function OptionPracticePage({ showTitle = true }: { showTitle?: boolean }) {
  const queryClient = useQueryClient();
  const load = useServerFn(getPractice);
  const start = useServerFn(startPractice);
  const practiceKey = usePracticeKey();
  const practice = useQuery({
    queryKey: practiceKey,
    queryFn: () => load(),
    // A refreshed token must not close a half-written order; another person's data is never shown.
    placeholderData: (previous, query) =>
      query?.queryKey[1] === practiceKey[1] ? previous : undefined,
    retry: false,
    throwOnError: false,
  });
  const starting = useMutation({
    mutationFn: () => start(),
    onSuccess: (result) => queryClient.setQueryData(practiceKey, result),
  });
  const result = practice.data;

  return (
    <div dir="rtl" className="mx-auto w-full max-w-3xl space-y-4 p-4 text-right sm:p-6">
      <header className="space-y-2">
        {showTitle && <h1 className="text-lg font-bold">{PRACTICE_TITLE}</h1>}
        <p className="rounded-lg border border-border bg-surface px-3 py-2 text-sm font-semibold">
          {PRACTICE_LABEL}
        </p>
      </header>
      {practice.isPending ? (
        <p role="status" className="text-sm text-muted-foreground">
          {PRACTICE_TEXT.loading}
        </p>
      ) : !result ? (
        <div role="alert" className="space-y-3 text-sm">
          <p>{PRACTICE_TEXT.loadFailed}</p>
          <button type="button" className={BUTTON} onClick={() => void practice.refetch()}>
            {PRACTICE_TEXT.retry}
          </button>
        </div>
      ) : result.ok ? (
        <>
          {practice.isError && <Stale onRetry={() => void practice.refetch()} />}
          <Content key={result.value.accountId} account={result.value} practiceKey={practiceKey} />
        </>
      ) : result.code === "not_started" ? (
        <>
          <Section title="شروع">
            <p className="text-sm leading-7">{PRACTICE_TEXT.intro}</p>
            {starting.isError && (
              <p role="alert" className="text-sm text-destructive">
                {PRACTICE_TEXT.loadFailed}
              </p>
            )}
            <button
              type="button"
              className={BUTTON}
              disabled={starting.isPending}
              onClick={() => starting.mutate()}
            >
              {PRACTICE_TEXT.start}
            </button>
          </Section>
          <Limits />
        </>
      ) : (
        <p role="status" className="text-sm">
          {failureText(result.code)}
        </p>
      )}
    </div>
  );
}

/** A refresh failed: the last answer stays, said to be old. */
function Stale({ onRetry }: { onRetry: () => void }) {
  return (
    <div role="alert" className="flex flex-wrap items-center gap-3 text-sm">
      <p>{PRACTICE_TEXT.stale}</p>
      <button type="button" className={BUTTON} onClick={onRetry}>
        {PRACTICE_TEXT.retry}
      </button>
    </div>
  );
}

function Content({
  account,
  practiceKey,
}: {
  account: PracticeAccount;
  practiceKey: readonly unknown[];
}) {
  return (
    <>
      {!account.endOfDayOn && (
        <p role="note" className="rounded-lg border border-border px-3 py-2 text-sm leading-7">
          {PRACTICE_TEXT.endOfDayOff}
        </p>
      )}
      <Balance account={account} />
      <PracticeChainSection
        today={account.today}
        heldUnderlyings={account.positions.map((position) => position.underlyingSymbol)}
      />
      <Positions account={account} />
      <PendingOrders orders={account.pendingOrders} />
      <OrderForm sessionCheckOn={account.sessionCheckOn} />
      <DecidedOrders orders={account.decidedOrders} />
      <History practiceKey={practiceKey} cycle={account.cycle} />
      <Settings account={account} />
      <Limits />
    </>
  );
}

function Balance({ account }: { account: PracticeAccount }) {
  const [last, before] = account.records;
  return (
    <Section title="موجودی مجازی">
      <dl className="grid grid-cols-1 gap-3 text-sm min-[360px]:grid-cols-2">
        <Figure label="موجودی نقد">{rial(account.cash)}</Figure>
        <Figure label="موجودی آزاد">{rial(account.freeCash)}</Figure>
        <Figure label="کنار گذاشته برای سفارش‌ها">{rial(account.reserved)}</Figure>
        <Figure label="ارزش قراردادها">
          {account.positionsValue === null ? "—" : rial(account.positionsValue)}
        </Figure>
        {last && (
          <Figure label="جمع در آخرین روز پردازش‌شده">
            {rial(last.cash + last.positionsValue)}
          </Figure>
        )}
        {last && before && (
          <Figure label="تغییر نسبت به روز پردازش‌شدهٔ قبل">
            <Signed
              amount={last.cash + last.positionsValue - before.cash - before.positionsValue}
            />
          </Figure>
        )}
      </dl>
      {last && <NotCurrent count={last.positionsNotCurrent} />}
      <p className="text-xs leading-6 text-muted-foreground">
        {account.lastProcessedDate
          ? `بر اساس دادهٔ پایان روز ${day(account.lastProcessedDate)}`
          : PRACTICE_TEXT.notProcessed}
      </p>
    </Section>
  );
}
