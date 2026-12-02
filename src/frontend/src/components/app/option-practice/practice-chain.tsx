import { useQuery } from "@tanstack/react-query";
import { useServerFn } from "@tanstack/react-start";
import {
  useEffect,
  useId,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
  type FormEvent,
  type ReactNode,
} from "react";
import { formatNumber } from "@/lib/format/persian";
import {
  getPracticeChain,
  getPracticeQuote,
  getPracticeUnderlyings,
  type PracticeAccount,
  type PracticeChain,
  type PracticeChainContract,
  type PracticePosition,
} from "@/lib/option-practice.functions";
import {
  OPTIONAL_COLUMNS,
  contractMarks,
  defaultUnderlying,
  inTheMoney,
  practiceDevice,
  readColumns,
  readDisplay,
  sameSymbol,
  symbolKey,
  writeColumns,
  type ChainDisplay,
  type ContractMarks,
  type OptionalColumn,
} from "@/lib/option-practice/chain";
import { day, daysBetween, moment, toneClass } from "@/lib/option-practice/format";
import { CHAIN_TEXT, PRACTICE_TEXT, failureText } from "@/lib/option-practice/wording";
import {
  PracticeRefusal,
  practiceChainKey,
  practiceUnderlyingsKey,
  refusalText,
  useMarketRefresh,
} from "./practice-queries";
import { OpenTicket } from "./practice-ticket";
import { useTicketController, type TicketController } from "./practice-ticket-state";
import { BUTTON, INPUT, SECONDARY, Section } from "./practice-ui";
import { CARD_WIDTH } from "./practice-width";

/**
 * Change 174 broker-style-terminal: the two-sided chain of one underlying and expiry, with its selectors, search, optional
 * columns, legend and the order ticket. With `fill` it takes the height of its panel and scrolls inside it.
 *
 * `tickets`: the page's ticket, shown by the page (the terminal's own column beside the chain and the lower panel, so the
 * lower panel's «بستن موقعیت» opens the same one). Without it the section keeps its own ticket: beside the table with
 * `fill`, else above it.
 */
export function PracticeChainSection({
  account,
  fill = false,
  tickets = null,
}: {
  account: PracticeAccount;
  fill?: boolean;
  tickets?: TicketController | null;
}) {
  const today = account.today;
  // Underlyings of the open positions, oldest first (OQ-270).
  const heldUnderlyings = useMemo(
    () => account.positions.map((position) => position.underlyingSymbol),
    [account.positions],
  );
  const marks = useMemo(
    () => contractMarks(account.positions, account.pendingOrders),
    [account.positions, account.pendingOrders],
  );
  const loadUnderlyings = useServerFn(getPracticeUnderlyings);
  const loadChain = useServerFn(getPracticeChain);
  const underlyingsQuery = useQuery({
    queryKey: practiceUnderlyingsKey(),
    queryFn: () => loadUnderlyings(),
    staleTime: 10 * 60_000,
    retry: false,
  });
  const listed = underlyingsQuery.data?.ok ? underlyingsQuery.data.value : null;

  const [chosen, setChosen] = useState<string | null>(null);
  const [expiry, setExpiry] = useState<string | null>(null);
  // The section mounts only after the account answered, in the browser; the device is read once.
  const [display, setDisplay] = useState<ChainDisplay>(readDisplay);
  const [columns, setColumns] = useState<OptionalColumn[]>(readColumns);
  const [found, setFound] = useState<string | null>(null);
  const underlying =
    chosen ??
    (listed ? defaultUnderlying(listed.symbols, heldUnderlyings, listed.suggested) : null);

  const chainQuery = useQuery({
    queryKey: practiceChainKey(underlying ?? "", expiry),
    // A refusal is thrown, so a failed refresh keeps the last chain and says that it is old (requirement 12).
    queryFn: async () => {
      const result = await loadChain({
        data: { underlying: underlying!, ...(expiry ? { expiry } : {}) },
      });
      if (!result.ok) throw new PracticeRefusal(result.code);
      return result.value;
    },
    enabled: underlying !== null,
    // The figures of another key are never shown as this one's; only a refresh of the same key keeps them.
    placeholderData: (previous, query) =>
      query?.queryKey[2] === underlying && query?.queryKey[3] === expiry ? previous : undefined,
    retry: false,
    refetchOnWindowFocus: false,
  });
  useMarketRefresh(chainQuery.refetch, underlying !== null);
  const loaded = chainQuery.data ?? null;

  // The listed expiries stay selectable while another expiry of the same underlying loads.
  const [known, setKnown] = useState<{
    underlying: string;
    expiries: string[];
    expiry: string;
  } | null>(null);
  useEffect(() => {
    if (loaded && underlying !== null)
      setKnown({ underlying, expiries: loaded.expiries, expiry: loaded.expiry });
  }, [loaded, underlying]);
  const expiries = known?.underlying === underlying ? known : null;

  // The ticket (D2). Its draft outlives a refresh, and a closing when a reason is written (requirement 18).
  const ownTickets = useTicketController(account.positions);
  const ticketState = tickets ?? ownTickets;
  const actions: ChainActions = {
    buy: (contract, limit) => ticketState.open(contract.symbol, "buy", contract.side, limit),
    sell: (contract) => ticketState.open(contract.symbol, "sell", contract.side),
    refuseSell: ticketState.refuseSell,
  };

  const choose = (
    symbol: string,
    nextExpiry: string | null = null,
    contract: { symbol: string; side: "call" | "put" } | null = null,
  ) => {
    setChosen(symbol);
    setExpiry(nextExpiry);
    setFound(contract?.symbol ?? null);
    ticketState.refuseSell(null);
    practiceDevice.write("underlying", symbol);
    // Requirement 13: a contract's full symbol opens its chain and its ticket.
    if (contract) ticketState.open(contract.symbol, "buy", contract.side);
  };
  const show = (next: ChainDisplay) => {
    setDisplay(next);
    practiceDevice.write("display", next);
  };
  const toggleColumn = (column: OptionalColumn, on: boolean) => {
    const next = OPTIONAL_COLUMNS.filter((item) => (item === column ? on : columns.includes(item)));
    setColumns(next);
    writeColumns(next);
  };

  // The page shows its own ticket; this section shows only the one it keeps.
  const ticket = tickets ? null : (
    <OpenTicket
      tickets={ownTickets}
      account={account}
      className={fill ? "w-80 shrink-0 overflow-y-auto" : undefined}
    />
  );

  return (
    <Section
      title={CHAIN_TEXT.title}
      className={fill ? "flex h-full min-h-0 flex-col gap-3" : undefined}
      titleHidden={fill}
    >
      {underlyingsQuery.isPending ? (
        <p aria-busy="true" className="text-sm text-muted-foreground">
          {PRACTICE_TEXT.loading}
        </p>
      ) : !listed ? (
        <Failed
          text={
            underlyingsQuery.data && !underlyingsQuery.data.ok
              ? failureText(underlyingsQuery.data.code)
              : CHAIN_TEXT.loadFailed
          }
          onRetry={() => void underlyingsQuery.refetch()}
        />
      ) : listed.symbols.length === 0 || underlying === null ? (
        <p className="text-sm">{CHAIN_TEXT.noUnderlyings}</p>
      ) : (
        <>
          <div className="flex flex-wrap items-end gap-3 text-sm">
            <Selectors
              symbols={listed.symbols}
              underlying={underlying}
              onUnderlying={(symbol) => choose(symbol)}
              expiries={expiries?.expiries ?? []}
              expiry={expiry ?? expiries?.expiry ?? null}
              onExpiry={(next) => {
                setExpiry(next);
                setFound(null);
              }}
              display={display}
              onDisplay={show}
              today={today}
            />
            <Search symbols={listed.symbols} onFound={choose} />
            <Columns chosen={columns} onToggle={toggleColumn} />
          </div>
          <div className={fill ? "flex min-h-0 flex-1 gap-3" : "space-y-3"}>
            {!fill && ticket}
            <div className={fill ? "flex min-h-0 min-w-0 flex-1 flex-col" : undefined}>
              {chainQuery.isPending ? (
                <p aria-busy="true" className="text-sm text-muted-foreground">
                  {PRACTICE_TEXT.loading}
                </p>
              ) : !loaded ? (
                <Failed
                  text={refusalText(chainQuery.error, CHAIN_TEXT.loadFailed)}
                  onRetry={() => void chainQuery.refetch()}
                />
              ) : (
                <ChainTable
                  chain={loaded}
                  display={display}
                  columns={columns}
                  found={found}
                  fill={fill}
                  marks={marks}
                  actions={actions}
                  preferredSide={ticketState.isOpen ? ticketState.side : null}
                  notes={
                    <>
                      {chainQuery.isError && (
                        <Failed text={CHAIN_TEXT.stale} onRetry={() => void chainQuery.refetch()} />
                      )}
                      {ticketState.sellRefused && (
                        <p role="status" className="text-sm">
                          {ticketState.sellRefused}
                        </p>
                      )}
                    </>
                  }
                />
              )}
            </div>
            {fill && ticket}
          </div>
        </>
      )}
    </Section>
  );
}

function Selectors({
  symbols,
  underlying,
  onUnderlying,
  expiries,
  expiry,
  onExpiry,
  display,
  onDisplay,
  today,
}: {
  symbols: readonly string[];
  underlying: string;
  onUnderlying: (symbol: string) => void;
  expiries: readonly string[];
  expiry: string | null;
  onExpiry: (expiry: string) => void;
  display: ChainDisplay;
  onDisplay: (display: ChainDisplay) => void;
  today: string;
}) {
  const underlyingId = useId();
  const expiryId = useId();
  const displayId = useId();
  return (
    <>
      <label htmlFor={underlyingId} className="flex min-w-0 flex-col gap-1">
        <span>{CHAIN_TEXT.underlying}</span>
        <select
          id={underlyingId}
          className={INPUT}
          value={underlying}
          onChange={(event) => onUnderlying(event.target.value)}
        >
          {symbols.map((symbol) => (
            <option key={symbol} value={symbol}>
              {symbol}
            </option>
          ))}
        </select>
      </label>
      <label htmlFor={expiryId} className="flex min-w-0 flex-col gap-1">
        <span>{CHAIN_TEXT.expiry}</span>
        <select
          id={expiryId}
          className={INPUT}
          value={expiry ?? ""}
          disabled={expiries.length === 0}
          onChange={(event) => onExpiry(event.target.value)}
        >
          {expiries.map((date) => (
            <option key={date} value={date}>
              {`${day(date)}، ${formatNumber(daysBetween(today, date))} روز`}
            </option>
          ))}
        </select>
      </label>
      <label htmlFor={displayId} className="flex min-w-0 flex-col gap-1">
        <span>{CHAIN_TEXT.display}</span>
        <select
          id={displayId}
          className={INPUT}
          value={display}
          onChange={(event) => onDisplay(event.target.value as ChainDisplay)}
        >
          <option value="both">{CHAIN_TEXT.displayBoth}</option>
          <option value="calls">{CHAIN_TEXT.displayCalls}</option>
          <option value="puts">{CHAIN_TEXT.displayPuts}</option>
        </select>
      </label>
    </>
  );
}

/** Requirement 13: an underlying by its symbol, or a contract by its full symbol (its chain and expiry open). */
function Search({
  symbols,
  onFound,
}: {
  symbols: readonly string[];
  onFound: (
    underlying: string,
    expiry: string | null,
    contract: { symbol: string; side: "call" | "put" } | null,
  ) => void;
}) {
  const quote = useServerFn(getPracticeQuote);
  const inputId = useId();
  const listId = useId();
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    const wanted = text.trim();
    if (wanted.length === 0 || busy) return;
    setProblem(null);
    const underlying = symbols.find((symbol) => sameSymbol(symbol, wanted));
    if (underlying) {
      onFound(underlying, null, null);
      setText("");
      return;
    }
    if (wanted.length > 64) {
      setProblem(CHAIN_TEXT.searchMissing);
      return;
    }
    setBusy(true);
    try {
      const result = await quote({ data: { contract: wanted } });
      if (result.ok) {
        const found = result.value;
        onFound(
          symbols.find((symbol) => sameSymbol(symbol, found.underlyingSymbol)) ??
            found.underlyingSymbol,
          found.expiry,
          { symbol: found.contractSymbol, side: found.side },
        );
        setText("");
      } else {
        setProblem(
          result.code === "unknown_contract" ? CHAIN_TEXT.searchMissing : failureText(result.code),
        );
      }
    } catch {
      setProblem(CHAIN_TEXT.loadFailed);
    } finally {
      setBusy(false);
    }
  };

  return (
    <form
      role="search"
      className="flex min-w-0 flex-col gap-1"
      onSubmit={(event) => void submit(event)}
    >
      <label htmlFor={inputId}>{CHAIN_TEXT.search}</label>
      <div className="flex gap-2">
        <input
          id={inputId}
          className={`${INPUT} sm:w-60`}
          list={listId}
          value={text}
          placeholder={CHAIN_TEXT.searchHint}
          autoComplete="off"
          maxLength={80}
          onChange={(event) => {
            setText(event.target.value);
            setProblem(null);
          }}
        />
        <datalist id={listId}>
          {symbols.map((symbol) => (
            <option key={symbol} value={symbol} />
          ))}
        </datalist>
        <button type="submit" className={SECONDARY} disabled={busy}>
          {CHAIN_TEXT.searchGo}
        </button>
      </div>
      {problem && (
        <p role="alert" className="text-xs text-destructive">
          {problem}
        </p>
      )}
    </form>
  );
}

const COLUMN_NAMES: Record<OptionalColumn, string> = {
  closing: CHAIN_TEXT.columnClosing,
  depth: CHAIN_TEXT.columnDepth,
  openInterest: CHAIN_TEXT.columnOpenInterest,
  impliedVolatility: CHAIN_TEXT.columnImpliedVolatility,
};

/** Optional columns, remembered on the device (requirement 9). */
function Columns({
  chosen,
  onToggle,
}: {
  chosen: readonly OptionalColumn[];
  onToggle: (column: OptionalColumn, on: boolean) => void;
}) {
  const [open, setOpen] = useState(false);
  const panelId = useId();
  return (
    <div className="relative">
      <button
        type="button"
        className={SECONDARY}
        aria-expanded={open}
        aria-controls={panelId}
        onClick={() => setOpen((value) => !value)}
      >
        {CHAIN_TEXT.columns}
      </button>
      {open && (
        <fieldset
          id={panelId}
          className="absolute end-0 top-full z-20 mt-1 w-64 space-y-2 rounded-lg border border-border bg-surface p-3 shadow-lg"
        >
          <legend className="sr-only">{CHAIN_TEXT.columns}</legend>
          {OPTIONAL_COLUMNS.map((column) => (
            <label key={column} className="flex min-h-11 items-center gap-2">
              <input
                type="checkbox"
                className="size-4"
                checked={chosen.includes(column)}
                onChange={(event) => onToggle(column, event.target.checked)}
              />
              {COLUMN_NAMES[column]}
            </label>
          ))}
        </fieldset>
      )}
    </div>
  );
}

function Failed({ text, onRetry }: { text: string; onRetry: () => void }) {
  return (
    <div role="alert" className="flex flex-wrap items-center gap-3 text-sm">
      <p>{text}</p>
      <button type="button" className={BUTTON} onClick={onRetry}>
        {PRACTICE_TEXT.retry}
      </button>
    </div>
  );
}

/** A row is 44px high (D1); its figures are tabular. */
const CELL = "h-11 whitespace-nowrap px-2 py-1 text-center tabular-nums";
const BADGE =
  "inline-block rounded-full border border-border bg-background px-1.5 text-[11px] font-normal leading-5";
const ACTION =
  "inline-flex h-8 min-w-10 items-center justify-center rounded-md px-2 text-xs font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring pointer-coarse:h-11 pointer-coarse:min-w-11";

/** What a row of the chain can do: open the ticket, or say why a sale is not possible (requirements 14, 15). */
interface ChainActions {
  buy: (contract: PracticeChainContract, limit?: number) => void;
  sell: (contract: PracticeChainContract) => void;
  refuseSell: (reason: string) => void;
}

interface CellContext {
  held: PracticePosition | undefined;
  pending: boolean;
  shaded: boolean;
  actions: ChainActions;
  /** Ids of the texts that say why a sale is not possible. */
  reasons: { notHeld: string; nothingSellable: string };
}

interface Column {
  key: string;
  label: string;
  cell: (contract: PracticeChainContract, context: CellContext) => ReactNode;
}

/** A price of the book opens the buy ticket with it as the limit; the buy button is the keyboard's way (requirement 15). */
function bookPrice(contract: PracticeChainContract, price: number | null, actions: ChainActions) {
  if (price === null) return "—";
  return (
    <button
      type="button"
      tabIndex={-1}
      className="rounded px-1 tabular-nums hover:underline"
      aria-label={`${CHAIN_TEXT.buy} ${contract.symbol} ${CHAIN_TEXT.atPrice} ${formatNumber(price)} ریال`}
      onClick={() => actions.buy(contract, price)}
    >
      {formatNumber(price)}
    </button>
  );
}

function SymbolCell({
  contract,
  context,
}: {
  contract: PracticeChainContract;
  context: CellContext;
}) {
  return (
    <span className="inline-flex items-center gap-1.5">
      <span>{contract.symbol}</span>
      {context.held && (
        <span className={BADGE}>
          <span className="sr-only">{`، ${CHAIN_TEXT.heldSpoken} `}</span>
          {`${formatNumber(context.held.quantity)} ${CHAIN_TEXT.held}`}
        </span>
      )}
      {context.pending && (
        <span className={BADGE}>
          <span className="sr-only">، </span>
          {CHAIN_TEXT.pending}
        </span>
      )}
      {context.shaded && <span className="sr-only">{`، ${CHAIN_TEXT.inTheMoney}`}</span>}
    </span>
  );
}

/** Buy on every contract; sell only on a held one with something to sell, otherwise refused with its reason (OQ-269). */
function ActionCell({
  contract,
  context,
}: {
  contract: PracticeChainContract;
  context: CellContext;
}) {
  const sellable = (context.held?.sellableQuantity ?? 0) > 0;
  const reason = context.held ? PRACTICE_TEXT.nothingSellable : CHAIN_TEXT.notHeld;
  return (
    <span className="inline-flex gap-1">
      <button
        type="button"
        className={`${ACTION} bg-emerald text-primary-foreground hover:brightness-110`}
        aria-label={`${CHAIN_TEXT.buy} ${contract.symbol}`}
        onClick={() => context.actions.buy(contract)}
      >
        {CHAIN_TEXT.buy}
      </button>
      <button
        type="button"
        className={`${ACTION} bg-destructive text-destructive-foreground ${
          sellable ? "hover:brightness-110" : "cursor-not-allowed opacity-40"
        }`}
        aria-label={`${CHAIN_TEXT.sell} ${contract.symbol}`}
        aria-disabled={sellable ? undefined : true}
        aria-describedby={
          sellable
            ? undefined
            : context.held
              ? context.reasons.nothingSellable
              : context.reasons.notHeld
        }
        title={sellable ? undefined : reason}
        onClick={() =>
          sellable ? context.actions.sell(contract) : context.actions.refuseSell(reason)
        }
      >
        {CHAIN_TEXT.sell}
      </button>
    </span>
  );
}

/** The columns of one side, in reading order from the outer edge to the strike. */
function sideColumns(optional: readonly OptionalColumn[]): Column[] {
  const has = (column: OptionalColumn) => optional.includes(column);
  return [
    {
      key: "symbol",
      label: CHAIN_TEXT.symbol,
      cell: (contract, context) => <SymbolCell contract={contract} context={context} />,
    },
    {
      key: "actions",
      label: CHAIN_TEXT.actions,
      cell: (contract, context) => <ActionCell contract={contract} context={context} />,
    },
    { key: "last", label: CHAIN_TEXT.last, cell: (contract) => amount(contract.lastPrice) },
    {
      key: "lastChange",
      label: CHAIN_TEXT.lastChange,
      cell: (contract) => percent(contract.lastChangePercent),
    },
    ...(has("closing")
      ? [
          {
            key: "closing",
            label: CHAIN_TEXT.closing,
            cell: (contract: PracticeChainContract) => amount(contract.closingPrice),
          },
          {
            key: "closingChange",
            label: CHAIN_TEXT.closingChange,
            cell: (contract: PracticeChainContract) => percent(contract.closingChangePercent),
          },
        ]
      : []),
    {
      key: "bid",
      label: CHAIN_TEXT.bid,
      cell: (contract, context) => bookPrice(contract, contract.bid, context.actions),
    },
    ...(has("depth")
      ? [
          {
            key: "bidDepth",
            label: CHAIN_TEXT.bidDepth,
            cell: (contract: PracticeChainContract) => amount(contract.bidDepth),
          },
        ]
      : []),
    {
      key: "ask",
      label: CHAIN_TEXT.ask,
      cell: (contract, context) => bookPrice(contract, contract.ask, context.actions),
    },
    ...(has("depth")
      ? [
          {
            key: "askDepth",
            label: CHAIN_TEXT.askDepth,
            cell: (contract: PracticeChainContract) => amount(contract.askDepth),
          },
        ]
      : []),
    {
      key: "theoretical",
      label: CHAIN_TEXT.theoretical,
      // Whole rial, as every other price (owner, 2026-12-02).
      cell: (contract) =>
        amount(contract.theoreticalValue === null ? null : Math.round(contract.theoreticalValue)),
    },
    ...(has("impliedVolatility")
      ? [
          {
            key: "impliedVolatility",
            label: CHAIN_TEXT.impliedVolatility,
            cell: (contract: PracticeChainContract) =>
              contract.impliedVolatility === null
                ? "—"
                : `${formatNumber(Math.round(contract.impliedVolatility * 1_000) / 10)}٪`,
          },
        ]
      : []),
    ...(has("openInterest")
      ? [
          {
            key: "openInterest",
            label: CHAIN_TEXT.openInterest,
            cell: (contract: PracticeChainContract) => amount(contract.openInterest),
          },
        ]
      : []),
  ];
}

/**
 * One real table: calls on the right, puts on the left, the strike as the row header (design D1, D6). When both sides do
 * not fit the width, one side is shown: the chosen one, else the open ticket's, else the calls; nothing scrolls sideways.
 * Below 640px of width each strike is a card of one side (D4).
 */
function ChainTable({
  chain,
  display,
  columns: optional,
  found,
  fill,
  marks,
  actions,
  preferredSide,
  notes,
}: {
  chain: PracticeChain;
  display: ChainDisplay;
  columns: readonly OptionalColumn[];
  /** A contract found by the search, scrolled to instead of the strike nearest the price. */
  found: string | null;
  fill: boolean;
  marks: ContractMarks;
  actions: ChainActions;
  /** The side of the open ticket's contract. */
  preferredSide: "call" | "put" | null;
  notes: ReactNode;
}) {
  const atTheMoney = useRef<HTMLElement>(null);
  const foundRow = useRef<HTMLElement>(null);
  const opened = useRef<string | null>(null);
  const scroller = useRef<HTMLDivElement>(null);
  const notHeldId = useId();
  const nothingSellableId = useId();
  const key = `${chain.underlyingSymbol}:${chain.expiry}:${found ?? ""}`;
  useEffect(() => {
    // Opened once per underlying, expiry and search; a refresh keeps the user's scroll.
    if (opened.current === key) return;
    opened.current = key;
    (foundRow.current ?? atTheMoney.current)?.scrollIntoView?.({ block: "center" });
  }, [key]);
  const firstAtTheMoney = useMemo(
    () => chain.rows.findIndex((row) => row.strike === chain.atTheMoneyStrike),
    [chain],
  );
  const columns = useMemo(() => sideColumns(optional), [optional]);

  // The width the two sides need, measured when they did not fit; another chain or other columns measure again.
  const layout = `${chain.underlyingSymbol}:${chain.expiry}:${optional.join()}`;
  const [width, setWidth] = useState<number | null>(null);
  const [needed, setNeeded] = useState<{ layout: string; width: number } | null>(null);
  useLayoutEffect(() => {
    const element = scroller.current;
    if (!element) return;
    setWidth(element.clientWidth);
    if (typeof ResizeObserver === "undefined") return;
    // A hidden tab reads 0; the chain keeps the layout it had (D4).
    const observer = new ResizeObserver(() =>
      setWidth((current) => (element.clientWidth > 0 ? element.clientWidth : current)),
    );
    observer.observe(element);
    return () => observer.disconnect();
  }, []);
  const bothWidth = needed?.layout === layout ? needed.width : null;
  // A width of 0 is no layout yet (or a test without one), not a narrow screen.
  const cards = width !== null && width > 0 && width < CARD_WIDTH;
  const oneSide =
    display === "both" && (cards || (bothWidth !== null && width !== null && width < bothWidth));
  const shown: ChainDisplay = oneSide ? (preferredSide === "put" ? "puts" : "calls") : display;
  useLayoutEffect(() => {
    const element = scroller.current;
    if (shown !== "both" || !element) return;
    const overflow = element.scrollWidth > element.clientWidth + 1;
    if (overflow && (needed?.layout !== layout || needed.width !== element.scrollWidth))
      setNeeded({ layout, width: element.scrollWidth });
  }, [shown, layout, needed, width, chain]);

  const calls = shown !== "puts";
  const puts = shown !== "calls";
  const span = (calls ? columns.length : 0) + 1 + (puts ? columns.length : 0);
  const isFound = (contract: PracticeChainContract | null) =>
    found !== null && contract !== null && sameSymbol(contract.symbol, found);
  const context = (contract: PracticeChainContract | null, shaded: boolean): CellContext | null =>
    contract && {
      held: marks.held.get(symbolKey(contract.symbol)),
      pending: marks.pending.has(symbolKey(contract.symbol)),
      shaded,
      actions,
      reasons: { notHeld: notHeldId, nothingSellable: nothingSellableId },
    };
  // The underlying's price falls before the first strike above it (rows are in ascending strike order).
  const priceAt =
    chain.underlyingPrice === null || chain.rows.length === 0
      ? -1
      : (() => {
          const index = chain.rows.findIndex((row) => row.strike > chain.underlyingPrice!);
          return index === -1 ? chain.rows.length : index;
        })();
  const priceLine =
    chain.underlyingPrice === null ? null : (
      <tr key="price-line">
        <td colSpan={span} className="h-6 p-0">
          <PriceLine price={chain.underlyingPrice} />
        </td>
      </tr>
    );

  return (
    <div className={fill ? "flex min-h-0 flex-1 flex-col gap-2" : "space-y-2"}>
      <Summary
        chain={chain}
        oneSide={
          oneSide ? (shown === "puts" ? CHAIN_TEXT.oneSidePuts : CHAIN_TEXT.oneSideCalls) : null
        }
      />
      {notes}
      <span id={notHeldId} hidden>
        {CHAIN_TEXT.notHeld}
      </span>
      <span id={nothingSellableId} hidden>
        {PRACTICE_TEXT.nothingSellable}
      </span>
      <div
        ref={scroller}
        className={
          cards
            ? "overflow-x-hidden"
            : `${fill ? "min-h-0 flex-1" : "max-h-[32rem]"} overflow-auto rounded-lg border border-border`
        }
      >
        {cards ? (
          <ul aria-label={`${CHAIN_TEXT.title} ${chain.underlyingSymbol}`} className="space-y-2">
            {chain.rows.flatMap((row, index) => {
              const contract = calls ? row.call : row.put;
              const priceCard =
                index === priceAt && priceLine !== null ? (
                  <li key="price-line">
                    <PriceLine price={chain.underlyingPrice!} />
                  </li>
                ) : null;
              if (!contract) return [priceCard];
              const cardContext = context(
                contract,
                inTheMoney(contract.side, row.strike, chain.underlyingPrice),
              )!;
              return [
                priceCard,
                <ChainCard
                  key={contract.symbol}
                  strike={row.strike}
                  contract={contract}
                  context={cardContext}
                  atTheMoney={index === firstAtTheMoney}
                  found={isFound(contract)}
                  cardRef={(element) => {
                    if (index === firstAtTheMoney) atTheMoney.current = element;
                    if (isFound(contract)) foundRow.current = element;
                  }}
                />,
              ];
            })}
            {priceAt === chain.rows.length && priceLine !== null && (
              <li key="price-line-end">
                <PriceLine price={chain.underlyingPrice!} />
              </li>
            )}
          </ul>
        ) : (
          <table className="w-full border-collapse text-xs">
            <caption className="sr-only">{`${CHAIN_TEXT.title} ${chain.underlyingSymbol}، ${CHAIN_TEXT.caption}`}</caption>
            {calls && <colgroup span={columns.length} />}
            <colgroup span={1} />
            {puts && <colgroup span={columns.length} />}
            <thead className="sticky top-0 z-10 bg-surface">
              <tr>
                {calls && (
                  <th colSpan={columns.length} scope="colgroup" className="px-2 py-2">
                    {CHAIN_TEXT.calls}
                  </th>
                )}
                <th rowSpan={2} scope="col" className="sticky inset-x-0 z-10 bg-surface px-2 py-2">
                  {CHAIN_TEXT.strike}
                </th>
                {puts && (
                  <th colSpan={columns.length} scope="colgroup" className="px-2 py-2">
                    {CHAIN_TEXT.puts}
                  </th>
                )}
              </tr>
              <tr className="text-muted-foreground">
                {calls &&
                  columns.map((column) => (
                    <th key={`call-${column.key}`} scope="col" className="px-2 py-1 font-normal">
                      {column.label}
                    </th>
                  ))}
                {puts &&
                  [...columns].reverse().map((column) => (
                    <th key={`put-${column.key}`} scope="col" className="px-2 py-1 font-normal">
                      {column.label}
                    </th>
                  ))}
              </tr>
            </thead>
            <tbody>
              {chain.rows.flatMap((row, index) => {
                const isAtTheMoney = index === firstAtTheMoney;
                const hasFound = isFound(row.call) || isFound(row.put);
                const callShaded = inTheMoney("call", row.strike, chain.underlyingPrice);
                const putShaded = inTheMoney("put", row.strike, chain.underlyingPrice);
                return [
                  index === priceAt ? priceLine : null,
                  <tr
                    key={`${row.strike}:${row.call?.symbol ?? ""}:${row.put?.symbol ?? ""}`}
                    ref={(element) => {
                      if (isAtTheMoney) atTheMoney.current = element;
                      if (hasFound) foundRow.current = element;
                    }}
                    className="border-t border-border"
                  >
                    {calls && (
                      <Side
                        contract={row.call}
                        columns={columns}
                        mirrored={false}
                        context={context(row.call, callShaded)}
                        found={isFound(row.call)}
                      />
                    )}
                    <th
                      scope="row"
                      className={`${CELL} sticky inset-x-0 z-[1] bg-muted font-semibold`}
                    >
                      {formatNumber(row.strike)}
                      {isAtTheMoney && (
                        <span className="sr-only">{`، ${CHAIN_TEXT.atTheMoney}`}</span>
                      )}
                    </th>
                    {puts && (
                      <Side
                        contract={row.put}
                        columns={columns}
                        mirrored
                        context={context(row.put, putShaded)}
                        found={isFound(row.put)}
                      />
                    )}
                  </tr>,
                ];
              })}
              {priceAt === chain.rows.length && priceLine}
            </tbody>
          </table>
        )}
      </div>
    </div>
  );
}

/** The underlying's price between the strikes around it. */
function PriceLine({ price }: { price: number }) {
  return (
    <div className="relative flex items-center justify-center">
      <span aria-hidden="true" className="absolute inset-x-0 top-1/2 border-t-2 border-emerald" />
      <span className="relative rounded-full bg-emerald px-2 text-[11px] font-semibold leading-5 text-primary-foreground tabular-nums">
        {`${CHAIN_TEXT.priceLine} ${formatNumber(price)}`}
      </span>
    </div>
  );
}

/**
 * D4: a strike of one side as a card of two lines: symbol, strike, last and change; buyer, seller and the buttons. The
 * same marks, shading, prices of the book and refusals as the table.
 */
function ChainCard({
  strike,
  contract,
  context,
  atTheMoney,
  found,
  cardRef,
}: {
  strike: number;
  contract: PracticeChainContract;
  context: CellContext;
  atTheMoney: boolean;
  found: boolean;
  cardRef: (element: HTMLLIElement | null) => void;
}) {
  return (
    <li
      ref={cardRef}
      className={`space-y-1 rounded-lg border border-border px-3 py-2 text-xs tabular-nums${
        context.shaded ? " bg-emerald/10" : ""
      }${found ? " outline outline-2 -outline-offset-2 outline-ring" : ""}`}
    >
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
        <span className="text-sm font-semibold">
          <SymbolCell contract={contract} context={context} />
        </span>
        <span>
          {CHAIN_TEXT.strike} <span className="font-semibold">{formatNumber(strike)}</span>
          {atTheMoney && <span className="sr-only">{`، ${CHAIN_TEXT.atTheMoney}`}</span>}
        </span>
        <span>
          {CHAIN_TEXT.last} {amount(contract.lastPrice)} {percent(contract.lastChangePercent, true)}
        </span>
      </div>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span>
          {CHAIN_TEXT.bid} {bookPrice(contract, contract.bid, context.actions)} · {CHAIN_TEXT.ask}{" "}
          {bookPrice(contract, contract.ask, context.actions)}
        </span>
        <ActionCell contract={contract} context={context} />
      </div>
    </li>
  );
}

/** The cells of one side; the put side is mirrored so both meet at the strike. */
function Side({
  contract,
  columns,
  mirrored,
  context,
  found,
}: {
  contract: PracticeChainContract | null;
  columns: readonly Column[];
  mirrored: boolean;
  /** Null for an absent contract: its cells are empty, not zeros. */
  context: CellContext | null;
  found: boolean;
}) {
  // In the money: shaded, and said in words to a screen reader (requirement 10).
  const tone = contract && context?.shaded ? " bg-emerald/10" : "";
  const cells = columns.map((column, index) => (
    <td
      key={column.key}
      className={`${CELL}${tone}${index === 0 ? " font-semibold" : ""}${
        index === 0 && found ? " outline outline-2 -outline-offset-2 outline-ring" : ""
      }`}
    >
      {contract && context && column.cell(contract, context)}
    </td>
  ));
  return <>{mirrored ? cells.reverse() : cells}</>;
}

/** One wrapping line over the table: the underlying, the book's time, the legend, and why one side is shown. */
function Summary({ chain, oneSide }: { chain: PracticeChain; oneSide: string | null }) {
  return (
    <div className="flex flex-wrap items-start gap-x-4 gap-y-1 text-xs leading-6 text-muted-foreground">
      <p>
        <span className="font-semibold text-foreground">{chain.underlyingSymbol}</span>
        {chain.underlyingPrice !== null && (
          <>
            {" "}
            {amount(chain.underlyingPrice)} {percent(chain.underlyingChangePercent, true)}
          </>
        )}
        {chain.underlyingTradingDate && ` · ${day(chain.underlyingTradingDate)}`}
        {" · "}
        {chain.orderBookObservedAt
          ? `${CHAIN_TEXT.book}: ${moment(chain.orderBookObservedAt)}`
          : CHAIN_TEXT.noBook}
      </p>
      {!chain.figuresAvailable && <p>{CHAIN_TEXT.figuresMissing}</p>}
      <p className="flex items-start gap-2">
        <span
          aria-hidden="true"
          className="mt-1.5 inline-block size-3 shrink-0 rounded-sm border border-border bg-emerald/10"
        />
        <span>{CHAIN_TEXT.legend}</span>
      </p>
      {oneSide && <p>{oneSide}</p>}
    </div>
  );
}

const amount = (value: number | null) => (value === null ? "—" : formatNumber(value));

/** A price change: its sign and, as profit and loss, its colour (OQ-266). */
function percent(value: number | null, inParentheses = false) {
  if (value === null) return inParentheses ? "" : "—";
  const sign = value > 0 ? "+" : value < 0 ? "−" : "";
  const text = (
    <bdi dir="ltr" className={toneClass(value)}>
      {sign}
      {formatNumber(Math.abs(value))}٪
    </bdi>
  );
  return inParentheses ? <>({text})</> : text;
}
