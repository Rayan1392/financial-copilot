import { fireEvent, render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { AssistantChatBlock } from "@/lib/chat.functions";
import {
  buyAmountText,
  coverageLine,
  parseGreenValueBuyersCard,
  type GreenValueBuyersCard as CardData,
} from "@/lib/chat/green-value-buyers";
import { MessageList } from "../message-list";
import { GreenValueBuyersCard } from "../green-value-buyers-card";

// Feature 184 (AC-09): the all-green buyers card, its parser and its place in the chat.
vi.mock("@/components/app/follow-symbol-button", () => ({ FollowSymbolButton: () => null }));

const gauges = {
  pe: 5.6,
  peMean: 8.2,
  ps: 1.1,
  psMean: 1.9,
  price: 1647,
  equilibriumMedian: 2100,
};

function card(extra: Partial<CardData> = {}): CardData {
  return {
    schemaVersion: 1,
    buyerKind: "funds",
    periodEndDate: "2026-11-21",
    periodEndJalali: "1405/08/30",
    valuedAtUtc: "2026-12-05T08:00:00Z",
    valuedOnJalali: "1405/09/14",
    tiles: { greenShares: 11, greenSharesBought: 2, buyers: 2, netAmount: 30_000_000_000 },
    coverage: {
      tickersRead: 30,
      unmatched: 3,
      missingGauge: 2,
      noPrice: 1,
      notGreen: 13,
      green: 11,
    },
    buyersInPeriod: 140,
    unresolvedNotCounted: 0,
    shares: [
      {
        symbol: "اخابر",
        companyName: "مخابرات ایران",
        isin: "IRO1MKBT0001",
        gauges,
        buyerCount: 2,
        netAmount: 25_000_000_000,
        buyers: [
          {
            key: "f1",
            name: "صندوق ابتکار",
            symbol: "ابتکار",
            netAmount: 20_000_000_000,
            endingWeight: 0.042,
            change: null,
            percentDelta: null,
          },
          {
            key: "f2",
            name: "صندوق آوا",
            symbol: null,
            netAmount: 5_000_000_000,
            endingWeight: null,
            change: null,
            percentDelta: null,
          },
        ],
      },
      {
        symbol: "فولاد",
        companyName: "فولاد مبارکه اصفهان",
        isin: "IRO1FOLD0001",
        gauges,
        buyerCount: 1,
        netAmount: 5_000_000_000,
        buyers: [
          {
            key: "f1",
            name: "صندوق ابتکار",
            symbol: "ابتکار",
            netAmount: 5_000_000_000,
            endingWeight: 0.01,
            change: null,
            percentDelta: null,
          },
        ],
      },
    ],
    moreShares: 0,
    buyers: [
      {
        key: "f1",
        name: "صندوق ابتکار",
        symbol: "ابتکار",
        shareCount: 2,
        netAmount: 25_000_000_000,
        shares: [
          {
            symbol: "اخابر",
            netAmount: 20_000_000_000,
            endingWeight: 0.042,
            change: null,
            percentDelta: null,
          },
          {
            symbol: "فولاد",
            netAmount: 5_000_000_000,
            endingWeight: 0.01,
            change: null,
            percentDelta: null,
          },
        ],
      },
      {
        key: "f2",
        name: "صندوق آوا",
        symbol: null,
        shareCount: 1,
        netAmount: 5_000_000_000,
        shares: [
          {
            symbol: "اخابر",
            netAmount: 5_000_000_000,
            endingWeight: null,
            change: null,
            percentDelta: null,
          },
        ],
      },
    ],
    moreBuyers: 0,
    window: null,
    sharesWithoutLists: 0,
    partialShares: 0,
    ...extra,
  };
}

describe("parseGreenValueBuyersCard", () => {
  it("accepts version 1 and fills missing nullable fields", () => {
    const raw = JSON.parse(JSON.stringify(card()));
    delete raw.shares[0].buyers[1].symbol;
    delete raw.buyers[1].shares[0].endingWeight;
    const parsed = parseGreenValueBuyersCard(raw);
    expect(parsed?.shares).toHaveLength(2);
    expect(parsed?.shares[0].buyers[1].symbol).toBeNull();
    expect(parsed?.buyers[1].shares[0].endingWeight).toBeNull();
  });

  it("rejects other shapes and an empty card", () => {
    expect(parseGreenValueBuyersCard({ ...card(), schemaVersion: 2 })).toBeNull();
    expect(parseGreenValueBuyersCard({ ...card(), buyerKind: "holders" })).toBeNull();
    expect(parseGreenValueBuyersCard({ ...card(), shares: [] })).toBeNull();
    expect(parseGreenValueBuyersCard({ ...card(), shares: [{ symbol: "x" }] })).toBeNull();
    expect(parseGreenValueBuyersCard(null)).toBeNull();
  });

  it("counts shares left out for a missing gauge or price", () => {
    expect(coverageLine(card().coverage)).toBe(
      "۳ سهم به‌دلیل نداشتن یکی از سه عقربه یا قیمت روز بررسی نشد.",
    );
    expect(
      coverageLine({
        tickersRead: 1,
        unmatched: 0,
        missingGauge: 0,
        noPrice: 0,
        notGreen: 0,
        green: 1,
      }),
    ).toBeNull();
  });
});

describe("GreenValueBuyersCard", () => {
  it("shows both dates, the tiles and the shares with their gauges; a row opens its funds", () => {
    const ask = vi.fn();
    render(<GreenValueBuyersCard data={card()} onAsk={ask} />);

    expect(screen.getByTestId("green-value-dates")).toHaveTextContent("امروز");
    expect(screen.getByTestId("green-value-dates")).toHaveTextContent("۱۴۰ صندوق");
    const tiles = screen.getByTestId("green-value-tiles");
    expect(tiles).toHaveTextContent("۱۱");
    expect(screen.getByTestId("green-value-coverage")).toHaveTextContent("۳ سهم");

    const rows = within(screen.getByTestId("green-value-shares")).getAllByRole("listitem", {
      name: undefined,
    });
    expect(rows[0]).toHaveTextContent("اخابر");
    expect(rows[0]).toHaveTextContent("۲ صندوق خریدار");
    expect(screen.queryByText("صندوق آوا")).toBeNull();

    fireEvent.click(screen.getAllByRole("button", { name: /صندوق‌های خریدار/u })[0]);
    expect(screen.getByText("صندوق آوا")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: /گیج‌های ارزش‌گذاری اخابر/u }));
    expect(ask).toHaveBeenCalledWith("گیج‌های ارزش‌گذاری اخابر");
  });

  it("switches to the by-fund tab with a click and the arrow keys, and a fund asks for its portfolio", () => {
    const ask = vi.fn();
    const onViewChange = vi.fn();
    render(<GreenValueBuyersCard data={card()} onAsk={ask} onViewChange={onViewChange} />);

    const tabs = screen.getAllByRole("tab");
    expect(tabs).toHaveLength(2);
    expect(tabs[0]).toHaveAttribute("aria-selected", "true");
    fireEvent.keyDown(tabs[0], { key: "ArrowLeft" });
    expect(onViewChange).toHaveBeenCalledWith("buyers");

    const buyers = screen.getByTestId("green-value-buyers");
    expect(buyers).toHaveTextContent("صندوق ابتکار");
    expect(buyers).toHaveTextContent("۲ سهم سه‌سبز خرید");
    fireEvent.click(within(buyers).getAllByRole("button")[0]);
    fireEvent.click(screen.getByRole("button", { name: /پرتفوی کامل این صندوق/u }));
    expect(ask).toHaveBeenCalledWith("پرتفوی صندوق ابتکار");

    // A fund without a symbol has no portfolio button.
    fireEvent.click(within(buyers).getAllByRole("button", { expanded: false })[0]);
    expect(screen.queryAllByRole("button", { name: /پرتفوی کامل این صندوق/u })).toHaveLength(0);
  });

  it("says how many more rows there are and has no question buttons without onAsk", () => {
    render(<GreenValueBuyersCard data={card({ moreShares: 7 })} />);

    expect(screen.getByTestId("green-value-more")).toHaveTextContent("و ۷ سهم دیگر");
    fireEvent.click(screen.getAllByRole("button", { name: /صندوق‌های خریدار/u })[0]);
    expect(screen.queryByRole("button", { name: /گیج‌های ارزش‌گذاری/u })).toBeNull();
  });
});

function holderCard(): CardData {
  const base = card();
  return {
    ...base,
    buyerKind: "major_holders",
    periodEndDate: "2026-12-05",
    periodEndJalali: "1405/09/14",
    window: "d30",
    buyersInPeriod: 9,
    sharesWithoutLists: 2,
    partialShares: 1,
    shares: [
      {
        ...base.shares[0],
        buyerCount: 2,
        netAmount: 10_000_000_000,
        buyers: [
          {
            key: "h1",
            name: "سرمایه گذاری تامین اجتماعی",
            symbol: null,
            netAmount: 10_000_000_000,
            endingWeight: 0.12,
            change: "increased",
            percentDelta: 1.5,
          },
          {
            key: "h2",
            name: "بانک ملت",
            symbol: null,
            netAmount: null,
            endingWeight: 0.011,
            change: "entered",
            percentDelta: null,
          },
        ],
      },
    ],
    buyers: [],
  };
}

describe("buyAmountText", () => {
  it("shows a positive value that would round to zero as less than 0.1", () => {
    expect(buyAmountText(300_000_000)).toBe("کمتر از ۰٫۱");
    expect(buyAmountText(1_000_000_000)).toBe("۰٫۱");
    expect(buyAmountText(0)).toBe("۰");
  });
});

describe("GreenValueBuyersCard for major holders (AC-07)", () => {
  it("parses the holder kind with its window and nullable values", () => {
    const parsed = parseGreenValueBuyersCard(JSON.parse(JSON.stringify(holderCard())));
    expect(parsed?.buyerKind).toBe("major_holders");
    expect(parsed?.window).toBe("d30");
    expect(parsed?.shares[0].buyers[1].netAmount).toBeNull();
    expect(parsed?.shares[0].buyers[1].change).toBe("entered");
  });

  it("names the window, the holders and their change, and asks for the share's major shareholders", () => {
    const ask = vi.fn();
    render(<GreenValueBuyersCard data={holderCard()} onAsk={ask} />);

    expect(screen.getByText("سهامداران عمدهٔ خریدار سهام سه‌سبز")).toBeInTheDocument();
    expect(screen.getByTestId("green-value-dates")).toHaveTextContent("۳۰ روز گذشته");
    expect(screen.getByTestId("green-value-without-lists")).toHaveTextContent("۲ سهم سه‌سبز");
    expect(screen.getAllByRole("tab")[1]).toHaveTextContent("به تفکیک سهامدار");

    fireEvent.click(screen.getByRole("button", { name: /سهامداران خریدار/u }));
    expect(screen.getByText("بانک ملت")).toBeInTheDocument();
    expect(screen.getByText("ورود به فهرست")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: /سهامداران عمده اخابر/u }));
    expect(ask).toHaveBeenCalledWith("سهامداران عمده اخابر");
  });
});

describe("MessageList with an all-green buyers card", () => {
  const block = (extra: Partial<AssistantChatBlock>): AssistantChatBlock => ({
    message: "صندوق‌هایی که در آبان سهام سه‌سبز امروز را خریدند",
    intent: "GreenValueFundBuyers",
    creditsUsed: 1,
    suggestedQuestions: [],
    suggestedActions: [],
    filters: [],
    citations: [],
    ...extra,
  });

  it("shows the card instead of its text, and the gauges button sends the share question", () => {
    const onSuggested = vi.fn();
    render(
      <MessageList
        messages={[
          {
            id: "m1",
            role: "assistant",
            content: block({ greenValueBuyers: card() }),
            created_at: "2026-12-05T00:00:00Z",
          },
        ]}
        loading={false}
        streaming={false}
        onSuggested={onSuggested}
      />,
    );

    expect(screen.getByTestId("green-value-buyers-card")).toBeInTheDocument();
    expect(screen.queryByText(/سهام سه‌سبز امروز را خریدند/u)).toBeNull();
    fireEvent.click(screen.getAllByRole("button", { name: /صندوق‌های خریدار/u })[0]);
    fireEvent.click(screen.getByRole("button", { name: /گیج‌های ارزش‌گذاری اخابر/u }));
    expect(onSuggested).toHaveBeenCalledWith("گیج‌های ارزش‌گذاری اخابر");
  });
});
