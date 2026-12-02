import { useQuery } from "@tanstack/react-query";
import { useServerFn } from "@tanstack/react-start";
import { useEffect, useId, useRef, type FormEvent, type KeyboardEvent } from "react";
import { formatNumber } from "@/lib/format/persian";
import {
  getPracticeQuote,
  placePracticeOrder,
  type PracticeAccount,
  type PracticeOrder,
  type PracticePosition,
} from "@/lib/option-practice.functions";
import { sameSymbol, symbolKey } from "@/lib/option-practice/chain";
import { buyCost, sellProceeds, tradeFee } from "@/lib/option-practice/cost";
import { day, rial, sideText } from "@/lib/option-practice/format";
import { readWholeNumber } from "@/lib/option-practice/input";
import {
  MAX_CONTRACTS,
  affordableContracts,
  orderRefusal,
  shareOf,
  type TicketDraft,
} from "@/lib/option-practice/order";
import { PRACTICE_TEXT, TICKET_TEXT, failureText } from "@/lib/option-practice/wording";
import { BottomSheet } from "@/components/mobile/bottom-sheet";
import { QuoteFigures } from "./practice-order-form";
import {
  PracticeRefusal,
  practiceTicketQuoteKey,
  refusalText,
  useMarketRefresh,
  useOrderKey,
  usePracticeWrite,
} from "./practice-queries";
import type { TicketController } from "./practice-ticket-state";
import { BUTTON, Field, Figure, INPUT, Notice, SECONDARY } from "./practice-ui";

interface TicketOrder {
  action: "buy" | "sell";
  contractSymbol: string;
  quantity: number;
  limitPrice: number;
  reason?: string;
}

const SHARES = [25, 50, 100] as const;
const SMALL =
  "inline-flex min-h-11 min-w-11 items-center justify-center rounded-lg border border-border bg-background px-2 text-sm font-semibold transition hover:bg-accent focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-50";

/** The open ticket of the page, or nothing; a new contract or action starts with a fresh ticket. */
export function OpenTicket({
  tickets,
  account,
  className,
  inSheet = false,
}: {
  tickets: TicketController;
  account: PracticeAccount;
  className?: string;
  inSheet?: boolean;
}) {
  const draft = tickets.draft;
  if (!tickets.isOpen || !draft) return null;
  return (
    <Ticket
      inSheet={inSheet}
      key={`${symbolKey(draft.symbol)}:${draft.action}`}
      draft={draft}
      onDraft={(change) => tickets.change(draft, change)}
      onClose={tickets.close}
      account={account}
      position={
        account.positions.find((position) => sameSymbol(position.contractSymbol, draft.symbol)) ??
        null
      }
      className={className}
    />
  );
}

/**
 * D4: on the phone and in narrow windows the ticket is a bottom sheet. The sheet gives the title, «بستن», Escape, the
 * swipe and the focus; closing it closes the ticket as «بستن» does (a draft with a reason is kept).
 */
export function TicketSheet({
  tickets,
  account,
}: {
  tickets: TicketController;
  account: PracticeAccount;
}) {
  const draft = tickets.draft;
  return (
    <BottomSheet
      autoFocus
      open={tickets.isOpen && draft !== null}
      onOpenChange={(open) => {
        if (!open) tickets.close();
      }}
      title={
        draft
          ? `${draft.action === "buy" ? TICKET_TEXT.buyTitle : TICKET_TEXT.sellTitle} ${draft.symbol}`
          : ""
      }
    >
      <OpenTicket tickets={tickets} account={account} inSheet />
    </BottomSheet>
  );
}

/**
 * Change 174 broker-style-terminal (D2): the order ticket beside the chain. The rules, refusal codes, Persian-digit input and
 * idempotency key are those of the slice 1 forms (`orderRefusal`, `useOrderKey`); nothing is sent but by its button.
 */
export function Ticket({
  draft,
  onDraft,
  onClose,
  account,
  position,
  className = "",
  inSheet = false,
}: {
  draft: TicketDraft;
  onDraft: (change: Partial<TicketDraft>) => void;
  onClose: () => void;
  account: PracticeAccount;
  /** The user's position in the contract, for a sale. */
  position: PracticePosition | null;
  className?: string;
  /** In a bottom sheet, which has its own title, close button, Escape and focus. */
  inSheet?: boolean;
}) {
  const fetchQuote = useServerFn(getPracticeQuote);
  const place = useServerFn(placePracticeOrder);
  const buy = draft.action === "buy";
  const headingId = useId();
  const quantityId = useId();
  const shareHintId = useId();
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => {
    if (!inSheet) heading.current?.focus();
  }, [inSheet]);

  const quoteQuery = useQuery({
    queryKey: practiceTicketQuoteKey(draft.symbol),
    queryFn: async () => {
      const result = await fetchQuote({ data: { contract: draft.symbol } });
      if (!result.ok) throw new PracticeRefusal(result.code);
      return result.value;
    },
    retry: false,
    refetchOnWindowFocus: false,
  });
  useMarketRefresh(quoteQuery.refetch);
  const quote = quoteQuery.data ?? null;

  const key = useOrderKey();
  const {
    mutation: placing,
    notice,
    setNotice,
  } = usePracticeWrite<TicketOrder, PracticeOrder>(
    (order) => place({ data: { ...order, idempotencyKey: key.of(JSON.stringify(order)) } }),
    (order) => {
      key.done();
      onDraft({ limit: "", reason: "" });
      return `${buy ? TICKET_TEXT.placed : TICKET_TEXT.sellPlaced} ${day(order.tradingDate)}`;
    },
  );

  const sellable = position?.sellableQuantity ?? 0;
  const contracts = readWholeNumber(draft.quantity);
  const price = readWholeNumber(draft.limit);
  const most = buy ? MAX_CONTRACTS : sellable;
  const shareBase = buy
    ? quote && price !== null && price > 0
      ? affordableContracts(account.freeCash, price, quote.contractSize, quote.tradeFeeRate)
      : null
    : sellable;

  const step = (by: number) =>
    onDraft({ quantity: String(Math.min(most, Math.max(1, (contracts ?? 0) + by))) });

  function submit(event: FormEvent) {
    event.preventDefault();
    const refusal = orderRefusal(draft.action, contracts, price, sellable);
    if (refusal !== null || contracts === null || price === null)
      setNotice({ text: failureText(refusal ?? "unknown"), failed: true });
    else
      placing.mutate({
        action: draft.action,
        contractSymbol: quote?.contractSymbol ?? position?.contractSymbol ?? draft.symbol,
        quantity: contracts,
        limitPrice: price,
        reason: draft.reason.trim() || undefined,
      });
  }

  function closeOnEscape(event: KeyboardEvent) {
    if (event.key !== "Escape") return;
    event.stopPropagation();
    onClose();
  }

  const value =
    quote && contracts !== null && price !== null && contracts > 0 && price > 0
      ? contracts * price * quote.contractSize
      : null;

  return (
    <section
      aria-labelledby={inSheet ? undefined : headingId}
      aria-label={
        inSheet
          ? `${buy ? TICKET_TEXT.buyTitle : TICKET_TEXT.sellTitle} ${draft.symbol}`
          : undefined
      }
      onKeyDown={inSheet ? undefined : closeOnEscape}
      className={`min-w-0 space-y-3 text-sm leading-7 ${inSheet ? "px-2" : "rounded-2xl border border-border bg-background p-3"} ${className}`}
    >
      {!inSheet && (
        <div className="flex items-start justify-between gap-2">
          <h3
            id={headingId}
            ref={heading}
            tabIndex={-1}
            className="pt-2 text-base font-bold focus-visible:outline-none"
          >
            {buy ? TICKET_TEXT.buyTitle : TICKET_TEXT.sellTitle} {draft.symbol}
          </h3>
          <button type="button" className={SECONDARY} onClick={onClose}>
            {TICKET_TEXT.close}
          </button>
        </div>
      )}

      {quoteQuery.isPending ? (
        <p aria-busy="true" className="text-muted-foreground">
          {PRACTICE_TEXT.loading}
        </p>
      ) : !quote ? (
        <div role="alert" className="flex flex-wrap items-center gap-3">
          <p>{refusalText(quoteQuery.error, TICKET_TEXT.quoteFailed)}</p>
          <button type="button" className={SECONDARY} onClick={() => void quoteQuery.refetch()}>
            {PRACTICE_TEXT.retry}
          </button>
        </div>
      ) : (
        <>
          <p>
            {quote.contractSymbol}: {sideText(quote.side)} {quote.underlyingSymbol}، قیمت اعمال{" "}
            {rial(quote.strike)}، سررسید {day(quote.expiry)}، اندازهٔ قرارداد{" "}
            {formatNumber(quote.contractSize)}
          </p>
          <QuoteFigures quote={quote} onPrice={(next) => onDraft({ limit: String(next) })} />
          {buy && !quote.underlyingRecentlyQuoted && (
            <p role="note">{PRACTICE_TEXT.notRecentlyQuoted}</p>
          )}
        </>
      )}

      {/* A sale can be written without the quote, as in slice 1; a purchase needs its terms. */}
      {(quote || !buy) && (
        <form onSubmit={submit} className="space-y-3 border-t border-border pt-3">
          {!buy && (
            <p className="text-muted-foreground">
              {TICKET_TEXT.sellable} {formatNumber(sellable)} قرارداد
            </p>
          )}
          <div className="space-y-1">
            <label htmlFor={quantityId}>
              {buy ? TICKET_TEXT.quantity : TICKET_TEXT.sellQuantity}
            </label>
            <div className="flex gap-2">
              <button
                type="button"
                className={SMALL}
                aria-label={TICKET_TEXT.fewer}
                disabled={contracts !== null && contracts <= 1}
                onClick={() => step(-1)}
              >
                −
              </button>
              <input
                id={quantityId}
                className={`${INPUT} text-center tabular-nums`}
                inputMode="numeric"
                value={draft.quantity}
                onChange={(event) => onDraft({ quantity: event.target.value })}
              />
              <button
                type="button"
                className={SMALL}
                aria-label={TICKET_TEXT.more}
                disabled={contracts !== null && contracts >= most}
                onClick={() => step(1)}
              >
                +
              </button>
            </div>
            <div className="flex flex-wrap gap-2">
              {SHARES.map((percent) => (
                <button
                  key={percent}
                  type="button"
                  className={SMALL}
                  aria-label={`${formatNumber(percent)}٪ ${buy ? TICKET_TEXT.shareOfCash : TICKET_TEXT.shareOfSellable}`}
                  aria-describedby={shareBase === null ? shareHintId : undefined}
                  disabled={!shareBase}
                  onClick={() =>
                    shareBase && onDraft({ quantity: String(shareOf(shareBase, percent)) })
                  }
                >
                  {formatNumber(percent)}٪
                </button>
              ))}
            </div>
            {shareBase === null && (
              <p id={shareHintId} className="text-xs text-muted-foreground">
                {TICKET_TEXT.needPrice}
              </p>
            )}
          </div>
          <Field label={buy ? TICKET_TEXT.buyLimit : TICKET_TEXT.sellLimit}>
            <input
              className={`${INPUT} tabular-nums`}
              inputMode="numeric"
              value={draft.limit}
              onChange={(event) => onDraft({ limit: event.target.value })}
            />
          </Field>
          <Field label={buy ? TICKET_TEXT.buyReason : TICKET_TEXT.sellReason}>
            <textarea
              className={`${INPUT} min-h-20 py-2`}
              maxLength={500}
              value={draft.reason}
              onChange={(event) => onDraft({ reason: event.target.value })}
            />
          </Field>
          {quote && value !== null && contracts !== null && price !== null && (
            <dl className="grid gap-2 min-[360px]:grid-cols-2">
              <Figure label={TICKET_TEXT.value}>{rial(value)}</Figure>
              <Figure label={TICKET_TEXT.fee}>{rial(tradeFee(value, quote.tradeFeeRate))}</Figure>
              {buy ? (
                <>
                  <Figure label={TICKET_TEXT.largestLoss}>
                    {rial(buyCost(contracts, price, quote.contractSize, quote.tradeFeeRate))}
                  </Figure>
                  <Figure
                    label={
                      quote.side === "call" ? TICKET_TEXT.breakEvenCall : TICKET_TEXT.breakEvenPut
                    }
                  >
                    {rial(Math.round(quote.breakEvenAtZero + quote.breakEvenPerRial * price))}
                  </Figure>
                </>
              ) : (
                <Figure label={TICKET_TEXT.leastReceived}>
                  {rial(sellProceeds(contracts, price, quote.contractSize, quote.tradeFeeRate))}
                </Figure>
              )}
            </dl>
          )}
          <p className="text-muted-foreground">
            {TICKET_TEXT.judgingDate} {day(quote?.orderTradingDate ?? account.orderTradingDate)}
          </p>
          <p className="text-muted-foreground">
            {account.sessionCheckOn ? PRACTICE_TEXT.mayNotFill : PRACTICE_TEXT.mayNotFillCloseOnly}
          </p>
          <button type="submit" className={`${BUTTON} w-full`} disabled={placing.isPending}>
            {TICKET_TEXT.submit}
          </button>
        </form>
      )}
      <Notice notice={notice} />
    </section>
  );
}
