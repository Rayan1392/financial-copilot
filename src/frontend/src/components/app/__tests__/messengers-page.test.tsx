import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";

const api = vi.hoisted(() => ({
  getMessengerConnections: vi.fn(),
  createTelegramLinkChallenge: vi.fn(),
  getTelegramEntitlement: vi.fn(),
  setMessengerNotifications: vi.fn(),
  unlinkTelegram: vi.fn(),
}));

vi.mock("@tanstack/react-router", () => ({
  createFileRoute: () => (options: Record<string, unknown>) => ({ options }),
  redirect: (value: unknown) => value,
  Link: ({ children, to }: { children: React.ReactNode; to: string }) => (
    <a href={to}>{children}</a>
  ),
}));
vi.mock("@/integrations/financial-copilot/telegram-link", () => api);
vi.mock("@/components/app/codal-alert-settings", () => ({
  CodalAlertSettings: () => <div data-testid="codal-alerts" />,
}));
vi.mock("@/components/app/monthly-activity-alert-queries", () => ({
  ALERTS_TITLE: "هشدارها",
  useMonthlyActivityAlertAvailable: () => false,
}));
vi.mock("@/lib/telegram-mini-app/telegram-mini-app", () => ({
  useTelegramMiniAppEnabled: () => false,
}));
vi.mock("@/lib/messenger-mini-app/bale-mini-app", () => ({ useBaleMiniAppEnabled: () => true }));

import { Route } from "@/routes/_app.messengers";
import { Route as OldRoute } from "@/routes/_app.telegram-link";

function renderPage() {
  const Page = (Route as unknown as { options: { component: () => React.ReactElement } }).options
    .component;
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <Page />
    </QueryClientProvider>,
  );
}

afterEach(() => vi.clearAllMocks());

describe("Feature 202 «اتصال به پیام‌رسان‌ها»", () => {
  it("shows only Telegram while Bale is off", async () => {
    api.getMessengerConnections.mockResolvedValue({
      baleEnabled: false,
      messengers: [
        { platform: "telegram", linked: false, notificationsEnabled: true, botUrl: "x" },
      ],
    });
    renderPage();
    expect(await screen.findByRole("button", { name: "اتصال به تلگرام" })).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "بله" })).toBeNull();
    expect(screen.queryByTestId("codal-alerts")).toBeNull();
  });

  it("gives Bale a code to send to the bot", async () => {
    api.getMessengerConnections.mockResolvedValue({
      baleEnabled: true,
      messengers: [
        { platform: "telegram", linked: false, notificationsEnabled: true, botUrl: "t" },
        {
          platform: "bale",
          linked: false,
          notificationsEnabled: false,
          botUrl: "https://ble.ir/SapioBot",
        },
      ],
    });
    api.createTelegramLinkChallenge.mockResolvedValue({
      deepLink: "https://ble.ir/SapioBot",
      expiresAtUtc: "2026-12-12T08:00:00Z",
      correlationId: "c",
      code: "K7M2Q9XA",
    });
    renderPage();
    fireEvent.click(await screen.findByRole("button", { name: "اتصال به بله" }));

    expect(await screen.findByText("K7M2Q9XA")).toBeInTheDocument();
    expect(api.createTelegramLinkChallenge).toHaveBeenCalledWith("bale");
    expect(screen.getByText("باز کردن بازوی بله").getAttribute("href")).toBe(
      "https://ble.ir/SapioBot",
    );
  });

  it("offers an alerts switch per messenger when both are linked", async () => {
    api.getMessengerConnections.mockResolvedValue({
      baleEnabled: true,
      messengers: [
        {
          platform: "telegram",
          linked: true,
          username: "kam",
          notificationsEnabled: true,
          botUrl: "t",
        },
        { platform: "bale", linked: true, notificationsEnabled: false, botUrl: "b" },
      ],
    });
    api.getTelegramEntitlement.mockRejectedValue(new Error("none"));
    api.setMessengerNotifications.mockResolvedValue(undefined);
    renderPage();

    const baleSwitch = await screen.findByRole("switch", { name: "هشدارها در بله" });
    expect(baleSwitch).toHaveAttribute("aria-checked", "false");
    expect(screen.getByRole("switch", { name: "هشدارها در تلگرام" })).toHaveAttribute(
      "aria-checked",
      "true",
    );
    expect(screen.getByTestId("codal-alerts")).toBeInTheDocument();
    expect(screen.getByText(/در بازوی ساپیو دکمهٔ «باز کردن ساپیو»/)).toBeInTheDocument();

    fireEvent.click(baleSwitch);
    await waitFor(() => expect(api.setMessengerNotifications).toHaveBeenCalledWith("bale", true));
  });

  it("falls back to Telegram when the server does not know the messengers page", async () => {
    api.getMessengerConnections.mockRejectedValue(new Error("404"));
    renderPage();
    expect(await screen.findByRole("button", { name: "اتصال به تلگرام" })).toBeInTheDocument();
  });

  it("moves the old Telegram link page to the Telegram card", () => {
    const beforeLoad = (OldRoute as unknown as { options: { beforeLoad: () => void } }).options
      .beforeLoad;
    expect(() => beforeLoad()).toThrow();
    try {
      beforeLoad();
    } catch (target) {
      expect(target).toEqual({ to: "/messengers", hash: "telegram", replace: true });
    }
  });
});
