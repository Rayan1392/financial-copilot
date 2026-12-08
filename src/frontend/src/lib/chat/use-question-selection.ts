import { useCallback, useRef, useState } from "react";
import {
  askQuestion,
  questionAction,
  type CatalogQuestion,
  type ComposerSeed,
} from "@/lib/chat/question-catalog";

/**
 * What selecting a catalog question does on the desktop page (Feature 183): a question without a slot is sent; a
 * symbol question opens the symbol picker, and the picked symbol sends it; a fund or contract question fills the
 * composer. Closing the picker sends nothing. `question` stays set after closing so the picker keeps its content
 * while it animates out.
 */
export function useQuestionSelection({
  slotToken,
  submit,
  prefill,
}: {
  slotToken: string;
  submit: (text: string) => void;
  prefill: (seed: ComposerSeed) => void;
}) {
  const [picker, setPicker] = useState<{ question: CatalogQuestion | null; open: boolean }>({
    question: null,
    open: false,
  });
  // The row that opened the picker. The dialog has no trigger element of its own, so it would drop focus on the
  // page body when it closes.
  const opener = useRef<HTMLElement | null>(null);
  const select = useCallback(
    (question: CatalogQuestion) => {
      const action = questionAction(question, slotToken);
      if (action.kind === "send") submit(action.text);
      else if (action.kind === "prefill") prefill(action.seed);
      else {
        opener.current =
          document.activeElement instanceof HTMLElement ? document.activeElement : null;
        setPicker({ question, open: true });
      }
    },
    [slotToken, submit, prefill],
  );
  const close = useCallback(() => setPicker((current) => ({ ...current, open: false })), []);
  const pick = useCallback(
    (symbol: string) => {
      if (!picker.open || !picker.question) return;
      close();
      submit(askQuestion(picker.question, slotToken, symbol));
    },
    [picker, close, submit, slotToken],
  );
  /** Change 188 hedge-input-form: the hedge form sends a whole question it built. */
  const ask = useCallback(
    (text: string) => {
      if (!picker.open) return;
      close();
      submit(text);
    },
    [picker.open, close, submit],
  );
  /** Give to the host's `onCloseAutoFocus`: returns focus to the row that opened the picker. */
  const restoreFocus = useCallback((event: Event) => {
    if (!opener.current?.isConnected) return;
    event.preventDefault();
    opener.current.focus();
  }, []);
  return { question: picker.question, open: picker.open, select, pick, ask, close, restoreFocus };
}
