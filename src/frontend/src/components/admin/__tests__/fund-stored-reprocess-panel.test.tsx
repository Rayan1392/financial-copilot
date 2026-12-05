import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  fundPortfolioAdminApi,
  type FundReprocessResult,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { FundStoredReprocessPanel } from "../fund-stored-reprocess-panel";

// Change portfolio-accuracy (BUG-107, AC-12): the reprocess runs as a dry run first; apply only after a confirmation.

vi.mock("@/integrations/financial-copilot/fund-portfolio-admin-client", () => ({
  fundPortfolioAdminApi: { reprocess: vi.fn() },
}));

const reprocess = vi.mocked(fundPortfolioAdminApi.reprocess);

function result(mode: "dry-run" | "apply"): FundReprocessResult {
  return {
    mode,
    reports: 12,
    reportsChanged: 1,
    rowsChanged: 2,
    changes: [
      {
        reportId: "r1",
        fundName: "پرتو ابتکار هدف",
        month: "1405/08/30",
        sheet: "سهام",
        row: 14,
        name: "گلتاش (تقدم)",
        field: "kind",
        before: "OrdinaryEquity",
        after: "PreemptiveRight",
      },
      {
        reportId: "r1",
        fundName: "پرتو ابتکار هدف",
        month: "1405/08/30",
        sheet: "سهام",
        row: 30,
        name: "رپویا",
        field: "capitalIncrease",
        before: null,
        after: "1300000",
      },
    ],
    needsReview: [
      {
        reportId: "r2",
        fundName: "صندوق دیگر",
        month: "1405/07/30",
        sheet: null,
        row: null,
        name: "",
        reason: "workbook-missing",
      },
    ],
  };
}

describe("FundStoredReprocessPanel", () => {
  beforeEach(() => reprocess.mockReset());

  it("shows the dry-run counts, changes and review rows without writing anything", async () => {
    reprocess.mockResolvedValue(result("dry-run"));
    const onApplied = vi.fn();
    render(<FundStoredReprocessPanel onApplied={onApplied} />);

    fireEvent.click(screen.getByRole("button", { name: "اجرای آزمایشی" }));

    const box = await screen.findByTestId("stored-reprocess-result");
    expect(reprocess).toHaveBeenCalledWith(false);
    expect(box).toHaveTextContent("نتیجهٔ اجرای آزمایشی");
    expect(box).toHaveTextContent("۱۲ گزارش بررسی شد");
    expect(box).toHaveTextContent("سهم ← حق تقدم");
    expect(box).toHaveTextContent("— ← ۱۳۰۰۰۰۰");
    expect(box).toHaveTextContent("فایل اصلی گزارش ذخیره نشده");
    expect(screen.getByRole("button", { name: "دانلود CSV" })).toBeInTheDocument();
    expect(onApplied).not.toHaveBeenCalled();
  });

  it("applies only after the on-page confirmation, then reloads the funds", async () => {
    reprocess.mockResolvedValueOnce(result("dry-run")).mockResolvedValueOnce(result("apply"));
    const onApplied = vi.fn();
    render(<FundStoredReprocessPanel onApplied={onApplied} />);

    fireEvent.click(screen.getByRole("button", { name: "اجرای آزمایشی" }));
    fireEvent.click(await screen.findByRole("button", { name: "اعمال بازپردازش" }));
    expect(reprocess).toHaveBeenCalledTimes(1);
    expect(screen.getByText(/۲ ردیف در ۱ گزارش اصلاح می‌شود/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "بله، اعمال شود" }));

    await waitFor(() => expect(onApplied).toHaveBeenCalledTimes(1));
    expect(reprocess).toHaveBeenLastCalledWith(true);
    expect(screen.getByTestId("stored-reprocess-result")).toHaveTextContent("اعمال شد");
    expect(screen.queryByRole("button", { name: "اعمال بازپردازش" })).toBeNull();
  });

  it("offers no apply when nothing changes", async () => {
    reprocess.mockResolvedValue({
      ...result("dry-run"),
      rowsChanged: 0,
      reportsChanged: 0,
      changes: [],
    });
    render(<FundStoredReprocessPanel onApplied={vi.fn()} />);

    fireEvent.click(screen.getByRole("button", { name: "اجرای آزمایشی" }));

    await screen.findByTestId("stored-reprocess-result");
    expect(screen.queryByRole("button", { name: "اعمال بازپردازش" })).toBeNull();
  });
});
