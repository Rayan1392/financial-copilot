import { fireEvent, render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { AssistantChatBlock } from "@/lib/chat.functions";
import {
  fundChangeText,
  fundShareText,
  parseFundCategoryListCard,
  type FundCategoryListCard as CardData,
} from "@/lib/chat/fund-category-list";
import { FUNDS_GUIDE_ANCHORS, FUNDS_GUIDE_CATEGORIES } from "@/lib/funds-guide/content";
import { MessageList } from "../message-list";
import { FundCategoryListCard } from "../fund-category-list-card";

// Feature 187: the fund category list card, its parser, its place in the chat and the guide anchors it links to.
vi.mock("@/components/app/follow-symbol-button", () => ({ FollowSymbolButton: () => null }));

function rows(count: number) {
  return Array.from({ length: count }, (_, index) => ({
    symbol: `صندوق${index + 1}`,
    name: `صندوق سرمایه گذاری نمونه ${index + 1}`,
    lastPrice: 10_000 + index,
    changePercent: index % 2 === 0 ? 1.25 : -0.5,
    marketValue: (count - index) * 10_000_000_000,
    hasPortfolio: index % 3 === 0,
  }));
}

function card(extra: Partial<CardData> = {}): CardData {
  return {
    schemaVersion: 1,
    categoryCode: "fixed-income",
    categoryLabel: "درآمد ثابت",
    familyCode: "FixedIncome",
    total: 45,
    rows: rows(45),
    relatedCategories: [],
    pricesAsOfJalali: "1405/09/15",
    pageSize: 30,
    guideUrl: "/funds-guide#fixed-income",
    ...extra,
  };
}

describe("parseFundCategoryListCard", () => {
  it("accepts the server's schema version 1", () => {
    expect(parseFundCategoryListCard(card())).not.toBeNull();
  });

  it("refuses another version, an empty list, a bad row or a foreign guide address", () => {
    expect(parseFundCategoryListCard({ ...card(), schemaVersion: 4 })).toBeNull();
    expect(parseFundCategoryListCard({ ...card(), rows: [] })).toBeNull();
    expect(parseFundCategoryListCard({ ...card(), rows: [{ name: 1 }] })).toBeNull();
    expect(parseFundCategoryListCard({ ...card(), guideUrl: "https://example.com" })).toBeNull();
    expect(parseFundCategoryListCard(null)).toBeNull();
  });
});

// Feature 209: the assets view.
function assetsCard(): CardData {
  const base = rows(3);
  return card({
    schemaVersion: 2,
    view: "assets",
    total: 3,
    assets: {
      totalAssets: 600_000_000_000_000,
      includedCount: 2,
      fundCount: 3,
      newestPeriodEndJalali: "1405/08/30",
      oldestIncludedPeriodEndJalali: "1405/07/30",
    },
    rows: [
      {
        ...base[0],
        totalAssets: 480_000_000_000_000,
        totalAssetsPeriodEndJalali: "1405/08/30",
        inSum: true,
        shareOfSum: 0.8,
      },
      {
        ...base[1],
        totalAssets: 120_000_000_000_000,
        totalAssetsPeriodEndJalali: "1405/07/30",
        inSum: true,
        shareOfSum: 0.2,
      },
      {
        ...base[2],
        totalAssets: null,
        totalAssetsPeriodEndJalali: null,
        inSum: false,
        shareOfSum: null,
      },
    ],
  });
}

describe("Feature 209 assets view", () => {
  it("parses schema 2 and refuses an assets view without its sum", () => {
    expect(parseFundCategoryListCard(assetsCard())).not.toBeNull();
    expect(parseFundCategoryListCard({ ...assetsCard(), assets: null })).toBeNull();
    expect(
      parseFundCategoryListCard({ ...card(), schemaVersion: 2, view: "list", assets: null }),
    ).not.toBeNull();
  });

  it("shows the sum, the coverage and each fund's share", () => {
    render(<FundCategoryListCard data={assetsCard()} />);
    const bar = screen.getByTestId("fund-category-assets");
    expect(bar.textContent).toContain("جمع دارایی‌ها");
    expect(bar.textContent).toContain("۲ از ۳ صندوق");
    expect(screen.getByTestId("fund-category-dates").textContent).toContain(
      "مهر ۱۴۰۵ تا آبان ۱۴۰۵",
    );
    const items = within(screen.getByTestId("fund-category-rows")).getAllByRole("listitem");
    expect(items[0].textContent).toContain("سهم از جمع ۸۰٪");
    expect(items[2].textContent).toContain("خارج از جمع (گزارش ندارد)");
  });

  it("keeps the list view as it was", () => {
    render(<FundCategoryListCard data={card()} />);
    expect(screen.queryByTestId("fund-category-assets")).toBeNull();
    expect(screen.getByTestId("fund-category-dates").textContent).toContain("به ترتیب ارزش بازار");
  });

  it("writes shares with Persian digits", () => {
    expect(fundShareText(0.098)).toBe("۹٫۸٪");
    expect(fundShareText(0.8)).toBe("۸۰٪");
    expect(fundShareText(null)).toBe("—");
  });
});

describe("fundChangeText", () => {
  it("writes the sign and Persian digits", () => {
    expect(fundChangeText(1.25)).toBe("+۱٫۲۵٪");
    expect(fundChangeText(-0.5)).toBe("−۰٫۵۰٪");
    expect(fundChangeText(null)).toBe("—");
  });
});

describe("FundCategoryListCard", () => {
  it("shows one page, then the rest on «نمایش بیشتر»", () => {
    render(<FundCategoryListCard data={card()} />);
    const list = screen.getByTestId("fund-category-rows");
    expect(within(list).getAllByRole("listitem")).toHaveLength(30);
    fireEvent.click(screen.getByTestId("fund-category-more"));
    expect(within(list).getAllByRole("listitem")).toHaveLength(45);
    expect(screen.queryByTestId("fund-category-more")).toBeNull();
  });

  it("links to the category's guide section and asks a related category", () => {
    const onAsk = vi.fn();
    render(
      <FundCategoryListCard
        data={card({
          categoryCode: "equity-active",
          categoryLabel: "سهامی عادی",
          familyCode: "Equity",
          relatedCategories: [{ code: "leveraged", label: "اهرمی", count: 8 }],
          guideUrl: "/funds-guide#equity-active",
        })}
        onAsk={onAsk}
      />,
    );
    expect(screen.getByTestId("fund-category-guide")).toHaveAttribute(
      "href",
      "/funds-guide#equity-active",
    );
    fireEvent.click(screen.getByRole("button", { name: /اهرمی/u }));
    expect(onAsk).toHaveBeenCalledWith("فهرست صندوق‌های اهرمی");
    expect(screen.getByText(/توصیهٔ خرید یا فروش نیست/u)).toBeInTheDocument();
  });
});

describe("MessageList with a fund category list", () => {
  it("shows the card instead of its text", () => {
    const block: AssistantChatBlock = {
      message: "متن پاسخ متنی فهرست صندوق‌ها",
      intent: "FundCategoryList",
      creditsUsed: 1,
      suggestedQuestions: [],
      suggestedActions: [],
      filters: [],
      citations: [],
      fundCategoryList: card(),
    };
    render(
      <MessageList
        messages={[
          { id: "m1", role: "assistant", content: block, created_at: "2026-12-06T00:00:00Z" },
        ]}
        loading={false}
        streaming={false}
        onSuggested={vi.fn()}
      />,
    );
    expect(screen.getByTestId("fund-category-list-card")).toBeInTheDocument();
    expect(screen.queryByText("متن پاسخ متنی فهرست صندوق‌ها")).toBeNull();
  });
});

describe("funds guide anchors", () => {
  it("has a section for every category code the server sends", () => {
    const codes = [
      "equity-active",
      "equity-index",
      "equity-sector",
      "leveraged",
      "mixed",
      "fixed-income",
      "capital-protected",
      "gold",
      "silver",
      "other-commodity",
      "real-estate",
      "venture-capital",
      "private-equity",
      "fund-of-funds",
      "project",
    ];
    for (const code of codes) expect(FUNDS_GUIDE_ANCHORS).toContain(code);
    expect(FUNDS_GUIDE_CATEGORIES).toHaveLength(codes.length);
  });
});
