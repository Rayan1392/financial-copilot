import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useEffect, useReducer, useRef, useState } from "react";
import {
  getStoredAuthenticatedUser,
  subscribeToAuthChanges,
} from "@/integrations/financial-copilot/auth";
import type { PracticeResult } from "@/lib/option-practice.functions";
import { MARKET_REFRESH_MS, isMarketRefreshTime } from "@/lib/option-practice/market-hours";
import { failureText } from "@/lib/option-practice/wording";
import type { PracticeNotice } from "./practice-ui";

export const PRACTICE_QUERY_KEY = ["option-practice"] as const;

/**
 * Change 174 broker-style-terminal: shared market data of the page. It belongs to no account, so writes never
 * invalidate it; it lives under its own root and is cleared with the rest on an auth change.
 */
export const PRACTICE_MARKET_KEY = ["option-practice-market"] as const;
export const practiceUnderlyingsKey = () => [...PRACTICE_MARKET_KEY, "underlyings"] as const;
export const practiceChainKey = (underlying: string, expiry: string | null) =>
  [...PRACTICE_MARKET_KEY, "chain", underlying, expiry] as const;
/** The quote of an open ticket: under the account's root, so an order placed loads it again. */
export const practiceTicketQuoteKey = (contract: string) =>
  [...PRACTICE_QUERY_KEY, "ticket-quote", contract] as const;

/**
 * A refusal with its stable code, thrown by a query so that a failed refresh keeps the last data (requirement 12) while
 * the error says why.
 */
export class PracticeRefusal extends Error {
  constructor(readonly code: string) {
    super(code);
    this.name = "PracticeRefusal";
  }
}

/** The text of a failed read: the refusal's own text, else the given one. */
export const refusalText = (error: unknown, otherwise: string) =>
  error instanceof PracticeRefusal ? failureText(error.code) : otherwise;

/**
 * Requirement 12: read again every minute, only while the tab is visible and the market is open (`market-hours.ts`).
 * Within the 60 requests a minute of the API: the chain and an open ticket make two a minute.
 */
export function useMarketRefresh(refetch: () => unknown, enabled = true) {
  const latest = useRef(refetch);
  useEffect(() => {
    latest.current = refetch;
  });
  useEffect(() => {
    if (!enabled) return;
    const timer = setInterval(() => {
      if (document.visibilityState === "visible" && isMarketRefreshTime(new Date()))
        void latest.current();
    }, MARKET_REFRESH_MS);
    return () => clearInterval(timer);
  }, [enabled]);
}

/**
 * The key of the signed-in person's practice. Every token refresh clears the whole query cache (`AuthSync`), and a
 * query cleared while it loads never answers, so each auth change must render the page again.
 */
export function usePracticeKey() {
  const [, renderAgain] = useReducer((count: number) => count + 1, 0);
  const [owner, setOwner] = useState<string | null>(null);
  useEffect(() => {
    const read = () => {
      const user = getStoredAuthenticatedUser();
      setOwner(user ? `${user.tenantId}:${user.userId}` : null);
      renderAgain();
    };
    read();
    return subscribeToAuthChanges(read);
  }, []);
  return [...PRACTICE_QUERY_KEY, owner] as const;
}

/**
 * A write and what it says afterwards. Every answer, a refusal included, loads the account again: the page may have
 * been older than what the server decided on.
 */
export function usePracticeWrite<TInput, TValue>(
  write: (input: TInput) => Promise<PracticeResult<TValue>>,
  done: (value: TValue) => string | null,
) {
  const queryClient = useQueryClient();
  const [notice, setNotice] = useState<PracticeNotice | null>(null);
  const mutation = useMutation({
    mutationFn: write,
    onSuccess: (result) => {
      const text = result.ok ? done(result.value) : failureText(result.code);
      setNotice(text === null ? null : { text, failed: !result.ok });
      void queryClient.invalidateQueries({ queryKey: PRACTICE_QUERY_KEY });
    },
    onError: () => setNotice({ text: failureText("unknown"), failed: true }),
  });
  return { mutation, notice, setNotice };
}

/** One key per order as written: sending it again after a lost answer returns the same order. */
export function useOrderKey() {
  const key = useRef<{ content: string; value: string } | null>(null);
  return {
    of(content: string): string {
      if (key.current?.content !== content)
        key.current = { content, value: crypto.randomUUID().replaceAll("-", "") };
      return key.current.value;
    },
    done() {
      key.current = null;
    },
  };
}
