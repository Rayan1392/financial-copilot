import { createFileRoute, useNavigate } from "@tanstack/react-router";
import { ComposerFinePrint, PromptInput } from "@/components/app/prompt-input";
import { MessageList } from "@/components/app/message-list";
import { NewChatHome } from "@/components/app/new-chat-home";
import { QuestionSymbolPickerDialog } from "@/components/app/question-symbol-picker-dialog";
import { useCallback, useMemo, useState } from "react";
import { composerExamples } from "@/lib/chat/composer-examples";
import { useNewChatIntent } from "@/lib/chat/new-chat-intent";
import { pickerWatchlistSymbols, type ComposerSeed } from "@/lib/chat/question-catalog";
import { useQuestionCatalog } from "@/lib/chat/use-question-catalog";
import { useQuestionSelection } from "@/lib/chat/use-question-selection";
import { useFollowedSymbols } from "@/lib/workspace/queries";
import { ChatErrorNotice } from "@/components/app/chat-error-notice";
import { useStartChat } from "@/lib/chat/use-start-chat";
import { withPendingQuestion } from "@/lib/chat/pending-question";

export const Route = createFileRoute("/_app/chat")({
  component: NewChatPage,
});

interface Seed {
  text: string;
  selection?: { start: number; end: number };
  version: number;
}

function NewChatPage() {
  const navigate = useNavigate();
  const startChat = useStartChat({
    navigateToThread: (threadId) => navigate({ to: "/c/$threadId", params: { threadId } }),
  });
  const { submit, pendingMessage } = startChat;
  // A symbol row in the market column sends its question here: submit it, or seed the composer with it. A fund or
  // contract question of the catalog seeds the composer too, with its example selected.
  const [seed, setSeed] = useState<Seed>({ text: "", version: 0 });
  // Change «capability-questions»: «همهٔ پرسش‌ها» under a help answer opens the catalog here.
  const [catalogRequest, setCatalogRequest] = useState(0);
  useNewChatIntent("/chat", ({ submitQuestion, prefillQuestion, openQuestionCatalog }) => {
    if (openQuestionCatalog) setCatalogRequest((current) => current + 1);
    if (prefillQuestion)
      setSeed((current) => ({ text: prefillQuestion, version: current.version + 1 }));
    if (submitQuestion) submit(submitQuestion);
  });
  const prefill = useCallback((next: ComposerSeed) => {
    setSeed((current) => ({
      text: next.text,
      selection: { start: next.selectionStart, end: next.selectionEnd },
      version: current.version + 1,
    }));
  }, []);
  // Feature 183: the askable question catalog. A symbol question opens the symbol picker, which offers the watchlist
  // symbols first.
  const catalog = useQuestionCatalog();
  const followed = useFollowedSymbols();
  const watchlistSymbols = useMemo(
    () => pickerWatchlistSymbols(followed.data?.symbols ?? []),
    [followed.data],
  );
  // Feature 213: the composer's example rotates through catalog questions filled with the user's own symbols.
  const examples = useMemo(
    () => composerExamples(catalog.data, watchlistSymbols),
    [catalog.data, watchlistSymbols],
  );
  const slotToken = catalog.data?.slotToken ?? "";
  const selection = useQuestionSelection({ slotToken, submit, prefill });

  return (
    <>
      {/* The page scrolls in its own region. While the chat is empty the composer sits inside it, in the middle of
          the column; with the first question it returns to the bottom, as on the thread page. */}
      <div
        className={`min-h-0 flex-1 overflow-y-auto scrollbar-thin ${pendingMessage ? "" : "flex flex-col px-6 pt-6 md:px-8"}`}
      >
        {pendingMessage ? (
          <MessageList
            messages={withPendingQuestion([], pendingMessage)}
            loading={false}
            streaming={startChat.isPending}
            onSuggested={submit}
          />
        ) : (
          <>
            <NewChatHome
              catalog={catalog.data}
              failed={catalog.isError}
              onRetry={() => void catalog.refetch()}
              disabled={startChat.isPending}
              onSelect={selection.select}
              openRequest={catalogRequest}
              composer={
                <PromptInput
                  key={seed.version}
                  variant="inline"
                  initialValue={seed.text}
                  initialSelection={seed.selection}
                  onSubmit={submit}
                  loading={startChat.isPending}
                  showAssistedQuery
                  examples={examples.texts}
                  hint={{ examplesNote: examples.fromWatchlist ? "نمونه از دیده‌بان شما" : null }}
                />
              }
            />
            <ComposerFinePrint className="mt-auto shrink-0 py-4" />
          </>
        )}
      </div>
      <QuestionSymbolPickerDialog
        question={selection.question}
        slotToken={slotToken}
        open={selection.open}
        watchlistSymbols={watchlistSymbols}
        onPick={selection.pick}
        onAsk={selection.ask}
        onClose={selection.close}
        onCloseAutoFocus={selection.restoreFocus}
      />
      <ChatErrorNotice failure={startChat.failure} />
      {pendingMessage && (
        <PromptInput onSubmit={submit} loading={startChat.isPending} showAssistedQuery />
      )}
    </>
  );
}
