import { Link } from "@tanstack/react-router";
import { MoreIcon } from "@/components/mobile/icons";
import type { ChatThread } from "@/lib/chat.functions";
import { conversationKindIcon } from "@/lib/chat/conversation-kind-icons";

/**
 * History row (design §5): the kind icon (Feature 213), title clamped to two lines, time or date, and a 44 px ⋯ for
 * row actions.
 */
export function ConversationRow({
  thread,
  timestamp,
  onActions,
}: {
  thread: ChatThread;
  timestamp: string;
  onActions: (thread: ChatThread) => void;
}) {
  const KindIcon = conversationKindIcon(thread.kind);
  return (
    <li className="flex items-center border-b border-hairline last:border-b-0">
      <Link
        to="/m/c/$threadId"
        params={{ threadId: thread.id }}
        className="flex min-h-16 min-w-0 flex-1 items-center gap-3 px-4 py-2.5 active:bg-surface-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-emerald/40"
      >
        <KindIcon
          data-testid="conversation-kind-icon"
          aria-hidden="true"
          className="size-5 shrink-0 text-muted-foreground"
        />
        <span
          dir="auto"
          className="line-clamp-2 min-w-0 flex-1 text-m-body leading-7 text-foreground"
        >
          {thread.title || "گفتگوی بدون عنوان"}
        </span>
        <span className="shrink-0 text-m-cap tabular-nums font-fanum text-muted-foreground">
          {timestamp}
        </span>
      </Link>
      <button
        type="button"
        onClick={() => onActions(thread)}
        aria-label={`گزینه‌های گفتگوی ${thread.title || "بدون عنوان"}`}
        className="flex size-11 shrink-0 items-center justify-center rounded-xl text-muted-foreground active:bg-surface-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
      >
        <MoreIcon weight="bold" className="size-6" aria-hidden="true" />
      </button>
    </li>
  );
}
