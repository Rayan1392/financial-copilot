import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { AnswerPictureContext } from "@/components/app/answer-picture";
import { FundPortfolioCard } from "@/components/app/fund-portfolio-card";
import { FundPortfolioMonthLoaderContext } from "@/components/app/fund-portfolio-month-context";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import {
  fundShareChange,
  parseFundPortfolioCard,
  type FundPortfolioCard as FundPortfolioCardData,
  type FundPortfolioHolding,
} from "@/lib/chat/fund-portfolio";

// Feature 179 T7: the fund portfolio card (requirement 18, UI part of the story, AC-11, AC-14).

function holding(
  index: number,
  overrides: Partial<FundPortfolioHolding> = {},
): FundPortfolioHolding {
  return {
    key: `i:${index}`,
    name: `شرکت ${index}`,
    symbol: `نماد${index}`,
    isResolved: true,
    kind: "OrdinaryEquity",
    change: "Increase",
    beginningQuantity: 1_000,
    endingQuantity: 1_200,
    quantityChangePercent: 20,
    endingWeight: 0.1 - index * 0.005,
    endingValue: 48_000_000_000_000 - index * 1e12,
    purchaseAmount: 0,
    saleAmount: 0,
    bonusShares: false,
    ...overrides,
  };
}

const holdings = Array.from({ length: 12 }, (_, index) => holding(index));
holdings[3] = holding(3, { change: "Decrease", quantityChangePercent: -12.5, endingQuantity: 875 });
holdings[11] = holding(11, {
  name: "بیمه زندگی کاریزما",
  symbol: null,
  isResolved: false,
  change: "NewEntry",
  beginningQuantity: 0,
  quantityChangePercent: null,
});

function card(overrides: Partial<FundPortfolioCardData> = {}): FundPortfolioCardData {
  return {
    fundId: "11111111-1111-1111-1111-111111111111",
    reportId: "r-aban",
    fundName: "صندوق سرمایه گذاری اهرمی کاریزما",
    symbol: "اهرم",
    officialName: "اهرمی کاریزما",
    periodEndDate: "2026-11-21",
    periodEndJalali: "1405/08/30",
    periodStartJalali: "1405/07/30",
    importedAtUtc: "2026-12-02T10:00:00Z",
    months: [{ periodEndDate: "2026-11-21", periodEndJalali: "1405/08/30" }],
    totalAssets: 480_985_188_738_522,
    mix: {
      equity: 0.82,
      options: 0.01,
      fundUnits: 0,
      fixedIncome: 0.02,
      deposits: 0.1,
      other: 0.05,
    },
    holdingsCount: 104,
    topTenWeight: 0.447,
    purchases: 46_410_000_000_000,
    sales: 42_820_000_000_000,
    bonusShareLines: 1,
    counts: { newEntries: 6, fullExits: 8, increases: 41, decreases: 47, unchanged: 10 },
    newEntries: [holdings[11]],
    fullExits: [
      holding(20, {
        name: "خروج یک",
        symbol: "خروج۱",
        change: "FullExit",
        endingQuantity: 0,
        endingWeight: null,
        saleAmount: 1e12,
      }),
    ],
    topPurchases: [holding(1, { purchaseAmount: 2e12 })],
    topSales: [holding(3, { saleAmount: 3e12 })],
    holdings,
    unresolvedCount: 1,
    previousMonth: { status: "none", mismatches: 0 },
    ...overrides,
  };
}

const twoMonths = card({
  months: [
    { periodEndDate: "2026-11-21", periodEndJalali: "1405/08/30" },
    { periodEndDate: "2026-10-22", periodEndJalali: "1405/07/30" },
  ],
});

describe("FundPortfolioCard", () => {
  it("shows the summary figures in میلیارد تومان with Persian digits (AC-11)", () => {
    render(<FundPortfolioCard data={card()} />);

    const root = screen.getByTestId("fund-portfolio-card");
    expect(root).toHaveTextContent("پرتفوی صندوق اهرم — آبان ۱۴۰۵");
    expect(root).toHaveTextContent("۴۸٬۰۹۹");
    expect(root).toHaveTextContent("۴٬۶۴۱ میلیارد تومان");
    expect(root).toHaveTextContent("فروش ۴٬۲۸۲ میلیارد تومان");
    expect(root).toHaveTextContent("۴۴٫۷٪");
    expect(root).toHaveTextContent("گزارش ماهانهٔ صندوق، منتهی به ۱۴۰۵/۰۸/۳۰؛ وضعیت لحظه‌ای نیست");
    expect(root).toHaveTextContent("سهام جایزهٔ افزایش سرمایه");
    // One month only: no month chips.
    expect(screen.queryByRole("group", { name: "ماه گزارش" })).toBeNull();
  });

  it("shows the top ten, then every holding on request", () => {
    render(<FundPortfolioCard data={card()} />);

    const rows = (title: string) => screen.getByText(title).nextElementSibling!.children.length;
    expect(rows("ده نماد اول")).toBe(10);
    fireEvent.click(screen.getByRole("button", { name: "نمایش همهٔ ۱۲ نماد" }));
    expect(rows("همهٔ نمادها (۱۲)")).toBe(12);
    // An unresolved line keeps its report name and the «نام گزارش» tag.
    expect(screen.getAllByText("نام گزارش").length).toBeGreaterThan(0);
  });

  it("uses the counters as filters", () => {
    render(<FundPortfolioCard data={card()} />);

    const decrease = screen.getByRole("button", { name: /۴۷\s*کاهش/ });
    fireEvent.click(decrease);
    expect(decrease).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByText("کاهش (۱)")).toBeInTheDocument();
    expect(screen.queryByText("بیشترین خرید و فروش ماه")).toBeNull();
    fireEvent.click(decrease);
    expect(screen.getByText("بیشترین خرید و فروش ماه")).toBeInTheDocument();
  });

  describe("changes board (change changes-board)", () => {
    const exits = Array.from({ length: 8 }, (_, index) =>
      holding(30 + index, {
        name: `خروج ${index}`,
        symbol: `خروج${index}`,
        change: "FullExit",
        endingQuantity: 0,
        endingWeight: null,
        endingValue: null,
        saleAmount: (8 - index) * 1e12,
      }),
    );

    it("shows entries and exits side by side with their counts and large symbol buttons (AC-01)", () => {
      render(<FundPortfolioCard data={card()} />);

      expect(screen.getByText("ورود به پرتفوی")).toBeInTheDocument();
      expect(screen.getByText("۶ نماد")).toBeInTheDocument();
      expect(screen.getByText("۸ نماد")).toBeInTheDocument();
      const exit = screen.getByRole("button", { name: /^خروج۱، خروج کامل، ۱۰۰ میلیارد تومان$/ });
      expect(exit).toHaveAttribute("aria-expanded", "false");
      expect(within(exit).getByText("خروج۱").className).toContain("text-[17px]");
      // The unresolved entry keeps its report name and tag inside the board.
      expect(screen.getByRole("button", { name: /^بیمه زندگی کاریزما، ورود، / })).toHaveTextContent(
        "نام گزارش",
      );
    });

    it("draws the purchases and sales on one scale (AC-02)", () => {
      render(<FundPortfolioCard data={card()} />);

      const bars = within(screen.getByTestId("fund-portfolio-flow")).getAllByTestId(
        "fund-portfolio-flow-bar",
      );
      // Purchase 2e12, sale 3e12: the sale has the full bar, the purchase two thirds of it.
      const widths = bars.map((bar) => parseFloat(bar.style.width));
      expect(widths[0]).toBeCloseTo(66.67, 1);
      expect(widths[1]).toBe(100);
    });

    it("opens the details of a symbol and closes them by click, button or Esc (AC-03)", () => {
      render(<FundPortfolioCard data={card()} />);

      const exit = screen.getByRole("button", { name: /^خروج۱،/ });
      fireEvent.click(exit);
      const details = screen.getByRole("region", { name: "جزئیات خروج۱" });
      expect(exit).toHaveAttribute("aria-expanded", "true");
      expect(details).toHaveTextContent("خروج کامل");
      expect(details).toHaveTextContent("خروج یک");
      expect(details).toHaveTextContent("۱٬۰۰۰ ← ۰");
      expect(details).toHaveTextContent("۱۰۰ میلیارد تومان");

      fireEvent.click(exit);
      expect(screen.queryByTestId("fund-portfolio-details")).toBeNull();

      fireEvent.click(exit);
      fireEvent.click(screen.getByRole("button", { name: "بستن جزئیات" }));
      expect(screen.queryByTestId("fund-portfolio-details")).toBeNull();

      fireEvent.click(exit);
      fireEvent.keyDown(screen.getByTestId("fund-portfolio-details"), { key: "Escape" });
      expect(screen.queryByTestId("fund-portfolio-details")).toBeNull();
    });

    it("opens one panel at a time, and a filter closes it", () => {
      render(<FundPortfolioCard data={card()} />);

      fireEvent.click(screen.getByRole("button", { name: /^خروج۱،/ }));
      fireEvent.click(screen.getByRole("button", { name: /^نماد3، فروش،/ }));
      expect(screen.getAllByTestId("fund-portfolio-details")).toHaveLength(1);
      expect(screen.getByRole("region", { name: "جزئیات نماد3" })).toHaveTextContent("افزایش");

      fireEvent.click(screen.getByRole("button", { name: /۴۷\s*کاهش/ }));
      expect(screen.queryByTestId("fund-portfolio-details")).toBeNull();
    });

    it("shows six symbols of a long column and «همه (n)» turns on its filter (AC-04)", () => {
      render(<FundPortfolioCard data={card({ fullExits: exits })} />);

      expect(screen.getAllByRole("button", { name: /، خروج کامل، / })).toHaveLength(6);
      fireEvent.click(screen.getByRole("button", { name: "همه (۸)" }));
      expect(screen.getByRole("button", { name: /۸\s*خروج/ })).toHaveAttribute(
        "aria-pressed",
        "true",
      );
      expect(screen.getByText("خروج کامل (۸)")).toBeInTheDocument();
      expect(screen.getAllByRole("button", { name: /، خروج کامل، / })).toHaveLength(8);
    });

    it("says so when a column is empty", () => {
      render(<FundPortfolioCard data={card({ newEntries: [] })} />);

      expect(screen.getByText("این ماه نماد تازه‌ای وارد نشد.")).toBeInTheDocument();
    });

    it("the picture lists every exit, with no buttons and no details (AC-05)", () => {
      const picture = render(
        <AnswerPictureContext.Provider value={true}>
          <FundPortfolioCard data={card({ fullExits: exits })} />
        </AnswerPictureContext.Provider>,
      );
      const root = within(picture.container);
      expect(root.queryAllByRole("button")).toHaveLength(0);
      expect(root.getByText("خروج7")).toBeInTheDocument();
      expect(root.queryByTestId("fund-portfolio-details")).toBeNull();
    });
  });

  it("marks a change with sign, colour and a word for screen readers", () => {
    render(<FundPortfolioCard data={card()} />);

    expect(fundShareChange(-12.5)).toBe("−۱۲٫۵٪");
    expect(fundShareChange(20)).toBe("+۲۰٫۰٪");
    const change = screen.getAllByText("−۱۲٫۵٪")[0];
    expect(change.className).toContain("text-rose");
    expect(change).toHaveTextContent("کاهش تعداد سهم");
  });

  it("loads another month through the loader and hands the card to the message (requirement 20)", async () => {
    const mehr = card({
      periodEndDate: "2026-10-22",
      periodEndJalali: "1405/07/30",
      months: twoMonths.months,
    });
    const loader = vi.fn().mockResolvedValue({ ok: true, card: mehr });
    const onDataChange = vi.fn();
    render(
      <FundPortfolioMonthLoaderContext.Provider value={loader}>
        <FundPortfolioCard data={twoMonths} onDataChange={onDataChange} />
      </FundPortfolioMonthLoaderContext.Provider>,
    );

    const chips = within(screen.getByRole("group", { name: "ماه گزارش" }));
    expect(chips.getByRole("button", { name: "آبان ۱۴۰۵" })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
    fireEvent.click(chips.getByRole("button", { name: "مهر ۱۴۰۵" }));

    await waitFor(() => expect(onDataChange).toHaveBeenCalledWith(mehr));
    expect(loader).toHaveBeenCalledWith(twoMonths.fundId, "2026-10-22");
  });

  it("says so when a month cannot be loaded", async () => {
    const loader = vi.fn().mockResolvedValue({ ok: false, code: "failed" });
    render(
      <FundPortfolioMonthLoaderContext.Provider value={loader}>
        <FundPortfolioCard data={twoMonths} onDataChange={vi.fn()} />
      </FundPortfolioMonthLoaderContext.Provider>,
    );

    fireEvent.click(screen.getByRole("button", { name: "مهر ۱۴۰۵" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("بارگذاری این ماه انجام نشد");
  });

  it("names the months without buttons when no loader is given (read-only views)", () => {
    render(<FundPortfolioCard data={twoMonths} onDataChange={vi.fn()} />);

    const chips = within(screen.getByRole("group", { name: "ماه گزارش" }));
    expect(chips.queryAllByRole("button")).toHaveLength(0);
    expect(chips.getByText("مهر ۱۴۰۵")).toBeInTheDocument();
  });

  it("does not scroll sideways at 360 px and the picture shows every holding without controls (AC-14)", () => {
    const { container } = render(
      <div style={{ width: 360 }}>
        <FundPortfolioCard data={twoMonths} />
      </div>,
    );
    expect(container.innerHTML).not.toMatch(
      /min-w-\[|overflow-x-auto|overflow-x-scroll|whitespace-nowrap|w-\[\d{3,}/,
    );

    const picture = render(
      <AnswerPictureContext.Provider value={true}>
        <FundPortfolioCard data={twoMonths} onDataChange={vi.fn()} />
      </AnswerPictureContext.Provider>,
    );
    const root = within(picture.container);
    expect(root.queryAllByRole("button")).toHaveLength(0);
    expect(root.queryByText("همهٔ نمادها (۱۲)")).toBeNull();
  });

  describe("picture (change picture-top-part)", () => {
    const renderPicture = (data: FundPortfolioCardData) =>
      within(
        render(
          <AnswerPictureContext.Provider value={true}>
            <FundPortfolioCard data={data} onDataChange={vi.fn()} />
          </AnswerPictureContext.Provider>,
        ).container,
      );

    it("keeps the top part and draws the four change boxes with every symbol (AC-01)", () => {
      const root = renderPicture(card());

      expect(root.getByText("کل دارایی‌ها")).toBeInTheDocument();
      expect(root.getByText("ترکیب دارایی‌ها")).toBeInTheDocument();
      expect(root.getByRole("group", { name: "فیلتر تغییرات" })).toBeInTheDocument();
      // Ten increases and one decrease in the fixture, each in its own box.
      expect(root.getByText("ورود (۱)")).toBeInTheDocument();
      expect(root.getByText("خروج کامل (۱)")).toBeInTheDocument();
      expect(root.getByText("افزایش (۱۰)")).toBeInTheDocument();
      expect(root.getByText("کاهش (۱)")).toBeInTheDocument();
      expect(root.getByText("نماد10")).toBeInTheDocument();
      expect(root.getByText("خروج۱")).toBeInTheDocument();
      expect(root.queryByText("ورود به پرتفوی")).toBeNull();
      expect(root.queryByText("بیشترین خرید و فروش ماه")).toBeNull();
      expect(root.queryByText("ده نماد اول")).toBeNull();
      expect(root.queryByText(/همهٔ نمادها/)).toBeNull();
      expect(root.getByText(/گزارش ماهانهٔ صندوق، منتهی به/)).toBeInTheDocument();
    });

    it("draws no box for a kind without symbols, and no buttons (AC-02, AC-03)", () => {
      const root = renderPicture(card({ fullExits: [] }));

      expect(root.queryByText(/^خروج کامل \(/)).toBeNull();
      expect(root.getByText("ورود (۱)")).toBeInTheDocument();
      expect(root.queryAllByRole("button")).toHaveLength(0);
    });
  });
});

describe("fund portfolio payload", () => {
  it("parses a valid card and maps it onto the chat block", () => {
    const block = mapAssistantBlock(
      { textAnswer: "پرتفوی صندوق اهرم", fundPortfolioCard: card() } as never,
      "",
    );
    expect(block.fundPortfolio?.symbol).toBe("اهرم");
  });

  it("rejects an unknown shape, so the text answer is shown", () => {
    expect(parseFundPortfolioCard(null)).toBeNull();
    // Feature 209: the one-fund total assets answer shows its sentence, not the card.
    expect(parseFundPortfolioCard({ ...card(), totalAssetsOnly: true })).toBeNull();
    expect(parseFundPortfolioCard({ ...card(), totalAssetsOnly: false })).not.toBeNull();
    expect(parseFundPortfolioCard({ ...card(), holdings: [{ key: 1 }] })).toBeNull();
    expect(
      parseFundPortfolioCard({ ...card(), previousMonth: { status: "later", mismatches: 0 } }),
    ).toBeNull();
  });
});

describe("FundPortfolioCard — portfolio accuracy (BUG-107)", () => {
  const rights = holding(30, {
    key: "i:30|rights",
    name: "گلتاش (تقدم)",
    symbol: "شگلح",
    kind: "PreemptiveRight",
    change: "NewEntry",
    beginningQuantity: 0,
    endingQuantity: 57_000_000,
    quantityChangePercent: null,
    endingWeight: 0.0004,
    issuerKey: "issuer:GOLG",
  });
  const bonus = holding(31, {
    name: "رپویا",
    symbol: "رپویا",
    change: "Increase",
    beginningQuantity: 100_000,
    endingQuantity: 1_400_000,
    quantityChangePercent: 1300,
    capitalIncreaseQuantity: 1_300_000,
    cause: "CorporateAction",
    endState: "Increase",
    tradeChangePercent: 0,
  });
  const closed = holding(32, {
    name: "گهرزمین",
    symbol: "کگهر",
    change: "Unchanged",
    beginningQuantity: 0,
    endingQuantity: 0,
    endingWeight: null,
    purchaseAmount: 12_000_000_000,
    saleAmount: 12_500_000_000,
    endState: "ClosedWithinPeriod",
  });

  const accurate = card({
    mix: { ...card().mix, equityIncludesRights: true },
    holdings: [...holdings.slice(0, 9), rights, bonus],
    instrumentConcentration: { count: 34, topTenWeight: 0.6426 },
    issuerConcentration: { count: 33, topTenWeight: 0.661 },
    closedWithinPeriod: {
      count: 1,
      purchases: 12_000_000_000,
      sales: 12_500_000_000,
      items: [closed],
    },
    dataQuality: [{ name: "x", code: "ROW_NOT_RECONCILED", difference: 3 }],
  });

  it("shows both concentrations, the rights label, closed trades and a tiny weight as «کمتر از ۰٫۱٪»", () => {
    render(<FundPortfolioCard data={accurate} />);
    const root = screen.getByTestId("fund-portfolio-card");

    expect(root).toHaveTextContent("تمرکز بر اساس نماد۳۴ نمادده نماد اول ۶۴٫۳٪");
    expect(root).toHaveTextContent("تمرکز بر اساس شرکت ناشر۳۳ ناشرده ناشر اول ۶۶٫۱٪");
    expect(root).toHaveTextContent("سهام و حق تقدم");
    expect(root).toHaveTextContent("کمتر از ۰٫۱٪");
    expect(root).toHaveTextContent("اعداد ۱ ردیف در خود گزارش با هم نمی‌خواند");

    const trades = screen.getByTestId("fund-portfolio-closed-trades");
    expect(trades).toHaveTextContent("معاملات بسته‌شده طی دوره (۱ نماد)");
    expect(trades).toHaveTextContent("خالص جریان معاملاتی ۵۰ میلیون تومان (سود قطعی نیست)");
    expect(trades).toHaveTextContent("کگهر");
  });

  it("tags a capital-increase-only change instead of colouring it as buying", () => {
    render(<FundPortfolioCard data={accurate} />);
    fireEvent.click(screen.getByRole("button", { name: /نمایش همهٔ/ }));

    const row = screen.getAllByText("رپویا")[0].closest("li");
    expect(row).not.toBeNull();
    expect(row!).toHaveTextContent("افزایش سرمایه");
  });

  it("keeps the old «سهام» label and one concentration for cards stored before the change", () => {
    render(<FundPortfolioCard data={card()} />);
    const root = screen.getByTestId("fund-portfolio-card");

    expect(root).not.toHaveTextContent("سهام و حق تقدم");
    expect(root).not.toHaveTextContent("تمرکز بر اساس شرکت ناشر");
    expect(screen.queryByTestId("fund-portfolio-closed-trades")).toBeNull();
  });

  // BUG-110: commodity certificates are their own bucket; a report whose items miss the workbook totals says so.
  it("shows the commodity bucket and list, and the completeness note only when the totals do not add up", () => {
    const withCommodity = card({
      mix: { ...card().mix, other: 0.02, commodityCertificates: 0.03 },
      commodityCertificates: [
        holding(30, {
          name: "گواهی سپرده شمش طلا",
          symbol: "طلا",
          kind: "CommodityCertificate",
          endingWeight: 0.03,
        }),
      ],
    });
    const { unmount } = render(<FundPortfolioCard data={withCommodity} />);

    const root = screen.getByTestId("fund-portfolio-card");
    expect(screen.getAllByText("گواهی سپرده کالایی").length).toBeGreaterThan(0);
    expect(root).toHaveTextContent("گواهی سپرده کالاییطلا۳٫۰٪");
    expect(screen.queryByRole("note")).toBeNull();
    unmount();

    render(<FundPortfolioCard data={card({ completenessIssues: ["SECTION_TOTAL_MISMATCH"] })} />);
    expect(screen.getByRole("note")).toHaveTextContent("با جمع کل فایل کدال نمی‌خواند");
  });
});
