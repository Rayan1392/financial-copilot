import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import {
  createMemoryHistory,
  createRootRoute,
  createRouter,
  RouterProvider,
} from "@tanstack/react-router";
import { fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { ReactNode } from "react";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import type { MonthlyActivityAlertSettings as Settings } from "@/integrations/financial-copilot/monthly-activity-alerts";

// BUG-081: the monthly activity alert is reached from «هشدارها» in both account menus, with or without
// Telegram; the pages themselves are tested, not only the settings block.

const settings: Settings = {
  enabled: false,
  scope: "FollowedSymbols",
  mode: "BigMoves",
  monthlyCreditCap: 30,
  version: 3,
  followedCompanies: 8,
  creditsPerMessage: 1,
  creditsUsedThisMonth: 0,
  telegramLinked: false,
  inAppDelivery: true,
  estimateMonths: 0,
  estimates: [],
};

const state = vi.hoisted(() => ({
  alert: vi.fn(),
  telegramLink: vi.fn(),
}));

vi.mock("@/integrations/financial-copilot/monthly-activity-alerts", async (importOriginal) => ({
  ...(await importOriginal<
    typeof import("@/integrations/financial-copilot/monthly-activity-alerts")
  >()),
  getMyMonthlyActivityAlert: () => state.alert(),
  updateMyMonthlyActivityAlert: () => Promise.reject(new Error("not used")),
}));
vi.mock("@/integrations/financial-copilot/telegram-link", () => ({
  getMessengerConnections: () => state.telegramLink(),
  setMessengerNotifications: () => Promise.reject(new Error("not used")),
  getTelegramEntitlement: () => Promise.reject(new Error("not used")),
  createTelegramLinkChallenge: () => Promise.reject(new Error("not used")),
  unlinkTelegram: () => Promise.reject(new Error("not used")),
}));
vi.mock("@/components/app/codal-alert-settings", () => ({
  CodalAlertSettings: () => <p>تنظیم هشدار کدال</p>,
}));
vi.mock("@/lib/chat.functions", () => ({
  getChatCapabilityAvailability: () => Promise.resolve({}),
}));
vi.mock("@/components/mobile/mobile-screen", () => ({
  MobileScreen: ({ title, children }: { title: string; children: ReactNode }) => (
    <main>
      <h1>{title}</h1>
      {children}
    </main>
  ),
}));
vi.mock("@/components/mobile/credit-summary", () => ({ CreditSummary: () => null }));
vi.mock("@/components/mobile/admin-panel-link", () => ({ AdminPanelLink: () => null }));
vi.mock("@/components/app/in-app-message-queries", () => ({
  useUnreadMessages: () => ({ count: 0, label: "" }),
}));
vi.mock("@/lib/workspace/queries", () => ({ useOwnProfile: () => ({ data: undefined }) }));
vi.mock("@/integrations/financial-copilot/auth", () => ({
  getOwnProfile: () => Promise.reject(new Error("no profile")),
  getAccountSummary: () => Promise.reject(new Error("no summary")),
  logout: () => Promise.resolve(),
  getStoredAuthenticatedUser: () => ({ tenantId: "t", userId: "u" }),
  subscribeToAuthChanges: () => () => {},
}));

const { AccountMenu } = await import("../account-menu");
const MobileAccount = (await import("@/routes/m.account.index")).Route.options.component!;
const DesktopAlerts = (await import("@/routes/_app.alerts")).Route.options.component!;
const MobileAlerts = (await import("@/routes/m.account.alerts")).Route.options.component!;
const TelegramPage = (await import("@/routes/_app.messengers")).Route.options.component!;

async function show(content: ReactNode) {
  const router = createRouter({
    routeTree: createRootRoute({
      component: () => (
        <>
          <span data-testid="ready" />
          {content}
        </>
      ),
    }),
    history: createMemoryHistory({ initialEntries: ["/"] }),
  });
  render(
    <QueryClientProvider client={new QueryClient()}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  );
  await screen.findByTestId("ready");
}

const openMenu = () =>
  fireEvent.keyDown(screen.getByRole("button", { name: /منوی حساب/ }), { key: "Enter" });
const featureOff = () => Promise.reject(new FinancialCopilotApiError("not found", 404));
const telegramCard = (linked: boolean) =>
  Promise.resolve({
    baleEnabled: false,
    messengers: [
      { platform: "telegram", linked, notificationsEnabled: true, botUrl: "https://t.me/bot" },
    ],
  });
const notLinked = () => telegramCard(false);

beforeEach(() => {
  state.alert.mockReset().mockResolvedValue(settings);
  state.telegramLink.mockReset().mockImplementation(notLinked);
});

describe("while the alert is on", () => {
  it("is in the desktop account menu", async () => {
    await show(<AccountMenu variant="full" showAdmin={false} onSignOut={() => {}} />);
    await vi.waitFor(() => expect(state.alert).toHaveBeenCalled());
    openMenu();
    expect(await screen.findByRole("menuitem", { name: "هشدارها" })).toHaveAttribute(
      "href",
      "/alerts",
    );
  });

  it("is on the phone's account page", async () => {
    await show(<MobileAccount />);
    expect(await screen.findByRole("link", { name: "هشدارها" })).toHaveAttribute(
      "href",
      "/m/account/alerts",
    );
  });

  it.each([
    ["desktop", DesktopAlerts],
    ["phone", MobileAlerts],
  ])("can be turned on from the %s page without Telegram", async (_name, Page) => {
    await show(<Page />);
    expect(await screen.findByRole("heading", { name: "هشدارها" })).toBeInTheDocument();
    expect(await screen.findByLabelText("همهٔ شرکت‌ها")).toBeInTheDocument();
    // The label also carries the count, «(۸ نماد)».
    expect(screen.getByLabelText(/^نمادهای دنبال‌شدهٔ من/)).toBeInTheDocument();
    expect(screen.getByRole("switch")).not.toBeDisabled();
  });

  it.each([
    ["not linked", notLinked],
    ["linked", () => telegramCard(true)],
  ])("is only pointed to from the messengers page (%s)", async (name, link) => {
    state.telegramLink.mockImplementation(link);
    await show(<TelegramPage />);
    const pointer = await screen.findByRole("link", { name: "«هشدارها»" });
    expect(pointer).toHaveAttribute("href", "/alerts");
    expect(screen.queryByRole("switch")).toBeNull();
    expect(screen.queryByText("هشدار گزارش تولید و فروش ماهانه")).toBeNull();
    if (name === "linked") expect(await screen.findByText("تنظیم هشدار کدال")).toBeInTheDocument();
  });
});

describe("while the alert is off on the server", () => {
  beforeEach(() => void state.alert.mockImplementation(featureOff));

  it("shows no entry point", async () => {
    await show(
      <>
        <AccountMenu variant="full" showAdmin={false} onSignOut={() => {}} />
        <MobileAccount />
        <TelegramPage />
      </>,
    );
    await vi.waitFor(() => expect(state.alert).toHaveBeenCalled());
    await vi.waitFor(() => expect(state.telegramLink).toHaveBeenCalled());
    expect(screen.queryByRole("link", { name: "هشدارها" })).toBeNull();
    expect(screen.queryByRole("link", { name: "«هشدارها»" })).toBeNull();
    openMenu();
    expect(await screen.findByRole("menuitem", { name: "پروفایل حساب" })).toBeTruthy();
    expect(screen.queryByRole("menuitem", { name: "هشدارها" })).toBeNull();
  });

  it("says so on the page", async () => {
    await show(<DesktopAlerts />);
    expect(await screen.findByText("این بخش فعلاً در دسترس نیست.")).toBeInTheDocument();
    expect(screen.queryByRole("switch")).toBeNull();
  });
});
