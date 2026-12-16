import { createFileRoute, Link, useRouter } from "@tanstack/react-router";
import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { MessageList } from "@/components/app/message-list";
import { MobileScreen } from "@/components/mobile/mobile-screen";
import { MobileComposer } from "@/components/mobile/mobile-composer";
import { AnalysisSettingsBar } from "@/components/app/analysis-settings";
import { ChatErrorCard } from "@/components/mobile/chat-error-card";
import { MobileUserBubble, PendingAnswer } from "@/components/mobile/pending-exchange";
import { BottomSheet, SheetAction } from "@/components/mobile/bottom-sheet";
import { ConfirmSheet } from "@/components/mobile/confirm-sheet";
import { QuestionCatalogSheet } from "@/components/mobile/question-catalog-sheet";
import { EmptyState, stateActionClass } from "@/components/mobile/empty-state";
import { ErrorState } from "@/components/mobile/error-state";
import { DeleteIcon, MoreIcon, SearchIcon, SendIcon } from "@/components/mobile/icons";
import { APP_BAR_ICON_BUTTON } from "@/components/mobile/top-app-bar";
import { Skeleton } from "@/components/ui/skeleton";
import { useChatThread } from "@/lib/chat/use-chat-thread";
import { restoresDraftImmediately } from "@/lib/chat/send-recovery";
import { pickerWatchlistSymbols } from "@/lib/chat/question-catalog";
import { useQuestionCatalog } from "@/lib/chat/use-question-catalog";
import { useComposerSeed } from "@/lib/chat/use-composer-seed";
import {
  useConversations,
  useDeleteConversation,
  useFollowedSymbols,
} from "@/lib/workspace/queries";
import { useOnlineStatus } from "@/hooks/use-online-status";

export const Route = createFileRoute("/m/c/$threadId")({
  head: () => ({ meta: [{ title: "گفتگو — ساپیو" }] }),
  component: MobileConversation,
});

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

function isNotFound(error: unknown): boolean {
  const message = error instanceof Error ? error.message : String(error ?? "");
  return /not found|\(404\)/i.test(message);
}

function MobileConversation() {
  const { threadId } = Route.useParams();
  if (!UUID.test(threadId)) return <ConversationNotFound />;
  return <ConversationScreen key={threadId} threadId={threadId} />;
}

function ConversationScreen({ threadId }: { threadId: string }) {
  const router = useRouter();
  const online = useOnlineStatus();
  const thread = useChatThread(threadId, { reconcileOnFailure: true });
  const conversations = useConversations({ limit: 100, includeId: threadId, freshness: true });
  const title = conversations.data?.find((item) => item.id === threadId)?.title || "گفتگو";
  const mainRef = useRef<HTMLElement>(null);
  const [draft, setDraft] = useState("");
  const [menuOpen, setMenuOpen] = useState(false);
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [showNewPill, setShowNewPill] = useState(false);
  // Feature 183: the askable question catalog, opened from the composer button; a chosen question is sent here.
  const [questionsOpen, setQuestionsOpen] = useState(false);
  const catalog = useQuestionCatalog();
  const followed = useFollowedSymbols();
  const seed = useComposerSeed(setDraft);
  const remove = useDeleteConversation({
    onDeleted: () => void router.navigate({ to: "/m/history", replace: true }),
  });
  const failure = thread.failure;

  // Definite failures put the text straight back; indeterminate follow-ups wait for reconciliation (AC-06b).
  useEffect(() => {
    if (failure && restoresDraftImmediately(failure.recovery)) {
      setDraft((current) => (current.trim() ? current : failure.draft));
    }
  }, [failure]);

  // Scroll: jump to the bottom on open; when an answer arrives, show its start (long answers read top-down),
  // unless the user has scrolled up to read, in which case a «پیام‌های جدید» pill appears instead.
  const seenCount = useRef<number | null>(null);
  const scrolledAway = useRef(false);
  useEffect(() => {
    const main = mainRef.current;
    if (!main) return;
    const onScroll = () => {
      scrolledAway.current = main.scrollHeight - main.scrollTop - main.clientHeight > 240;
      if (!scrolledAway.current) setShowNewPill(false);
    };
    main.addEventListener("scroll", onScroll, { passive: true });
    return () => main.removeEventListener("scroll", onScroll);
  }, []);
  useLayoutEffect(() => {
    const main = mainRef.current;
    if (!main || thread.isLoading) return;
    const count = thread.messages.length;
    if (seenCount.current === null) {
      main.scrollTop = main.scrollHeight;
    } else if (count > seenCount.current) {
      const answers = main.querySelectorAll<HTMLElement>('[data-role="assistant"]');
      if (scrolledAway.current) setShowNewPill(true);
      else answers[answers.length - 1]?.scrollIntoView({ block: "start" });
    }
    seenCount.current = count;
  }, [thread.messages.length, thread.isLoading]);

  // Keep the pending question and status in view.
  useEffect(() => {
    if (thread.pendingMessage || failure) {
      const main = mainRef.current;
      main?.scrollTo({ top: main.scrollHeight });
    }
  }, [thread.pendingMessage, failure]);

  function submit(text: string) {
    setDraft("");
    thread.submit(text);
  }

  if (thread.loadError && isNotFound(thread.loadError)) return <ConversationNotFound />;

  const exchangeText =
    thread.pendingMessage ??
    (failure && failure.recovery.kind !== "answered" ? failure.draft : null);

  return (
    <MobileScreen
      title={title}
      backFallback="/m/history"
      showTabBar={false}
      mainRef={mainRef}
      actions={
        <button
          type="button"
          aria-label="گزینه‌های گفتگو"
          onClick={() => setMenuOpen(true)}
          className={APP_BAR_ICON_BUTTON}
        >
          <MoreIcon weight="bold" className="size-6" aria-hidden="true" />
        </button>
      }
      footer={
        <MobileComposer
          value={draft}
          onChange={setDraft}
          onSubmit={submit}
          pending={thread.isPending}
          online={online}
          onOpenQuestions={() => setQuestionsOpen(true)}
          selection={seed.selection}
          accessory={
            thread.analysisHint?.available ? (
              <AnalysisSettingsBar
                hint={thread.analysisHint}
                choice={thread.analysisChoice}
                onChange={thread.setAnalysisChoice}
                disabled={thread.isPending}
                compact
              />
            ) : undefined
          }
        />
      }
    >
      {thread.isLoading ? (
        <div className="space-y-4 p-4" aria-busy="true" aria-label="در حال بارگذاری گفتگو">
          <Skeleton className="ms-auto h-12 w-3/5 rounded-2xl" />
          <Skeleton className="h-24 w-full rounded-2xl" />
          <Skeleton className="ms-auto h-12 w-2/5 rounded-2xl" />
        </div>
      ) : thread.loadError ? (
        <ErrorState
          message="بارگذاری گفتگو ناموفق بود"
          onRetry={() => void thread.refetchMessages()}
        />
      ) : (
        <MessageList
          threadId={threadId}
          messages={thread.messages}
          loading={false}
          streaming={false}
          density="compact"
          onSuggested={thread.submit}
          onOpenQuestionCatalog={() => setQuestionsOpen(true)}
          onPageChange={thread.changeScannerPage}
          onDisclosurePageChange={thread.changeDisclosurePage}
          showDiagnostics={false}
          followedSymbols={thread.followedSymbols}
          analysis={{
            hint: thread.analysisHint,
            messageId: thread.analysisHintMessageId,
            choice: thread.analysisChoice,
            onChoiceChange: thread.setAnalysisChoice,
          }}
        />
      )}
      {(exchangeText !== null || thread.isPending) && (
        <div className="space-y-5 pb-5">
          {exchangeText !== null && (
            <MobileUserBubble
              text={exchangeText}
              uncertain={failure?.recovery.kind === "reconcile_failed"}
            />
          )}
          {thread.isPending && <PendingAnswer />}
        </div>
      )}
      {failure && (
        <div className="pb-5">
          <ChatErrorCard
            failure={failure}
            recovery={failure.recovery}
            onEditAndResend={() => {
              setDraft(failure.draft);
              thread.clearFailure();
            }}
            onRecheck={thread.recheck}
          />
        </div>
      )}
      {showNewPill && (
        <button
          type="button"
          onClick={() => {
            setShowNewPill(false);
            const answers =
              mainRef.current?.querySelectorAll<HTMLElement>('[data-role="assistant"]');
            answers?.[answers.length - 1]?.scrollIntoView({ block: "start", behavior: "smooth" });
          }}
          className="sticky bottom-3 mx-auto flex min-h-12 items-center gap-2 rounded-full bg-emerald px-5 text-m-title font-bold text-primary-foreground shadow-lg"
        >
          <SendIcon weight="bold" className="size-5 rotate-180" aria-hidden="true" />
          پیام‌های جدید
        </button>
      )}
      <BottomSheet open={menuOpen} onOpenChange={setMenuOpen} title={title}>
        <SheetAction
          tone="danger"
          icon={DeleteIcon}
          onClick={() => {
            setMenuOpen(false);
            setConfirmOpen(true);
          }}
        >
          حذف گفتگو
        </SheetAction>
      </BottomSheet>
      <QuestionCatalogSheet
        open={questionsOpen}
        onOpenChange={setQuestionsOpen}
        catalog={catalog.data}
        failed={catalog.isError}
        onRetry={() => void catalog.refetch()}
        watchlistSymbols={pickerWatchlistSymbols(followed.data?.symbols ?? [])}
        disabled={thread.isPending || !online}
        onAsk={submit}
        onPrefill={seed.prefill}
      />
      <ConfirmSheet
        open={confirmOpen}
        onOpenChange={setConfirmOpen}
        title="حذف گفتگو"
        description="این گفتگو برای همیشه حذف می‌شود."
        confirmLabel="حذف"
        pending={remove.isPending}
        error={remove.isError ? "حذف گفتگو انجام نشد. دوباره تلاش کنید." : null}
        onConfirm={() => remove.mutate(threadId)}
      />
    </MobileScreen>
  );
}

function ConversationNotFound() {
  return (
    <MobileScreen title="گفتگو" backFallback="/m/history" showTabBar={false}>
      <EmptyState
        icon={SearchIcon}
        title="این گفتگو پیدا نشد"
        action={
          <div className="flex gap-2">
            <Link
              to="/m/history"
              className="flex min-h-12 items-center rounded-xl bg-surface px-5 text-m-title font-semibold ring-1 ring-hairline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
            >
              تاریخچه
            </Link>
            <Link to="/m" className={stateActionClass}>
              گفتگوی جدید
            </Link>
          </div>
        }
      />
    </MobileScreen>
  );
}
