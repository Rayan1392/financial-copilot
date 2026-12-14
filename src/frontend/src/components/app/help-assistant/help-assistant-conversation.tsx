import { Link, useRouter } from "@tanstack/react-router";
import {
  ArrowCircleUp,
  ArrowCounterClockwise,
  ChatCircleText,
  ThumbsDown,
  ThumbsUp,
} from "@phosphor-icons/react";
import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState, type FormEvent, type KeyboardEvent } from "react";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import {
  helpAssistantApi,
  type HelpChannel,
  type HelpStatus,
} from "@/integrations/financial-copilot/help-assistant";
import { formatNumber } from "@/lib/format/persian";
import {
  HELP_LIMIT_TEXT,
  HELP_MAX_QUESTION,
  historyToSend,
  readStoredConversation,
  storeConversation,
  type HelpMessage,
} from "@/lib/help-assistant/conversation";
import { HELP_STATUS_KEY } from "@/lib/help-assistant/use-help-assistant";
import { cn } from "@/lib/utils";

const LINK_CLASS =
  "rounded-full border border-emerald/30 bg-emerald-soft px-3 py-1.5 text-xs font-semibold text-emerald focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40";

/** The helper may link one page outside Sapio (TahlilApp's plans); it opens in a new tab, not through the router. */
function isExternalLink(path: string): boolean {
  return path.startsWith("https://");
}

interface HelpAssistantConversationProps {
  channel: HelpChannel;
  scope: string;
  remainingToday: number;
  /** Sample questions from the server; it answers them with fixed texts, so a tap answers at once. */
  starters?: readonly string[];
  /** Called before the helper sends the user to another page (a sheet closes itself). */
  onNavigate?: () => void;
  /** Embedded in a page: a shorter message area. */
  embedded?: boolean;
}

const newId = () =>
  typeof crypto !== "undefined" && "randomUUID" in crypto
    ? crypto.randomUUID()
    : `${Date.now()}-${Math.random()}`;

/**
 * Feature 194: the helper conversation (starter questions, answers with page chips, 👍/👎, «پرسیدن در چت اصلی»).
 * History lives in this tab's sessionStorage only; answers are plain text, never HTML.
 */
export function HelpAssistantConversation({
  channel,
  scope,
  remainingToday,
  starters = [],
  onNavigate,
  embedded,
}: HelpAssistantConversationProps) {
  const router = useRouter();
  const queryClient = useQueryClient();
  const [messages, setMessages] = useState<HelpMessage[]>(() => readStoredConversation(scope));
  const [draft, setDraft] = useState("");
  const [pending, setPending] = useState(false);
  const [remaining, setRemaining] = useState(remainingToday);
  const abort = useRef<AbortController | null>(null);
  const end = useRef<HTMLDivElement | null>(null);

  useEffect(() => setRemaining(remainingToday), [remainingToday]);
  useEffect(() => storeConversation(scope, messages), [scope, messages]);
  useEffect(() => {
    end.current?.scrollIntoView?.({ block: "end" });
  }, [messages.length, pending]);
  useEffect(() => () => abort.current?.abort(), []);

  async function ask(raw: string) {
    const question = raw.trim();
    if (!question || pending) return;
    const history = historyToSend(messages);
    setMessages((current) => [...current, { id: newId(), role: "user", text: question }]);
    setDraft("");
    setPending(true);
    abort.current = new AbortController();
    try {
      const answer = await helpAssistantApi.ask(question, history, channel, abort.current.signal);
      setRemaining(answer.remainingToday);
      queryClient.setQueryData<HelpStatus>([HELP_STATUS_KEY, scope], (status) =>
        status ? { ...status, remainingToday: answer.remainingToday } : status,
      );
      setMessages((current) => [
        ...current,
        {
          id: newId(),
          role: "assistant",
          text: answer.answer,
          links: answer.links,
          disposition: answer.disposition,
          interactionId: answer.interactionId,
          question,
          feedback: null,
          local: answer.disposition === null,
        },
      ]);
    } catch (error) {
      if (error instanceof DOMException && error.name === "AbortError") return;
      const text =
        error instanceof FinancialCopilotApiError
          ? error.status === 429
            ? HELP_LIMIT_TEXT.rate
            : error.status === 404
              ? HELP_LIMIT_TEXT.off
              : error.status === 400
                ? error.message
                : HELP_LIMIT_TEXT.failed
          : HELP_LIMIT_TEXT.failed;
      setMessages((current) => [
        ...current,
        {
          id: newId(),
          role: "assistant",
          text,
          links: [{ label: "راهنمای ساپیو", path: "/guide" }],
          disposition: null,
          interactionId: null,
          question,
          feedback: null,
          local: true,
        },
      ]);
    } finally {
      setPending(false);
    }
  }

  function rate(id: string, helpful: boolean) {
    setMessages((current) =>
      current.map((message) =>
        message.id === id && message.role === "assistant"
          ? { ...message, feedback: helpful ? "up" : "down" }
          : message,
      ),
    );
    const message = messages.find((item) => item.id === id);
    if (message?.role === "assistant" && message.interactionId)
      void helpAssistantApi.feedback(message.interactionId, helpful).catch(() => undefined);
  }

  function askMainChat(question: string) {
    onNavigate?.();
    void router.navigate({
      to: channel === "mobile" ? "/m" : "/chat",
      state: { prefillQuestion: question },
    });
  }

  function submit(event: FormEvent) {
    event.preventDefault();
    void ask(draft);
  }

  function onKeyDown(event: KeyboardEvent<HTMLTextAreaElement>) {
    if (event.key === "Enter" && !event.shiftKey && !event.nativeEvent.isComposing) {
      event.preventDefault();
      void ask(draft);
    }
  }

  const empty = messages.length === 0;

  return (
    <div className={cn("flex min-h-0 flex-col", embedded ? "max-h-[32rem]" : "h-full")}>
      <div
        className="min-h-0 flex-1 space-y-3 overflow-y-auto px-4 py-3"
        aria-live="polite"
        aria-busy={pending}
      >
        {empty && (
          <div className="space-y-2">
            <p className="text-sm leading-7 text-muted-foreground">
              {starters.length > 0
                ? "هر پرسشی دربارهٔ کار با ساپیو دارید بپرسید؛ مثلاً:"
                : "هر پرسشی دربارهٔ کار با ساپیو دارید بپرسید."}
            </p>
            {starters.map((starter) => (
              <button
                key={starter}
                type="button"
                onClick={() => void ask(starter)}
                className="flex w-full items-center gap-2 rounded-2xl border border-hairline bg-surface px-3 py-2.5 text-start text-sm leading-6 transition-colors hover:bg-surface-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
              >
                <ChatCircleText
                  weight="duotone"
                  className="size-5 shrink-0 text-emerald"
                  aria-hidden="true"
                />
                {starter}
              </button>
            ))}
          </div>
        )}

        {messages.map((message) =>
          message.role === "user" ? (
            <div key={message.id} className="flex justify-start">
              <p className="max-w-[85%] rounded-2xl rounded-ss-md bg-emerald-soft px-3 py-2 text-sm leading-7 whitespace-pre-wrap text-foreground">
                {message.text}
              </p>
            </div>
          ) : (
            <div key={message.id} className="space-y-2">
              <p className="rounded-2xl rounded-se-md border border-hairline bg-surface px-3 py-2 text-sm leading-7 whitespace-pre-wrap text-foreground">
                {message.text}
              </p>
              {(message.links.length > 0 || message.disposition === "AskMainChat") && (
                <div className="flex flex-wrap gap-2">
                  {message.links.map((link) =>
                    isExternalLink(link.path) ? (
                      <a
                        key={link.path}
                        href={link.path}
                        target="_blank"
                        rel="noopener noreferrer"
                        className={LINK_CLASS}
                      >
                        {link.label}
                      </a>
                    ) : (
                      <Link
                        key={link.path}
                        to={link.path}
                        onClick={() => onNavigate?.()}
                        className={LINK_CLASS}
                      >
                        {link.label}
                      </Link>
                    ),
                  )}
                  {message.disposition === "AskMainChat" && (
                    <button
                      type="button"
                      onClick={() => askMainChat(message.question)}
                      className="rounded-full bg-emerald px-3 py-1.5 text-xs font-semibold text-white focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
                    >
                      پرسیدن در چت اصلی
                    </button>
                  )}
                </div>
              )}
              {message.interactionId && !message.local && (
                <div className="flex items-center gap-1 text-muted-foreground">
                  <span className="text-xs">مفید بود؟</span>
                  <FeedbackButton
                    label="مفید بود"
                    active={message.feedback === "up"}
                    disabled={message.feedback !== null}
                    onClick={() => rate(message.id, true)}
                  >
                    <ThumbsUp
                      weight={message.feedback === "up" ? "fill" : "regular"}
                      className="size-4"
                    />
                  </FeedbackButton>
                  <FeedbackButton
                    label="مفید نبود"
                    active={message.feedback === "down"}
                    disabled={message.feedback !== null}
                    onClick={() => rate(message.id, false)}
                  >
                    <ThumbsDown
                      weight={message.feedback === "down" ? "fill" : "regular"}
                      className="size-4"
                    />
                  </FeedbackButton>
                </div>
              )}
            </div>
          ),
        )}

        {pending && (
          <p className="animate-pulse text-sm text-muted-foreground" role="status">
            در حال نوشتن پاسخ…
          </p>
        )}
        <div ref={end} />
      </div>

      <form onSubmit={submit} className="border-t border-hairline px-3 pt-2 pb-3">
        <div className="mb-1.5 flex min-h-6 items-center justify-between gap-2 text-xs text-muted-foreground">
          <span>
            {remaining <= 5
              ? `امروز ${formatNumber(remaining)} پرسش رایگان دیگر دارید.`
              : "رایگان؛ پاسخ را هوش مصنوعی از روی راهنمای ساپیو می‌نویسد."}
          </span>
          {!empty && (
            <button
              type="button"
              onClick={() => {
                abort.current?.abort();
                setMessages([]);
              }}
              className="flex items-center gap-1 rounded-lg px-1.5 py-1 hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
            >
              <ArrowCounterClockwise className="size-3.5" aria-hidden="true" />
              گفتگوی تازه
            </button>
          )}
        </div>
        <div className="flex items-end gap-2 rounded-2xl border border-hairline bg-surface px-3 py-2 focus-within:ring-2 focus-within:ring-emerald/30">
          <label htmlFor={`help-question-${channel}`} className="sr-only">
            پرسش از دستیار راهنما
          </label>
          <textarea
            id={`help-question-${channel}`}
            rows={1}
            value={draft}
            maxLength={HELP_MAX_QUESTION}
            onChange={(event) => setDraft(event.target.value)}
            onKeyDown={onKeyDown}
            placeholder="پرسش خود را بنویسید…"
            className="max-h-32 min-h-7 flex-1 resize-none bg-transparent text-sm leading-7 outline-none placeholder:text-muted-foreground"
          />
          <button
            type="submit"
            disabled={pending || !draft.trim()}
            aria-label="ارسال پرسش"
            className="flex size-9 shrink-0 items-center justify-center rounded-full text-emerald transition-opacity disabled:opacity-40 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
          >
            <ArrowCircleUp weight="fill" className="size-8" aria-hidden="true" />
          </button>
        </div>
      </form>
    </div>
  );
}

function FeedbackButton({
  label,
  active,
  disabled,
  onClick,
  children,
}: {
  label: string;
  active: boolean;
  disabled: boolean;
  onClick: () => void;
  children: React.ReactNode;
}) {
  return (
    <button
      type="button"
      aria-label={label}
      aria-pressed={active}
      disabled={disabled}
      onClick={onClick}
      className={cn(
        "flex size-8 items-center justify-center rounded-lg transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40",
        active ? "text-emerald" : "hover:text-foreground disabled:opacity-50",
      )}
    >
      {children}
    </button>
  );
}
