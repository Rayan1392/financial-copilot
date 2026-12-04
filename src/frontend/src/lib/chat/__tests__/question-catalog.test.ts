import { existsSync } from "node:fs";
import { resolve } from "node:path";
import { describe, expect, it } from "vitest";
import {
  PICKER_WATCHLIST_LIMIT,
  askQuestion,
  catalogSummary,
  pickerWatchlistSymbols,
  questionAction,
  questionDisplayParts,
  questionTitle,
  questionTopicTone,
} from "../question-catalog";
import {
  SLOT,
  catalogFixture,
  fundPortfolio,
  monthlySales,
  optionScenario,
  ranking,
  salesMix,
  valuationGauges,
} from "./question-catalog-fixture";

const followed = (symbol: string, followedAtUtc: string) => ({ symbol, followedAtUtc });

// Feature 183: the catalog comes from the API; the frontend only fills and describes its questions.
describe("catalog summary", () => {
  it("names the size in Persian digits and the new questions of the last 30 days", () => {
    expect(catalogSummary(catalogFixture)).toEqual({
      size: "۷ پرسش در ۴ موضوع",
      fresh: "۲ پرسش تازه در ۳۰ روز اخیر",
    });
  });

  it("says nothing about new questions when there are none", () => {
    expect(catalogSummary({ ...catalogFixture, newQuestionCount: 0 }).fresh).toBeNull();
  });
});

describe("a question's texts", () => {
  it("fills the slot of the sent question with the chosen value", () => {
    expect(askQuestion(monthlySales, SLOT, " فولاد ")).toBe("روند فروش ماهانه فولاد را نشان بده");
    expect(askQuestion(ranking, SLOT, "فولاد")).toBe("رتبه‌بندی گزارش‌های ماهانه را نشان بده");
  });

  it("splits the row text around its slot and names the slot", () => {
    expect(questionDisplayParts(optionScenario, SLOT)).toEqual({
      before: "سود و زیان ",
      slotLabel: "قرارداد",
      after: " در سررسید",
    });
    expect(questionDisplayParts(fundPortfolio, SLOT).slotLabel).toBe("صندوق");
    expect(questionDisplayParts(salesMix, SLOT)).toEqual({
      before: "ترکیب فروش محصولات کگهر",
      slotLabel: null,
      after: "",
    });
  });

  it("gives the row text as plain text with the slot word", () => {
    expect(questionTitle(valuationGauges, SLOT)).toBe("گیج‌های ارزش‌گذاری نماد");
    expect(questionTitle(ranking, SLOT)).toBe("رتبه‌بندی گزارش‌های ماهانه");
  });
});

describe("what selecting a question does", () => {
  it("sends a question without a slot", () => {
    expect(questionAction(ranking, SLOT)).toEqual({
      kind: "send",
      text: "رتبه‌بندی گزارش‌های ماهانه را نشان بده",
    });
    expect(questionAction(salesMix, SLOT)).toEqual({
      kind: "send",
      text: "ترکیب فروش محصولات کگهر را بررسی کن",
    });
  });

  it("asks for the symbol of a symbol question", () => {
    expect(questionAction(valuationGauges, SLOT)).toEqual({ kind: "pick-symbol" });
  });

  it("fills the composer for a fund or contract question, with the example selected", () => {
    const fund = questionAction(fundPortfolio, SLOT);
    expect(fund).toEqual({
      kind: "prefill",
      seed: { text: "پرتفوی اهرم", selectionStart: 7, selectionEnd: 11 },
    });

    const contract = questionAction(optionScenario, SLOT);
    if (contract.kind !== "prefill") throw new Error("expected a prefill");
    expect(contract.seed.text).toBe("سود و زیان ضمخا۹۰۲۱ در سررسید");
    expect(contract.seed.text.slice(contract.seed.selectionStart, contract.seed.selectionEnd)).toBe(
      "ضمخا۹۰۲۱",
    );
  });
});

describe("topic tones", () => {
  it("gives a topic the frontend does not know the neutral tone", () => {
    expect(questionTopicTone("funds")).toBe("emerald");
    expect(questionTopicTone("statements")).toBe("gold");
    expect(questionTopicTone("shareholders")).toBe("gold");
    expect(questionTopicTone("a-topic-added-later")).toBe("neutral");
  });
});

describe("pickerWatchlistSymbols", () => {
  it("lists the watchlist symbols newest first", () => {
    expect(
      pickerWatchlistSymbols([
        followed("شگل", "2026-11-01T10:00:00Z"),
        followed("فاذر", "2026-11-05T10:00:00Z"),
        followed("کگهر", "2026-11-03T10:00:00Z"),
      ]),
    ).toEqual(["فاذر", "کگهر", "شگل"]);
  });

  it("leaves out rights issues (symbol + «ح»), blank and repeated symbols", () => {
    expect(
      pickerWatchlistSymbols([
        followed("شگلح", "2026-11-06T10:00:00Z"),
        followed(" ", "2026-11-05T10:00:00Z"),
        followed(" کگهر ", "2026-11-04T10:00:00Z"),
        followed("کگهر", "2026-11-03T10:00:00Z"),
      ]),
    ).toEqual(["کگهر"]);
  });

  it("offers at most eight symbols", () => {
    const many = Array.from({ length: 12 }, (_, index) =>
      followed(`نماد${index}`, `2026-11-${String(index + 1).padStart(2, "0")}T10:00:00Z`),
    );

    expect(pickerWatchlistSymbols(many)).toHaveLength(PICKER_WATCHLIST_LIMIT);
    expect(pickerWatchlistSymbols(many)[0]).toBe("نماد11");
  });

  it("is empty for an empty watchlist", () => {
    expect(pickerWatchlistSymbols([])).toEqual([]);
  });
});

// AC-20: the server owns the list of questions; the frontend list and its cards are gone.
describe("the former starter prompt list", () => {
  it.each([
    "src/lib/chat/starter-prompts.ts",
    "src/components/app/starter-card.tsx",
    "src/components/app/starter-card-grid.tsx",
    "src/components/app/new-chat-introduction.tsx",
    "src/components/mobile/mobile-starter-list.tsx",
  ])("%s no longer exists", (path) => {
    expect(existsSync(resolve(process.cwd(), path))).toBe(false);
  });
});
