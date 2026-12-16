import { fireEvent, render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import {
  fundTypeShareText,
  parseFundCategoryListCard,
  type FundCategoryListCard as CardData,
} from "@/lib/chat/fund-category-list";
import { FundCategoryListCard } from "../fund-category-list-card";

// Feature 211: the fund types list and the comparison of the types' total assets.

const base = {
  schemaVersion: 3,
  familyCode: "",
  rows: [],
  relatedCategories: [],
  pricesAsOfJalali: null,
  pageSize: 30,
  guideUrl: "/funds-guide",
};

function typesCard(): CardData {
  return {
    ...base,
    categoryCode: "types",
    categoryLabel: "",
    total: 5,
    view: "types",
    types: [
      {
        code: "equity",
        title: "سهامی",
        types: [
          { code: "leveraged", label: "اهرمی" },
          { code: "equity-sector", label: "بخشی" },
        ],
      },
      {
        code: "commodity",
        title: "کالایی",
        types: [
          { code: "gold", label: "طلا" },
          { code: "silver", label: "نقره" },
        ],
      },
      { code: "other", title: "سایر", types: [{ code: "project", label: "پروژه" }] },
    ],
  } as CardData;
}

function comparisonCard(): CardData {
  return {
    ...base,
    categoryCode: "comparison",
    categoryLabel: "",
    total: 3,
    view: "comparison",
    comparison: {
      allTypes: true,
      totalAssets: 24_072_060_000_000_000,
      includedCount: 149,
      fundCount: 159,
      newestPeriodEndJalali: "1405/09/30",
      oldestIncludedPeriodEndJalali: "1405/08/30",
      rows: [
        {
          code: "fixed-income",
          label: "درآمد ثابت",
          totalAssets: 14_682_720_000_000_000,
          share: 0.61,
          includedCount: 110,
          fundCount: 114,
          newestPeriodEndJalali: "1405/09/30",
          oldestIncludedPeriodEndJalali: "1405/08/30",
        },
        {
          code: "gold",
          label: "طلا",
          totalAssets: 7_515_170_000_000_000,
          share: 0.312,
          includedCount: 30,
          fundCount: 31,
          newestPeriodEndJalali: "1405/08/30",
          oldestIncludedPeriodEndJalali: "1405/08/30",
        },
        {
          code: "leveraged",
          label: "اهرمی",
          totalAssets: 1_874_170_000_000_000,
          share: 0.0005,
          includedCount: 9,
          fundCount: 9,
          newestPeriodEndJalali: "1405/08/30",
          oldestIncludedPeriodEndJalali: "1405/08/30",
        },
      ],
      withoutReports: [{ code: "project", label: "پروژه", count: 5 }],
    },
  } as CardData;
}

describe("parseFundCategoryListCard (Feature 211)", () => {
  it("accepts the types and comparison views of schema 3", () => {
    expect(parseFundCategoryListCard(typesCard())).not.toBeNull();
    expect(parseFundCategoryListCard(comparisonCard())).not.toBeNull();
  });

  it("refuses a types view without titles and a comparison without rows", () => {
    expect(parseFundCategoryListCard({ ...typesCard(), types: [] })).toBeNull();
    const empty = comparisonCard();
    expect(
      parseFundCategoryListCard({ ...empty, comparison: { ...empty.comparison!, rows: [] } }),
    ).toBeNull();
    expect(parseFundCategoryListCard({ ...comparisonCard(), schemaVersion: 2 })).toBeNull();
  });
});

describe("Fund types list card", () => {
  it("shows the titles by group and asks a type's list or the comparison", () => {
    const onAsk = vi.fn();
    render(<FundCategoryListCard data={typesCard()} onAsk={onAsk} />);
    const card = screen.getByTestId("fund-types-card");
    expect(within(card).getAllByTestId("fund-types-group")).toHaveLength(3);
    fireEvent.click(within(card).getByRole("button", { name: "طلا" }));
    expect(onAsk).toHaveBeenCalledWith("فهرست صندوق‌های طلا");
    fireEvent.click(within(card).getByTestId("fund-types-compare"));
    expect(onAsk).toHaveBeenLastCalledWith("مقایسه جمع دارایی انواع صندوق‌ها");
  });

  it("shows titles without buttons in history", () => {
    render(<FundCategoryListCard data={typesCard()} />);
    expect(screen.queryAllByRole("button")).toHaveLength(0);
    expect(screen.getByText("نقره")).toBeTruthy();
  });
});

describe("Fund types comparison card", () => {
  it("shows the total, one row per type largest first and the types without reports", () => {
    const onAsk = vi.fn();
    render(<FundCategoryListCard data={comparisonCard()} onAsk={onAsk} />);
    const rows = screen.getAllByTestId("fund-types-row");
    expect(rows).toHaveLength(3);
    expect(rows[0].textContent).toContain("درآمد ثابت");
    expect(rows[0].textContent).toContain("۱٬۴۶۸٬۲۷۲");
    expect(rows[0].textContent).toContain("۱۱۰ از ۱۱۴");
    expect(screen.getByTestId("fund-types-total").textContent).toContain("۱۴۹ از ۱۵۹ صندوق");
    expect(screen.getByTestId("fund-types-period").textContent).toContain("آبان ۱۴۰۵ تا آذر ۱۴۰۵");
    expect(screen.getByTestId("fund-types-without-reports").textContent).toContain(
      "پروژه (۵ صندوق)",
    );
    fireEvent.click(within(rows[1]).getByRole("button"));
    expect(onAsk).toHaveBeenCalledWith("جمع دارایی صندوق‌های طلا");
  });
});

describe("fundTypeShareText", () => {
  it("rounds large shares and marks tiny ones", () => {
    expect(fundTypeShareText(0.61)).toBe("۶۱٪");
    expect(fundTypeShareText(0.031)).toBe("۳٫۱٪");
    expect(fundTypeShareText(0.0005)).toBe("کمتر از ۰٫۱٪");
  });
});
