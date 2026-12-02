import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useServerFn } from "@tanstack/react-start";
import { useRef, type ReactNode } from "react";
import { Group, Panel, Separator } from "react-resizable-panels";
import { getPractice, startPractice, type PracticeAccount } from "@/lib/option-practice.functions";
import { day, rial } from "@/lib/option-practice/format";
import {
  PRACTICE_LABEL,
  PRACTICE_TEXT,
  PRACTICE_TITLE,
  TERMINAL_TEXT,
  failureText,
} from "@/lib/option-practice/wording";
import { PracticeChainSection } from "./practice-chain";
import { NotCurrent } from "./practice-history";
import { LowerPanel, NarrowTabs } from "./practice-lower-panel";
import { usePracticeKey } from "./practice-queries";
import { Limits, SettingsDialog } from "./practice-settings";
import { OpenTicket, TicketSheet } from "./practice-ticket";
import { useTicketController } from "./practice-ticket-state";
import { BUTTON, Section, Signed } from "./practice-ui";
import { TERMINAL_WIDTH, below, useWidth } from "./practice-width";

/**
 * Feature 174: the option practice. The label is above every state of the page.
 *
 * Change 174 broker-style-terminal. `terminal` (desktop route): balance strip, the chain and the lower panel split by a
 * divider, the ticket in its own column, filling the height of the shell (D1); below 1024px of content width it is the
 * narrow layout. `phone` (`/m/option-practice`): always the narrow layout (D4): the balance strip, the tabs زنجیره /
 * موقعیت‌ها / سفارش‌ها / بیشتر, and the ticket in a bottom sheet.
 */
export function OptionPracticePage({
  showTitle = true,
  layout = "phone",
}: {
  showTitle?: boolean;
  layout?: "phone" | "terminal";
}) {
  const queryClient = useQueryClient();
  const load = useServerFn(getPractice);
  const start = useServerFn(startPractice);
  const practiceKey = usePracticeKey();
  const page = useRef<HTMLDivElement>(null);
  const width = useWidth(page);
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
  const wide = layout === "terminal" && !below(width, TERMINAL_WIDTH);

  return (
    <div
      ref={page}
      dir="rtl"
      className={
        wide
          ? "flex min-h-0 w-full flex-1 flex-col gap-3 p-3 text-right sm:p-4"
          : "mx-auto w-full max-w-3xl space-y-3 p-3 text-right sm:p-4"
      }
    >
      <header className="flex flex-wrap items-center gap-x-3 gap-y-2">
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
          <Started
            key={result.value.accountId}
            account={result.value}
            practiceKey={practiceKey}
            wide={wide}
          />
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

/**
 * A started practice. One ticket for the chain's buttons and «بستن موقعیت» (D2, requirement 23); it is kept here so a
 * window resized across 1024px keeps a half-written ticket.
 */
function Started({
  account,
  practiceKey,
  wide,
}: {
  account: PracticeAccount;
  practiceKey: readonly unknown[];
  wide: boolean;
}) {
  const tickets = useTicketController(account.positions);
  const strip = (
    <>
      <EndOfDayOff account={account} />
      <BalanceStrip account={account} settings={<SettingsDialog account={account} />} />
    </>
  );
  if (!wide)
    return (
      <>
        {strip}
        <NarrowTabs
          account={account}
          practiceKey={practiceKey}
          tickets={tickets}
          chain={<PracticeChainSection account={account} tickets={tickets} />}
        />
        <TicketSheet tickets={tickets} account={account} />
      </>
    );
  return (
    <div className="flex min-h-[36rem] flex-1 flex-col gap-3">
      {strip}
      <div className="flex min-h-0 flex-1 gap-3">
        <Group
          orientation="vertical"
          className="min-h-0 min-w-0 flex-1"
          resizeTargetMinimumSize={{ coarse: 44, fine: 12 }}
        >
          <Panel id="chain" defaultSize="72%" minSize="25%">
            <PracticeChainSection fill account={account} tickets={tickets} />
          </Panel>
          <Separator
            aria-label={TERMINAL_TEXT.divider}
            className="group flex h-3 shrink-0 items-center justify-center rounded focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
          >
            <span
              aria-hidden="true"
              className="h-1 w-12 rounded-full bg-border transition group-hover:bg-muted-foreground"
            />
          </Separator>
          <Panel id="lower" minSize="10%">
            <LowerPanel account={account} practiceKey={practiceKey} tickets={tickets} />
          </Panel>
        </Group>
        {/* The ticket's own column, on the left of the chain and the lower panel, with the full height (D2). */}
        <OpenTicket tickets={tickets} account={account} className="w-80 shrink-0 overflow-y-auto" />
      </div>
    </div>
  );
}

function EndOfDayOff({ account }: { account: PracticeAccount }) {
  return account.endOfDayOn ? null : (
    <p role="note" className="rounded-lg border border-border px-3 py-2 text-sm leading-7">
      {PRACTICE_TEXT.endOfDayOff}
    </p>
  );
}

/**
 * The balance of every layout in one wrapping strip: free and reserved cash, the positions' value, the last processed
 * day's total and its change from the day before, the judging date (AC-09), and the settings one click away
 * (requirement 24).
 */
function BalanceStrip({ account, settings }: { account: PracticeAccount; settings: ReactNode }) {
  const [last, before] = account.records;
  return (
    <section
      aria-label="موجودی مجازی"
      className="flex flex-wrap items-center gap-x-6 gap-y-1 rounded-2xl border border-border bg-surface px-4 py-2 text-sm"
    >
      <h2 className="sr-only">موجودی مجازی</h2>
      <dl className="flex flex-wrap gap-x-6 gap-y-1">
        <StripFigure label={TERMINAL_TEXT.freeCash}>{rial(account.freeCash)}</StripFigure>
        <StripFigure label={TERMINAL_TEXT.reserved}>{rial(account.reserved)}</StripFigure>
        <StripFigure label={TERMINAL_TEXT.positionsValue}>
          {account.positionsValue === null ? "—" : rial(account.positionsValue)}
        </StripFigure>
        {last && (
          <StripFigure label={TERMINAL_TEXT.total}>
            {rial(last.cash + last.positionsValue)}
          </StripFigure>
        )}
        {last && before && (
          <StripFigure label={TERMINAL_TEXT.change}>
            <Signed
              amount={last.cash + last.positionsValue - before.cash - before.positionsValue}
            />
          </StripFigure>
        )}
        <StripFigure label={TERMINAL_TEXT.judgingDate}>{day(account.orderTradingDate)}</StripFigure>
      </dl>
      <div className="text-xs leading-6 text-muted-foreground">
        <p>
          {account.lastProcessedDate
            ? `بر اساس دادهٔ پایان روز ${day(account.lastProcessedDate)}`
            : PRACTICE_TEXT.notProcessed}
        </p>
        {last && <NotCurrent count={last.positionsNotCurrent} />}
      </div>
      <div className="ms-auto">{settings}</div>
    </section>
  );
}

function StripFigure({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex min-w-0 items-baseline gap-2">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="font-semibold tabular-nums">{children}</dd>
    </div>
  );
}
