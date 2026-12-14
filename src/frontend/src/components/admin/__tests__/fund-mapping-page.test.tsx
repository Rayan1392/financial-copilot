import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type {
  FundMappingFundsPage,
  FundSecuritiesPage,
  FundSecurityDetail,
  FundSecurityPreview,
  FundSecurityRow,
} from "@/integrations/financial-copilot/fund-mapping-client";

const listMappingFunds = vi.fn<(filter: unknown) => Promise<FundMappingFundsPage>>();
const listMappingSecurities = vi.fn<(filter: unknown) => Promise<FundSecuritiesPage>>();
const getMappingSecurity = vi.fn<(name: string) => Promise<FundSecurityDetail>>();
const previewSecurityDecision = vi.fn<(decision: unknown) => Promise<FundSecurityPreview>>();
const applySecurityDecision = vi.fn<(decision: unknown) => Promise<FundSecurityPreview>>();
const unlinkFund = vi.fn();

vi.mock("@tanstack/react-router", () => ({
  Link: ({ children, className }: { children: React.ReactNode; className?: string }) => (
    <a className={className}>{children}</a>
  ),
}));

vi.mock("@/integrations/financial-copilot/fund-mapping-client", async (importOriginal) => ({
  ...(await importOriginal<object>()),
  listMappingFunds: (filter: unknown) => listMappingFunds(filter),
  listMappingSecurities: (filter: unknown) => listMappingSecurities(filter),
  getMappingSecurity: (name: string) => getMappingSecurity(name),
  previewSecurityDecision: (decision: unknown) => previewSecurityDecision(decision),
  applySecurityDecision: (decision: unknown) => applySecurityDecision(decision),
  unlinkFund: (fundId: string) => unlinkFund(fundId),
}));

const { FundMappingPage } = await import("../fund-mapping-page");
const { previewSentence } = await import("@/lib/fund-portfolio/fund-mapping");
const { securitiesQuery } = await import("@/integrations/financial-copilot/fund-mapping-client");

function security(overrides: Partial<FundSecurityRow> = {}): FundSecurityRow {
  return {
    normalizedName: "فولاد مبارکه اصفهان",
    rawSample: "فولاد مبارکه اصفهان",
    tradingInstrumentId: "i1",
    symbol: "فولاد",
    instrumentName: "فولاد مبارکه اصفهان",
    source: "Automatic",
    instrumentCount: 2,
    funds: 12,
    lines: 40,
    latestPeriodEndJalali: "1405/08/30",
    version: 0,
    inheritedDecision: false,
    ...overrides,
  };
}

const preview: FundSecurityPreview = {
  names: ["فولاد مبارکه اصفهان"],
  counts: { lines: 40, snapshots: 38, reports: 20, funds: 12 },
  groups: [
    {
      fromInstrumentId: "i1",
      fromSymbol: "فولاد",
      toInstrumentId: null,
      toSymbol: null,
      lines: 40,
    },
  ],
};

function fundsPage(): FundMappingFundsPage {
  return {
    total: 1,
    page: 1,
    pageSize: 50,
    statusCounts: { Mapped: 1 },
    items: [
      {
        fundId: "f1",
        nameInReports: "صندوق اهرمی مفید",
        officialName: null,
        symbol: "اهرم",
        codalSymbol: null,
        tradingInstrumentId: "t1",
        instrumentName: "صندوق اهرمی مفید",
        isin: "IRTKAHRM0001",
        status: "Mapped",
        monthsOnFile: 8,
        lastPeriodEndJalali: "1405/08/30",
        aliases: [],
      },
    ],
  };
}

afterEach(() => vi.clearAllMocks());

describe("FundMappingPage (Feature 206)", () => {
  it("lists funds with their status and unlinks one after confirmation", async () => {
    listMappingFunds.mockResolvedValue(fundsPage());
    listMappingSecurities.mockResolvedValue({
      total: 0,
      page: 1,
      pageSize: 50,
      items: [],
      sourceCounts: {},
    });
    unlinkFund.mockResolvedValue({
      ...fundsPage().items[0],
      symbol: null,
      tradingInstrumentId: null,
      codalSymbol: "اهرم",
      status: "Unlisted",
    });
    render(<FundMappingPage />);

    fireEvent.click((await screen.findAllByText("صندوق اهرمی مفید"))[0]);
    const sheet = await screen.findByRole("dialog");
    fireEvent.click(within(sheet).getByRole("button", { name: "حذف نگاشت" }));
    const confirm = await screen.findByRole("alertdialog");
    fireEvent.click(within(confirm).getByRole("button", { name: "حذف نگاشت" }));
    await waitFor(() => expect(unlinkFund).toHaveBeenCalledWith("f1"));
    expect(await screen.findByText("نگاشت صندوق برداشته شد.")).toBeInTheDocument();
  });

  it("previews taking an automatic mapping off and applies it with the version it read", async () => {
    listMappingFunds.mockResolvedValue(fundsPage());
    const row = security();
    listMappingSecurities.mockResolvedValue({
      total: 1,
      page: 1,
      pageSize: 50,
      items: [row],
      sourceCounts: { Automatic: 1, Multiple: 1 },
    });
    getMappingSecurity.mockResolvedValue({
      row,
      decidedBy: null,
      decidedAtUtc: null,
      holders: [],
      variants: [],
    });
    previewSecurityDecision.mockResolvedValue(preview);
    applySecurityDecision.mockResolvedValue(preview);
    render(<FundMappingPage />);

    fireEvent.mouseDown(screen.getByRole("tab", { name: "اقلام پرتفوی صندوق‌ها" }));
    fireEvent.click(screen.getByRole("tab", { name: "اقلام پرتفوی صندوق‌ها" }));
    fireEvent.click(await screen.findByRole("button", { name: "فولاد مبارکه اصفهان" }));
    const sheet = await screen.findByRole("dialog");
    await within(sheet).findByText("خودکار");
    expect(within(sheet).getByRole("button", { name: "بازگشت به تطبیق خودکار" })).toBeDisabled();

    fireEvent.click(within(sheet).getByRole("button", { name: "حذف نگاشت" }));
    await waitFor(() =>
      expect(previewSecurityDecision).toHaveBeenCalledWith({
        name: "فولاد مبارکه اصفهان",
        kind: "Unmapped",
        tradingInstrumentId: null,
        expectedVersion: 0,
      }),
    );
    expect(await within(sheet).findByText(previewSentence(preview))).toBeInTheDocument();
    fireEvent.click(within(sheet).getByRole("button", { name: "تأیید و اعمال" }));
    await waitFor(() => expect(applySecurityDecision).toHaveBeenCalledTimes(1));
    expect(await within(sheet).findByText(/حذف نگاشت ثبت شد/)).toBeInTheDocument();
  });
});

describe("fund mapping helpers", () => {
  it("writes the preview sentence in Persian digits", () => {
    expect(previewSentence(preview)).toBe(
      "۴۰ ردیف در ۲۰ گزارش از ۱۲ صندوق تغییر می‌کند: فولاد ← بی‌نماد (۴۰)",
    );
    expect(
      previewSentence({
        names: ["x"],
        counts: { lines: 0, snapshots: 0, reports: 0, funds: 0 },
        groups: [],
      }),
    ).toMatch(/هیچ ردیف/);
  });

  it("builds the securities query from the filters", () => {
    expect(
      securitiesQuery({
        source: "Unmapped",
        multiple: true,
        search: " فولاد ",
        page: 2,
        pageSize: 50,
      }),
    ).toBe("page=2&pageSize=50&source=Unmapped&multiple=true&q=%D9%81%D9%88%D9%84%D8%A7%D8%AF");
  });
});
