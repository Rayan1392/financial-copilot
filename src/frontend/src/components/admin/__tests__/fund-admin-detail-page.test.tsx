import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  fundPortfolioAdminApi,
  type FundAdminDetail,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { FundAdminDetailPage } from "../fund-admin-detail-page";

// Change delete-report (AC-06): a stored report is deleted only after a confirmation, and the page reloads.

vi.mock("@tanstack/react-router", () => ({
  Link: ({ children }: { children: React.ReactNode }) => <a href="#">{children}</a>,
}));

vi.mock("@/integrations/financial-copilot/fund-portfolio-codal-client", () => ({
  fundPortfolioCodalApi: { funds: vi.fn().mockResolvedValue([]), setCodalSymbol: vi.fn() },
}));

vi.mock("@/integrations/financial-copilot/fund-portfolio-admin-client", () => ({
  fundPortfolioAdminApi: {
    fund: vi.fn(),
    updateFund: vi.fn(),
    deleteReport: vi.fn(),
    searchInstruments: vi.fn(),
  },
}));

const report = {
  reportId: "report-1",
  periodEndDate: "2026-11-21",
  periodEndJalali: "1405/08/30",
  revision: 2,
  isActive: true,
  originalFileName: "ahrom-aban.xlsx",
  importedByActorId: "admin",
  importedAtUtc: "2026-12-03T08:00:00Z",
  lineCount: 113,
  issueCount: 0,
  unresolvedCount: 2,
};

function detail(reports = [report]): FundAdminDetail {
  return {
    summary: {
      fund: {
        fundId: "fund-1",
        nameInReports: "صندوق سرمایه گذاری اهرمی کاریزما",
        officialName: "اهرمی کاریزما",
        symbol: "اهرم",
        tradingInstrumentId: "inst-1",
        aliases: ["اهرم"],
      },
      monthsOnFile: reports.length,
      lastPeriodEnd: null,
      lastPeriodEndJalali: null,
      unresolvedLinesInLastReport: 0,
    },
    reports,
  };
}

describe("FundAdminDetailPage — delete a report", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(fundPortfolioAdminApi.fund)
      .mockResolvedValueOnce(detail())
      .mockResolvedValueOnce(detail([]));
    vi.mocked(fundPortfolioAdminApi.deleteReport).mockResolvedValue(undefined);
  });

  it("asks first, then deletes the report and reloads the page", async () => {
    render(<FundAdminDetailPage fundId="fund-1" />);
    fireEvent.click(await screen.findByRole("button", { name: "حذف گزارش آبان ۱۴۰۵ نسخهٔ ۲" }));

    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toHaveTextContent("ahrom-aban.xlsx");
    expect(dialog).toHaveTextContent("برای همیشه پاک می‌شود");
    expect(fundPortfolioAdminApi.deleteReport).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole("button", { name: "حذف گزارش" }));

    await waitFor(() =>
      expect(fundPortfolioAdminApi.deleteReport).toHaveBeenCalledWith("fund-1", "report-1"),
    );
    expect(await screen.findByText("گزارش آبان ۱۴۰۵ (نسخهٔ ۲) حذف شد.")).toBeInTheDocument();
    expect(await screen.findByText("گزارشی ثبت نشده است.")).toBeInTheDocument();
    expect(fundPortfolioAdminApi.fund).toHaveBeenCalledTimes(2);
  });

  it("sends nothing when the admin cancels", async () => {
    render(<FundAdminDetailPage fundId="fund-1" />);
    fireEvent.click(await screen.findByRole("button", { name: "حذف گزارش آبان ۱۴۰۵ نسخهٔ ۲" }));
    fireEvent.click(await screen.findByRole("button", { name: "انصراف" }));

    await waitFor(() => expect(screen.queryByRole("alertdialog")).toBeNull());
    expect(fundPortfolioAdminApi.deleteReport).not.toHaveBeenCalled();
  });
});
