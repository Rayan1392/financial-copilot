import { beforeEach, describe, expect, it } from "vitest";
import type { FundImportUnresolvedLine } from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { clearChoiceDraft, loadChoiceDraft, saveChoiceDraft } from "../choice-draft";
import { buildMappings, restoreChoices, type LineChoice } from "../import-choices";

// BUG-093 — the admin's line choices kept in the browser per file.

const instrument = {
  tradingInstrumentId: "inst-9",
  symbol: "غزر",
  name: "صنعتي زر ماكارون",
  isin: "IRO1ZARM0001",
};
const DAY = 24 * 60 * 60 * 1000;
const now = Date.UTC(2026, 11, 2);

const line = (name: string): FundImportUnresolvedLine => ({
  rawName: name,
  normalizedName: name,
  kind: "OrdinaryEquity",
  change: "Unchanged",
  endingWeight: null,
  endingValue: null,
});

describe("choice draft", () => {
  beforeEach(() => window.localStorage.clear());

  it("keeps only choices with a value and reads them back", () => {
    const choices: Record<string, LineChoice> = {
      "صنعتی زر ماکارون": { mode: "symbol", instrument },
      "پتروشیمی جم": { mode: "symbol", instrument: null },
      "فولاد ۵۰٪ تادیه": { mode: "link", linkedName: "فولاد" },
      خالی: { mode: "link", linkedName: "  " },
      "شمش طلا": { mode: "none" },
    };
    saveChoiceDraft("SHA", choices, now);

    expect(loadChoiceDraft("SHA", now + DAY)).toEqual({
      "صنعتی زر ماکارون": { mode: "symbol", instrument },
      "فولاد ۵۰٪ تادیه": { mode: "link", linkedName: "فولاد" },
      "شمش طلا": { mode: "none" },
    });
  });

  it("ignores a draft older than 14 days, a broken one and a wrong shape", () => {
    saveChoiceDraft("OLD", { a: { mode: "link", linkedName: "x" } }, now);
    expect(loadChoiceDraft("OLD", now + 15 * DAY)).toEqual({});

    window.localStorage.setItem("fund-import-choices:BROKEN", "{not json");
    expect(loadChoiceDraft("BROKEN", now)).toEqual({});

    window.localStorage.setItem(
      "fund-import-choices:SHAPE",
      JSON.stringify({
        savedAt: now,
        choices: {
          a: { mode: "symbol", instrument: { symbol: "x" } },
          b: { mode: "other" },
          c: "text",
          d: { mode: "link", linkedName: "ok" },
        },
      }),
    );
    expect(loadChoiceDraft("SHAPE", now)).toEqual({ d: { mode: "link", linkedName: "ok" } });
  });

  it("drops old drafts of other files when saving, and clears one file", () => {
    saveChoiceDraft("OLD", { a: { mode: "link", linkedName: "x" } }, now);
    saveChoiceDraft("NEW", { a: { mode: "link", linkedName: "y" } }, now + 15 * DAY);
    expect(window.localStorage.getItem("fund-import-choices:OLD")).toBeNull();

    clearChoiceDraft("NEW");
    expect(loadChoiceDraft("NEW", now + 15 * DAY)).toEqual({});
  });
});

describe("restored choices", () => {
  it("carries earlier choices to names that are still unresolved", () => {
    const earlier: Record<string, LineChoice> = {
      "صنعتی زر ماکارون": { mode: "symbol", instrument },
      "matched by the server now": { mode: "link", linkedName: "x" },
    };
    const restored = restoreChoices([line("صنعتی زر ماکارون"), line("پتروشیمی جم")], earlier);

    expect(restored.restored).toBe(1);
    expect(restored.choices).toEqual({
      "صنعتی زر ماکارون": { mode: "symbol", instrument },
      "پتروشیمی جم": { mode: "symbol", instrument: null },
    });
    expect(
      buildMappings([line("صنعتی زر ماکارون"), line("پتروشیمی جم")], restored.choices),
    ).toEqual([{ rawName: "صنعتی زر ماکارون", tradingInstrumentId: "inst-9", linkedName: null }]);
  });
});
