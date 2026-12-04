import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { FundAdminSummary } from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import {
  fundPortfolioCodalApi,
  type CodalFetchRunView,
} from "@/integrations/financial-copilot/fund-portfolio-codal-client";
import { FundsTable } from "../fund-portfolio-funds-table";

// Change 179 «funds-table-redesign».

vi.mock("@tanstack/react-router", () => ({
  Link: ({ children }: { children: React.ReactNode }) => <a href="#">{children}</a>,
}));

vi.mock("@/integrations/financial-copilot/fund-portfolio-codal-client", async (importOriginal) => {
  const actual =
    await importOriginal<
      typeof import("@/integrations/financial-copilot/fund-portfolio-codal-client")
    >();
  return {
    ...actual,
    fundPortfolioCodalApi: { ...actual.fundPortfolioCodalApi, funds: vi.fn() },
  };
});

const SYMBOLS = ["الف", "ب", "پ", "ت", "ث", "ج", "چ", "ح", "خ", "د", "ذ", "ر"];

const funds: FundAdminSummary[] = SYMBOLS.map((symbol, index) => ({
  fund: {
    fundId: `f${index}`,
    nameInReports: `صندوق ${symbol}`,
    officialName: null,
    symbol,
    tradingInstrumentId: null,
    aliases: [],
  },
  monthsOnFile: index + 1,
  lastPeriodEnd: "2026-11-21",
  lastPeriodEndJalali: "1405/08/30",
  unresolvedLinesInLastReport: index === 0 ? 4 : 0,
}));

const rowSymbols = () =>
  screen.getAllByTestId("fund-row").map((row) => within(row).getAllByRole("cell")[0].textContent);

function runView(run: Partial<CodalFetchRunView["run"]>): CodalFetchRunView {
  return {
    run: {
      id: "run-1",
      status: "Running",
      requestedBy: "admin",
      fundId: null,
      monthsBack: 1,
      createdAtUtc: "",
      startedAtUtc: null,
      finishedAtUtc: null,
      failureMessage: null,
      lettersSeen: 0,
      attachmentsSeen: 0,
      ...run,
    },
    items: [],
  };
}

describe("FundsTable", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    window.localStorage.clear();
    vi.mocked(fundPortfolioCodalApi.funds).mockResolvedValue(
      funds.map((item) => ({
        fundId: item.fund.fundId,
        symbol: item.fund.symbol,
        codalSymbol: null,
        effectiveCodalSymbol: item.fund.symbol,
      })),
    );
  });

  it("shows the total, ten rows per page and the range", () => {
    render(<FundsTable funds={funds} error={null} />);

    expect(screen.getByTestId("funds-count")).toHaveTextContent("۱۲ صندوق");
    expect(screen.getAllByTestId("fund-row")).toHaveLength(10);
    expect(screen.getByTestId("funds-range")).toHaveTextContent("نمایش ۱ تا ۱۰ از ۱۲");

    fireEvent.click(screen.getByRole("button", { name: "صفحهٔ بعد" }));
    expect(rowSymbols()).toEqual(["ذ", "ر"]);
    expect(screen.getByTestId("funds-range")).toHaveTextContent("نمایش ۱۱ تا ۱۲ از ۱۲");
    expect(screen.getByRole("button", { name: "صفحهٔ بعد" })).toBeDisabled();
  });

  it("changes the page size and remembers it", () => {
    render(<FundsTable funds={funds} error={null} />);

    fireEvent.change(screen.getByLabelText("تعداد در صفحه"), { target: { value: "25" } });

    expect(screen.getAllByTestId("fund-row")).toHaveLength(12);
    expect(screen.queryByRole("button", { name: "صفحهٔ بعد" })).toBeNull();
    expect(window.localStorage.getItem("fund-portfolio-admin:funds-page-size")).toBe("25");
  });

  it("searches and counts the matches, and sorts by a column", () => {
    render(<FundsTable funds={funds} error={null} />);

    fireEvent.change(screen.getByPlaceholderText("جست‌وجوی نماد یا نام صندوق"), {
      target: { value: "صندوق ر" },
    });
    expect(screen.getByTestId("funds-count")).toHaveTextContent("۱ از ۱۲ صندوق");
    expect(rowSymbols()).toEqual(["ر"]);

    fireEvent.change(screen.getByPlaceholderText("جست‌وجوی نماد یا نام صندوق"), {
      target: { value: "" },
    });
    fireEvent.click(screen.getByRole("button", { name: /ماه‌های ثبت‌شده/ }));
    expect(rowSymbols()[0]).toBe("ر");
  });

  it("says when nothing is stored and when the search finds nothing", () => {
    const { rerender } = render(<FundsTable funds={[]} error={null} />);
    expect(screen.getByText("هنوز گزارشی ثبت نشده است.")).toBeInTheDocument();

    rerender(<FundsTable funds={funds} error={null} />);
    fireEvent.change(screen.getByPlaceholderText("جست‌وجوی نماد یا نام صندوق"), {
      target: { value: "ناموجود" },
    });
    expect(screen.getByText("صندوقی با «ناموجود» پیدا نشد.")).toBeInTheDocument();
  });

  it("names the fund and month being fetched, marks the row, and jumps to its page", async () => {
    const view = runView({
      currentCodalSymbol: "ر",
      currentPeriodEndJalali: "1405/08/30",
      symbolsTotal: 12,
      symbolsDone: 11,
    });
    render(<FundsTable funds={funds} error={null} codalView={view} showCodal />);

    expect(screen.getByTestId("funds-codal-strip")).toHaveTextContent(
      "در حال دریافت از کدال: ر — صورت وضعیت آبان ۱۴۰۵",
    );
    expect(screen.getByTestId("funds-codal-strip")).toHaveTextContent("صندوق ۱۲ از ۱۲");
    await waitFor(() => expect(screen.getAllByText("گزارش جدیدی نبود").length).toBeGreaterThan(0));

    fireEvent.click(screen.getByRole("button", { name: "برو به صندوق در حال دریافت" }));
    const current = screen
      .getAllByTestId("fund-row")
      .find((row) => row.getAttribute("aria-current") === "true");
    expect(current).toHaveTextContent("در حال دریافت · آبان ۱۴۰۵");
  });

  it("says the run finished with its counts, and can be closed", async () => {
    const onDismiss = vi.fn();
    const view: CodalFetchRunView = {
      ...runView({ status: "Succeeded", symbolsTotal: 12, symbolsDone: 12 }),
      items: [
        {
          id: "i1",
          tracingNo: 1,
          attachmentId: "a",
          codalSymbol: "الف",
          attachmentDescription: "d",
          periodEndJalali: "1405/08/30",
          isCorrection: false,
          fundId: "f0",
          fundSymbol: "الف",
          outcome: "Imported",
          message: null,
          reportId: null,
          revision: 1,
          unresolvedCount: 0,
          letterUrl: null,
          createdAtUtc: "",
        },
      ],
    };
    render(
      <FundsTable
        funds={funds}
        error={null}
        codalView={view}
        showCodal
        onDismissCodal={onDismiss}
      />,
    );

    expect(screen.getByTestId("funds-codal-strip")).toHaveTextContent(
      "دریافت از کدال تمام شد: ۱ گزارش ثبت شد",
    );
    await act(async () => undefined);
    expect(rowSymbols()).toContain("الف");
    expect(screen.getByText("ثبت شد · آبان ۱۴۰۵")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "بستن" }));
    expect(onDismiss).toHaveBeenCalled();
  });
});
