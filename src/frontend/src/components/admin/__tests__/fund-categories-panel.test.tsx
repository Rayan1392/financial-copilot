import { fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fundCategoriesAdminApi } from "@/integrations/financial-copilot/fund-categories-admin-client";
import { FundCategoriesPanel } from "../fund-categories-panel";

// Feature 187: the «دسته‌بندی صندوق‌ها» admin panel: counts, the Unknown queue, dry run then confirmed apply, override.
vi.mock("@/integrations/financial-copilot/fund-categories-admin-client", () => ({
  fundCategoriesAdminApi: { get: vi.fn(), dryRun: vi.fn(), apply: vi.fn(), override: vi.fn() },
}));

const categories = [
  { category: "gold", label: "طلا", count: 1 },
  { category: "other-commodity", label: "کالایی", count: 0 },
  { category: "unknown", label: "نامشخص", count: 1 },
];
const unknownRow = {
  key: "i:11111111111111111111111111111111",
  symbol: "سافرون",
  name: "صندوق س. كالاي گنجينه زمين",
  category: "unknown",
  categoryLabel: "نامشخص",
  suggested: "gold",
  source: "NameRule",
  evidence: "کالای",
  reviewedBy: null,
  reviewReason: null,
  updatedAtUtc: "2026-12-06T10:00:00Z",
};
const run = {
  applied: false,
  universe: 2,
  added: 2,
  changed: 0,
  unchanged: 0,
  keptAdminDecisions: 0,
  providerTitlesSeen: 0,
  providerTitlesMapped: 0,
  categoriesAfter: categories,
  sourcesAfter: [],
  changes: [],
};

describe("FundCategoriesPanel", () => {
  beforeEach(() => {
    vi.mocked(fundCategoriesAdminApi.get).mockResolvedValue({
      universe: 2,
      classified: 2,
      notYetClassified: 0,
      categories,
      sources: [{ source: "NameRule", count: 2 }],
      rows: [unknownRow],
      totalRows: 1,
    });
  });

  it("applies only after a dry run and an on-page confirmation", async () => {
    vi.mocked(fundCategoriesAdminApi.dryRun).mockResolvedValue(run);
    vi.mocked(fundCategoriesAdminApi.apply).mockResolvedValue({ ...run, applied: true });
    render(<FundCategoriesPanel />);
    expect(await screen.findByText("سافرون")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "اعمال" })).toBeNull();

    fireEvent.click(screen.getByRole("button", { name: "اجرای آزمایشی" }));
    fireEvent.click(await screen.findByRole("button", { name: "اعمال" }));
    fireEvent.click(screen.getByRole("button", { name: "بله، اعمال شود" }));
    expect(await screen.findByText(/اعمال شد/u)).toBeInTheDocument();
    expect(fundCategoriesAdminApi.apply).toHaveBeenCalledTimes(1);
  });

  it("saves the admin's category with a reason", async () => {
    vi.mocked(fundCategoriesAdminApi.override).mockResolvedValue({
      ...unknownRow,
      category: "other-commodity",
    });
    render(<FundCategoriesPanel />);
    fireEvent.click(await screen.findByRole("button", { name: "تغییر دسته" }));
    fireEvent.change(screen.getByLabelText("دستهٔ تازه"), { target: { value: "other-commodity" } });
    const save = screen.getByRole("button", { name: "ذخیره" });
    expect(save).toBeDisabled();
    fireEvent.change(screen.getByLabelText("دلیل تغییر"), { target: { value: "گواهی زعفران" } });
    fireEvent.click(save);
    await vi.waitFor(() =>
      expect(fundCategoriesAdminApi.override).toHaveBeenCalledWith(
        unknownRow.key,
        "other-commodity",
        "گواهی زعفران",
      ),
    );
  });
});
