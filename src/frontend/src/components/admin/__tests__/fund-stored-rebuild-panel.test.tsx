import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  fundPortfolioAdminApi,
  type FundRebuildResult,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { FundStoredRebuildPanel } from "../fund-stored-rebuild-panel";

// BUG-110: the full rebuild from stored workbooks runs as a dry run first; apply only after a confirmation.

vi.mock("@/integrations/financial-copilot/fund-portfolio-admin-client", () => ({
  fundPortfolioAdminApi: { rebuild: vi.fn() },
}));

const rebuild = vi.mocked(fundPortfolioAdminApi.rebuild);

function result(mode: "dry-run" | "apply", changed = 1): FundRebuildResult {
  return {
    mode,
    reports: 40,
    reportsChanged: changed,
    items:
      changed === 0
        ? []
        : [
            {
              reportId: "r1",
              fundName: "تکپاد",
              month: "1405/08/30",
              linesBefore: 20,
              linesAfter: 65,
              valueBefore: 12_000_000_000_000,
              valueAfter: 38_654_466_097_198,
              depositsBefore: 3,
              depositsAfter: 3,
              sheetsAdded: ["سهام1", "سهام2"],
              newIssueCodes: [],
              newReportId: mode === "apply" ? "r9" : null,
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
        reason: "blocked-today",
      },
    ],
  };
}

describe("FundStoredRebuildPanel", () => {
  beforeEach(() => rebuild.mockReset());

  it("shows the dry-run lines, added sheets and review rows without writing", async () => {
    rebuild.mockResolvedValue(result("dry-run"));
    const onApplied = vi.fn();
    render(<FundStoredRebuildPanel onApplied={onApplied} />);

    fireEvent.click(screen.getByRole("button", { name: "اجرای آزمایشی بازخوانی" }));

    const box = await screen.findByTestId("stored-rebuild-result");
    expect(rebuild).toHaveBeenCalledWith(false);
    expect(box).toHaveTextContent("۴۰ گزارش بررسی شد");
    expect(box).toHaveTextContent("۲۰ ← ۶۵");
    expect(box).toHaveTextContent("سهام1، سهام2");
    expect(box).toHaveTextContent("فایل با خوانندهٔ فعلی هم خطای مانع ثبت دارد");
    expect(onApplied).not.toHaveBeenCalled();
  });

  it("applies only after the confirmation, then reloads", async () => {
    rebuild.mockResolvedValueOnce(result("dry-run")).mockResolvedValueOnce(result("apply"));
    const onApplied = vi.fn();
    render(<FundStoredRebuildPanel onApplied={onApplied} />);

    fireEvent.click(screen.getByRole("button", { name: "اجرای آزمایشی بازخوانی" }));
    fireEvent.click(await screen.findByRole("button", { name: "اعمال بازخوانی" }));
    expect(rebuild).toHaveBeenCalledTimes(1);

    fireEvent.click(screen.getByRole("button", { name: "بله، اعمال شود" }));

    await waitFor(() => expect(onApplied).toHaveBeenCalledTimes(1));
    expect(rebuild).toHaveBeenLastCalledWith(true);
    expect(screen.getByTestId("stored-rebuild-result")).toHaveTextContent("اعمال شد");
  });

  it("offers no apply when nothing reads differently", async () => {
    rebuild.mockResolvedValue(result("dry-run", 0));
    render(<FundStoredRebuildPanel onApplied={vi.fn()} />);

    fireEvent.click(screen.getByRole("button", { name: "اجرای آزمایشی بازخوانی" }));

    await screen.findByTestId("stored-rebuild-result");
    expect(screen.queryByRole("button", { name: "اعمال بازخوانی" })).toBeNull();
  });
});
