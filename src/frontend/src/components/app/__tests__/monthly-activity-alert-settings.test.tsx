import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import {
  createMemoryHistory,
  createRootRoute,
  createRouter,
  RouterProvider,
} from "@tanstack/react-router";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import type { MonthlyActivityAlertSettings as Settings } from "@/integrations/financial-copilot/monthly-activity-alerts";
import { MonthlyActivityAlertSettings } from "../monthly-activity-alert-settings";

const base: Settings = {
  enabled: false,
  scope: "FollowedSymbols",
  mode: "BigMoves",
  monthlyCreditCap: 30,
  version: 3,
  followedCompanies: 8,
  creditsPerMessage: 1,
  creditsUsedThisMonth: 4,
  telegramLinked: true,
  estimateMonths: 3,
  estimates: [
    { mode: "BigMoves", messagesPerMonth: 1.3, creditsPerMonth: 1.3 },
    { mode: "AllImportantChanges", messagesPerMonth: 3.7, creditsPerMonth: 3.7 },
  ],
};

const get = vi.fn<() => Promise<Settings>>();
const update = vi.fn<(change: unknown) => Promise<Settings>>();

vi.mock("@/integrations/financial-copilot/monthly-activity-alerts", async (importOriginal) => ({
  ...(await importOriginal<
    typeof import("@/integrations/financial-copilot/monthly-activity-alerts")
  >()),
  getMyMonthlyActivityAlert: () => get(),
  updateMyMonthlyActivityAlert: (change: unknown) => update(change),
}));

// The block links to «اتصال تلگرام», so it is rendered inside a router.
async function renderSettings() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createRouter({
    routeTree: createRootRoute({
      component: () => (
        <div data-testid="host">
          <MonthlyActivityAlertSettings />
        </div>
      ),
    }),
    history: createMemoryHistory({ initialEntries: ["/"] }),
  });
  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  );
  return { container: await screen.findByTestId("host") };
}

describe("MonthlyActivityAlertSettings", () => {
  beforeEach(() => {
    get.mockReset();
    update.mockReset();
    get.mockResolvedValue(base);
  });

  it("shows the two modes with their estimate, the price of a message and this month's spending", async () => {
    await renderSettings();

    expect(await screen.findByText("جهش‌ها و افت‌های بزرگ")).toBeInTheDocument();
    expect(screen.getByText("همهٔ تغییرات مهم")).toBeInTheDocument();
    const text = screen.getByRole("region").textContent ?? "";
    expect(text).toMatch(/ماهی ۱[.٫]۳ پیام و ۱[.٫]۳ اعتبار/);
    expect(text).toMatch(/ماهی ۳[.٫]۷ پیام و ۳[.٫]۷ اعتبار/);
    expect(text).toContain("هر پیام ۱ اعتبار");
    expect(text).toContain("مصرف این ماه: ۴ از ۳۰ اعتبار");
    expect(screen.getByText("(۸ نماد)")).toBeInTheDocument();
  });

  it("saves a change with the version it read, and takes the default cap when the scope changes", async () => {
    update.mockResolvedValue({ ...base, enabled: true, version: 4 });
    await renderSettings();

    fireEvent.click(await screen.findByRole("switch"));
    await waitFor(() =>
      expect(update).toHaveBeenCalledWith({
        enabled: true,
        scope: "FollowedSymbols",
        mode: "BigMoves",
        monthlyCreditCap: 30,
        version: 3,
      }),
    );

    update.mockResolvedValue({ ...base, enabled: true, scope: "AllCompanies", version: 5 });
    fireEvent.click(screen.getByLabelText("همهٔ شرکت‌ها"));
    await waitFor(() =>
      expect(update).toHaveBeenLastCalledWith({
        enabled: true,
        scope: "AllCompanies",
        mode: "BigMoves",
        monthlyCreditCap: null,
        version: 4,
      }),
    );
  });

  it("saves the cap only when it is a whole number in range", async () => {
    update.mockResolvedValue({ ...base, monthlyCreditCap: 60, version: 4 });
    await renderSettings();
    const input = await screen.findByLabelText("سقف مصرف ماهانه (اعتبار)");
    const button = screen.getByRole("button", { name: "ذخیرهٔ سقف" });

    expect(button).toBeDisabled();
    fireEvent.change(input, { target: { value: "6000" } });
    expect(button).toBeDisabled();
    fireEvent.change(input, { target: { value: "60" } });
    fireEvent.click(button);

    await waitFor(() =>
      expect(update).toHaveBeenCalledWith(
        expect.objectContaining({ monthlyCreditCap: 60, version: 3 }),
      ),
    );
  });

  it("cannot be turned on without a linked Telegram account", async () => {
    get.mockResolvedValue({ ...base, telegramLinked: false });
    await renderSettings();

    const link = await screen.findByRole("link", { name: "حساب تلگرام یا بله خود را وصل کنید" });
    expect(link).toHaveAttribute("href", "/messengers");
    expect(screen.getByRole("switch")).toBeDisabled();
  });

  it("with in-app delivery on, can be turned on without Telegram and says where the alert arrives and when it is charged", async () => {
    get.mockResolvedValue({ ...base, telegramLinked: false, inAppDelivery: true });
    await renderSettings();

    expect(await screen.findByText(/در بخش «پیام‌ها»ی برنامه برایتان می‌آید/)).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "حساب تلگرام یا بله خود را وصل کنید" })).toBeNull();
    expect(
      screen.getByText(/پیام‌رسانی وصل نیست؛ پیام فقط در «پیام‌ها» می‌آید/),
    ).toBeInTheDocument();
    expect(screen.getByRole("switch")).not.toBeDisabled();
    const text = screen.getByRole("region").textContent ?? "";
    expect(text).toContain(
      "هنگام ثبت پیام در «پیام‌ها» کسر می‌شود؛ ارسال در تلگرام و بله رایگان است.",
    );
  });

  it("tells the user when the setting changed elsewhere", async () => {
    update.mockRejectedValue(new FinancialCopilotApiError("conflict", 409));
    await renderSettings();

    fireEvent.click(await screen.findByRole("switch"));

    expect(await screen.findByRole("alert")).toHaveTextContent("جای دیگری تغییر کرده است");
  });

  it("renders nothing while the feature is off on the server", async () => {
    get.mockRejectedValue(new FinancialCopilotApiError("not found", 404));
    const { container } = await renderSettings();

    await waitFor(() => expect(get).toHaveBeenCalled());
    await waitFor(() => expect(container).toBeEmptyDOMElement());
  });
});
