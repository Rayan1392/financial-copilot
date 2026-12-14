import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type {
  InsCodeLink,
  TechnicalCoverageStatus,
} from "@/integrations/financial-copilot/technical-data-admin-client";

const getTechnicalCoverage = vi.fn<(include: boolean) => Promise<TechnicalCoverageStatus | null>>();
const startTechnicalCoverage = vi.fn();
const listBackfillRuns = vi.fn();
const listInsCodeLinks = vi.fn<(status?: string) => Promise<InsCodeLink[]>>();
const scanInsCodeLinks = vi.fn();
const decideInsCodeLink = vi.fn();

vi.mock("@/integrations/financial-copilot/technical-data-admin-client", () => ({
  getTechnicalCoverage: (include: boolean) => getTechnicalCoverage(include),
  startTechnicalCoverage: () => startTechnicalCoverage(),
  listBackfillRuns: () => listBackfillRuns(),
  listInsCodeLinks: (status?: string) => listInsCodeLinks(status),
  scanInsCodeLinks: () => scanInsCodeLinks(),
  decideInsCodeLink: (id: string, confirm: boolean, note?: string) =>
    decideInsCodeLink(id, confirm, note),
}));

const { TechnicalDataPage } = await import("../technical-data-page");
const { faDate } = await import("../technical-data-format");

function coverage(): TechnicalCoverageStatus {
  return {
    running: false,
    progress: { instrumentsDone: 1, instrumentsTotal: 1 },
    error: null,
    report: {
      generatedAt: "2026-12-14T07:00:00Z",
      instrumentsBuilt: 1,
      votes: 26,
      groups: [
        {
          marketCode: "300",
          instrumentKind: "1",
          isinPrefix: "IRO1",
          instruments: 1,
          active: 1,
          atLeast1Year: 1,
          atLeast2Years: 1,
          atLeast4Years: 1,
          atLeast5Years: 0,
          bars: 1000,
          ohlcCompletePercent: 98.5,
          defectPercent: { MissingOhlc: 1.5 },
          factPercent: { LimitClose: 4 },
          dailyAllVotes: 1,
          dailyGaugeRuleMet: 1,
          weeklyAllVotes: 0,
          weeklyGaugeRuleMet: 1,
          medianDailyVotes: 26,
          medianWeeklyVotes: 24,
        },
      ],
      voteAvailability: [
        {
          vote: "SMA200",
          group: "MovingAverage",
          minimumBars: 200,
          dailyInstruments: 1,
          weeklyInstruments: 0,
        },
      ],
      adjustmentEvents: { Verified: 40, Pending: 2 },
      calendar: {
        weekdaysRead: 2661,
        tradingDays: 2436,
        holidays: 225,
        firstDay: "2016-03-20",
        lastDay: "2026-12-13",
      },
      insCodeLinks: { Proposed: 3 },
      recentBackfillRuns: [],
      instruments: [
        {
          insCode: 46348559193224090,
          symbol: "فولاد",
          groupKey: "300|1|IRO1",
          isActive: true,
          firstDate: "2022-01-01",
          lastDate: "2026-12-13",
          bars: 1000,
          years: 4.95,
          missingOhlcBars: 15,
          dailyVotes: 26,
          weeklyVotes: 24,
          dailyGaugeRuleMet: true,
          weeklyGaugeRuleMet: true,
          dailyMissingVotes: [],
          weeklyMissingVotes: ["SMA200", "EMA200"],
        },
      ],
    },
  };
}

function link(): InsCodeLink {
  return {
    id: "l1",
    symbol: "وتجارت",
    oldInsCode: 11,
    oldSource: "Catalogue",
    oldFirstDay: "2020-01-01",
    oldLastDay: "2023-01-10",
    oldBars: 700,
    oldLastClose: 100,
    newInsCode: 12,
    newSource: "Catalogue",
    newFirstDay: "2023-02-10",
    newLastDay: "2026-12-13",
    newBars: 900,
    newFirstYesterday: 100,
    newFirstClose: 104,
    gapCalendarDays: 31,
    baseChangePercent: 0,
    firstCloseChangePercent: 4,
    evidence: "BasePriceMatches",
    status: "Proposed",
    proposedAt: "2026-12-14T07:00:00Z",
    lastScannedAt: "2026-12-14T07:00:00Z",
    stillProposedByLastScan: true,
    decidedAt: null,
    decidedBy: null,
    decisionNote: null,
  };
}

afterEach(() => vi.clearAllMocks());

describe("TechnicalDataPage (Feature 199 C2)", () => {
  it("shows the coverage summary, groups with Persian flag labels, and votes", async () => {
    getTechnicalCoverage.mockResolvedValue(coverage());
    render(<TechnicalDataPage />);

    expect(await screen.findByText("نماد با کندل ذخیره‌شده")).toBeInTheDocument();
    expect(screen.getByText("300 / 1 / IRO1")).toBeInTheDocument();
    expect(screen.getByText(/بدون باز\/بیشینه\/کمینه/)).toBeInTheDocument();
    expect(getTechnicalCoverage).toHaveBeenCalledWith(true);
  });

  it("offers to build the report when none exists", async () => {
    getTechnicalCoverage.mockResolvedValueOnce(null).mockResolvedValue(coverage());
    startTechnicalCoverage.mockResolvedValue({});
    render(<TechnicalDataPage />);

    expect(await screen.findByText("هنوز گزارشی ساخته نشده است")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: /ساخت گزارش/ }));
    await waitFor(() => expect(startTechnicalCoverage).toHaveBeenCalledTimes(1));
  });

  it("formats a date-only value as a Shamsi date", () => {
    expect(faDate("2026-03-21")).toContain("۱۴۰۵");
    expect(faDate(null)).toBe("—");
  });
});

describe("InsCode links tab", () => {
  it("confirms a proposed link with the typed note", async () => {
    getTechnicalCoverage.mockResolvedValue(null);
    listBackfillRuns.mockResolvedValue([]);
    listInsCodeLinks.mockResolvedValue([link()]);
    decideInsCodeLink.mockResolvedValue({});
    render(<TechnicalDataPage />);

    fireEvent.mouseDown(screen.getByRole("tab", { name: "پیوند نمادها" }));
    fireEvent.click(screen.getByRole("tab", { name: "پیوند نمادها" }));
    expect(await screen.findByText("وتجارت")).toBeInTheDocument();
    expect(listInsCodeLinks).toHaveBeenCalledWith("Proposed");

    fireEvent.change(screen.getByLabelText("یادداشت وتجارت"), { target: { value: "checked" } });
    fireEvent.click(screen.getByRole("button", { name: /تأیید/ }));
    await waitFor(() => expect(decideInsCodeLink).toHaveBeenCalledWith("l1", true, "checked"));
  });
});
