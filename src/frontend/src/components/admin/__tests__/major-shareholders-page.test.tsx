import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import { formatDisclosurePublicationDate as jalali } from "@/lib/format/disclosure";
import type {
  InstrumentShareholders,
  ShareholderRun,
  ShareholderStatus,
} from "@/integrations/financial-copilot/shareholders-admin-client";

const getShareholderStatus = vi.fn<() => Promise<ShareholderStatus>>();
const queueShareholdersForAllSymbols = vi.fn();
const syncShareholdersForSymbol = vi.fn();
const searchShareholderInstruments = vi.fn();
const getInstrumentShareholders = vi.fn();

vi.mock("@/integrations/financial-copilot/shareholders-admin-client", () => ({
  getShareholderStatus: () => getShareholderStatus(),
  queueShareholdersForAllSymbols: () => queueShareholdersForAllSymbols(),
  syncShareholdersForSymbol: (code: string) => syncShareholdersForSymbol(code),
  searchShareholderInstruments: (query: string) => searchShareholderInstruments(query),
  getInstrumentShareholders: (code: string) => getInstrumentShareholders(code),
  // Change «history-backfill»: the page also shows the backfill block (its own tests are in major-shareholders-backfill.test.tsx).
  startShareholderBackfill: vi.fn(),
  stopShareholderBackfill: vi.fn(),
  resumeShareholderBackfill: vi.fn(),
}));

const { MajorShareholdersPage } = await import("../major-shareholders-page");
const { runCounts, scheduleSlotLabel } = await import("../major-shareholders-format");

// Beyond Number.MAX_SAFE_INTEGER: the page must pass it on as the string it received.
const FOOLAD = "46348559193224090";

function run(overrides: Partial<ShareholderRun> = {}): ShareholderRun {
  return {
    id: "11111111-1111-1111-1111-111111111111",
    trigger: "Scheduled",
    scope: "AllSymbols",
    instrumentCode: null,
    slot: "2026-12-02T15:30:00Z",
    requestedBy: "schedule",
    status: "Completed",
    publishedFor: "2026-12-06",
    afterSession: "2026-12-02",
    planned: 1136,
    processed: 1136,
    changed: 40,
    unchanged: 1090,
    empty: 4,
    refused: 0,
    failed: 2,
    rowsDropped: 0,
    requestedAt: "2026-12-02T15:30:00Z",
    startedAt: "2026-12-02T15:30:05Z",
    completedAt: "2026-12-02T15:40:05Z",
    lastError: null,
    ...overrides,
  };
}

function status(overrides: Partial<ShareholderStatus> = {}): ShareholderStatus {
  return {
    enabled: true,
    scheduleEnabled: true,
    scheduleTehran: ["Saturday 19:00", "Wednesday 22:00"],
    nextAttempt: "2026-12-06T15:30:00Z",
    lastPublishedFor: "2026-12-06",
    lastAfterSession: "2026-12-02",
    activeRun: null,
    recentRuns: [run({ lastError: "ثبت: status 500" })],
    backfill: null,
    ordinaryShares: 700,
    delayBetweenRequestsMilliseconds: 300,
    backfillMaxDays: 400,
    ...overrides,
  };
}

function fooladView(): InstrumentShareholders {
  return {
    instrumentCode: FOOLAD,
    symbol: "فولاد",
    name: "فولاد مبارکه اصفهان",
    observedOn: "2026-12-03",
    fetchedAt: "2026-12-03T15:31:00Z",
    totalPercent: 60.5,
    holders: [],
    previousObservedOn: "2026-12-01",
    changes: [
      {
        name: "شرکت الف",
        kind: "Increased",
        previousShares: 100,
        currentShares: 150,
        previousPercent: 1,
        currentPercent: 1.5,
      },
      {
        name: "شرکت ب",
        kind: "Entered",
        previousShares: null,
        currentShares: 120,
        previousPercent: null,
        currentPercent: 1.2,
      },
      {
        name: "شرکت ج",
        kind: "Unchanged",
        previousShares: 200,
        currentShares: 200,
        previousPercent: 2,
        currentPercent: 2,
      },
      {
        name: "شرکت د",
        kind: "Left",
        previousShares: 110,
        currentShares: null,
        previousPercent: 1.1,
        currentPercent: null,
      },
    ],
    snapshotDates: ["2026-12-03", "2026-12-01"],
    asOf: "2026-12-02",
    asOfAfterSession: true,
    listSince: "2026-12-02",
    changedOnLatestSession: true,
  };
}

/** Change 181 «latest-session-date» (BUG-102): the list of 2 December was read the same after the session of 6 December. */
function unchangedView(): InstrumentShareholders {
  const view = fooladView();
  return {
    ...view,
    asOf: "2026-12-06",
    changedOnLatestSession: false,
    changes: view.changes
      .filter((change) => change.kind !== "Left")
      .map((change) => ({
        ...change,
        kind: "Unchanged" as const,
        previousShares: change.currentShares,
        previousPercent: change.currentPercent,
      })),
  };
}

async function pickFoolad() {
  searchShareholderInstruments.mockResolvedValue([
    { instrumentCode: FOOLAD, symbol: "فولاد", name: "فولاد مبارکه اصفهان", isin: "IRO1FOLD0009" },
  ]);
  fireEvent.change(screen.getByRole("textbox", { name: "جست‌وجوی نماد" }), {
    target: { value: "فول" },
  });
  const list = await screen.findByRole("list", { name: "نمادهای پیدا شده" });
  fireEvent.click(within(list).getByRole("button", { name: /فولاد/ }));
}

describe("MajorShareholdersPage", () => {
  afterEach(() => {
    getShareholderStatus.mockReset();
    queueShareholdersForAllSymbols.mockReset();
    syncShareholdersForSymbol.mockReset();
    searchShareholderInstruments.mockReset();
    getInstrumentShareholders.mockReset();
  });

  it("shows the switches, the schedule in Persian and the session the last data follows", async () => {
    getShareholderStatus.mockResolvedValue(status());

    render(<MajorShareholdersPage />);

    expect(await screen.findByText(/پس از معاملات/, { selector: "dd span" })).toBeInTheDocument();
    expect(screen.getByText("شنبه ۱۹:۰۰")).toBeInTheDocument();
    expect(screen.getByText("چهارشنبه ۲۲:۰۰")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "دریافت برای همه نمادها" })).toBeEnabled();
    // No symbol is chosen yet.
    expect(screen.getByRole("button", { name: "دریافت این نماد" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "مشاهده" })).toBeDisabled();
    // Follow-ups are not reported by this status, so no retry line.
    expect(screen.queryByText(/دوباره تلاش می‌شود/)).not.toBeInTheDocument();
  });

  it("states the half-hourly retry until midnight when the server reports it", async () => {
    getShareholderStatus.mockResolvedValue(status({ scheduleRetryMinutes: 30 }));

    render(<MajorShareholdersPage />);

    expect(await screen.findByText(/هر ۳۰ دقیقه تا ساعت ۲۴ همان روز دوباره تلاش می‌شود/)).toBeInTheDocument();
  });

  it("names the switch and keeps reads available while the feature is off", async () => {
    getShareholderStatus.mockResolvedValue(status({ enabled: false, recentRuns: [] }));

    render(<MajorShareholdersPage />);

    expect(await screen.findByText("TsetmcShareholders__Enabled=true")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "دریافت برای همه نمادها" })).toBeDisabled();
    expect(screen.getByText("اجرایی ثبت نشده است.")).toBeInTheDocument();
    await pickFoolad();
    expect(screen.getByRole("button", { name: "دریافت این نماد" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "مشاهده" })).toBeEnabled();
  });

  it("queues all symbols after the confirmation", async () => {
    getShareholderStatus.mockResolvedValue(status());
    queueShareholdersForAllSymbols.mockResolvedValue(run({ status: "Queued", trigger: "Manual" }));

    render(<MajorShareholdersPage />);

    fireEvent.click(await screen.findByRole("button", { name: "دریافت برای همه نمادها" }));
    expect(queueShareholdersForAllSymbols).not.toHaveBeenCalled();
    fireEvent.click(await screen.findByRole("button", { name: "بله، دریافت کن" }));

    expect(
      await screen.findByText("دریافت همهٔ نمادها در صف پردازش پس‌زمینه قرار گرفت."),
    ).toBeInTheDocument();
    expect(queueShareholdersForAllSymbols).toHaveBeenCalledTimes(1);
  });

  it("disables the all-symbols run while one is active and shows its progress", async () => {
    getShareholderStatus.mockResolvedValue(
      status({ activeRun: run({ status: "Running", processed: 300, completedAt: null }) }),
    );

    render(<MajorShareholdersPage />);

    expect(await screen.findByText("در حال دریافت همهٔ نمادها")).toBeInTheDocument();
    expect(screen.getByText(/خوانده ۳۰۰/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "دریافت برای همه نمادها" })).toBeDisabled();
  });

  it("reads one symbol with its string code and shows the holder changes", async () => {
    getShareholderStatus.mockResolvedValue(status());
    syncShareholdersForSymbol.mockResolvedValue({
      outcome: "Changed",
      error: null,
      observedOn: "2026-12-03",
      run: run({ scope: "SingleSymbol", instrumentCode: FOOLAD, trigger: "Manual" }),
      instrument: fooladView(),
    });

    render(<MajorShareholdersPage />);
    await screen.findByRole("button", { name: "دریافت برای همه نمادها" });
    await pickFoolad();
    fireEvent.click(screen.getByRole("button", { name: "دریافت این نماد" }));

    expect(await screen.findByText("فولاد: فهرست تازه ذخیره شد.")).toBeInTheDocument();
    expect(syncShareholdersForSymbol).toHaveBeenCalledWith(FOOLAD);
    const table = screen.getByText("شرکت الف").closest("table")!;
    expect(
      within(screen.getByText("شرکت الف").closest("tr")!).getByText("افزایش"),
    ).toBeInTheDocument();
    expect(within(screen.getByText("شرکت ب").closest("tr")!).getByText("ورود")).toBeInTheDocument();
    expect(within(screen.getByText("شرکت د").closest("tr")!).getByText("خروج")).toBeInTheDocument();
    expect(within(screen.getByText("شرکت ج").closest("tr")!).queryByText("کاهش")).toBeNull();
    expect(within(table).getByText("جمع")).toBeInTheDocument();
  });

  it("dates a list that changed on the latest session by that session", async () => {
    getShareholderStatus.mockResolvedValue(status());
    getInstrumentShareholders.mockResolvedValue(fooladView());

    render(<MajorShareholdersPage />);
    await screen.findByRole("button", { name: "دریافت برای همه نمادها" });
    await pickFoolad();
    fireEvent.click(screen.getByRole("button", { name: "مشاهده" }));

    expect(await screen.findByText("سهامداران عمدهٔ فولاد")).toBeInTheDocument();
    expect(
      screen.getByText(
        `فهرست پس از معاملات ${jalali("2026-12-02")} در مقایسه با فهرست ${jalali("2026-12-01")} · ۲ فهرست ذخیره‌شده`,
      ),
    ).toBeInTheDocument();
    expect(screen.queryByTestId("shareholders-last-change")).toBeNull();
    expect(
      within(screen.getByText("شرکت الف").closest("tr")!).getByText("افزایش"),
    ).toBeInTheDocument();
  });

  it("shows no change when the latest session left the list as it was, and names the last change", async () => {
    getShareholderStatus.mockResolvedValue(status());
    getInstrumentShareholders.mockResolvedValue(unchangedView());

    render(<MajorShareholdersPage />);
    await screen.findByRole("button", { name: "دریافت برای همه نمادها" });
    await pickFoolad();
    fireEvent.click(screen.getByRole("button", { name: "مشاهده" }));

    expect(await screen.findByText("سهامداران عمدهٔ فولاد")).toBeInTheDocument();
    expect(
      screen.getByText(
        `فهرست پس از معاملات ${jalali("2026-12-06")} · بدون تغییر از ${jalali("2026-12-02")} · ۲ فهرست ذخیره‌شده`,
      ),
    ).toBeInTheDocument();
    expect(screen.getByTestId("shareholders-last-change")).toHaveTextContent(
      `آخرین تغییر فهرست: ${jalali("2026-12-02")}، نسبت به ${jalali("2026-12-01")}`,
    );
    const table = screen.getByText("شرکت الف").closest("table")!;
    for (const badge of ["افزایش", "کاهش", "ورود", "خروج"])
      expect(within(table).queryByText(badge)).toBeNull();
    const row = within(screen.getByText("شرکت الف").closest("tr")!);
    expect(row.getAllByText("۱٫۵٪")).toHaveLength(2);
    expect(row.getByText("—")).toBeInTheDocument();
  });

  it("shows a stored list without comparison when it is the first one", async () => {
    getShareholderStatus.mockResolvedValue(status());
    getInstrumentShareholders.mockResolvedValue({
      ...fooladView(),
      previousObservedOn: null,
      changes: [fooladView().changes[2]],
      snapshotDates: ["2026-12-03"],
    });

    render(<MajorShareholdersPage />);
    await screen.findByRole("button", { name: "دریافت برای همه نمادها" });
    await pickFoolad();
    fireEvent.click(screen.getByRole("button", { name: "مشاهده" }));

    expect(await screen.findByText("سهامداران عمدهٔ فولاد")).toBeInTheDocument();
    expect(screen.getByText(/نخستین فهرست ذخیره‌شده/)).toBeInTheDocument();
    const holders = screen.getByText("شرکت ج").closest("table")!;
    expect(within(holders).queryByText("درصد قبلی")).toBeNull();
    expect(within(holders).queryByText("تغییر")).toBeNull();
    expect(getInstrumentShareholders).toHaveBeenCalledWith(FOOLAD);
  });

  it("explains a TSETMC failure of a single read", async () => {
    getShareholderStatus.mockResolvedValue(status());
    syncShareholdersForSymbol.mockRejectedValue(new FinancialCopilotApiError("failed", 503));

    render(<MajorShareholdersPage />);
    await screen.findByRole("button", { name: "دریافت برای همه نمادها" });
    await pickFoolad();
    fireEvent.click(screen.getByRole("button", { name: "دریافت این نماد" }));

    expect(await screen.findByText(/TSETMC پاسخ نداد/)).toBeInTheDocument();
    await waitFor(() => expect(getShareholderStatus).toHaveBeenCalledTimes(2));
  });

  it("opens a run's error in the side panel", async () => {
    getShareholderStatus.mockResolvedValue(status());

    render(<MajorShareholdersPage />);

    const row = (await screen.findByText("همهٔ نمادها", { selector: "td span" })).closest("tr")!;
    expect(within(row).getByText("زمان‌بندی‌شده")).toBeInTheDocument();
    expect(within(row).getByText("انجام شد")).toHaveAttribute("title", "Completed");
    fireEvent.click(within(row).getByRole("button", { name: "جزئیات اجرای همهٔ نمادها" }));
    expect(await screen.findByText("ثبت: status 500")).toBeInTheDocument();
  });
});

describe("scheduleSlotLabel", () => {
  it("writes the day in Persian and the time in Persian digits", () => {
    expect(scheduleSlotLabel("Thursday 08:00")).toBe("پنجشنبه ۰۸:۰۰");
    expect(scheduleSlotLabel("Funday 08:00")).toBe("Funday ۰۸:۰۰");
  });
});

describe("runCounts", () => {
  it("shows «منتظر انتشار» only when shares are waiting for their dated list", () => {
    expect(runCounts(run())).not.toContain("منتظر انتشار");
    expect(runCounts(run({ waiting: 0 }))).not.toContain("منتظر انتشار");
    expect(runCounts(run({ waiting: 12 }))).toContain("منتظر انتشار ۱۲");
  });
});
