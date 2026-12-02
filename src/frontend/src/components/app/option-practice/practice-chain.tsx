import { useQuery } from "@tanstack/react-query";
import { useServerFn } from "@tanstack/react-start";
import { useEffect, useId, useMemo, useRef, useState } from "react";
import { formatNumber } from "@/lib/format/persian";
import {
  getPracticeChain,
  getPracticeUnderlyings,
  type PracticeChain,
  type PracticeChainContract,
} from "@/lib/option-practice.functions";
import { defaultUnderlying, practiceDevice } from "@/lib/option-practice/chain";
import { day, daysBetween, moment } from "@/lib/option-practice/format";
import { CHAIN_TEXT, PRACTICE_TEXT, failureText } from "@/lib/option-practice/wording";
import { practiceChainKey, practiceUnderlyingsKey } from "./practice-queries";
import { BUTTON, INPUT, Section } from "./practice-ui";

/** Change 174 broker-style-terminal: the two-sided chain of one underlying and expiry, read-only (group 1). */
export function PracticeChainSection({
  today,
  heldUnderlyings,
}: {
  /** The Tehran date of the account view, for the days to expiry. */
  today: string;
  /** Underlyings of the open positions, oldest first (OQ-270). */
  heldUnderlyings: readonly string[];
}) {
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
  const underlying =
    chosen ??
    (listed ? defaultUnderlying(listed.symbols, heldUnderlyings, listed.suggested) : null);

  const chainQuery = useQuery({
    queryKey: practiceChainKey(underlying ?? "", expiry),
    queryFn: () => loadChain({ data: { underlying: underlying!, ...(expiry ? { expiry } : {}) } }),
    enabled: underlying !== null,
    // The figures of another key are never shown as this one's; only a refresh of the same key keeps them.
    placeholderData: (previous, query) =>
      query?.queryKey[2] === underlying && query?.queryKey[3] === expiry ? previous : undefined,
    retry: false,
  });
  const loaded = chainQuery.data?.ok ? chainQuery.data.value : null;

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

  const choose = (symbol: string) => {
    setChosen(symbol);
    setExpiry(null);
    practiceDevice.write("underlying", symbol);
  };

  return (
    <Section title={CHAIN_TEXT.title}>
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
          <Selectors
            symbols={listed.symbols}
            underlying={underlying}
            onUnderlying={choose}
            expiries={expiries?.expiries ?? []}
            expiry={expiry ?? expiries?.expiry ?? null}
            onExpiry={setExpiry}
            today={today}
          />
          {chainQuery.isPending ? (
            <p aria-busy="true" className="text-sm text-muted-foreground">
              {PRACTICE_TEXT.loading}
            </p>
          ) : !chainQuery.data ? (
            <Failed text={CHAIN_TEXT.loadFailed} onRetry={() => void chainQuery.refetch()} />
          ) : !chainQuery.data.ok ? (
            <Failed
              text={failureText(chainQuery.data.code)}
              onRetry={() => void chainQuery.refetch()}
            />
          ) : (
            <ChainTable chain={chainQuery.data.value} />
          )}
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
  today,
}: {
  symbols: readonly string[];
  underlying: string;
  onUnderlying: (symbol: string) => void;
  expiries: readonly string[];
  expiry: string | null;
  onExpiry: (expiry: string) => void;
  today: string;
}) {
  const underlyingId = useId();
  const expiryId = useId();
  return (
    <div className="flex flex-wrap items-end gap-3 text-sm">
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

const CELL = "whitespace-nowrap px-2 py-2 text-center tabular-nums";

/** One real table: calls on the right, puts on the left, the strike as the row header (design D1, D6). */
function ChainTable({ chain }: { chain: PracticeChain }) {
  const atTheMoney = useRef<HTMLTableRowElement>(null);
  const opened = useRef<string | null>(null);
  const key = `${chain.underlyingSymbol}:${chain.expiry}`;
  useEffect(() => {
    // Opened at the strike nearest the price once per underlying and expiry; a refresh keeps the user's scroll.
    if (opened.current === key) return;
    opened.current = key;
    atTheMoney.current?.scrollIntoView?.({ block: "center" });
  }, [key]);
  const firstAtTheMoney = useMemo(
    () => chain.rows.findIndex((row) => row.strike === chain.atTheMoneyStrike),
    [chain],
  );

  return (
    <div className="space-y-2">
      <Summary chain={chain} />
      <div className="max-h-[32rem] overflow-auto rounded-lg border border-border">
        <table className="w-full border-collapse text-xs">
          <caption className="sr-only">{`${CHAIN_TEXT.title} ${chain.underlyingSymbol}، ${CHAIN_TEXT.caption}`}</caption>
          <colgroup span={6} />
          <colgroup span={1} />
          <colgroup span={6} />
          <thead className="sticky top-0 z-10 bg-surface">
            <tr>
              <th colSpan={6} scope="colgroup" className="px-2 py-2">
                {CHAIN_TEXT.calls}
              </th>
              <th rowSpan={2} scope="col" className="px-2 py-2">
                {CHAIN_TEXT.strike}
              </th>
              <th colSpan={6} scope="colgroup" className="px-2 py-2">
                {CHAIN_TEXT.puts}
              </th>
            </tr>
            <tr className="text-muted-foreground">
              {COLUMNS.map((column) => (
                <th key={`call-${column}`} scope="col" className="px-2 py-1 font-normal">
                  {column}
                </th>
              ))}
              {[...COLUMNS].reverse().map((column) => (
                <th key={`put-${column}`} scope="col" className="px-2 py-1 font-normal">
                  {column}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {chain.rows.map((row, index) => {
              const isAtTheMoney = index === firstAtTheMoney;
              return (
                <tr
                  key={`${row.strike}:${row.call?.symbol ?? ""}:${row.put?.symbol ?? ""}`}
                  ref={isAtTheMoney ? atTheMoney : undefined}
                  className={isAtTheMoney ? "border-y-2 border-emerald" : "border-t border-border"}
                >
                  <Side contract={row.call} mirrored={false} />
                  <th scope="row" className={`${CELL} bg-muted font-semibold`}>
                    {formatNumber(row.strike)}
                    {isAtTheMoney && (
                      <span className="sr-only">{`، ${CHAIN_TEXT.atTheMoney}`}</span>
                    )}
                  </th>
                  <Side contract={row.put} mirrored />
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </div>
  );
}

const COLUMNS = [
  CHAIN_TEXT.symbol,
  CHAIN_TEXT.last,
  CHAIN_TEXT.lastChange,
  CHAIN_TEXT.bid,
  CHAIN_TEXT.ask,
  CHAIN_TEXT.theoretical,
] as const;

/** The six cells of one side; the put side is mirrored so both meet at the strike. */
function Side({
  contract,
  mirrored,
}: {
  contract: PracticeChainContract | null;
  mirrored: boolean;
}) {
  const cells = contract
    ? [
        <td key="symbol" className={`${CELL} font-semibold`}>
          {contract.symbol}
        </td>,
        <td key="last" className={CELL}>
          {amount(contract.lastPrice)}
        </td>,
        <td key="change" className={CELL}>
          {percent(contract.lastChangePercent)}
        </td>,
        <td key="bid" className={CELL}>
          {amount(contract.bid)}
        </td>,
        <td key="ask" className={CELL}>
          {amount(contract.ask)}
        </td>,
        <td key="theoretical" className={CELL}>
          {amount(contract.theoreticalValue)}
        </td>,
      ]
    : COLUMNS.map((column) => <td key={column} className={CELL} />);
  return <>{mirrored ? cells.reverse() : cells}</>;
}

function Summary({ chain }: { chain: PracticeChain }) {
  return (
    <div className="space-y-1 text-xs leading-6 text-muted-foreground">
      <p>
        <span className="font-semibold text-foreground">{chain.underlyingSymbol}</span>
        {chain.underlyingPrice !== null && (
          <>
            {" "}
            {amount(chain.underlyingPrice)} {percent(chain.underlyingChangePercent, true)}
          </>
        )}
        {chain.underlyingTradingDate && ` · ${day(chain.underlyingTradingDate)}`}
      </p>
      <p>
        {chain.orderBookObservedAt
          ? `دفتر سفارش: ${moment(chain.orderBookObservedAt)}`
          : CHAIN_TEXT.noBook}
      </p>
      {!chain.figuresAvailable && <p>{CHAIN_TEXT.figuresMissing}</p>}
    </div>
  );
}

const amount = (value: number | null) => (value === null ? "—" : formatNumber(value));

/** A sign, never a colour alone; the colour of OQ-266 comes with the lower panel (task 5.3). */
function percent(value: number | null, inParentheses = false) {
  if (value === null) return inParentheses ? "" : "—";
  const sign = value > 0 ? "+" : value < 0 ? "−" : "";
  const text = (
    <bdi dir="ltr">
      {sign}
      {formatNumber(Math.abs(value))}٪
    </bdi>
  );
  return inParentheses ? <>({text})</> : text;
}
