import { describe, expect, it } from "vitest";
import {
  OPTION_ANALYTICS_DISCLAIMER,
  OPTION_ANALYTICS_GREEK_LABEL,
  OPTION_ANALYTICS_GREEKS_TITLE,
  OPTION_ANALYTICS_HISTORICAL_TITLE,
  OPTION_ANALYTICS_LABEL,
  OPTION_ANALYTICS_MONEYNESS_TEXT,
  OPTION_ANALYTICS_SIDE_TEXT,
  OPTION_ANALYTICS_WORDING,
  OPTION_IV_HISTORY,
  OPTION_SCENARIO_LABEL,
  OPTION_SCENARIO_THRESHOLD_LABEL,
  OPTION_SCENARIO_TITLE,
} from "@/lib/chat/option-analytics";
import {
  OPTION_THEORETICAL_NOTE,
  OPTION_VIEW_NOTE,
  OPTION_VIEW_TAB,
} from "@/lib/chat/option-comparison";
import {
  OPTION_SCREEN,
  OPTION_SCREEN_FIELDS,
  OPTION_SCREEN_LABEL,
  OPTION_SCREEN_SORT_KEYS,
  OPTION_SCREEN_TERMS,
} from "@/lib/chat/option-screen";
import { marketGuideGroups } from "@/lib/market-guide/catalog";
import {
  normalizeGuideSearch,
  OPTIONS_GUIDE_DIAGRAMS,
  OPTIONS_GUIDE_FAQ,
  OPTIONS_GUIDE_GLOSSARY,
  OPTIONS_GUIDE_LEVELS,
  OPTIONS_GUIDE_SECTIONS,
  OPTIONS_GUIDE_WORDING,
  optionsGuideGlossaryEntryFor,
  searchOptionsGuideGlossary,
} from "./content";
import { OPTIONS_GUIDE_ANCHORS } from "./navigation";

const BANNED = ["بهترین", "مناسب", "پیشنهاد", "فرصت"];

const A = OPTION_ANALYTICS_LABEL;
const S = OPTION_SCREEN_LABEL;

/**
 * Every label of the option answers that names a financial term (the rest — «روز»، «ریال»، «جزئیات» — are plain words).
 * The comparison card's column headers live in the card itself, so they are listed as written there.
 */
const TERM_LABELS: readonly string[] = [
  A.underlyingPrice,
  A.strike,
  A.expiry,
  A.marketPrice,
  A.theoreticalValue,
  A.difference,
  A.impliedVolatility,
  A.impliedRange,
  A.breakEven,
  A.intrinsicValue,
  A.timeValue,
  A.simpleLeverage,
  A.effectiveLeverage,
  A.moneyness,
  A.moneynessRatio,
  A.basis,
  A.riskFreeRate,
  A.modelVolatility,
  A.fees,
  A.dataTime,
  A.historical,
  OPTION_ANALYTICS_HISTORICAL_TITLE,
  OPTION_ANALYTICS_GREEKS_TITLE,
  ...Object.values(OPTION_ANALYTICS_GREEK_LABEL),
  ...Object.values(OPTION_ANALYTICS_MONEYNESS_TEXT),
  ...Object.values(OPTION_ANALYTICS_SIDE_TEXT),
  OPTION_SCENARIO_TITLE,
  OPTION_SCENARIO_LABEL.entryPrice,
  OPTION_SCENARIO_LABEL.breakEven,
  OPTION_SCENARIO_LABEL.volatilityTabs,
  OPTION_SCENARIO_THRESHOLD_LABEL.full_loss,
  OPTION_IV_HISTORY.rankLabel,
  OPTION_IV_HISTORY.percentileLabel,
  ...Object.values(OPTION_VIEW_TAB),
  OPTION_SCREEN.title,
  S.theoretical,
  S.difference,
  S.impliedVolatility,
  S.impliedToHistorical,
  S.delta,
  S.spread,
  S.depth,
  S.openInterest,
  S.daysToExpiry,
  S.volume,
  S.tradeValue,
  S.historical90,
  S.effectiveLeverage,
  S.thetaToPrice,
  S.gamma,
  S.theta,
  S.vega,
  S.rho,
  S.contractSize,
  S.basis,
  S.bidAskDepth,
  S.scope,
  ...Object.entries(OPTION_SCREEN_FIELDS)
    .filter(([field]) => field !== "side" && field !== "trade_value" && field !== "depth")
    .map(([, label]) => label),
  OPTION_SCREEN_FIELDS.depth,
  ...Object.values(OPTION_SCREEN_SORT_KEYS),
  // option-comparison-card.tsx column headers
  "قیمت تئوریک",
  "عرضه",
  "تقاضا",
  "هزینهٔ مؤثر",
  "نرخ ضمنی سالانه",
  "قیمت فروش مؤثر",
  "هزینهٔ پوشش",
  "بازده در صورت اعمال",
  "بازده بدون اعمال",
];

describe("options guide content", () => {
  it("has the three levels and 23 sections in anchor order", () => {
    expect(OPTIONS_GUIDE_LEVELS.map((level) => level.title)).toEqual(["مبتدی", "متوسط", "پیشرفته"]);
    expect(OPTIONS_GUIDE_SECTIONS.map((section) => section.anchor)).toEqual(OPTIONS_GUIDE_ANCHORS);
    expect(OPTIONS_GUIDE_SECTIONS.filter((s) => s.level === "beginner")).toHaveLength(8);
    // 8 since Feature 188 part B added «protective-put», 9 since Feature 196 added «contract-selection».
    expect(OPTIONS_GUIDE_SECTIONS.filter((s) => s.level === "intermediate")).toHaveLength(9);
    expect(OPTIONS_GUIDE_SECTIONS.filter((s) => s.level === "advanced")).toHaveLength(6);
    // Levels do not interleave.
    const levels = OPTIONS_GUIDE_SECTIONS.map((section) => section.level);
    expect(levels).toEqual([...levels].sort((a, b) => order(a) - order(b)));
  });

  it("gives every section a short explanation, a hypothetical example and a question in Sapio", () => {
    for (const section of OPTIONS_GUIDE_SECTIONS) {
      expect(section.paragraphs.length, section.anchor).toBeGreaterThanOrEqual(2);
      expect(section.paragraphs.length, section.anchor).toBeLessThanOrEqual(3);
      expect(section.example.length, section.anchor).toBeGreaterThan(0);
      expect(section.inSapio.trim(), section.anchor).not.toBe("");
      expect(section.question.trim(), section.anchor).not.toBe("");
      for (const index of section.marketRules ?? [])
        expect(section.paragraphs[index], `${section.anchor} rule ${index}`).toBeDefined();
    }
    expect(new Set(OPTIONS_GUIDE_SECTIONS.map((section) => section.title)).size).toBe(23);
  });

  it("never presents exercise as automatic or as tied to one settlement (OQ-237)", () => {
    const texts = [
      ...OPTIONS_GUIDE_WORDING,
      ...OPTION_ANALYTICS_WORDING,
      ...Object.values(OPTION_VIEW_NOTE),
    ];
    for (const text of texts)
      for (const claim of ["قرارداد اعمال نمی‌شود", "اعمال می‌شود", "اعمال فقط در سررسید"])
        expect(text).not.toContain(claim);
    for (const view of ["Call", "Put"] as const)
      expect(OPTION_VIEW_NOTE[view]).toContain("درخواست دارنده");
    for (const term of ["درخواست اعمال", "تسویهٔ نقدی", "تسویهٔ فیزیکی", "نکول"])
      expect(OPTIONS_GUIDE_GLOSSARY.some((entry) => entry.term === term)).toBe(true);
  });

  it("has a text alternative for every diagram a section shows", () => {
    for (const kind of OPTIONS_GUIDE_SECTIONS.flatMap((section) => section.diagrams ?? [])) {
      expect(OPTIONS_GUIDE_DIAGRAMS[kind].title).not.toBe("");
      expect(OPTIONS_GUIDE_DIAGRAMS[kind].description.length).toBeGreaterThan(60);
    }
  });

  it("explains the Greeks with the card's own labels", () => {
    const greeks = OPTIONS_GUIDE_SECTIONS.find((section) => section.anchor === "greeks")!;
    expect(greeks.terms?.map((term) => term.name)).toEqual(
      Object.values(OPTION_ANALYTICS_GREEK_LABEL),
    );
  });

  it("has a glossary entry for every term label of the option answers", () => {
    const missing = TERM_LABELS.filter((label) => !optionsGuideGlossaryEntryFor(label));
    expect(missing).toEqual([]);
  });

  it("links every glossary entry to a section and lists each term once", () => {
    const anchors = new Set<string>(OPTIONS_GUIDE_ANCHORS);
    for (const entry of OPTIONS_GUIDE_GLOSSARY)
      expect(anchors.has(entry.section), entry.term).toBe(true);
    const names = OPTIONS_GUIDE_GLOSSARY.flatMap((entry) => [
      entry.term,
      ...(entry.aliases ?? []),
    ]).map(normalizeGuideSearch);
    expect(names.filter((name, index) => names.indexOf(name) !== index)).toEqual([]);
    expect(OPTIONS_GUIDE_FAQ.length).toBeGreaterThanOrEqual(5);
    expect(OPTIONS_GUIDE_FAQ.length).toBeLessThanOrEqual(8);
  });

  it("never recommends", () => {
    for (const text of OPTIONS_GUIDE_WORDING)
      for (const word of BANNED) expect(text, text).not.toContain(word);
  });

  it("spells the model one way", () => {
    for (const text of OPTIONS_GUIDE_WORDING) {
      expect(text).not.toMatch(/بلک‌شولز|بلک شولز|بلک-شولز/);
      // Word joiners keep «بلک–شولز» from breaking after the dash on narrow screens.
      for (const match of text.matchAll(/بلک.{0,3}شولز/gu))
        expect(match[0]).toBe("بلک\u2060–\u2060شولز");
    }
  });

  it("keeps the model name on one line in the option cards and the market guide too", () => {
    const texts = [
      OPTION_ANALYTICS_DISCLAIMER,
      OPTION_ANALYTICS_LABEL.model,
      OPTION_THEORETICAL_NOTE,
      ...Object.values(OPTION_SCREEN_TERMS).map((term) => term.help),
      JSON.stringify(marketGuideGroups),
    ];
    const matches = texts.flatMap((text) => [...text.matchAll(/بلک.{0,3}شولز/gu)].map((m) => m[0]));
    expect(matches).toHaveLength(6);
    for (const match of matches) expect(match).toBe("بلک\u2060–\u2060شولز");
  });

  it("uses Persian digits in the explanations", () => {
    for (const section of OPTIONS_GUIDE_SECTIONS)
      for (const text of [...section.paragraphs, ...section.example])
        expect(text, section.anchor).not.toMatch(/[0-9]/);
  });
});

describe("options guide glossary search", () => {
  const terms = (query: string) => searchOptionsGuideGlossary(query).map((entry) => entry.term);

  it("lists every entry for an empty query", () => {
    expect(searchOptionsGuideGlossary("  ")).toHaveLength(OPTIONS_GUIDE_GLOSSARY.length);
  });

  it("finds a term by its Persian name, other form or English name", () => {
    expect(terms("دلتا")[0]).toBe("دلتا");
    expect(terms("theta")).toContain("تتا");
    const model = normalizeGuideSearch("مدل بلک–شولز");
    for (const query of ["Black", "بلک-شولز", "بلک شولز", "بلک–شولز"])
      expect(terms(query).map(normalizeGuideSearch), query).toContain(model);
    expect(terms("قیمت تئوریک")).toContain("ارزش نظری");
  });

  it("folds Arabic letters, ZWNJ, spaces and digits", () => {
    expect(normalizeGuideSearch("يونانيها")).toBe(normalizeGuideSearch("یونانی‌ها"));
    expect(normalizeGuideSearch("ك")).toBe("ک");
    expect(normalizeGuideSearch("اندازهٔ قرارداد")).toBe(normalizeGuideSearch("اندازه قرارداد"));
    expect(normalizeGuideSearch("نوسان‌ضمنی")).toBe(normalizeGuideSearch("نوسان ضمنی"));
    expect(normalizeGuideSearch("۹۰")).toBe("90");
    expect(terms("يونانيها")).toContain("یونانی‌ها");
    expect(terms("کاورد کال")).toContain("کاورد کال");
    expect(terms("كاورد")).toContain("کاورد کال");
  });

  it("puts name matches before entries that only mention the query", () => {
    const query = normalizeGuideSearch("اعمال");
    const byName = searchOptionsGuideGlossary("اعمال").map((entry) =>
      [entry.term, entry.english, ...(entry.aliases ?? [])].some((name) =>
        normalizeGuideSearch(name).includes(query),
      ),
    );
    expect(byName[0]).toBe(true);
    expect(byName).toContain(false);
    expect(byName).toEqual([...byName].sort((a, b) => Number(b) - Number(a)));
  });

  it("finds nothing for an unrelated query", () => {
    expect(searchOptionsGuideGlossary("xyzzy")).toEqual([]);
  });
});

function order(level: string) {
  return ["beginner", "intermediate", "advanced"].indexOf(level);
}
