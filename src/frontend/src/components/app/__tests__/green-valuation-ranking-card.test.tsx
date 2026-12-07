import { fireEvent, render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { AssistantChatBlock } from "@/lib/chat.functions";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import {
  discountText,
  parseGreenValuationRankingCard,
  sortRows,
  type GreenValuationRankingCard as CardData,
  type GreenValuationRankingRow,
} from "@/lib/chat/green-valuation-ranking";
import { MessageList } from "../message-list";
import { GreenValuationRankingCard } from "../green-valuation-ranking-card";

// Feature 190 (AC-08): the all-green ranking card, its parser, the client-side sort and its place in the chat.
vi.mock("@/components/app/follow-symbol-button", () => ({ FollowSymbolButton: () => null }));

function row(
  symbol: string,
  pe: number,
  ps: number,
  equilibrium: number,
  rank = 1,
): GreenValuationRankingRow {
  return {
    rank,
    symbol,
    companyName: `شرکت ${symbol}`,
    isin: `IR${symbol}`,
    gauges: { pe: 10, peMean: 14, ps: 3, psMean: 6, price: 1647, equilibriumMedian: 4713 },
    priceDate: "2026-12-05",
    peDiscount: pe,
    psDiscount: ps,
    equilibriumDiscount: equilibrium,
    averageDiscount: (pe + ps + equilibrium) / 3,
    weakestDiscount: Math.min(pe, ps, equilibrium),
  };
}

function card(extra: Partial<CardData> = {}): CardData {
  return {
    schemaVersion: 1,
    order: "average",
    count: 2,
    valuedAtUtc: "2026-12-05T08:30:00Z",
    valuedOnJalali: "1405/09/14",
    gaugesFetchedAtUtc: "2026-12-05T02:30:00Z",
    greenShares: 4,
    coverage: {
      tickersRead: 30,
      unmatched: 3,
      missingGauge: 2,
      noPrice: 0,
      notGreen: 21,
      green: 4,
    },
    // Average: اخابر 43.3, فولاد 28.3, خودرو 26.7; P/E: فولاد, اخابر, خودرو.
    rows: [
      row("اخابر", 0.266, 0.382, 0.651, 1),
      row("فولاد", 0.3, 0.3, 0.25, 2),
      row("خودرو", 0.1, 0.4, 0.3, 3),
    ],
    moreRows: 1,
    ...extra,
  };
}

const symbols = () =>
  within(screen.getByTestId("green-ranking-rows"))
    .getAllByTestId("green-ranking-row")
    .map((item) => item.querySelector(".text-\\[17px\\]")?.textContent?.trim());

describe("parseGreenValuationRankingCard", () => {
  it("accepts version 1 and rejects other shapes and an empty list", () => {
    expect(parseGreenValuationRankingCard(JSON.parse(JSON.stringify(card())))?.rows).toHaveLength(
      3,
    );
    expect(parseGreenValuationRankingCard({ ...card(), schemaVersion: 2 })).toBeNull();
    expect(parseGreenValuationRankingCard({ ...card(), order: "best" })).toBeNull();
    expect(parseGreenValuationRankingCard({ ...card(), rows: [] })).toBeNull();
    expect(parseGreenValuationRankingCard({ ...card(), rows: [{ symbol: "x" }] })).toBeNull();
    expect(parseGreenValuationRankingCard(null)).toBeNull();
  });

  it("is mapped from the API's greenValuationRankingCard field", () => {
    const block = mapAssistantBlock(
      {
        textAnswer: "سهام سه‌سبز امروز",
        greenValuationRankingCard: card(),
      } as never,
      "",
    );
    expect(block.greenValuationRanking?.rows).toHaveLength(3);
  });
});

describe("sortRows and discountText", () => {
  it("orders by the chosen discount, biggest first, ties by symbol", () => {
    expect(sortRows(card().rows, "average").map((item) => item.symbol)).toEqual([
      "اخابر",
      "فولاد",
      "خودرو",
    ]);
    expect(sortRows(card().rows, "pe").map((item) => item.symbol)).toEqual([
      "فولاد",
      "اخابر",
      "خودرو",
    ]);
    expect(sortRows(card().rows, "ps").map((item) => item.symbol)).toEqual([
      "خودرو",
      "اخابر",
      "فولاد",
    ]);
    expect(
      sortRows([row("ب", 0.1, 0.1, 0.1), row("الف", 0.1, 0.1, 0.1)], "average").map(
        (item) => item.symbol,
      ),
    ).toEqual(["الف", "ب"]);
    expect(discountText(0.382)).toBe("۳۸٫۲٪");
  });
});

describe("GreenValuationRankingCard", () => {
  it("shows the sort line, the asked rows, the discounts, coverage and the no-advice line", () => {
    render(<GreenValuationRankingCard data={card()} />);

    expect(screen.getByTestId("green-ranking-sort-line")).toHaveTextContent(
      "مرتب‌شده بر اساس: میانگین فاصله از میانگین تاریخی",
    );
    expect(symbols()).toEqual(["اخابر", "فولاد", "خودرو"]);
    const rows = screen.getAllByTestId("green-ranking-row");
    expect(rows[0]).toHaveAttribute("data-asked", "true");
    expect(rows[2]).not.toHaveAttribute("data-asked");
    expect(rows[0]).toHaveTextContent("۶۵٫۱٪ زیر");
    expect(screen.getByTestId("green-ranking-more")).toHaveTextContent("و ۱ سهم سه‌سبز دیگر");
    expect(screen.getByTestId("green-ranking-coverage")).toHaveTextContent("۲ سهم");
    expect(screen.getByText("این فهرست توصیهٔ خرید یا فروش نیست.")).toBeInTheDocument();
    expect(screen.getByTestId("green-valuation-ranking-card").textContent).not.toMatch(
      /بهترین|برترین|پیشنهاد/u,
    );
  });

  it("re-sorts on a click or an arrow key without a request, and a symbol asks for its gauges", () => {
    const ask = vi.fn();
    const onOrderChange = vi.fn();
    render(<GreenValuationRankingCard data={card()} onAsk={ask} onOrderChange={onOrderChange} />);

    const options = screen.getAllByRole("radio");
    expect(options).toHaveLength(5);
    expect(options[0]).toHaveAttribute("aria-checked", "true");
    fireEvent.click(screen.getByRole("radio", { name: "P/E" }));
    expect(onOrderChange).toHaveBeenCalledWith("pe");
    expect(symbols()).toEqual(["فولاد", "اخابر", "خودرو"]);
    expect(screen.getByTestId("green-ranking-sort-line")).toHaveTextContent(
      "فاصلهٔ P/E از میانگین",
    );

    fireEvent.keyDown(screen.getByRole("radio", { name: "P/E" }), { key: "ArrowLeft" });
    expect(onOrderChange).toHaveBeenLastCalledWith("ps");

    fireEvent.click(screen.getByRole("button", { name: /اخابر/u }));
    expect(ask).toHaveBeenCalledWith("گیج‌های ارزش‌گذاری اخابر");
  });

  it("has no question buttons without onAsk", () => {
    render(<GreenValuationRankingCard data={card()} />);
    expect(screen.queryByRole("button", { name: /اخابر/u })).toBeNull();
  });
});

describe("MessageList with an all-green ranking card", () => {
  const block = (extra: Partial<AssistantChatBlock>): AssistantChatBlock => ({
    message: "سهام سه‌سبز امروز — ۴ سهم",
    intent: "GreenValuationRanking",
    creditsUsed: 1,
    suggestedQuestions: [],
    suggestedActions: [],
    filters: [],
    citations: [],
    ...extra,
  });

  it("shows the card instead of its text, and a symbol sends the gauges question", () => {
    const onSuggested = vi.fn();
    render(
      <MessageList
        messages={[
          {
            id: "m1",
            role: "assistant",
            content: block({ greenValuationRanking: card() }),
            created_at: "2026-12-05T00:00:00Z",
          },
        ]}
        loading={false}
        streaming={false}
        onSuggested={onSuggested}
      />,
    );

    expect(screen.getByTestId("green-valuation-ranking-card")).toBeInTheDocument();
    expect(screen.queryByText("سهام سه‌سبز امروز — ۴ سهم")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: /فولاد/u }));
    expect(onSuggested).toHaveBeenCalledWith("گیج‌های ارزش‌گذاری فولاد");
  });
});
