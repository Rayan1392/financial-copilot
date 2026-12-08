import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import {
  fundPortfolioCodalApi,
  type CodalFetchRunView,
} from "@/integrations/financial-copilot/fund-portfolio-codal-client";
import { CodalFetchPanel } from "../codal-fetch-panel";
import { CodalSymbolEditor } from "../codal-symbol-editor";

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
    fundPortfolioCodalApi: {
      latest: vi.fn(),
      run: vi.fn(),
      start: vi.fn(),
      funds: vi.fn(),
      schedule: vi.fn(),
      setCodalSymbol: vi.fn(),
      assign: vi.fn(),
    },
  };
});

const fund = {
  fund: {
    fundId: "fund-1",
    nameInReports: "صندوق سرمایه گذاری بخشی صنایع سورنا",
    officialName: null,
    symbol: "سورنافود",
    tradingInstrumentId: "i-1",
    aliases: [],
  },
  monthsOnFile: 1,
  lastPeriodEnd: "2026-11-21",
  lastPeriodEndJalali: "1405/08/30",
  unresolvedLinesInLastReport: 0,
};

function run(
  status: CodalFetchRunView["run"]["status"],
  items: CodalFetchRunView["items"] = [],
): CodalFetchRunView {
  return {
    run: {
      id: "run-1",
      status,
      requestedBy: "admin",
      fundId: null,
      monthsBack: 1,
      createdAtUtc: "2026-12-04T08:00:00Z",
      startedAtUtc: null,
      finishedAtUtc: null,
      failureMessage: null,
      lettersSeen: 1,
      attachmentsSeen: items.length,
    },
    items,
  };
}

const item = (outcome: CodalFetchRunView["items"][number]["outcome"], symbol: string | null) => ({
  id: `item-${outcome}`,
  tracingNo: 1645889,
  attachmentId: outcome,
  codalSymbol: "رویین",
  attachmentDescription: `صورت وضعیت پرتفوی - نماد ${symbol ?? "؟"}`,
  periodEndJalali: "1405/08/30",
  isCorrection: false,
  fundId: outcome === "Imported" ? "fund-1" : null,
  fundSymbol: symbol,
  outcome,
  message: outcome === "FundNotRegistered" ? "صندوقی با نماد «امگا» ثبت نشده است" : null,
  reportId: null,
  revision: 1,
  unresolvedCount: outcome === "Imported" ? 3 : null,
  letterUrl: "https://www.codal.ir/Reports/Attachment.aspx?LetterSerial=x",
  createdAtUtc: "2026-12-04T08:00:05Z",
});

describe("CodalFetchPanel", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.useRealTimers();
    vi.mocked(fundPortfolioCodalApi.schedule).mockResolvedValue({
      enabled: false,
      firstDay: 5,
      lastDay: 25,
      hourTehran: 10,
    });
  });

  it("starts a run for the chosen range and fund, then shows each workbook's outcome", async () => {
    vi.mocked(fundPortfolioCodalApi.latest).mockResolvedValue(undefined as never);
    vi.mocked(fundPortfolioCodalApi.start).mockResolvedValue(run("Queued").run);
    vi.mocked(fundPortfolioCodalApi.run).mockResolvedValue(
      run("Succeeded", [item("Imported", "سورنافود"), item("FundNotRegistered", "امگا")]),
    );
    const onImported = vi.fn();
    vi.useFakeTimers({ shouldAdvanceTime: true });
    render(<CodalFetchPanel funds={[fund]} onImported={onImported} />);

    fireEvent.change(screen.getByRole("combobox", { name: "بازهٔ دریافت" }), {
      target: { value: "3" },
    });
    fireEvent.change(screen.getByRole("combobox", { name: "صندوق‌های دریافت" }), {
      target: { value: "fund-1" },
    });
    fireEvent.click(screen.getByRole("button", { name: "دریافت از کدال" }));

    await waitFor(() =>
      expect(fundPortfolioCodalApi.start).toHaveBeenCalledWith({ fundId: "fund-1", monthsBack: 3 }),
    );
    expect(await screen.findByText("در صف")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "دریافت از کدال" })).toBeDisabled();

    await vi.advanceTimersByTimeAsync(3100);
    expect(await screen.findByText("تمام شد")).toBeInTheDocument();
    expect(screen.getByText("ثبت شد")).toBeInTheDocument();
    expect(screen.getByText("صندوق ثبت نشده")).toBeInTheDocument();
    expect(screen.getByText("صندوقی با نماد «امگا» ثبت نشده است")).toBeInTheDocument();
    expect(onImported).toHaveBeenCalledTimes(1);
    vi.useRealTimers();
  });

  it("BUG-127: lets the admin choose the fund of a review row and shows the stored result", async () => {
    const review = {
      ...item("FundNotDetected", null),
      message: "۲ پیوست؛ نامشخص: پیوست ۱، پیوست ۲؛ نماد «رزگلد» در ۲ پیوست پیدا شد",
    };
    vi.mocked(fundPortfolioCodalApi.latest).mockResolvedValue(
      run("Succeeded", [item("Imported", "سورنافود"), review]),
    );
    vi.mocked(fundPortfolioCodalApi.assign).mockResolvedValue({
      ...review,
      outcome: "Replaced",
      fundId: "fund-1",
      fundSymbol: "سورنافود",
      message: "ثبت دستی توسط ادمین",
    });
    const onImported = vi.fn();
    render(<CodalFetchPanel funds={[fund]} onImported={onImported} />);

    // Only the review row offers the choice.
    fireEvent.click(await screen.findByRole("button", { name: "انتخاب صندوق" }));
    expect(screen.queryAllByRole("button", { name: "انتخاب صندوق" })).toHaveLength(0);
    fireEvent.change(screen.getByRole("textbox", { name: "جست‌وجوی صندوق" }), {
      target: { value: "سورنا" },
    });
    fireEvent.change(screen.getByRole("combobox", { name: "صندوق این پیوست" }), {
      target: { value: "fund-1" },
    });
    fireEvent.click(screen.getByRole("button", { name: "ثبت" }));

    await waitFor(() =>
      expect(fundPortfolioCodalApi.assign).toHaveBeenCalledWith("item-FundNotDetected", "fund-1"),
    );
    expect(await screen.findByText("جایگزین شد (اصلاحیه)")).toBeInTheDocument();
    expect(screen.getByText("ثبت دستی توسط ادمین")).toBeInTheDocument();
    expect(screen.queryByTestId("codal-assign")).not.toBeInTheDocument();
    expect(onImported).toHaveBeenCalledTimes(1);
  });

  it("shows the server's refusal when the fetch is switched off", async () => {
    vi.mocked(fundPortfolioCodalApi.latest).mockResolvedValue(undefined as never);
    vi.mocked(fundPortfolioCodalApi.start).mockRejectedValue(
      new FinancialCopilotApiError(
        "دریافت از کدال روی این سرور خاموش است",
        503,
        undefined,
        undefined,
        "CODAL_FETCH_DISABLED",
      ),
    );
    render(<CodalFetchPanel funds={[fund]} />);

    fireEvent.click(screen.getByRole("button", { name: "دریافت از کدال" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("خاموش");
  });

  it("shows why a run stopped", async () => {
    vi.mocked(fundPortfolioCodalApi.latest).mockResolvedValue({
      ...run("Failed"),
      run: { ...run("Failed").run, failureMessage: "کدال درخواست‌ها را رد کرد" },
    });
    render(<CodalFetchPanel funds={[fund]} />);

    expect(await screen.findByText("متوقف شد")).toBeInTheDocument();
    expect(screen.getByText("کدال درخواست‌ها را رد کرد")).toBeInTheDocument();
  });

  it("lists a letter Codal did not give, with its fund, month and reason, under a partial success (BUG-104)", async () => {
    const failed = {
      ...item("AttachmentsUnavailable", "داریوش"),
      attachmentId: "",
      attachmentDescription: "صورت وضعیت پورتفوی منتهی به ۱۴۰۵/۰۸/۳۰",
      message: "پاسخ کدال شکل مورد انتظار را نداشت.",
    };
    const view = run("PartialSuccess", [item("Imported", "سورنافود"), failed]);
    vi.mocked(fundPortfolioCodalApi.latest).mockResolvedValue({
      ...view,
      run: { ...view.run, failureMessage: "1 مورد از کدال دریافت نشد" },
    });
    render(<CodalFetchPanel funds={[fund]} />);

    expect(await screen.findByText("تمام شد با خطا")).toBeInTheDocument();
    expect(screen.getByText("فهرست پیوست‌ها دریافت نشد")).toHaveClass("text-destructive");
    expect(screen.getByText("پاسخ کدال شکل مورد انتظار را نداشت.")).toBeInTheDocument();
    expect(screen.getByText("داریوش")).toBeInTheDocument();
    expect(screen.getByText(/نیازمند بررسی/)).toBeInTheDocument();
  });
});

describe("CodalFetchPanel over Codal's list (codal-fetch-skip-stored)", () => {
  it("counts the letters already received instead of listing them, and shows the list pages read", async () => {
    const skipped = (n: number) => ({
      ...item("AlreadyStored", `صندوق${n}`),
      id: `skipped-${n}`,
      message: "گزارش 1405/08/30 قبلاً ثبت شده است.",
    });
    const view = run("Succeeded", [item("Imported", "سورنافود"), skipped(1), skipped(2)]);
    vi.mocked(fundPortfolioCodalApi.latest).mockResolvedValue({
      ...view,
      run: { ...view.run, pagesRead: 3 },
    });
    render(<CodalFetchPanel funds={[fund]} />);

    expect(await screen.findByText("۲ از قبل دریافت شده")).toBeInTheDocument();
    expect(screen.getByText(/۳ صفحهٔ فهرست/)).toBeInTheDocument();
    expect(screen.queryByText("صندوق1")).not.toBeInTheDocument();
    expect(screen.getByText("ثبت شد")).toBeInTheDocument();
    expect(screen.getByText(/فهرست گزارش‌های «صورت وضعیت پورتفوی» خود کدال/)).toBeInTheDocument();
  });
});

describe("CodalFetchPanel schedule (codal-fetch-schedule)", () => {
  it("shows the daily window and marks a scheduled run as automatic", async () => {
    vi.mocked(fundPortfolioCodalApi.schedule).mockResolvedValue({
      enabled: true,
      firstDay: 5,
      lastDay: 25,
      hourTehran: 10,
    });
    vi.mocked(fundPortfolioCodalApi.latest).mockResolvedValue({
      ...run("Succeeded"),
      run: { ...run("Succeeded").run, requestedBy: "schedule" },
    });
    render(<CodalFetchPanel funds={[fund]} />);

    expect(
      await screen.findByText("اجرای خودکار: هر روز از ۵ تا ۲۵ ماه، از ساعت ۱۰"),
    ).toBeInTheDocument();
    expect(await screen.findByText("خودکار")).toBeInTheDocument();
  });

  it("says when the automatic run is off", async () => {
    vi.mocked(fundPortfolioCodalApi.schedule).mockResolvedValue({
      enabled: false,
      firstDay: 5,
      lastDay: 25,
      hourTehran: 10,
    });
    vi.mocked(fundPortfolioCodalApi.latest).mockResolvedValue(undefined as never);
    render(<CodalFetchPanel funds={[fund]} />);

    expect(await screen.findByText("اجرای خودکار: خاموش")).toBeInTheDocument();
  });
});

describe("CodalSymbolEditor", () => {
  it("loads and saves the fund's Codal symbol (blank clears it)", async () => {
    vi.mocked(fundPortfolioCodalApi.funds).mockResolvedValue([
      { fundId: "fund-1", symbol: "سورنافود", codalSymbol: "رویین", effectiveCodalSymbol: "رویین" },
    ]);
    vi.mocked(fundPortfolioCodalApi.setCodalSymbol).mockResolvedValue(undefined);
    render(<CodalSymbolEditor fundId="fund-1" fundSymbol="سورنافود" />);

    const input = await screen.findByDisplayValue("رویین");
    fireEvent.change(input, { target: { value: " " } });
    fireEvent.click(screen.getByRole("button", { name: "ذخیرهٔ نماد کدال" }));

    await waitFor(() =>
      expect(fundPortfolioCodalApi.setCodalSymbol).toHaveBeenCalledWith("fund-1", null),
    );
    expect(await screen.findByRole("status")).toHaveTextContent("ذخیره شد");
  });
});
