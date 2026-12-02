import { useEffect, useRef, useState } from "react";
import type { PracticePosition } from "@/lib/option-practice.functions";
import { sameSymbol } from "@/lib/option-practice/chain";
import { newDraft, type TicketDraft } from "@/lib/option-practice/order";

/**
 * Change 174 broker-style-terminal (D2): the one order ticket of the page. The chain's buttons and the lower panel's
 * «بستن موقعیت» open the same ticket, so the terminal owns it; a chain on its own keeps one itself.
 */
export interface TicketController {
  draft: TicketDraft | null;
  isOpen: boolean;
  /** The side the ticket's contract is on, kept visible when the chain shows one side. */
  side: "call" | "put" | null;
  /** Why a sale from the chain was refused, said once in the chain. */
  sellRefused: string | null;
  /**
   * The same contract and action keep the draft written so far (requirement 18); another one starts a new one: one
   * contract to buy, or everything that can be sold (requirement 23). A price chosen from the book becomes the limit.
   */
  open(symbol: string, action: "buy" | "sell", side: "call" | "put" | null, limit?: number): void;
  /** A draft with a written reason outlives the closing until another contract is chosen. */
  close(): void;
  change(draft: TicketDraft, change: Partial<TicketDraft>): void;
  refuseSell(text: string | null): void;
}

export function useTicketController(positions: readonly PracticePosition[]): TicketController {
  const [draft, setDraft] = useState<TicketDraft | null>(null);
  const [side, setSide] = useState<"call" | "put" | null>(null);
  const [isOpen, setOpen] = useState(false);
  const [sellRefused, setSellRefused] = useState<string | null>(null);
  const opener = useRef<HTMLElement | null>(null);
  useEffect(() => {
    // Focus goes back to what opened the ticket (D6).
    if (isOpen) return;
    opener.current?.focus();
    opener.current = null;
  }, [isOpen]);

  return {
    draft,
    isOpen,
    side,
    sellRefused,
    open(symbol, action, contractSide, limit) {
      if (document.activeElement instanceof HTMLElement) opener.current = document.activeElement;
      const sellable =
        positions.find((position) => sameSymbol(position.contractSymbol, symbol))
          ?.sellableQuantity ?? 0;
      setDraft((current) =>
        current && sameSymbol(current.symbol, symbol) && current.action === action
          ? limit === undefined
            ? current
            : { ...current, limit: String(limit) }
          : newDraft(symbol, action, sellable, limit),
      );
      setSide(contractSide);
      setOpen(true);
      setSellRefused(null);
    },
    close() {
      setOpen(false);
      setDraft((current) => (current && current.reason.trim() ? current : null));
    },
    change(written, change) {
      setDraft((current) =>
        current && sameSymbol(current.symbol, written.symbol) && current.action === written.action
          ? { ...current, ...change }
          : current,
      );
    },
    refuseSell: setSellRefused,
  };
}
