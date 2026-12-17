import { fireEvent, render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { AnswerPictureContext } from "@/components/app/answer-picture";
import { FundHoldersCard } from "@/components/app/fund-holders-card";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import { fundHoldersImageFileName } from "@/lib/chat/answer-image";
import {
  fundHoldersBasisLine,
  fundHoldersWindowLabel,
  fundPortfolioQuestion,
  listOrder,
  parseFundHoldersCard,
  type FundHoldersCard as FundHoldersCardData,
  type FundHoldersFund,
} from "@/lib/chat/fund-holders";

// Feature 180: the fund holders card (requirement 8, UI part of the story, AC-10).

const SHAHRIVAR = { periodEndDate: "2026-09-22", periodEndJalali: "1405/06/31" };
const MEHR = { periodEndDate: "2026-10-22", periodEndJalali: "1405/07/30" };
const ABAN = { periodEndDate: "2026-11-21", periodEndJalali: "1405/08/30" };

function fund(index: number, overrides: Partial<FundHoldersFund> = {}): FundHoldersFund {
  return {
    fundId: `f-${index}`,
    fundName: `صندوق سرمایه گذاری ${index}`,
    symbol: `صندوق${index}`,
    officialName: `نام رسمی ${index}`,
    latestPeriodEnd: ABAN.periodEndDate,
    latestPeriodEndJalali: ABAN.periodEndJalali,
    filedLatestMonth: true,
    endingQuantity: 1_000_000 - index * 1_000,
    endingWeight: 0.05 - index * 0.001,
    endingValue: 30_000_000_000 - index * 1e9,
    latestChange: "Increase",
    eventPeriodEnd: null,
    eventPeriodEndJalali: null,
    eventWeight: null,
    purchaseAmount: 20_000_000_000,
    saleAmount: 0,
    history: [
      {
        ...MEHR,
        beginningQuantity: 500_000,
        endingQuantity: 800_000,
        endingWeight: 0.03,
        endingValue: 1e10,
        purchaseAmount: 1e10,
        saleAmount: 0,
        change: "Increase",
      },
      {
        ...ABAN,
        beginningQuantity: 800_000,
        endingQuantity: 1_000_000 - index * 1_000,
        endingWeight: 0.05 - index * 0.001,
        endingValue: 3e10,
        purchaseAmount: 1e10,
        saleAmount: 0,
        change: "Increase",
      },
    ],
    ...overrides,
  };
}

const holders = Array.from({ length: 12 }, (_, index) => fund(index));
holders[11] = fund(11, {
  symbol: null,
  filedLatestMonth: false,
  latestPeriodEnd: MEHR.periodEndDate,
  latestPeriodEndJalali: MEHR.periodEndJalali,
});
const exit = fund(20, {
  symbol: "خروجی",
  endingQuantity: 0,
  endingWeight: null,
  endingValue: null,
  latestChange: "FullExit",
  eventPeriodEnd: ABAN.periodEndDate,
  eventPeriodEndJalali: ABAN.periodEndJalali,
  purchaseAmount: 0,
  saleAmount: 45_000_000_000,
});
const entry = fund(21, {
  symbol: "ورودی",
  latestChange: "NewEntry",
  eventPeriodEnd: MEHR.periodEndDate,
  eventPeriodEndJalali: MEHR.periodEndJalali,
  eventWeight: 0.021,
});

function card(overrides: Partial<FundHoldersCardData> = {}): FundHoldersCardData {
  return {
    symbol: "فولاد",
    companyName: "فولاد مبارکه اصفهان",
    measure: "exits",
    order: "weight",
    months: [SHAHRIVAR, MEHR, ABAN],
    requestedMonths: null,
    capped: false,
    fundsOnFile: 42,
    fundsInLatestMonth: 40,
    unresolvedNotCounted: 3,
    tiles: {
      holdersNow: 12,
      holdersAtStart: 10,
      entries: 1,
      exits: 1,
      netPurchase: -25_000_000_000,
    },
    perMonth: [
      { ...SHAHRIVAR, funds: 38, holders: 10, netPurchase: 0 },
      { ...MEHR, funds: 40, holders: 12, netPurchase: 1e10 },
      { ...ABAN, funds: 40, holders: 12, netPurchase: -3.5e10 },
    ],
    counts: { holders: 12, entries: 1, exits: 1, buyers: 12, sellers: 1 },
    holders,
    entries: [entry],
    exits: [exit],
    buyers: holders,
    sellers: [exit],
    ...overrides,
  };
}

describe("FundHoldersCard", () => {
  it("opens the asked list first and folds the others with their counts (AC-10)", () => {
    render(<FundHoldersCard data={card()} />);

    expect(listOrder("exits")).toEqual(["exits", "holders", "entries", "buyers", "sellers"]);
    expect(listOrder("overview")[0]).toBe("holders");
    expect(screen.getByRole("heading", { level: 3 })).toHaveTextContent(
      "صندوق‌ها و فولاد — سه ماه اخیر (شهریور ۱۴۰۵ تا آبان ۱۴۰۵)",
    );
    const exits = within(screen.getByTestId("fund-holders-list-exits"));
    expect(exits.getByRole("button", { name: /خروج کامل/ })).toHaveAttribute(
      "aria-expanded",
      "true",
    );
    expect(exits.getByText("خروجی")).toBeInTheDocument();
    const folded = within(screen.getByTestId("fund-holders-list-holders"));
    expect(folded.getByRole("button", { name: /صندوق‌های دارنده/ })).toHaveAttribute(
      "aria-expanded",
      "false",
    );
    expect(folded.getByText("۱۲ صندوق")).toBeInTheDocument();
    expect(folded.queryByText("صندوق0")).toBeNull();

    fireEvent.click(folded.getByRole("button", { name: /صندوق‌های دارنده/ }));
    expect(folded.getByText("صندوق0")).toBeInTheDocument();
    // Ten rows, then «همه (۱۲)»; a fund that did not file the latest month says its month.
    fireEvent.click(folded.getByRole("button", { name: "همه (۱۲)" }));
    expect(folded.getByText("نام رسمی 11")).toBeInTheDocument();
    expect(folded.getByText("تا مهر ۱۴۰۵")).toBeInTheDocument();
  });

  it("shows details on click, and the fund button sends the fund question (OQ-325)", () => {
    const onAskFund = vi.fn();
    render(<FundHoldersCard data={card()} onAskFund={onAskFund} />);

    fireEvent.click(screen.getByRole("button", { name: /^خروجی،/ }));
    const details = within(screen.getByTestId("fund-holders-details"));
    expect(details.getByText("خروج کامل")).toBeInTheDocument();
    expect(details.getByLabelText("تعداد سهم در هر ماه")).toHaveTextContent("مهر ۱۴۰۵");
    fireEvent.click(details.getByRole("button", { name: "پرتفوی کامل این صندوق" }));
    expect(onAskFund).toHaveBeenCalledWith("پرتفوی صندوق خروجی");

    fireEvent.click(details.getByRole("button", { name: "بستن جزئیات" }));
    expect(screen.queryByTestId("fund-holders-details")).toBeNull();
  });

  it("has no fund button in read-only views", () => {
    render(<FundHoldersCard data={card()} />);

    fireEvent.click(screen.getByRole("button", { name: /^خروجی،/ }));
    expect(screen.queryByRole("button", { name: "پرتفوی کامل این صندوق" })).toBeNull();
  });

  it("marks movements with colour, an icon and a word, and says the window was capped", () => {
    render(<FundHoldersCard data={card({ capped: true, requestedMonths: 12 })} />);

    expect(screen.getByText(/پاسخ برای سه ماه اخیر است؛ بیش از شش ماه/)).toBeInTheDocument();
    const net = screen.getByText("خالص خرید − فروش").closest("div")!;
    expect(net).toHaveTextContent("−۲٫۵");
    expect(net).toHaveTextContent("خالص فروش");
    expect(within(net).getByText(/−۲٫۵/).className).toContain("text-rose");
    expect(screen.getByText("گزارش‌های ماهانهٔ صندوق‌ها؛ وضعیت لحظه‌ای نیست")).toBeInTheDocument();
    expect(
      screen.getByText(/بر اساس گزارش ۴۲ صندوق؛ ۴۰ صندوق گزارش آبان ۱۴۰۵ را دارند/),
    ).toBeInTheDocument();
    expect(
      within(screen.getByTestId("fund-holders-per-month")).getAllByRole("listitem"),
    ).toHaveLength(3);
  });

  it("orders the holders' figure by the asked order", () => {
    render(<FundHoldersCard data={card({ measure: "top_holders", order: "value" })} />);

    const list = within(screen.getByTestId("fund-holders-list-holders"));
    expect(list.getByText("ارزش")).toBeInTheDocument();
    expect(list.getByRole("button", { name: /^صندوق0، ۳ میلیارد تومان$/ })).toBeInTheDocument();
  });

  it("says so when the asked list is empty, and when a list was cut", () => {
    render(
      <FundHoldersCard
        data={card({
          measure: "entries",
          entries: [],
          counts: { holders: 400, entries: 0, exits: 1, buyers: 12, sellers: 1 },
        })}
      />,
    );

    expect(screen.getByText("در این دوره صندوقی وارد این سهم نشد.")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: /صندوق‌های دارنده/ }));
    expect(screen.getByText("۱۲ صندوق از ۴۰۰ صندوق نشان داده شده است.")).toBeInTheDocument();
  });

  it("does not scroll sideways at 360 px, and the picture has no buttons and no details (AC-10)", () => {
    const { container } = render(
      <div style={{ width: 360 }}>
        <FundHoldersCard data={card()} onAskFund={vi.fn()} />
      </div>,
    );
    expect(container.innerHTML).not.toMatch(
      /min-w-\[|overflow-x-auto|overflow-x-scroll|whitespace-nowrap|w-\[\d{3,}/,
    );

    const picture = render(
      <AnswerPictureContext.Provider value={true}>
        <FundHoldersCard data={card()} onAskFund={vi.fn()} />
      </AnswerPictureContext.Provider>,
    );
    const root = within(picture.container);
    expect(root.queryAllByRole("button")).toHaveLength(0);
    expect(root.getByText("خروجی")).toBeInTheDocument();
    expect(root.queryByText("صندوق0")).toBeNull();
    expect(root.queryByTestId("fund-holders-details")).toBeNull();
  });
});

describe("BUG-169: a thin newest month", () => {
  const AZAR = { periodEndDate: "2026-12-12", periodEndJalali: "1405/09/21", isPartial: true };
  const thin = () =>
    card({
      measure: "holders",
      months: [ABAN, AZAR],
      fundsOnFile: 599,
      fundsInLatestMonth: 588,
      perMonth: [
        { ...ABAN, funds: 588, holders: 16, netPurchase: -3.7e10 },
        { ...AZAR, funds: 19, holders: 0, netPurchase: 0 },
      ],
      basis: [
        { ...ABAN, funds: 580 },
        { ...AZAR, funds: 19 },
      ],
    });

  it("names the newest full month and the partial month, and states the basis", () => {
    render(<FundHoldersCard data={thin()} />);

    expect(screen.getByRole("heading", { level: 3 })).toHaveTextContent(
      "صندوق‌ها و فولاد — آبان ۱۴۰۵ و گزارش‌های آذر ۱۴۰۵",
    );
    expect(screen.getByTestId("fund-holders-basis")).toHaveTextContent(
      "بر اساس آخرین گزارش هر صندوق (۵۹۹ صندوق): ۵۸۰ صندوق آبان ۱۴۰۵، ۱۹ صندوق آذر ۱۴۰۵. گزارش‌های آذر ۱۴۰۵ هنوز کامل نیست.",
    );
    expect(
      within(screen.getByTestId("fund-holders-per-month")).getByText("ناقص"),
    ).toBeInTheDocument();
    // One full month: no «ابتدای دوره» note.
    expect(screen.queryByText(/ابتدای دوره/)).toBeNull();
  });

  it("names a thin older month with its count", () => {
    const MEHR_THIN = { ...MEHR, isPartial: true };
    const line = fundHoldersBasisLine(
      card({
        months: [SHAHRIVAR, MEHR_THIN, ABAN],
        perMonth: [
          { ...SHAHRIVAR, funds: 300, holders: 1, netPurchase: 0 },
          { ...MEHR_THIN, funds: 27, holders: 1, netPurchase: 0 },
          { ...ABAN, funds: 588, holders: 16, netPurchase: 0 },
        ],
      }),
    );
    expect(line).toContain("گزارش مهر ۱۴۰۵ فقط برای ۲۷ صندوق ثبت شده است.");
    expect(fundHoldersBasisLine(card())).toBeNull();
  });

  it("keeps the list count and hint on one line in the picture, and hides the hint of an empty list", () => {
    const picture = render(
      <AnswerPictureContext.Provider value={true}>
        <FundHoldersCard data={thin()} />
      </AnswerPictureContext.Provider>,
    );
    const asked = within(picture.container).getByTestId("fund-holders-list-holders");
    expect(within(asked).getByText(/^۱۲ صندوق$/)).toHaveClass("whitespace-nowrap");
    expect(within(asked).getByText("وزن در دارایی صندوق")).toHaveClass("whitespace-nowrap");

    const empty = render(<FundHoldersCard data={card({ measure: "entries", entries: [] })} />);
    expect(within(empty.container).queryByText("ماه ورود · وزن")).toBeNull();
  });

  it("parses old cards without the new fields, and rejects a bad basis", () => {
    expect(parseFundHoldersCard(card())).not.toBeNull();
    expect(parseFundHoldersCard(thin())).not.toBeNull();
    expect(parseFundHoldersCard({ ...thin(), basis: [{ periodEndDate: 1 }] })).toBeNull();
    expect(parseFundHoldersCard({ ...card(), months: [{ ...ABAN, isPartial: "yes" }] })).toBeNull();
  });
});

describe("fund holders payload", () => {
  it("parses a valid card and maps it onto the chat block", () => {
    const block = mapAssistantBlock(
      { textAnswer: "صندوق‌ها و فولاد", fundHoldersCard: card() } as never,
      "",
    );
    expect(block.fundHolders?.symbol).toBe("فولاد");
    expect(fundHoldersWindowLabel(card({ months: [ABAN] }))).toBe("آبان ۱۴۰۵");
    expect(fundPortfolioQuestion(holders[11])).toBe("پرتفوی صندوق نام رسمی 11");
    expect(fundHoldersImageFileName("فولاد", "1405/08/30")).toBe("صندوق‌ها-و-فولاد-1405-08-30.png");
  });

  it("rejects an unknown shape, so the text answer is shown", () => {
    expect(parseFundHoldersCard(null)).toBeNull();
    expect(parseFundHoldersCard({ ...card(), measure: "everything" })).toBeNull();
    expect(parseFundHoldersCard({ ...card(), months: [] })).toBeNull();
    expect(parseFundHoldersCard({ ...card(), exits: [{ fundId: 1 }] })).toBeNull();
    expect(parseFundHoldersCard({ ...card(), counts: { holders: 1 } })).toBeNull();
    expect(
      parseFundHoldersCard({ ...card(), holders: [{ ...holders[0], history: [] }] }),
    ).toBeNull();
  });
});
