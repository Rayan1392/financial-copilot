import { act, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { fundPortfolioAdminApi } from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { CODAL_POLL_MS } from "../codal-fetch-panel";
import {
  fundPortfolioCodalApi,
  type CodalFetchItem,
  type CodalFetchRunView,
} from "@/integrations/financial-copilot/fund-portfolio-codal-client";
import { FundPortfolioAdminPage } from "../fund-portfolio-admin-page";

// Change 179 «funds-table-redesign»: the funds table reloads after each report a running Codal fetch stores.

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
    },
  };
});

vi.mock("@/integrations/financial-copilot/fund-portfolio-admin-client", () => ({
  fundPortfolioAdminApi: { funds: vi.fn() },
}));

const summary = (months: number) => [
  {
    fund: {
      fundId: "f1",
      nameInReports: "صندوق داریوش",
      officialName: null,
      symbol: "داریوش",
      tradingInstrumentId: null,
      aliases: [],
    },
    monthsOnFile: months,
    lastPeriodEnd: "2026-11-21",
    lastPeriodEndJalali: "1405/08/30",
    unresolvedLinesInLastReport: 0,
  },
];

const stored = (id: string): CodalFetchItem => ({
  id,
  tracingNo: 1,
  attachmentId: id,
  codalSymbol: "داریوش",
  attachmentDescription: "d",
  periodEndJalali: "1405/08/30",
  isCorrection: false,
  fundId: "f1",
  fundSymbol: "داریوش",
  outcome: "Imported",
  message: null,
  reportId: null,
  revision: 1,
  unresolvedCount: 0,
  letterUrl: null,
  createdAtUtc: "",
});

const view = (status: "Running" | "Succeeded", items: CodalFetchItem[]): CodalFetchRunView => ({
  run: {
    id: "run-1",
    status,
    requestedBy: "schedule",
    fundId: null,
    monthsBack: 1,
    createdAtUtc: "",
    startedAtUtc: null,
    finishedAtUtc: null,
    failureMessage: null,
    lettersSeen: 1,
    attachmentsSeen: items.length,
    currentCodalSymbol: status === "Running" ? "داریوش" : null,
    currentPeriodEndJalali: status === "Running" ? "1405/09/30" : null,
    symbolsTotal: 1,
    symbolsDone: status === "Running" ? 0 : 1,
  },
  items,
});

describe("FundPortfolioAdminPage with a running Codal fetch", () => {
  beforeEach(() => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    vi.mocked(fundPortfolioCodalApi.schedule).mockResolvedValue({
      enabled: true,
      firstDay: 5,
      lastDay: 25,
      hourTehran: 10,
    });
    vi.mocked(fundPortfolioCodalApi.funds).mockResolvedValue([
      { fundId: "f1", symbol: "داریوش", codalSymbol: null, effectiveCodalSymbol: "داریوش" },
    ]);
  });
  afterEach(() => {
    vi.useRealTimers();
    vi.clearAllMocks();
  });

  it("reloads the funds after each stored report and once at the end", async () => {
    vi.mocked(fundPortfolioAdminApi.funds)
      .mockResolvedValueOnce(summary(1))
      .mockResolvedValueOnce(summary(2))
      .mockResolvedValue(summary(2));
    vi.mocked(fundPortfolioCodalApi.latest).mockResolvedValue(view("Running", []));
    vi.mocked(fundPortfolioCodalApi.run)
      .mockResolvedValueOnce(view("Running", []))
      .mockResolvedValueOnce(view("Running", [stored("a")]))
      .mockResolvedValueOnce(view("Succeeded", [stored("a")]));

    render(<FundPortfolioAdminPage />);
    await act(async () => undefined);
    expect(fundPortfolioAdminApi.funds).toHaveBeenCalledTimes(1);
    expect(await screen.findByTestId("funds-codal-strip")).toHaveTextContent(
      "در حال دریافت از کدال: داریوش — صورت وضعیت آذر ۱۴۰۵",
    );

    await act(async () => vi.advanceTimersByTimeAsync(CODAL_POLL_MS));
    expect(fundPortfolioAdminApi.funds).toHaveBeenCalledTimes(1); // nothing new stored

    await act(async () => vi.advanceTimersByTimeAsync(CODAL_POLL_MS));
    expect(fundPortfolioAdminApi.funds).toHaveBeenCalledTimes(2); // one report stored

    await act(async () => vi.advanceTimersByTimeAsync(CODAL_POLL_MS));
    expect(fundPortfolioAdminApi.funds).toHaveBeenCalledTimes(3); // the run ended
    expect(screen.getByTestId("funds-codal-strip")).toHaveTextContent(
      "دریافت از کدال تمام شد: ۱ گزارش ثبت شد",
    );
  });

  it("an old finished run does not reload the funds or show the progress", async () => {
    vi.mocked(fundPortfolioAdminApi.funds).mockResolvedValue(summary(1));
    vi.mocked(fundPortfolioCodalApi.latest).mockResolvedValue(view("Succeeded", [stored("a")]));

    render(<FundPortfolioAdminPage />);
    await act(async () => undefined);

    expect(fundPortfolioAdminApi.funds).toHaveBeenCalledTimes(1);
    expect(screen.queryByTestId("funds-codal-strip")).toBeNull();
  });
});
