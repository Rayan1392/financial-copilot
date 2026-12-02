import { useId, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { formatNumber } from "@/lib/format/persian";
import type { PracticeAccount, PracticeHistoryKind } from "@/lib/option-practice.functions";
import { PANEL_TEXT } from "@/lib/option-practice/wording";
import { HistoryList } from "./practice-history";
import { PendingOrderList } from "./practice-orders";
import { PositionsTable } from "./practice-positions-table";
import type { TicketController } from "./practice-ticket-state";
import { SECONDARY } from "./practice-ui";

export interface PanelTab {
  id: string;
  label: string;
  content: () => ReactNode;
}

/**
 * Change 174 broker-style-terminal (D3, D4, requirement 19): tabs with the keyboard of WAI-ARIA tabs (arrow keys move and
 * select, Home and End; the next tab is on the left in RTL). A tab's panel is made, and its data read, when the tab is
 * first opened; it then stays, hidden, so going back reads nothing again. `sticky` keeps the tab row in view while the
 * page scrolls, and `even` gives every tab the same width in one row (the narrow layout, down to 320px).
 */
export function PanelTabs({
  label,
  tabs,
  className = "",
  panelClassName = "",
  sticky = false,
  even = false,
}: {
  label: string;
  tabs: readonly PanelTab[];
  className?: string;
  panelClassName?: string;
  sticky?: boolean;
  even?: boolean;
}) {
  const [active, setActive] = useState(tabs[0].id);
  const [opened, setOpened] = useState<ReadonlySet<string>>(() => new Set([tabs[0].id]));
  const buttons = useRef(new Map<string, HTMLButtonElement>());
  const id = useId();

  const select = (tab: string, focus = false) => {
    setActive(tab);
    setOpened((current) => (current.has(tab) ? current : new Set(current).add(tab)));
    if (focus) buttons.current.get(tab)?.focus();
  };
  const onKeyDown = (event: KeyboardEvent) => {
    const index = tabs.findIndex((tab) => tab.id === active);
    const target = (
      { ArrowLeft: index + 1, ArrowRight: index - 1, Home: 0, End: tabs.length - 1 } as Record<
        string,
        number
      >
    )[event.key];
    if (target === undefined) return;
    event.preventDefault();
    select(tabs[(target + tabs.length) % tabs.length].id, true);
  };

  return (
    <section aria-label={label} className={className}>
      <div
        role="tablist"
        aria-label={label}
        onKeyDown={onKeyDown}
        className={`shrink-0 gap-1 border-b border-border ${
          even ? "grid grid-flow-col auto-cols-fr" : "flex flex-wrap px-2"
        } ${sticky ? "sticky top-0 z-20 bg-background" : ""}`}
      >
        {tabs.map((tab) => (
          <button
            key={tab.id}
            ref={(element) => {
              if (element) buttons.current.set(tab.id, element);
              else buttons.current.delete(tab.id);
            }}
            type="button"
            role="tab"
            id={`${id}-${tab.id}-tab`}
            aria-selected={active === tab.id}
            aria-controls={`${id}-${tab.id}`}
            tabIndex={active === tab.id ? 0 : -1}
            onClick={() => select(tab.id)}
            className={`-mb-px min-h-10 min-w-0 border-b-2 border-transparent ${
              even ? "px-1 text-center leading-5" : "px-3"
            } text-sm font-semibold text-muted-foreground hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring aria-selected:border-emerald aria-selected:text-foreground pointer-coarse:min-h-11`}
          >
            {tab.label}
          </button>
        ))}
      </div>
      {tabs
        .filter((tab) => opened.has(tab.id))
        .map((tab) => (
          <div
            key={tab.id}
            role="tabpanel"
            id={`${id}-${tab.id}`}
            aria-labelledby={`${id}-${tab.id}-tab`}
            hidden={active !== tab.id}
            tabIndex={0}
            className={`space-y-3 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset ${panelClassName}`}
          >
            {tab.content()}
          </div>
        ))}
    </section>
  );
}

const positionsLabel = (account: PracticeAccount) =>
  `${PANEL_TEXT.positions} (${formatNumber(account.positions.length)})`;
const ordersLabel = (account: PracticeAccount) =>
  `${PANEL_TEXT.orders} (${formatNumber(account.pendingOrders.length)})`;

/** The terminal's lower panel: six tabs (requirement 19). */
export function LowerPanel({
  account,
  practiceKey,
  tickets,
}: {
  account: PracticeAccount;
  practiceKey: readonly unknown[];
  tickets: TicketController;
}) {
  const history = (kind: PracticeHistoryKind) => () => (
    <HistoryList practiceKey={practiceKey} kind={kind} table key={account.cycle} />
  );
  return (
    <PanelTabs
      label={PANEL_TEXT.tabs}
      className="flex h-full min-h-0 flex-col rounded-2xl border border-border bg-surface"
      panelClassName="min-h-0 flex-1 overflow-y-auto p-3"
      tabs={[
        {
          id: "positions",
          label: positionsLabel(account),
          content: () => <PositionsTable account={account} tickets={tickets} />,
        },
        {
          id: "orders",
          label: ordersLabel(account),
          content: () => <OrdersTab account={account} practiceKey={practiceKey} />,
        },
        { id: "ledger", label: PANEL_TEXT.ledger, content: history("ledger") },
        { id: "trades", label: PANEL_TEXT.trades, content: history("trades") },
        { id: "records", label: PANEL_TEXT.records, content: history("records") },
        { id: "events", label: PANEL_TEXT.events, content: history("events") },
      ]}
    />
  );
}

/**
 * The narrow layout (D4, requirement 28): زنجیره / موقعیت‌ها / سفارش‌ها / بیشتر. «بیشتر» holds the ledger, the trades, the
 * days and the events, each read when first asked for.
 */
export function NarrowTabs({
  account,
  practiceKey,
  tickets,
  chain,
}: {
  account: PracticeAccount;
  practiceKey: readonly unknown[];
  tickets: TicketController;
  chain: ReactNode;
}) {
  return (
    <PanelTabs
      label={PANEL_TEXT.narrowTabs}
      sticky
      even
      panelClassName="pt-3"
      tabs={[
        { id: "chain", label: PANEL_TEXT.chain, content: () => chain },
        {
          id: "positions",
          label: `${PANEL_TEXT.positionsShort} (${formatNumber(account.positions.length)})`,
          content: () => <PositionsTable account={account} tickets={tickets} />,
        },
        {
          id: "orders",
          label: ordersLabel(account),
          content: () => <OrdersTab account={account} practiceKey={practiceKey} />,
        },
        {
          id: "more",
          label: PANEL_TEXT.more,
          content: () => <MoreTab account={account} practiceKey={practiceKey} />,
        },
      ]}
    />
  );
}

const PRESSED = `${SECONDARY.replace("min-h-11", "min-h-9 pointer-coarse:min-h-11")} aria-pressed:border-emerald aria-pressed:bg-emerald-soft`;

/** Buttons that choose one part, each made when first chosen and then kept, hidden (as the tabs). */
function Parts<T extends string>({
  label,
  parts,
  initial,
  content,
}: {
  label: string;
  parts: readonly { id: T; label: string }[];
  initial: T | null;
  content: (part: T) => ReactNode;
}) {
  const [chosen, setChosen] = useState<T | null>(initial);
  const [opened, setOpened] = useState<ReadonlySet<T>>(() => new Set(initial ? [initial] : []));
  return (
    <>
      <div role="group" aria-label={label} className="flex flex-wrap gap-2">
        {parts.map((part) => (
          <button
            key={part.id}
            type="button"
            aria-pressed={chosen === part.id}
            className={PRESSED}
            onClick={() => {
              setChosen(part.id);
              setOpened((current) =>
                current.has(part.id) ? current : new Set(current).add(part.id),
              );
            }}
          >
            {part.label}
          </button>
        ))}
      </div>
      {parts
        .filter((part) => opened.has(part.id))
        .map((part) => (
          <div key={part.id} hidden={chosen !== part.id} className="space-y-2">
            {content(part.id)}
          </div>
        ))}
    </>
  );
}

/** Requirement 24: the active orders, with reserve, reasons and cancel; the results are read when first asked for. */
function OrdersTab({
  account,
  practiceKey,
}: {
  account: PracticeAccount;
  practiceKey: readonly unknown[];
}) {
  return (
    <Parts
      label={PANEL_TEXT.ordersFilter}
      parts={[
        { id: "active", label: PANEL_TEXT.active },
        { id: "results", label: PANEL_TEXT.results },
      ]}
      initial="active"
      content={(part) =>
        part === "active" ? (
          <PendingOrderList orders={account.pendingOrders} />
        ) : (
          <HistoryList practiceKey={practiceKey} kind="orders" key={account.cycle} />
        )
      }
    />
  );
}

function MoreTab({
  account,
  practiceKey,
}: {
  account: PracticeAccount;
  practiceKey: readonly unknown[];
}) {
  return (
    <Parts
      label={PANEL_TEXT.more}
      parts={[
        { id: "ledger", label: PANEL_TEXT.ledger },
        { id: "trades", label: PANEL_TEXT.trades },
        { id: "records", label: PANEL_TEXT.records },
        { id: "events", label: PANEL_TEXT.events },
      ]}
      initial={null}
      content={(kind) => (
        <HistoryList practiceKey={practiceKey} kind={kind} table key={account.cycle} />
      )}
    />
  );
}
