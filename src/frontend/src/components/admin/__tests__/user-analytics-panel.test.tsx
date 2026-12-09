import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { UserAnalyticsPanel } from "../user-analytics-panel";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import {
  adminApi,
  type AdminCreditReport,
  type AdminCreditUsersPage,
  type AdminUserAnalyticsCube,
} from "@/integrations/financial-copilot/admin-client";

vi.mock("@/integrations/financial-copilot/admin-client", () => ({
  adminApi: {
    userAnalytics: vi.fn(),
    creditReport: vi.fn(),
    creditUsers: vi.fn(),
    creditUsersCsv: vi.fn(),
  },
}));

const cube: AdminUserAnalyticsCube = {
  cells: [
    {
      acquisitionSource: "tahlilapp",
      plan: "Free",
      status: "enabled",
      activity: "active7d",
      registeredOn: "2026-11-01",
      users: 10,
    },
    {
      acquisitionSource: "tahlilapp",
      plan: "Plus",
      status: "enabled",
      activity: "dormant",
      registeredOn: "2026-11-02",
      users: 4,
    },
    {
      acquisitionSource: "native",
      plan: "none",
      status: "enabled",
      activity: "never",
      registeredOn: null,
      users: 6,
    },
  ],
  plans: [
    { code: "Free", name: "Free" },
    { code: "Plus", name: "Plus" },
  ],
  subscriptionBreakdownAvailable: true,
  reportingTimeZone: "Asia/Tehran",
  asOfUtc: "2026-11-09T08:00:00Z",
  planSources: [
    { plan: "Free", source: "tahlilapp", users: 10 },
    { plan: "Plus", source: "manual", users: 1 },
    { plan: "Plus", source: "tahlilapp", users: 3 },
  ],
};

const buckets = { zero: 0, low: 0, medium: 0, high: 0 };
const creditReport: AdminCreditReport = {
  asOfUtc: "2026-11-09T08:00:00Z",
  reportingTimeZone: "Asia/Tehran",
  unlimitedPlanCodes: ["Max"],
  totals: {
    users: 5,
    unlimitedUsers: 1,
    remainingCredits: 340,
    averageCredits: 85,
    medianCredits: 20,
    usersWithoutCredit: 2,
    expiringWithin7Days: 90,
    loggedInWithin30Days: 2,
    tahlilAppUsers: 4,
    manualUsers: 1,
    buckets: { zero: 2, low: 0, medium: 1, high: 1 },
  },
  plans: [
    {
      planCode: "Max",
      planName: "Max",
      isUnlimited: true,
      users: 1,
      tahlilAppUsers: 1,
      manualUsers: 0,
      remainingCredits: 0,
      averageCredits: null,
      medianCredits: null,
      usersWithoutCredit: 0,
      expiringWithin7Days: 0,
      loggedInWithin30Days: 1,
      buckets,
    },
    {
      planCode: "Plus",
      planName: "Plus",
      isUnlimited: false,
      users: 4,
      tahlilAppUsers: 3,
      manualUsers: 1,
      remainingCredits: 300,
      averageCredits: 75,
      medianCredits: 70,
      usersWithoutCredit: 2,
      expiringWithin7Days: 90,
      loggedInWithin30Days: 1,
      buckets: { zero: 2, low: 0, medium: 1, high: 1 },
    },
  ],
};
const firstCreditPage: AdminCreditUsersPage = {
  items: [
    {
      userId: "user-1",
      customerAccountId: "account-1",
      email: "plus@example.test",
      displayName: "Plus User",
      status: "enabled",
      planCode: "Plus",
      planSource: "tahlilapp",
      isUnlimited: false,
      hasWallet: true,
      remainingCredits: 0,
      planCredits: 0,
      topUpCredits: 0,
      nextExpiryUtc: null,
      lastSuccessfulLoginAtUtc: null,
      lastLoginProviderCode: null,
      lastQuestionAtUtc: null,
      planEffectiveFromUtc: "2026-10-01T08:00:00Z",
      lastExternalSyncAtUtc: "2026-11-09T07:00:00Z",
    },
  ],
  nextCursor: "next-credit-page",
  hasMore: true,
  totalMatches: 4,
  asOfUtc: "2026-11-09T08:00:00Z",
};

describe("UserAnalyticsPanel", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(adminApi.userAnalytics).mockResolvedValue(cube);
  });

  it("drills a source down into its plans", async () => {
    render(<UserAnalyticsPanel tab="analysis" />);

    const drill = (await screen.findByText("تحلیل سلسله‌مراتبی (Drill-down)")).closest("section")!;
    const tahlilApp = within(drill).getByRole("button", { name: /تحلیل‌اپ/ });
    expect(tahlilApp).toHaveAttribute("aria-expanded", "false");

    fireEvent.click(tahlilApp);

    expect(tahlilApp).toHaveAttribute("aria-expanded", "true");
    expect(within(drill).getByRole("button", { name: /رایگان/ })).toBeInTheDocument();
    expect(within(drill).getByRole("button", { name: /پلاس/ })).toBeInTheDocument();
  });

  it("cross-filters the whole page from a slicer", async () => {
    render(<UserAnalyticsPanel />);

    await screen.findByRole("region", { name: "شاخص‌های کلیدی" });
    const usersKpi = () =>
      screen.getByText("کاربران (با فیلتر فعلی)").closest("div")!.parentElement!;
    expect(within(usersKpi()).getByText("۲۰")).toBeInTheDocument();

    const slicers = screen.getByRole("region", { name: "تفکیک‌ها" });
    fireEvent.click(within(slicers).getByRole("button", { name: /تحلیل‌اپ/ }));

    expect(within(usersKpi()).getByText("۱۴")).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "حذف فیلتر منبع جذب: تحلیل‌اپ" }),
    ).toBeInTheDocument();
  });

  it("keeps the open tab in the URL through onTabChange", async () => {
    const onTabChange = vi.fn();
    render(<UserAnalyticsPanel tab="overview" onTabChange={onTabChange} />);

    const tabs = await screen.findByRole("tablist", { name: "بخش‌های آمار کاربران" });
    expect(
      within(tabs)
        .getAllByRole("tab")
        .map((tab) => tab.textContent?.trim()),
    ).toEqual(["نمای کلی", "اشتراک و اعتبار", "تحلیل چندبعدی", "روند"]);
    fireEvent.mouseDown(within(tabs).getByRole("tab", { name: "روند" }));
    expect(onTabChange).toHaveBeenCalledWith("trend");
  });

  it("shows remaining credit per plan and a filtered, paged user list", async () => {
    vi.mocked(adminApi.creditReport).mockResolvedValue(creditReport);
    vi.mocked(adminApi.creditUsers)
      .mockResolvedValueOnce(firstCreditPage)
      .mockResolvedValueOnce({ ...firstCreditPage, items: [firstCreditPage.items[0]] })
      .mockResolvedValue({ ...firstCreditPage, hasMore: false, nextCursor: null });

    render(<UserAnalyticsPanel tab="credits" />);

    const plans = await screen.findByRole("region", { name: "اعتبار به تفکیک اشتراک" });
    const plusRow = within(plans).getByRole("button", { name: "پلاس" }).closest("tr")!;
    expect(within(plusRow).getByText("تحلیل‌اپ ۳ · دستی ۱")).toBeInTheDocument();
    expect(within(plusRow).getByText("۳۰۰")).toBeInTheDocument();
    const maxRow = within(plans).getByRole("button", { name: "مکس" }).closest("tr")!;
    expect(within(maxRow).getAllByText("نامحدود").length).toBeGreaterThan(0);

    const list = await screen.findByRole("region", { name: "کاربران و اعتبار" });
    expect(await within(list).findAllByText("plus@example.test")).not.toHaveLength(0);
    expect(within(list).getAllByText("هرگز").length).toBeGreaterThan(0);
    expect(adminApi.creditUsers).toHaveBeenLastCalledWith(
      expect.objectContaining({ pageSize: 20, cursor: null, sort: "credit-asc", plan: "" }),
    );

    fireEvent.click(within(list).getByRole("button", { name: "بعدی" }));
    await waitFor(() =>
      expect(adminApi.creditUsers).toHaveBeenLastCalledWith(
        expect.objectContaining({ cursor: "next-credit-page" }),
      ),
    );

    // Clicking a plan row filters the list and starts again from the first page.
    fireEvent.click(within(plans).getByRole("button", { name: "پلاس" }));
    await waitFor(() =>
      expect(adminApi.creditUsers).toHaveBeenLastCalledWith(
        expect.objectContaining({ plan: "Plus", cursor: null }),
      ),
    );
    fireEvent.change(screen.getByRole("combobox", { name: "آخرین ورود" }), {
      target: { value: "never" },
    });
    await waitFor(() =>
      expect(adminApi.creditUsers).toHaveBeenLastCalledWith(
        expect.objectContaining({ plan: "Plus", lastLogin: "never" }),
      ),
    );
  });

  it("explains a missing credit permission", async () => {
    vi.mocked(adminApi.creditReport).mockRejectedValue(
      new FinancialCopilotApiError("Forbidden", 403),
    );
    vi.mocked(adminApi.creditUsers).mockRejectedValue(
      new FinancialCopilotApiError("Forbidden", 403),
    );

    render(<UserAnalyticsPanel tab="credits" />);

    expect(await screen.findByText(/«خواندن دفتر مصرف» لازم است/)).toBeInTheDocument();
  });

  it("explains a missing subscription permission instead of showing plans", async () => {
    vi.mocked(adminApi.userAnalytics).mockResolvedValue({
      ...cube,
      cells: cube.cells.map((cell) => ({ ...cell, plan: "restricted" })),
      plans: [],
      subscriptionBreakdownAvailable: false,
    });

    render(<UserAnalyticsPanel />);

    expect(await screen.findByText(/مجوز «خواندن اشتراک‌ها» لازم است/)).toBeInTheDocument();
    expect(screen.queryByRole("option", { name: "اشتراک" })).not.toBeInTheDocument();
  });
});
