import { createContext } from "react";
import type { OptionAnswerRefreshResult } from "@/lib/chat/option-answer-refresh";

/*
 * Change 168 «option-answer-refresh»: what an option card needs to be refreshed, given to it from outside. The card
 * never imports a server function: the message list supplies the call (`OptionAnswerRefreshScopeProvider`) and the
 * message the card belongs to. Without either, as in read-only views and in tests of a card alone, there is no
 * «به‌روزرسانی».
 */

/** The option capabilities a card can belong to; a card is refreshable only while its own is available. */
export type OptionAnswerCapability =
  | "optionComparison"
  | "optionContractAnalysis"
  | "optionVolatility"
  | "optionScreen"
  | "optionScenario";

export interface OptionAnswerRefreshScope {
  /** Asks the server for the option answer of one message with the data stored now. It never rejects. */
  refresh: (messageId: string) => Promise<OptionAnswerRefreshResult>;
  /** Seconds a card waits after an answer before it offers the next refresh. */
  gapSeconds: number;
  capabilities: Readonly<Record<OptionAnswerCapability, boolean>>;
}

/** Null while the refresh is off, unknown, or the conversation is not the viewer's own. */
export const OptionAnswerRefreshScopeContext = createContext<OptionAnswerRefreshScope | null>(null);

/** The id of the saved message an option card belongs to. */
export const OptionAnswerMessageContext = createContext<string | null>(null);
