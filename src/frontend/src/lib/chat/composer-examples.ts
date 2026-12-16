import { askQuestion, type QuestionCatalog } from "@/lib/chat/question-catalog";

/** The composer's hint before the catalog arrives, and when it has no symbol question. */
export const DEFAULT_COMPOSER_EXAMPLE = "روند فروش ماهانه شاراک را نشان بده";

/** At most this many examples rotate in the composer. */
export const COMPOSER_EXAMPLE_LIMIT = 8;

export interface ComposerExamples {
  /** Example questions, without the «مثلاً:» lead. */
  texts: string[];
  /** The symbols come from the user's watchlist, so the hint can say so. */
  fromWatchlist: boolean;
}

/**
 * Feature 213: examples for the composer's placeholder. Each symbol question of the catalog is filled with one of
 * the user's watchlist symbols in turn («روند فروش ماهانه شگل»), or with its own example when the watchlist is
 * empty. Questions without a symbol slot are not used: their text does not show how to name a symbol.
 */
export function composerExamples(
  catalog: QuestionCatalog | undefined,
  watchlistSymbols: readonly string[],
): ComposerExamples {
  const questions = (catalog?.topics ?? [])
    .flatMap((topic) => topic.questions)
    .filter((question) => question.slot === "symbol" && question.example);
  if (!catalog || questions.length === 0)
    return { texts: [DEFAULT_COMPOSER_EXAMPLE], fromWatchlist: false };

  const fromWatchlist = watchlistSymbols.length > 0;
  const texts = questions
    .slice(0, COMPOSER_EXAMPLE_LIMIT)
    .map((question, index) =>
      askQuestion(
        question,
        catalog.slotToken,
        fromWatchlist
          ? watchlistSymbols[index % watchlistSymbols.length]
          : (question.example ?? ""),
      ),
    );
  return { texts: texts.filter((text, index) => texts.indexOf(text) === index), fromWatchlist };
}
