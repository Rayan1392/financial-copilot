import { isRightsIssueSymbol } from "@/lib/market/instrument-kind";

/**
 * Feature 183: the askable question catalog as the API returns it (`GET /api/ai/v1/questions/catalog`). The server
 * is the only owner of the questions and their wording; this file only reads, fills and describes them.
 */
export type QuestionSlot = "none" | "symbol" | "fund" | "contract" | "hedge";

export interface CatalogQuestion {
  id: string;
  /** The short text of the row; holds the slot token when the question has a slot. */
  display: string;
  /** The exact text sent to the assistant; holds the slot token when the question has a slot. */
  question: string;
  slot: QuestionSlot;
  example: string | null;
  detail: string | null;
  /** The question works for the one symbol it names; shown as «نمونه». */
  isFixedExample: boolean;
  isNew: boolean;
}

export interface CatalogTopic {
  id: string;
  title: string;
  isNew: boolean;
  /**
   * Set while the topic's answers are still partial (shown as «آزمایشی»): why its answers may be incomplete.
   * Null for a finished topic.
   */
  experimentalNote: string | null;
  questions: CatalogQuestion[];
}

export interface QuestionCatalog {
  questionCount: number;
  topicCount: number;
  newQuestionCount: number;
  /** Marks the slot inside `display` and `question`. */
  slotToken: string;
  topics: CatalogTopic[];
}

/**
 * The headline of the new-chat pages (Feature 213, OQ-576): an invitation that names what can be asked about, rather
 * than a question about Sapio itself. The catalog opens from «همهٔ پرسش‌ها» under it.
 */
export const QUESTION_HEADLINE = "دربارهٔ هر سهم، صندوق یا کل بازار بپرس";
/** The control under the headline that opens the catalog. */
export const ALL_QUESTIONS_LABEL = "همهٔ پرسش‌ها";
export const QUESTION_CATALOG_TITLE = "پرسش‌هایی که الان پاسخ می‌دهم";

/** The word shown in a row's slot. */
export const QUESTION_SLOT_LABELS: Record<Exclude<QuestionSlot, "none">, string> = {
  symbol: "نماد",
  fund: "صندوق",
  contract: "قرارداد",
  hedge: "نماد",
};

const PERSIAN_DIGITS = "۰۱۲۳۴۵۶۷۸۹";

function persianCount(value: number): string {
  return String(value).replace(/\d/g, (digit) => PERSIAN_DIGITS[Number(digit)]);
}

/** «۱۸ پرسش در ۵ موضوع», and «۴ پرسش تازه در ۱۴ روز اخیر» while something is new (Feature 213, OQ-577). */
export function catalogSummary(catalog: QuestionCatalog): { size: string; fresh: string | null } {
  return {
    size: `${persianCount(catalog.questionCount)} پرسش در ${persianCount(catalog.topicCount)} موضوع`,
    fresh:
      catalog.newQuestionCount > 0
        ? `${persianCount(catalog.newQuestionCount)} پرسش تازه در ۱۴ روز اخیر`
        : null,
  };
}

/** The question for a slot value; a question without a slot is returned as it is. */
export function askQuestion(question: CatalogQuestion, slotToken: string, value: string): string {
  return question.question.replace(slotToken, value.trim());
}

/** The row text around its slot, or the whole text when the question has no slot. */
export function questionDisplayParts(
  question: CatalogQuestion,
  slotToken: string,
): { before: string; slotLabel: string | null; after: string } {
  const at = question.slot === "none" ? -1 : question.display.indexOf(slotToken);
  if (question.slot === "none" || at < 0)
    return { before: question.display, slotLabel: null, after: "" };
  return {
    before: question.display.slice(0, at),
    slotLabel: QUESTION_SLOT_LABELS[question.slot],
    after: question.display.slice(at + slotToken.length),
  };
}

/** The row text as plain text, with the slot word in place of the slot: «گیج‌های ارزش‌گذاری نماد». */
export function questionTitle(question: CatalogQuestion, slotToken: string): string {
  const parts = questionDisplayParts(question, slotToken);
  return `${parts.before}${parts.slotLabel ?? ""}${parts.after}`;
}

/** A composer text with the part the user is expected to replace. */
export interface ComposerSeed {
  text: string;
  selectionStart: number;
  selectionEnd: number;
}

/**
 * What selecting a row does, the same on web and phone (OQ-352):
 * - no slot: the question is sent;
 * - symbol slot: the symbol picker opens;
 * - hedge slot (change 188 hedge-input-form): the same host opens the hedge form instead of the picker;
 * - fund or contract slot: the composer is filled with the question and its example, the example selected, so
 *   typing replaces it. Nothing is sent.
 */
export type QuestionAction =
  | { kind: "send"; text: string }
  | { kind: "pick-symbol" }
  | { kind: "prefill"; seed: ComposerSeed };

export function questionAction(question: CatalogQuestion, slotToken: string): QuestionAction {
  if (question.slot === "none") return { kind: "send", text: question.question };
  if (question.slot === "symbol" || question.slot === "hedge") return { kind: "pick-symbol" };
  const example = question.example ?? "";
  const start = Math.max(question.question.indexOf(slotToken), 0);
  return {
    kind: "prefill",
    seed: {
      text: askQuestion(question, slotToken, example),
      selectionStart: start,
      selectionEnd: start + example.length,
    },
  };
}

/** Visual family of a topic; each tone maps to theme-aware design tokens. */
export type QuestionTopicTone = "emerald" | "gold" | "valuation" | "neutral";

const TOPIC_TONES: Record<string, QuestionTopicTone> = {
  funds: "emerald",
  shareholders: "gold",
  valuation: "valuation",
  statements: "gold",
  "production-sales": "emerald",
  options: "valuation",
  hedge: "gold",
  technical: "valuation",
};

/** A topic the frontend does not know yet (added on the server later) gets the neutral tone. */
export function questionTopicTone(topicId: string): QuestionTopicTone {
  return TOPIC_TONES[topicId] ?? "neutral";
}

/** How many watchlist symbols the symbol picker offers before the user types. */
export const PICKER_WATCHLIST_LIMIT = 8;

/**
 * The watchlist symbols the symbol picker offers: newest followed first, each once. Rights issues (شگلح) are left
 * out because they have no statements or monthly sales of their own.
 */
export function pickerWatchlistSymbols(
  followed: readonly { symbol: string; followedAtUtc?: string }[],
): string[] {
  return [...followed]
    .filter((item) => item.symbol.trim().length > 0 && !isRightsIssueSymbol(item.symbol))
    .sort((a, b) => (b.followedAtUtc ?? "").localeCompare(a.followedAtUtc ?? ""))
    .map((item) => item.symbol.trim())
    .filter((symbol, index, all) => all.indexOf(symbol) === index)
    .slice(0, PICKER_WATCHLIST_LIMIT);
}
