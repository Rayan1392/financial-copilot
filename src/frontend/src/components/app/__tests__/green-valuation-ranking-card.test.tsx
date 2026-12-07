import { fireEvent, render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { AssistantChatBlock } from "@/lib/chat.functions";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import {
  discountText,
  parseGreenValuationRankingCard,
  type GreenValuationRankingCard as CardData,
  type GreenValuationRankingRow,
} from "@/lib/chat/green-valuation-ranking";
import { MessageList } from "../message-list";
import { GreenValuationRankingCard } from "../green-valuation-ranking-card";

// Feature 190 (AC-08), change «paged-paid-list» (AC-06, AC-07): the one-page all-green card, its parser, its paid
// next-page and order buttons and its place in the chat.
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
    schemaVersion: 2,
    order: "average",
    offset: 5,
    valuedAtUtc: "2026-12-05T08:30:00Z",
    valuedOnJalali: "1405/09/14",
    gaugesFetchedAtUtc: "2026-12-05T02:30:00Z",
    greenShares: 23,
    coverage: {
      tickersRead: 30,
      unmatched: 3,
      missingGauge: 2,
      noPrice: 0,
      notGreen: 21,
      green: 4,
    },
    rows: [
      row("اخابر", 0.266, 0.382, 0.651, 6),
      row("فولاد", 0.3, 0.3, 0.25, 7),
      row("خودرو", 0.1, 0.4, 0.3, 8),
    ],
    nextQuestion: "سهام سه‌سبز، ردیف ۱۱ تا ۱۵",
    orderChoices: [
      { order: "average", label: "میانگین", question: "سهام سه‌سبز" },
      { order: "weakest", label: "کمترین فاصله", question: "سهام سه‌سبز به ترتیب کمترین فاصله" },
      { order: "pe", label: "P/E", question: "سهام سه‌سبز مرتب بر اساس P/E" },
      { order: "ps", label: "P/S", question: "سهام سه‌سبز مرتب بر اساس P/S" },
      { order: "equilibrium", label: "تعادلی", question: "سهام سه‌سبز مرتب بر اساس قیمت تعادلی" },
    ],
    creditsPerPage: 3,
    ...extra,
  };
}

const symbols = () =>
  within(screen.getByTestId("green-ranking-rows"))
    .getAllByTestId("green-ranking-row")
    .map((item) => item.querySelector(".text-\\[17px\\]")?.textContent?.trim());

describe("parseGreenValuationRankingCard", () => {
  it("accepts version 2 and rejects other shapes and an empty page", () => {
    expect(parseGreenValuationRankingCard(JSON.parse(JSON.stringify(card())))?.rows).toHaveLength(
      3,
    );
    expect(parseGreenValuationRankingCard({ ...card(), schemaVersion: 1 })).toBeNull();
    expect(
      parseGreenValuationRankingCard({ ...card(), nextQuestion: null })?.nextQuestion,
    ).toBeNull();
    expect(
      parseGreenValuationRankingCard({ ...card(), orderChoices: [{ order: "x" }] }),
    ).toBeNull();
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

describe("discountText", () => {
  it("words a fraction as a Persian percent", () => {
    expect(discountText(0.382)).toBe("۳۸٫۲٪");
  });
});

describe("GreenValuationRankingCard", () => {
  it("shows the sort line, the page, global ranks, the discounts, coverage and the no-advice line", () => {
    render(<GreenValuationRankingCard data={card()} />);

    expect(screen.getByTestId("green-ranking-sort-line")).toHaveTextContent(
      "مرتب‌شده بر اساس: میانگین فاصله از میانگین تاریخی",
    );
    expect(screen.getByTestId("green-ranking-page")).toHaveTextContent("ردیف ۶ تا ۸ از ۲۳");
    expect(symbols()).toEqual(["اخابر", "فولاد", "خودرو"]);
    const rows = screen.getAllByTestId("green-ranking-row");
    expect(rows[0]).toHaveTextContent("۶");
    const price = within(rows[0]).getByTestId("green-ranking-gauge-equilibrium");
    expect(price).toHaveTextContent("۶۵٫۱٪");
    expect(price).toHaveAccessibleName(
      /قیمت: ۶۵٫۱٪ زیر میانهٔ تعادلی؛ امروز ۱٬۶۴۷، میانهٔ تعادلی ۴٬۷۱۳/u,
    );
    // Each number is isolated, so «today» and «middle» never run together in right-to-left text.
    expect(price.querySelectorAll("bdi")).toHaveLength(3);
    expect(within(rows[0]).getByTestId("green-ranking-gauge-pe")).toHaveTextContent(
      "امروز۱۰میانگین۱۴",
    );
    expect(within(rows[0]).getByTestId("green-ranking-headline")).toHaveTextContent(
      "میانگین سه فاصله",
    );
    expect(rows[0].querySelector("[data-marked]")).toBeNull();
    expect(screen.getByTestId("green-ranking-coverage")).toHaveTextContent("۲ سهم");
    expect(screen.getByText("این فهرست توصیهٔ خرید یا فروش نیست.")).toBeInTheDocument();
    expect(screen.getByTestId("green-valuation-ranking-card").textContent).not.toMatch(
      /بهترین|برترین|پیشنهاد/u,
    );
  });

  it("asks the next page and another order as new questions that show their price", () => {
    const ask = vi.fn();
    render(<GreenValuationRankingCard data={card()} onAsk={ask} />);

    const next = screen.getByTestId("green-ranking-next");
    expect(next).toHaveTextContent("۵ سهم بعدی (۳ اعتبار)");
    fireEvent.click(next);
    expect(ask).toHaveBeenCalledWith("سهام سه‌سبز، ردیف ۱۱ تا ۱۵");

    expect(screen.getByTestId("green-ranking-order-average")).toBeDisabled();
    expect(screen.getByText(/مرتب‌سازی دیگر \(پرسش تازه، ۳ اعتبار\)/u)).toBeInTheDocument();
    fireEvent.click(screen.getByTestId("green-ranking-order-pe"));
    expect(ask).toHaveBeenLastCalledWith("سهام سه‌سبز مرتب بر اساس P/E");

    fireEvent.click(screen.getByRole("button", { name: /اخابر/u }));
    expect(ask).toHaveBeenLastCalledWith("گیج‌های ارزش‌گذاری اخابر");
  });

  it("in the weakest order, names and outlines the gauge with the smallest distance", () => {
    render(<GreenValuationRankingCard data={card({ order: "weakest" })} />);
    const first = screen.getAllByTestId("green-ranking-row")[0];

    // اخابر: P/E 26.6%, P/S 38.2%, price 65.1% → P/E is the smallest.
    expect(within(first).getByTestId("green-ranking-headline")).toHaveTextContent("۲۶٫۶٪");
    expect(within(first).getByTestId("green-ranking-headline")).toHaveTextContent("کمترین: P/E");
    expect(within(first).getByTestId("green-ranking-gauge-pe")).toHaveAttribute(
      "data-marked",
      "true",
    );
    expect(within(first).getByTestId("green-ranking-gauge-ps")).not.toHaveAttribute("data-marked");
  });

  it("shows ratios under ten with two decimals", () => {
    const data = card();
    data.rows[0] = { ...data.rows[0], gauges: { ...data.rows[0].gauges, ps: 1.12, psMean: 1.15 } };
    render(<GreenValuationRankingCard data={data} />);
    expect(screen.getAllByTestId("green-ranking-gauge-ps")[0]).toHaveTextContent(
      "امروز۱٫۱۲میانگین۱٫۱۵",
    );
  });

  it("has no next button on the last page", () => {
    render(<GreenValuationRankingCard data={card({ nextQuestion: null })} onAsk={vi.fn()} />);
    expect(screen.queryByTestId("green-ranking-next")).toBeNull();
  });

  it("has no question buttons without onAsk", () => {
    render(<GreenValuationRankingCard data={card()} />);
    expect(screen.queryByRole("button", { name: /اخابر/u })).toBeNull();
    expect(screen.queryByTestId("green-ranking-next")).toBeNull();
    expect(screen.queryByTestId("green-ranking-order-pe")).toBeNull();
  });
});

describe("MessageList with an all-green ranking card", () => {
  const block = (extra: Partial<AssistantChatBlock>): AssistantChatBlock => ({
    message: "سهام سه‌سبز امروز — ۲۳ سهم",
    intent: "GreenValuationRanking",
    creditsUsed: 3,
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
    expect(screen.queryByText("سهام سه‌سبز امروز — ۲۳ سهم")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: /فولاد/u }));
    expect(onSuggested).toHaveBeenCalledWith("گیج‌های ارزش‌گذاری فولاد");
  });
});
