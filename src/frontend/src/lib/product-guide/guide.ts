import {
  askQuestion,
  type CatalogQuestion,
  type QuestionCatalog,
} from "@/lib/chat/question-catalog";

/**
 * Feature 186: the Sapio guide as `GET /api/ai/v1/guide` returns it. The server owns the content (the hand-written
 * sections and the Feature 183 catalog); this file only reads it.
 */
export const PRODUCT_GUIDE_TITLE = "راهنمای ساپیو";

export interface ProductGuidePlace {
  label: string;
  path: string;
}

export interface ProductGuideSection {
  id: string;
  title: string;
  summary: string;
  places: ProductGuidePlace[];
  steps: string[];
  examples: string[];
  notSupported: string[];
  /** `public` opens without signing in. */
  audience: "public" | "signed-in";
  catalogTopicId: string | null;
}

export interface ProductGuide {
  version: string;
  title: string;
  intro: string;
  sections: ProductGuideSection[];
  catalog: QuestionCatalog;
  notSupported: string[];
}

/** The listed catalog questions that belong under a section; empty for a section without a topic. */
export function sectionQuestions(
  guide: ProductGuide,
  section: ProductGuideSection,
): CatalogQuestion[] {
  if (!section.catalogTopicId) return [];
  return guide.catalog.topics.find((topic) => topic.id === section.catalogTopicId)?.questions ?? [];
}

/** The text put into the composer for a guide question: the question with its example, ready to edit. */
export function guideQuestionText(question: CatalogQuestion, slotToken: string): string {
  return askQuestion(question, slotToken, question.example ?? "");
}

/** The phone has its own pages for a few routes. */
const MOBILE_PATHS: Record<string, string> = {
  "/chat": "/m",
  "/followed-symbols": "/m/watchlist",
  "/messages": "/m/account/messages",
  "/alerts": "/m/account/alerts",
  "/profile": "/m/account/profile",
  "/option-practice": "/m/option-practice",
  "/support": "/support?source=mobile",
};

export function placePath(path: string, mobile: boolean): string {
  return mobile ? (MOBILE_PATHS[path] ?? path) : path;
}
