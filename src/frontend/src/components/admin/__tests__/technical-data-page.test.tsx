import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type {
  InsCodeLink,
  TechnicalCoverageStatus,
  TechnicalUniverseReport,
} from "@/integrations/financial-copilot/technical-data-admin-client";

const getTechnicalCoverage = vi.fn<(include: boolean) => Promise<TechnicalCoverageStatus | null>>();
const startTechnicalCoverage = vi.fn();
const listBackfillRuns = vi.fn();
const listInsCodeLinks = vi.fn<(status?: string) => Promise<InsCodeLink[]>>();
const scanInsCodeLinks = vi.fn();
const decideInsCodeLink = vi.fn();
const getTechnicalUniverse = vi.fn<() => Promise<TechnicalUniverseReport>>();
const getBandSampling = vi.fn();
const startBandSampling = vi.fn();
const listBandPeriods = vi.fn();
const applyBandPeriods = vi.fn();
const listSnapshotRuns = vi.fn();
const startSnapshotRun = vi.fn();
const getInstrumentSnapshots = vi.fn();
const rebuildInstrumentSnapshots = vi.fn();

vi.mock("@/integrations/financial-copilot/technical-data-admin-client", () => ({
  getTechnicalCoverage: (include: boolean) => getTechnicalCoverage(include),
  startTechnicalCoverage: () => startTechnicalCoverage(),
  listBackfillRuns: () => listBackfillRuns(),
  listInsCodeLinks: (status?: string) => listInsCodeLinks(status),
  scanInsCodeLinks: () => scanInsCodeLinks(),
  decideInsCodeLink: (id: string, confirm: boolean, note?: string) =>
    decideInsCodeLink(id, confirm, note),
  getTechnicalUniverse: () => getTechnicalUniverse(),
  getBandSampling: () => getBandSampling(),
  startBandSampling: () => startBandSampling(),
  listBandPeriods: () => listBandPeriods(),
  applyBandPeriods: (markets?: string[]) => applyBandPeriods(markets),
  listSnapshotRuns: () => listSnapshotRuns(),
  startSnapshotRun: (historyDays?: number, refresh?: boolean) =>
    startSnapshotRun(historyDays, refresh),
  getInstrumentSnapshots: (code: string) => getInstrumentSnapshots(code),
  rebuildInstrumentSnapshots: (code: string) => rebuildInstrumentSnapshots(code),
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
          universeClass: "Share",
          marketCode: "300",
          instrumentKind: "1",
          isinPrefix: "IRO1",
          instruments: 1,
          active: 1,
          eligible: 1,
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
          groupKey: "Share|300|1|IRO1",
          universeClass: "Share",
          isActive: true,
          eligible: true,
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

  it("shows the base-price adjustment dry run (BUG-158) in its own tab", async () => {
    const status = coverage();
    status.report!.derivedAdjustments = {
      instruments: 700,
      instrumentsChanged: 120,
      failed: 0,
      groups: [
        {
          universeClass: "Share",
          marketCode: "NO",
          instruments: 700,
          instrumentsChanged: 120,
          derivedBoundaries: 340,
          confirmedBoundaries: 900,
          publishedBoundaries: 12,
          provisionalBoundaries: 3,
          unsupportedPublished: 41,
          bars: 1_500_000,
          barsWithoutYesterday: 2000,
        },
      ],
      largestChanges: [
        {
          insCode: 3839324986781871,
          symbol: "تپسی",
          universeClass: "Share",
          changedBars: 23,
          largestChangePercent: 567.48,
          largestChangeDate: "2026-11-08",
          baseGapBoundaries: 4,
          unsupported: 0,
        },
      ],
    };
    getTechnicalCoverage.mockResolvedValue(status);
    render(<TechnicalDataPage />);

    const tab = await screen.findByRole("tab", { name: "تعدیل از قیمت دیروز" });
    fireEvent.mouseDown(tab);
    fireEvent.click(tab);
    expect(await screen.findByText("تپسی")).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "بیشترین تغییر" })).toBeInTheDocument();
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

function universe(): TechnicalUniverseReport {
  return {
    asOf: "2026-12-14",
    settings: {
      windowMarketDays: 60,
      minimumTradedDays: 45,
      minimumMedianDailyValueRial: 0,
      notTradingAfterMarketDays: 5,
    },
    marketDaysInWindow: 60,
    windowFirstDay: "2026-09-10",
    windowLastDay: "2026-12-13",
    catalogueInstruments: 3,
    classes: [
      {
        class: "Share",
        instruments: 2,
        active: 2,
        eligible: 1,
        ineligibility: { TooFewTradingDays: 1, LowMedianValue: 0, NotTradingNow: 0 },
        medianValuePercentilesRial: { p10: 1e10, p25: 2e10, p50: 5e10, p75: 1e11, p90: 3e11 },
      },
      {
        class: "UnclassifiedFund",
        instruments: 1,
        active: 1,
        eligible: 0,
        ineligibility: { TooFewTradingDays: 0, LowMedianValue: 0, NotTradingNow: 0 },
        medianValuePercentilesRial: {},
      },
    ],
    exclusions: { NotNormalBoard: 5 },
    instruments: [
      {
        insCode: 1,
        symbol: "فولاد",
        name: "فولاد مباركه",
        isin: "IRO1FOLD0001",
        marketCode: "NO",
        class: "Share",
        exclusion: "None",
        fundCategory: null,
        isEligible: true,
        ineligibility: "None",
        tradedDays: 40,
        medianDailyValueRial: 3e12,
        lastTradedDay: "2026-12-13",
        longestHaltMarketDays: 20,
        requiredTradedDays: 30,
      },
      {
        insCode: 2,
        symbol: "خکم",
        name: "",
        isin: "IRO1KAMM0001",
        marketCode: "NO",
        class: "Share",
        exclusion: "None",
        fundCategory: null,
        isEligible: false,
        ineligibility: "TooFewTradingDays",
        tradedDays: 12,
        medianDailyValueRial: 0,
        lastTradedDay: "2026-12-10",
      },
    ],
  };
}

describe("Universe tab", () => {
  it("shows classes, value percentiles in billion tomans and ineligibility reasons", async () => {
    getTechnicalCoverage.mockResolvedValue(null);
    getTechnicalUniverse.mockResolvedValue(universe());
    render(<TechnicalDataPage />);

    fireEvent.mouseDown(screen.getByRole("tab", { name: "دامنهٔ نمادها" }));
    fireEvent.click(screen.getByRole("tab", { name: "دامنهٔ نمادها" }));
    expect(await screen.findByText("۱ از ۲")).toBeInTheDocument();
    expect(screen.getByText("خکم")).toBeInTheDocument();
    expect(screen.getAllByText("روز معاملهٔ کم").length).toBeGreaterThan(0);
    expect(screen.getByText(/تابلوی غیرعادی/)).toBeInTheDocument();
    expect(screen.getByText("توقف ۲۰ روزه")).toBeInTheDocument();

    fireEvent.click(screen.getByLabelText("فقط فاقد شرایط"));
    expect(screen.queryByText("فولاد")).not.toBeInTheDocument();
  });
});

describe("Bands tab", () => {
  it("shows the periods found and applies them", async () => {
    getTechnicalCoverage.mockResolvedValue(null);
    listBandPeriods.mockResolvedValue([]);
    applyBandPeriods.mockResolvedValue({});
    getBandSampling.mockResolvedValue({
      running: false,
      error: null,
      report: {
        startedAt: "2026-12-14T13:00:00Z",
        finishedAt: "2026-12-14T13:05:00Z",
        from: "2016-03-20",
        to: "2026-12-13",
        callsMade: 300,
        stoppedAtCallLimit: false,
        cancelled: false,
        markets: [
          {
            market: "IRO1",
            references: [
              {
                insCode: 1,
                symbol: "فولاد",
                tradedDays: 2364,
                firstDay: "2016-03-26",
                lastDay: "2026-12-13",
              },
            ],
            periods: [
              { from: "2016-03-26", to: "2020-01-10", percent: 5 },
              { from: "2020-01-11", to: null, percent: 3 },
            ],
            samples: 140,
            irregularSamples: 2,
            disagreements: 0,
            failedCalls: 0,
            sampleRows: [],
          },
        ],
      },
    });
    render(<TechnicalDataPage />);

    fireEvent.mouseDown(screen.getByRole("tab", { name: "دامنهٔ نوسان" }));
    fireEvent.click(screen.getByRole("tab", { name: "دامنهٔ نوسان" }));
    expect(await screen.findByText("سهام بورس")).toBeInTheDocument();
    expect(screen.getByText(/اکنون/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: /اعمال دوره‌ها/ }));
    await waitFor(() => expect(applyBandPeriods).toHaveBeenCalledTimes(1));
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

describe("Snapshots tab", () => {
  it("lists runs, starts one, and shows an instrument's gauges with the halt warning", async () => {
    getTechnicalCoverage.mockResolvedValue(null);
    listSnapshotRuns.mockResolvedValue({
      running: false,
      runs: [
        {
          id: "r1",
          asOf: "2026-12-14",
          trigger: "nightly",
          status: "Completed",
          instruments: 1038,
          written: 1000,
          unchanged: 30,
          noBars: 6,
          failed: 2,
          signalsWritten: 412,
          startedAt: "2026-12-14T18:00:00Z",
          finishedAt: "2026-12-14T18:20:00Z",
          error: null,
          failures: [],
        },
      ],
    });
    startSnapshotRun.mockResolvedValue({});
    getInstrumentSnapshots.mockResolvedValue([
      {
        tradingDate: "2026-12-14",
        timeframe: "Daily",
        basis: "Close",
        algorithmVersion: "199.1.0",
        dataVersion: "abc",
        generation: 1,
        summary: 0.6,
        summaryLabel: "StrongPositive",
        summaryNeedle: true,
        oscillatorsPresent: 11,
        oscillatorsApplicable: 11,
        movingAveragesPresent: 15,
        movingAveragesApplicable: 15,
        eligible: true,
        haltMarketDays: 7,
        createdAt: "2026-12-14T18:01:00Z",
        payload: {},
      },
    ]);
    render(<TechnicalDataPage />);

    fireEvent.mouseDown(screen.getByRole("tab", { name: "اسنپ‌شات‌ها" }));
    fireEvent.click(screen.getByRole("tab", { name: "اسنپ‌شات‌ها" }));
    expect(await screen.findByText("شبانه")).toBeInTheDocument();
    expect(screen.getByText("۱٬۰۰۰ / ۳۰ / ۶ / ۲")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: /اجرای همه/ }));
    await waitFor(() => expect(startSnapshotRun).toHaveBeenCalledTimes(1));
    // Owner 2026-12-15: one button re-reads the daily trades and rebuilds bars and snapshots of every symbol.
    await waitFor(() =>
      expect(screen.getByRole("button", { name: /تازه‌سازی کامل/ })).not.toBeDisabled(),
    );
    fireEvent.click(screen.getByRole("button", { name: /تازه‌سازی کامل/ }));
    await waitFor(() => expect(startSnapshotRun).toHaveBeenLastCalledWith(0, true));

    fireEvent.change(screen.getByLabelText("InsCode"), { target: { value: "4634 8559193224090" } });
    fireEvent.click(screen.getByRole("button", { name: /نمایش/ }));
    expect(await screen.findByText("مثبت قوی")).toBeInTheDocument();
    expect(getInstrumentSnapshots).toHaveBeenCalledWith("46348559193224090");
    expect(screen.getByText("توقف ۷ روزه")).toBeInTheDocument();
  });
});
