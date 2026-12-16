import { createContext } from "react";
import type { ScannerTable } from "@/lib/chat.functions";
import type { ScreenPage, ScreenPageFailure } from "@/lib/chat/screen-paging";
import type { TechnicalScreenCard } from "@/lib/chat/technical-screen";

/*
 * Feature 210: the call that opens the next ten rows of a filter answer, supplied by the message list of the viewer's
 * own conversation. Null in read-only views, pictures and tests of a card alone: then the card shows no «بعدی».
 */

export type ScreenPageResult =
  | {
      ok: true;
      rankFrom: number;
      screenPage: ScreenPage;
      table?: ScannerTable;
      technicalScreen?: TechnicalScreenCard;
    }
  | { ok: false; failure: ScreenPageFailure };

export type OpenScreenPage = (
  messageId: string,
  idempotencyKey: string,
) => Promise<ScreenPageResult>;

export const ScreenPageContext = createContext<OpenScreenPage | null>(null);
