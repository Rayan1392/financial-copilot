import { useContext, useRef, useState } from "react";
import { QueryClientContext } from "@tanstack/react-query";
import { OptionAnswerMessageContext } from "@/components/app/option-answer-refresh-context";
import { ScreenPageContext, type ScreenPageResult } from "@/components/app/screen-page-context";
import type { ScreenPage, ScreenPageFailure } from "@/lib/chat/screen-paging";

/*
 * Feature 210: the paging state of one filter answer card. Each call of `openNext` opens the next ten saved rows of the
 * same answer; a failed or refused page appends nothing, and a retry after a failure reuses its key so the server
 * charges that page once.
 */

export interface ScreenPaging<Row> {
  /** Rows opened after the answer's own rows, in order. */
  appended: Row[];
  page?: ScreenPage;
  pending: boolean;
  failure?: ScreenPageFailure;
  /** Null when this view cannot open pages (read-only, pictures, a card alone). */
  openNext: (() => void) | null;
}

export function useScreenPaging<Row>(
  initial: ScreenPage | undefined,
  rowsOf: (result: Extract<ScreenPageResult, { ok: true }>) => Row[],
): ScreenPaging<Row> {
  const open = useContext(ScreenPageContext);
  const messageId = useContext(OptionAnswerMessageContext);
  // Optional: pictures and tests of a card alone have no query client and no «بعدی».
  const queryClient = useContext(QueryClientContext);
  const [appended, setAppended] = useState<Row[]>([]);
  const [page, setPage] = useState<ScreenPage | undefined>(initial);
  const [pending, setPending] = useState(false);
  const [failure, setFailure] = useState<ScreenPageFailure>();
  // One key per page: a retry after a failure reuses it, so the server charges that page once.
  const pendingKey = useRef<string | null>(null);

  const canOpen = Boolean(open && messageId && page?.hasMore && !page.expired);
  const openNext = canOpen
    ? () => {
        if (pending || !open || !messageId) return;
        pendingKey.current ??= crypto.randomUUID();
        setPending(true);
        setFailure(undefined);
        void open(messageId, pendingKey.current)
          .then((result) => {
            if (result.ok) {
              pendingKey.current = null;
              setAppended((rows) => [...rows, ...rowsOf(result)]);
              setPage(result.screenPage);
              void queryClient?.invalidateQueries({ queryKey: ["usage"] });
              void queryClient?.invalidateQueries({ queryKey: ["subscription"] });
              return;
            }
            if (result.failure !== "failed") pendingKey.current = null;
            if (result.failure === "expired" && page) setPage({ ...page, expired: true });
            if (result.failure === "no_more" && page) setPage({ ...page, hasMore: false });
            setFailure(result.failure);
          })
          .catch(() => setFailure("failed"))
          .finally(() => setPending(false));
      }
    : null;

  return { appended, page, pending, failure, openNext };
}
