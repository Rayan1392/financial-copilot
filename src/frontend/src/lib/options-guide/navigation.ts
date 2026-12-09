/*
 * Feature 173 options learning guide: its address, the anchors other parts of the app link to, and where «بازگشت به
 * ساپیو» goes. The backend's OptionGuideLine pins the same anchor list; a change here needs the same change there.
 */

export type OptionsGuideSource = "desktop" | "mobile";

export const OPTIONS_GUIDE_PATH = "/options-guide";
export const OPTIONS_GUIDE_TITLE = "راهنما و آموزش اختیار معامله";

/** Section anchors, in page order. Stable: cards, Telegram lines and bookmarks link to them. */
export const OPTIONS_GUIDE_ANCHORS = [
  // مبتدی
  "what-is-an-option",
  "call-and-put",
  "contract-terms",
  "exercise-and-settlement",
  "moneyness",
  "intrinsic-and-time-value",
  "break-even-and-payoff",
  "fees-and-open-interest",
  // متوسط
  "order-book",
  "buying-through-options",
  "covered-call",
  "protective-put",
  "leverage",
  "contract-selection",
  "historical-volatility",
  "implied-volatility",
  "black-scholes",
  // پیشرفته
  "greeks",
  "scenarios",
  "volatility-structure",
  "screening",
  "contract-adjustments",
  "writer-risks",
] as const;

export type OptionsGuideSectionAnchor = (typeof OPTIONS_GUIDE_ANCHORS)[number];
export type OptionsGuideAnchor = OptionsGuideSectionAnchor | "glossary" | "faq";

/** The option answer kinds that carry a guide link, and the section each one opens. */
export const OPTIONS_GUIDE_CARD_ANCHOR = {
  comparison: "buying-through-options",
  contractAnalysis: "black-scholes",
  volatility: "implied-volatility",
  scenario: "scenarios",
  screen: "screening",
  hedge: "protective-put",
  selection: "contract-selection",
} as const satisfies Record<string, OptionsGuideSectionAnchor>;

export type OptionsGuideCardKind = keyof typeof OPTIONS_GUIDE_CARD_ANCHOR;

const ANCHORS: ReadonlySet<string> = new Set<string>([...OPTIONS_GUIDE_ANCHORS, "glossary", "faq"]);

export function isOptionsGuideAnchor(value: unknown): value is OptionsGuideAnchor {
  return typeof value === "string" && ANCHORS.has(value);
}

export function parseOptionsGuideSearch(search: Record<string, unknown>): {
  source?: OptionsGuideSource;
} {
  const { source } = search;
  return { source: source === "desktop" || source === "mobile" ? source : undefined };
}

/** The in-app address of the guide, optionally at one section: `/options-guide?source=mobile#greeks`. */
export function optionsGuideHref(source: OptionsGuideSource, anchor?: OptionsGuideAnchor): string {
  const query = new URLSearchParams({ source });
  return `${OPTIONS_GUIDE_PATH}?${query}${anchor ? `#${anchor}` : ""}`;
}

/** Where «بازگشت به ساپیو» goes when there is no earlier page of the app to go back to. */
export function optionsGuideReturnPath(source: OptionsGuideSource | undefined): "/m" | "/chat" {
  return source === "mobile" ? "/m" : "/chat";
}
