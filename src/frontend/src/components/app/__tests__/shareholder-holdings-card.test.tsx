import { fireEvent, render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { AssistantChatBlock } from "@/lib/chat.functions";
import {
  holdingValue,
  parseShareholderHoldingsCard,
  type ShareholderHoldingsCard as CardData,
} from "@/lib/chat/shareholder-holdings";
import { MessageList } from "../message-list";
import { ShareholderHoldingsCard } from "../shareholder-holdings-card";

// Change 182 «holder-holdings»: the card of the reverse question, its parser and its place in the chat.
vi.mock("@/components/app/follow-symbol-button", () => ({ FollowSymbolButton: () => null }));

const day = (date: string, jalali: string) => ({ date, jalali, afterSession: false });

function card(extra: Partial<CardData> = {}): CardData {
  return {
    schemaVersion: 1,
    query: "سازمان توسعه",
    moreHolders: 0,
    holders: [
      {
        key: "imidro",
        name: "سازمان توسعه ونوسازی معادن وصنایع معدنی ایران",
        asOf: day("2026-12-03", "1405/09/12"),
        shareCount: 3,
        totalValueToman: 1_250_000_000_000,
        rowsWithoutValue: 1,
        rows: [
          {
            symbol: "فولاد",
            companyName: "فولاد مبارکه اصفهان",
            percent: 18,
            shares: 52_000_000_000,
            valueToman: 1_000_000_000_000,
            listDate: null,
          },
          {
            symbol: "فملی",
            companyName: "ملی صنایع مس ایران",
            percent: 17,
            shares: 30_000_000_000,
            valueToman: 250_000_000_000,
            listDate: null,
          },
          {
            symbol: "نی ریز",
            companyName: "آهن و فولاد نی ریز",
            percent: 12,
            shares: 200_000,
            valueToman: null,
            listDate: day("2026-11-20", "1405/08/29"),
          },
        ],
      },
      {
        key: "trade",
        name: "سازمان توسعه تجارت",
        asOf: day("2026-12-03", "1405/09/12"),
        shareCount: 1,
        totalValueToman: null,
        rowsWithoutValue: 1,
        rows: [
          {
            symbol: "تجارت",
            companyName: "بانک تجارت",
            percent: 3,
            shares: 10,
            valueToman: null,
            listDate: null,
          },
        ],
      },
    ],
    ...extra,
  };
}

describe("parseShareholderHoldingsCard", () => {
  it("accepts version 1 and fills a missing list date", () => {
    const raw = JSON.parse(JSON.stringify(card()));
    delete raw.holders[1].rows[0].listDate;
    const parsed = parseShareholderHoldingsCard(raw);
    expect(parsed?.holders).toHaveLength(2);
    expect(parsed?.holders[1].rows[0].listDate).toBeNull();
  });

  it("rejects other shapes and an empty card", () => {
    expect(parseShareholderHoldingsCard({ ...card(), schemaVersion: 2 })).toBeNull();
    expect(parseShareholderHoldingsCard({ ...card(), holders: [] })).toBeNull();
    expect(parseShareholderHoldingsCard({ ...card(), holders: [{ key: "x" }] })).toBeNull();
    expect(parseShareholderHoldingsCard(null)).toBeNull();
  });

  it("writes values in words", () => {
    expect(holdingValue(1_250_000_000_000)).toBe("۱٫۳ همت");
    expect(holdingValue(850_000_000_000)).toBe("۸۵۰ میلیارد تومان");
    expect(holdingValue(null)).toBeNull();
  });
});

describe("ShareholderHoldingsCard", () => {
  it("lists the holder's shares with percent, count and value, and a row asks for that share's holders", () => {
    const ask = vi.fn();
    render(<ShareholderHoldingsCard data={card()} layout="rows" onAskShare={ask} />);

    expect(screen.getByTestId("shareholder-holdings-name")).toHaveTextContent(
      "سازمان توسعه ونوسازی معادن وصنایع معدنی ایران",
    );
    const tiles = screen.getByTestId("shareholder-holdings-tiles");
    expect(tiles).toHaveTextContent("۳");
    expect(tiles).toHaveTextContent("۱٫۳ همت");
    expect(tiles).toHaveTextContent("بدون ۱ سهم بی‌قیمت");
    const rows = within(screen.getByTestId("shareholder-holdings-rows")).getAllByRole("listitem");
    expect(rows.map((row) => row.querySelector(".font-semibold")?.textContent)).toEqual([
      "فولاد",
      "فملی",
      "نی ریز",
    ]);
    expect(rows[0]).toHaveTextContent("۱۸٪");
    expect(rows[0]).toHaveTextContent("۵۲ میلیارد سهم");
    expect(rows[2]).toHaveTextContent("فهرست ۲۹ آبان ۱۴۰۵");

    fireEvent.click(within(rows[1]).getByRole("button"));
    expect(ask).toHaveBeenCalledWith("سهامداران عمده فملی");
  });

  it("switches between holders with chips and the arrow keys", () => {
    const onChange = vi.fn();
    render(<ShareholderHoldingsCard data={card()} layout="rows" onHolderChange={onChange} />);

    const tabs = within(screen.getByTestId("shareholder-holdings-chips")).getAllByRole("tab");
    expect(tabs).toHaveLength(2);
    expect(tabs[0]).toHaveAttribute("aria-selected", "true");
    fireEvent.keyDown(tabs[0], { key: "ArrowLeft" });
    expect(onChange).toHaveBeenCalledWith("trade");
    expect(screen.getByTestId("shareholder-holdings-name")).toHaveTextContent("سازمان توسعه تجارت");
    // Without a value the tile says so, and rows without onAskShare are not buttons.
    expect(screen.getByTestId("shareholder-holdings-tiles")).toHaveTextContent("—");
    expect(
      within(screen.getByTestId("shareholder-holdings-rows")).queryByRole("button"),
    ).toBeNull();
  });

  it("asks for a fuller name when more holders matched, and shows a table when wide", () => {
    render(<ShareholderHoldingsCard data={card({ moreHolders: 4 })} layout="table" />);

    expect(screen.getByTestId("shareholder-holdings-more")).toHaveTextContent(
      "و ۴ سهامدار دیگر هم با این نام پیدا شد؛ نام کامل‌تری بنویسید.",
    );
    const table = screen.getByTestId("shareholder-holdings-table");
    expect(within(table).getAllByRole("row")).toHaveLength(4);
  });
});

describe("MessageList with a holdings card", () => {
  const block = (extra: Partial<AssistantChatBlock>): AssistantChatBlock => ({
    message: "سازمان توسعه ونوسازی معادن وصنایع معدنی ایران — آخرین فهرست‌ها تا ۱۴۰۵/۰۹/۱۲",
    intent: "ShareholderHoldings",
    creditsUsed: 1,
    suggestedQuestions: [],
    suggestedActions: [],
    filters: [],
    citations: [],
    ...extra,
  });

  it("shows the card instead of its text, and a row tap sends the share question", () => {
    const onSuggested = vi.fn();
    render(
      <MessageList
        messages={[
          {
            id: "m1",
            role: "assistant",
            content: block({ shareholderHoldings: card() }),
            created_at: "2026-12-04T00:00:00Z",
          },
        ]}
        loading={false}
        streaming={false}
        onSuggested={onSuggested}
      />,
    );

    expect(screen.getByTestId("shareholder-holdings-card")).toBeInTheDocument();
    expect(screen.queryByText(/آخرین فهرست‌ها تا/u)).toBeNull();
    fireEvent.click(screen.getByTitle("سهامداران عمده فولاد"));
    expect(onSuggested).toHaveBeenCalledWith("سهامداران عمده فولاد");
  });
});
