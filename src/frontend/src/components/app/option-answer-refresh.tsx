import { useQuery, useQueryClient } from "@tanstack/react-query";
import { RefreshCw } from "lucide-react";
import { useContext, useEffect, useId, useReducer, type ReactNode } from "react";
import { useAnswerDensity } from "@/components/app/answer-density";
import {
  OptionAnswerMessageContext,
  OptionAnswerRefreshScopeContext,
  type OptionAnswerCapability,
  type OptionAnswerRefreshScope,
} from "@/components/app/option-answer-refresh-context";
import {
  OPTION_REFRESH_BUSY,
  OPTION_REFRESH_DATA_TIME_LABEL,
  OPTION_REFRESH_FREE_HINT,
  OPTION_REFRESH_IDLE,
  OPTION_REFRESH_LABEL,
  OPTION_REFRESH_NOTICE_TEXT,
  OPTION_REFRESH_TIMEOUT_MS,
  optionRefreshAfterAnswer,
  optionRefreshWaitMs,
  type OptionAnswerPayload,
  type OptionAnswerRefreshResult,
  type OptionAnswerRefreshState,
  type OptionRefreshNotice,
} from "@/lib/chat/option-answer-refresh";
import { cn } from "@/lib/utils";

/*
 * Change 168 «option-answer-refresh»: the «به‌روزرسانی» button of an option card. The card says only which message it
 * shows; the server rebuilds the question and answers it from the data stored now, without a charge. The refreshed
 * figures live in the query cache, per message, until the page is reloaded or the person signs out (the cache is
 * cleared on every auth change). The saved message is never changed.
 *
 * This module imports no server function: the call comes through `OptionAnswerRefreshScopeContext`, so a card can be
 * drawn anywhere (read-only views, pictures, browser fixtures) without the chat's server modules.
 */

const optionAnswerRefreshKey = (messageId: string) => ["option-answer-refresh", messageId] as const;

/** What a card needs to draw its refresh. */
export interface OptionAnswerRefreshView {
  busy: boolean;
  /** False while a request runs or the gap after the last answer has not passed. */
  canRefresh: boolean;
  notice: OptionRefreshNotice | null;
  run: () => void;
}

interface BoundaryProps<T> {
  /** The payload saved with the message. */
  saved: T;
  /** The card's own capability; a card is refreshable only while it is available. */
  capability: OptionAnswerCapability;
  /** The card's payload inside an answer of the API, or null when the answer is of another kind. */
  pick: (payload: OptionAnswerPayload) => T | null | undefined;
  /** A value that changes when the card's data is newer. */
  dataTimeOf: (value: T) => string;
  /** Draws the card with the payload to show and, when the card can be refreshed, its refresh. */
  children: (shown: T, refresh: OptionAnswerRefreshView | null) => ReactNode;
}

/**
 * Gives a card the payload to show: the saved one, or the refreshed one once there is one. Without a refresh scope
 * and a message around it (read-only views, tests of the card alone), or while the card's own capability is off, it
 * draws the saved payload and uses no query.
 */
export function OptionAnswerRefreshBoundary<T>(props: BoundaryProps<T>) {
  const scope = useContext(OptionAnswerRefreshScopeContext);
  const messageId = useContext(OptionAnswerMessageContext);
  if (!scope || !messageId || !scope.capabilities[props.capability])
    return <>{props.children(props.saved, null)}</>;
  return <Refreshable {...props} scope={scope} messageId={messageId} />;
}

function Refreshable<T>({
  saved,
  pick,
  dataTimeOf,
  children,
  scope,
  messageId,
}: BoundaryProps<T> & { scope: OptionAnswerRefreshScope; messageId: string }) {
  const queryClient = useQueryClient();
  const key = optionAnswerRefreshKey(messageId);
  // The cache is the store; nothing is fetched for this key.
  const { data } = useQuery<OptionAnswerRefreshState>({
    queryKey: key,
    queryFn: () => OPTION_REFRESH_IDLE,
    enabled: false,
    staleTime: Infinity,
    gcTime: Infinity,
  });
  const state = data ?? OPTION_REFRESH_IDLE;
  const shown = (state.fresh ? pick(state.fresh) : null) ?? saved;

  const { gapSeconds } = scope;
  const wait = optionRefreshWaitMs(state, gapSeconds, Date.now());
  // Draw again when the gap has passed, so the button becomes available without another event.
  const [, drawAgain] = useReducer((count: number) => count + 1, 0);
  useEffect(() => {
    if (wait <= 0) return;
    const timer = setTimeout(drawAgain, wait);
    return () => clearTimeout(timer);
  }, [wait, state.lastAnswerAt]);

  const read = () => queryClient.getQueryData<OptionAnswerRefreshState>(key) ?? OPTION_REFRESH_IDLE;
  const run = () => {
    const current = read();
    // One request at a time, and none before the gap has passed, whatever was drawn when the button was pressed.
    if (current.busy || optionRefreshWaitMs(current, gapSeconds, Date.now()) > 0) return;
    queryClient.setQueryData<OptionAnswerRefreshState>(key, { ...current, busy: true });
    const onScreen = (current.fresh ? pick(current.fresh) : null) ?? saved;
    void answerInTime(() => scope.refresh(messageId)).then((result) =>
      queryClient.setQueryData<OptionAnswerRefreshState>(
        key,
        optionRefreshAfterAnswer(read(), result, onScreen, pick, dataTimeOf, Date.now()),
      ),
    );
  };

  return (
    <>
      {children(shown, {
        busy: state.busy,
        canRefresh: !state.busy && wait <= 0,
        notice: state.notice,
        run,
      })}
    </>
  );
}

/** The answer of the API, or «failed» when it throws or does not arrive in time. A late answer is dropped. */
function answerInTime(
  call: () => Promise<OptionAnswerRefreshResult>,
): Promise<OptionAnswerRefreshResult> {
  const failed: OptionAnswerRefreshResult = { ok: false, code: "failed" };
  let timer: ReturnType<typeof setTimeout> | undefined;
  const late = new Promise<OptionAnswerRefreshResult>((resolve) => {
    timer = setTimeout(() => resolve(failed), OPTION_REFRESH_TIMEOUT_MS);
  });
  return Promise.race([call().catch(() => failed), late]).finally(() => clearTimeout(timer));
}

/** The button, the time of the data on screen and the note that a refresh is free. */
export function OptionAnswerRefreshControl({
  refresh,
  dataTime,
}: {
  refresh: OptionAnswerRefreshView;
  /** The time of the data the card shows, already formatted; null when unknown. */
  dataTime: string | null;
}) {
  const compact = useAnswerDensity() === "compact";
  const hintId = useId();
  return (
    <div
      data-testid="option-answer-refresh"
      className="flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-muted-foreground"
    >
      <button
        type="button"
        onClick={refresh.run}
        disabled={!refresh.canRefresh}
        aria-busy={refresh.busy}
        aria-describedby={hintId}
        className={cn(
          "inline-flex items-center gap-1.5 rounded-full border border-border px-3 text-xs text-foreground transition-colors",
          "hover:bg-foreground/5 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
          "disabled:cursor-not-allowed disabled:text-muted-foreground disabled:hover:bg-transparent",
          // A touch target of 44 px on phones; the desktop chat keeps the height of the card's tabs.
          compact ? "min-h-11" : "min-h-11 md:min-h-8",
        )}
      >
        <RefreshCw className={cn("size-3.5", refresh.busy && "animate-spin")} aria-hidden="true" />
        {refresh.busy ? OPTION_REFRESH_BUSY : OPTION_REFRESH_LABEL}
      </button>
      {dataTime && (
        <span data-testid="option-answer-data-time">
          {OPTION_REFRESH_DATA_TIME_LABEL}: <span className="text-foreground">{dataTime}</span>
        </span>
      )}
      <span id={hintId}>{OPTION_REFRESH_FREE_HINT}</span>
    </div>
  );
}

/**
 * The one status line after a refresh. It is always in the page so screen readers hear its changes; «به‌روز شد» is for
 * them only, because the data time already shows it.
 */
export function OptionAnswerRefreshStatus({ refresh }: { refresh: OptionAnswerRefreshView }) {
  const notice = refresh.busy ? null : refresh.notice;
  return (
    <p
      role="status"
      data-testid="option-answer-refresh-status"
      data-notice={notice ?? undefined}
      className={cn(
        notice === null || notice === "refreshed"
          ? "sr-only"
          : "mt-2 rounded-lg border border-border bg-muted/40 px-3 py-2 text-xs text-foreground",
      )}
    >
      {notice ? OPTION_REFRESH_NOTICE_TEXT[notice] : ""}
    </p>
  );
}
