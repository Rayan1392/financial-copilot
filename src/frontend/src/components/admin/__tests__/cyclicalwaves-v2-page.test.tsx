import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type {
  CyclicalWavesV2Run,
  CyclicalWavesV2StatusResponse,
} from "@/integrations/financial-copilot/data-admin-client";

const getCyclicalWavesV2Status = vi.fn<() => Promise<CyclicalWavesV2StatusResponse>>();
const queueCyclicalWavesV2FullSync = vi.fn();

vi.mock("@/integrations/financial-copilot/data-admin-client", () => ({
  getCyclicalWavesV2Status: () => getCyclicalWavesV2Status(),
  runCyclicalWavesV2CatalogSync: vi.fn(),
  runCyclicalWavesV2TickerSync: vi.fn(),
  queueCyclicalWavesV2ScreenerSync: vi.fn(),
  queueCyclicalWavesV2IncomeStatementsSync: vi.fn(),
  queueCyclicalWavesV2AnalysisSync: vi.fn(),
  queueCyclicalWavesV2FullSync: () => queueCyclicalWavesV2FullSync(),
  queueCyclicalWavesV2GaugeCatalogSync: vi.fn(),
  queueCyclicalWavesV2GaugeDetailsSync: vi.fn(),
  queueCyclicalWavesV2EquilibriumCatalogSync: vi.fn(),
  queueCyclicalWavesV2EquilibriumRangesSync: vi.fn(),
  runCyclicalWavesV2TickerGaugeEquilibriumSync: vi.fn(),
}));

const { CyclicalWavesV2Page } = await import("../cyclicalwaves-v2-page");

const ACTION_LABELS = [
  "کاتالوگ نمادها",
  "همگام‌سازی یک نماد",
  "اسکرینر مالی",
  "صورت‌های سود و زیان",
  "تحلیل جامع",
  "همگام‌سازی کامل",
  "کاتالوگ گیج‌ها",
  "جزئیات گیج‌ها",
  "کاتالوگ قیمت تعادلی",
  "بازه‌های قیمت تعادلی",
  "گیج و قیمت تعادلی یک نماد",
];
const STATUS_REGION = "وضعیت و زمان‌بندی";
const TICKER_ACTIONS = ["همگام‌سازی یک نماد", "گیج و قیمت تعادلی یک نماد"];

function run(overrides: Partial<CyclicalWavesV2Run> = {}): CyclicalWavesV2Run {
  return {
    runId: "11111111-1111-1111-1111-111111111111",
    scope: "Screener",
    ticker: null,
    analysisMode: null,
    trigger: "Admin",
    status: "Succeeded",
    requestedAt: "2026-10-30T10:00:00Z",
    startedAt: "2026-10-30T10:00:05Z",
    completedAt: "2026-10-30T10:02:00Z",
    counts: { total: 10, processed: 10, updated: 4, unchanged: 6, failed: 0 },
    errorSummary: null,
    requestedBy: "User:admin",
    ...overrides,
  };
}

function status(
  overrides: Partial<CyclicalWavesV2StatusResponse> = {},
): CyclicalWavesV2StatusResponse {
  return {
    ingestionEnabled: true,
    dailySyncEnabled: false,
    dailySyncCronUtc: "30 1 * * *",
    nextScheduledRunUtc: null,
    credentialsConfigured: true,
    chatProvider: "CyclicalWavesV2",
    activeRun: null,
    lastSuccessByScope: [],
    recentRuns: [run({ errorSummary: "ticker X: timeout" })],
    intradaySyncEnabled: true,
    intradayWindowStartTehran: "09:00",
    intradayWindowEndTehran: "12:30",
    intradayIntervalMinutes: 30,
    nextIntradayRunUtc: "2026-10-31T05:30:00Z",
    codalGaugeRefreshEnabled: true,
    codalGaugeRecheckMinutes: 30,
    ...overrides,
  };
}

function actionButton(label: string) {
  return screen.getByRole("button", { name: label });
}

describe("CyclicalWavesV2Page", () => {
  afterEach(() => {
    getCyclicalWavesV2Status.mockReset();
    queueCyclicalWavesV2FullSync.mockReset();
  });

  it("renders the status header and enables actions when no run is active", async () => {
    getCyclicalWavesV2Status.mockResolvedValue(status());

    render(<CyclicalWavesV2Page />);

    const header = await screen.findByRole("region", { name: STATUS_REGION });
    expect(within(header).getByText("30 1 * * *")).toBeInTheDocument();
    expect(within(header).getByText("اعتبارنامه پیکربندی شده")).toBeInTheDocument();
    expect(within(header).getByText("CyclicalWavesV2")).toBeInTheDocument();

    for (const label of ACTION_LABELS.filter((l) => !TICKER_ACTIONS.includes(l)))
      expect(actionButton(label)).toBeEnabled();
    // Single-ticker actions stay disabled until a ticker is typed.
    for (const label of TICKER_ACTIONS) expect(actionButton(label)).toBeDisabled();
  });

  it("shows a run row in Persian and opens its error in a side panel", async () => {
    getCyclicalWavesV2Status.mockResolvedValue(status());

    render(<CyclicalWavesV2Page />);

    const row = (await screen.findByText("اسکرینر مالی", { selector: "td span" })).closest("tr")!;
    expect(within(row).getByText("دستی (ادمین)")).toBeInTheDocument();
    expect(within(row).getByText("موفق")).toHaveAttribute("title", "Succeeded");
    expect(within(row).getByText("۱۰")).toBeInTheDocument();
    expect(within(row).getByText("۶")).toBeInTheDocument();
    expect(screen.queryByText("ticker X: timeout")).not.toBeInTheDocument();

    fireEvent.click(within(row).getByRole("button", { name: "جزئیات اجرای اسکرینر مالی" }));

    const panel = await screen.findByRole("dialog", { name: "اجرای اسکرینر مالی" });
    expect(within(panel).getByText("ticker X: timeout")).toBeInTheDocument();
    expect(within(panel).getByText("User:admin")).toBeInTheDocument();
  });

  it("asks before queueing a full sync", async () => {
    getCyclicalWavesV2Status.mockResolvedValue(status());
    queueCyclicalWavesV2FullSync.mockResolvedValue({
      runId: "33333333-3333-3333-3333-333333333333",
      status: "Requested",
    });

    render(<CyclicalWavesV2Page />);

    fireEvent.click(await screen.findByRole("button", { name: "همگام‌سازی کامل" }));
    const dialog = await screen.findByRole("alertdialog", {
      name: "همگام‌سازی کامل در صف قرار گیرد؟",
    });
    expect(queueCyclicalWavesV2FullSync).not.toHaveBeenCalled();

    fireEvent.click(within(dialog).getByRole("button", { name: "بله، در صف بگذار" }));

    await waitFor(() => expect(queueCyclicalWavesV2FullSync).toHaveBeenCalledTimes(1));
    expect(
      await screen.findByText(/همگام‌سازی کامل: در صف پردازش پس‌زمینه قرار گرفت/),
    ).toBeInTheDocument();
  });

  it("shows the market-hours schedule and the announcement refresh", async () => {
    getCyclicalWavesV2Status.mockResolvedValue(
      status({
        recentRuns: [
          run({ scope: "TickerGaugeEquilibrium", ticker: "فولاد", trigger: "CodalAnnouncement" }),
        ],
      }),
    );

    render(<CyclicalWavesV2Page />);

    const header = await screen.findByRole("region", { name: STATUS_REGION });
    expect(within(header).getByText("همگام‌سازی حین بازار فعال")).toBeInTheDocument();
    expect(within(header).getByText("09:00–12:30")).toBeInTheDocument();
    expect(within(header).getByText(/هر ۳۰ دقیقه/)).toBeInTheDocument();
    // 05:30 UTC is 09:00 in Tehran (OQ-318); the UTC time stays in the tooltip.
    expect(within(header).getByText(/۱۴۰۵\/۰۸\/۰۹.*۰۹:۰۰/)).toHaveAttribute(
      "title",
      "UTC: 2026-10-31T05:30:00.000Z",
    );
    expect(within(header).getByText("به‌روزرسانی با اطلاعیهٔ کدال فعال")).toBeInTheDocument();
    expect(within(header).getByText("۳۰ دقیقه بعد")).toBeInTheDocument();
    expect(screen.getByText("اطلاعیهٔ کدال")).toHaveAttribute("title", "CodalAnnouncement");
    expect(screen.getByText("گیج و قیمت تعادلی نماد", { selector: "td span" })).toBeInTheDocument();
  });

  it("says that the second fetch after an announcement is off", async () => {
    getCyclicalWavesV2Status.mockResolvedValue(
      status({ codalGaugeRecheckMinutes: 0, nextIntradayRunUtc: null }),
    );

    render(<CyclicalWavesV2Page />);

    const header = await screen.findByRole("region", { name: STATUS_REGION });
    const recheck = within(header).getByText("دریافت دوباره پس از اطلاعیه").parentElement!;
    expect(within(recheck).getByText("غیرفعال")).toBeInTheDocument();
  });

  it("disables every action button while a run is active", async () => {
    const active = run({
      runId: "22222222-2222-2222-2222-222222222222",
      status: "Running",
      completedAt: null,
    });
    getCyclicalWavesV2Status.mockResolvedValue(status({ activeRun: active, recentRuns: [active] }));

    render(<CyclicalWavesV2Page />);

    await screen.findByRole("region", { name: STATUS_REGION });
    for (const label of ACTION_LABELS) expect(actionButton(label)).toBeDisabled();
  });
});
