import { useCallback, useState } from "react";
import type { ComposerSeed } from "@/lib/chat/question-catalog";

/**
 * Feature 183, phone: puts a catalog question into the controlled composer and tells it which part to select, so
 * typing replaces the example. `selection` goes to `MobileComposer`.
 */
export function useComposerSeed(setDraft: (text: string) => void) {
  const [selection, setSelection] = useState<
    { start: number; end: number; version: number } | undefined
  >(undefined);
  const prefill = useCallback(
    (seed: ComposerSeed) => {
      setDraft(seed.text);
      setSelection((current) => ({
        start: seed.selectionStart,
        end: seed.selectionEnd,
        version: (current?.version ?? 0) + 1,
      }));
    },
    [setDraft],
  );
  return { selection, prefill };
}
