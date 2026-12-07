import { describe, expect, it } from "vitest";
import { fireEvent, render, screen } from "@testing-library/react";
import type { ReactNode } from "react";
import { AnswerDensityContext } from "@/components/app/answer-density";
import { OptionAnalyticsCard } from "../option-analytics-card";
import { hasOptionAnalyticsCard } from "@/lib/chat/option-analytics";
import {
  OPTION_UNDERLYINGS,
  OPTION_UNDERLYINGS_ALL_TEXT,
  OPTION_UNDERLYINGS_VISIBLE_ROWS,
  listedOptionsOf,
  underlyingsSymbolSentence,
  type OptionUnderlyingsAnalysis,
  type OptionUnderlyingsRow,
} from "@/lib/chat/option-underlyings";
import { symbolAnalysisPrompts } from "@/lib/chat/symbol-prompts";

// Feature 188 part A: the underlyings list card, its wording and the «اختیار فروش X» shortcut (AC-A01, AC-A04).

const BANNED = ["بهترین", "مناسب", "پیشنهاد", "فرصت"];

const row = (
  symbol: string,
  overrides: Partial<OptionUnderlyingsRow> = {},
): OptionUnderlyingsRow => ({
  symbol,
  underlyingClass: "Share",
  activeCalls: 10,
  activePuts: 4,
  nearestExpiry: "2026-12-24",
  farthestExpiry: "2027-03-17",
  putOpenInterest: 5000,
  putsWithAsk: 2,
  ...overrides,
});

const analysis = (
  overrides: Partial<OptionUnderlyingsAnalysis> = {},
): OptionUnderlyingsAnalysis => ({
  side: "Puts",
  requestedSymbol: null,
  rows: [row("اهرم", { underlyingClass: "FundUnit", putOpenInterest: 9000 }), row("اخابر")],
  totalUnderlyings: 3,
  orderBookObservedAt: "2026-12-07T09:00:00Z",
  ...overrides,
});

const renderWith = (node: ReactNode, density: "compact" | "default" = "default") =>
  render(<AnswerDensityContext.Provider value={density}>{node}</AnswerDensityContext.Provider>);

const symbolsIn = (element: HTMLElement) =>
  [...element.querySelectorAll("[data-symbol]")].map((item) => item.getAttribute("data-symbol"));

describe("option underlyings card", () => {
  it("draws only an answer with rows", () => {
    expect(
      hasOptionAnalyticsCard({ version: 6, kind: "Underlyings", underlyings: analysis() }),
    ).toBe(true);
    expect(
      hasOptionAnalyticsCard({
        version: 6,
        kind: "Underlyings",
        underlyings: analysis({ rows: [] }),
      }),
    ).toBe(false);
    expect(hasOptionAnalyticsCard({ version: 6, kind: "Underlyings" })).toBe(false);
  });

  it("lists the rows in the server's order with the counts", () => {
    renderWith(
      <OptionAnalyticsCard data={{ version: 6, kind: "Underlyings", underlyings: analysis() }} />,
    );

    const card = screen.getByTestId("option-underlyings-card");
    expect(screen.getByRole("heading", { name: OPTION_UNDERLYINGS.titlePuts })).toBeTruthy();
    expect(screen.getByTestId("underlyings-counts").textContent).toBe(
      "۲ نماد از ۳ نماد دارای اختیار معامله",
    );
    expect(symbolsIn(card)).toEqual(["اهرم", "اخابر"]);
    expect(card.textContent).toContain("واحد صندوق");
    expect(card.textContent).toContain("۹٬۰۰۰");
    expect(screen.getByTestId("underlyings-book").textContent).toContain("۱۴۰۵/۰۹/۱۶");
  });

  it("says when the book is not current instead of counting asks", () => {
    renderWith(
      <OptionAnalyticsCard
        data={{
          version: 6,
          kind: "Underlyings",
          underlyings: analysis({ rows: [row("اخابر", { putsWithAsk: null })] }),
        }}
      />,
      "compact",
    );

    expect(screen.getByTestId("underlyings-book").textContent).toBe(
      OPTION_UNDERLYINGS.bookNotCurrent,
    );
    expect(screen.getByTestId("underlyings-rows").textContent).toContain("—");
  });

  it("shows the first rows and reveals the rest", () => {
    const rows = Array.from({ length: OPTION_UNDERLYINGS_VISIBLE_ROWS + 3 }, (_, index) =>
      row(`نماد${index}`, { putOpenInterest: 1000 - index }),
    );
    renderWith(
      <OptionAnalyticsCard
        data={{ version: 6, kind: "Underlyings", underlyings: analysis({ rows }) }}
      />,
    );

    const card = screen.getByTestId("option-underlyings-card");
    expect(symbolsIn(card)).toHaveLength(OPTION_UNDERLYINGS_VISIBLE_ROWS);
    fireEvent.click(screen.getByRole("button", { name: "نمایش همهٔ ۱۸ نماد" }));
    expect(symbolsIn(card)).toHaveLength(rows.length);
  });

  it("answers a one-symbol question with a sentence", () => {
    const data = analysis({
      requestedSymbol: "شستا",
      rows: [row("شستا", { activePuts: 0, activeCalls: 12 })],
    });

    expect(underlyingsSymbolSentence(data)).toBe(
      "شستا اکنون اختیار فروش سررسیدنشده‌ای ندارد؛ ۱۲ اختیار خرید دارد.",
    );
    renderWith(
      <OptionAnalyticsCard data={{ version: 6, kind: "Underlyings", underlyings: data }} />,
    );
    expect(screen.getByTestId("underlyings-sentence")).toBeTruthy();
    expect(screen.queryByTestId("underlyings-counts")).toBeNull();
  });

  it("uses no ranking or advice word", () => {
    for (const text of OPTION_UNDERLYINGS_ALL_TEXT)
      for (const word of BANNED) expect(text.includes(word), `${word} in «${text}»`).toBe(false);
  });
});

describe("put shortcut (AC-A04)", () => {
  it("reads puts from the detail rows, and nothing from an older plain list", () => {
    const detail = analysis({ rows: [row("اخابر"), row("شستا", { activePuts: 0 })] });

    expect(listedOptionsOf(detail, "اخابر")).toEqual({ any: true, puts: true });
    expect(listedOptionsOf(detail, "شستا")).toEqual({ any: true, puts: false });
    expect(listedOptionsOf(detail, "فولاد")).toEqual({ any: false, puts: false });
    expect(listedOptionsOf(["اخابر"], "اخابر")).toEqual({ any: true, puts: false });
    expect(listedOptionsOf({ ...detail, rows: [row("كاوه")] }, "کاوه")).toEqual({
      any: true,
      puts: true,
    });
    expect(listedOptionsOf(undefined, "اخابر")).toEqual({ any: false, puts: false });
  });

  it("offers «اختیار فروش X» only when asked for", () => {
    expect(
      symbolAnalysisPrompts("اخابر", { optionCalls: true }).some(
        (prompt) => prompt.id === "option-puts",
      ),
    ).toBe(false);
    expect(
      symbolAnalysisPrompts("اخابر", { optionCalls: true, optionPuts: true }).find(
        (prompt) => prompt.id === "option-puts",
      )?.text,
    ).toBe("اختیار فروش اخابر");
  });
});
