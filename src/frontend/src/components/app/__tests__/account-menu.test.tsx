import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import {
  createMemoryHistory,
  createRootRoute,
  createRouter,
  RouterProvider,
} from "@tanstack/react-router";
import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";

const onSignOut = vi.fn();
const { summary } = vi.hoisted(() => ({ summary: vi.fn() }));

vi.mock("@/integrations/financial-copilot/in-app-messages", () => ({ messageApi: { summary } }));

vi.mock("@/integrations/financial-copilot/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/integrations/financial-copilot/auth")>()),
  // A user without a TahlilApp profile: the header chip hides, the menu must still work.
  getOwnProfile: () => Promise.reject(new Error("no TahlilApp profile")),
  getStoredAuthenticatedUser: () => ({
    userId: "u1",
    email: "user@example.com",
    tenantId: "t1",
    roles: [],
    permissions: [],
  }),
}));

const { AccountMenu } = await import("../account-menu");

function renderMenu(variant: "full" | "rail" = "full") {
  const router = createRouter({
    routeTree: createRootRoute({
      component: () => (
        <>
          <span data-testid="router-ready" />
          <AccountMenu
            variant={variant}
            creditSummary="۶۶۴ از ۲٬۶۰۰"
            showAdmin={false}
            onSignOut={onSignOut}
          />
        </>
      ),
    }),
    history: createMemoryHistory({ initialEntries: ["/chat"] }),
  });
  return render(
    <QueryClientProvider client={new QueryClient()}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  );
}

describe("AccountMenu", () => {
  it("keeps profile, Telegram, credit and sign-out reachable without a TahlilApp display name", async () => {
    summary.mockResolvedValue({ unreadCount: 0 });
    renderMenu();
    await screen.findByTestId("router-ready");

    const trigger = screen.getByRole("button", { name: "منوی حساب: حساب کاربری" });
    fireEvent.keyDown(trigger, { key: "Enter" });

    expect(await screen.findByRole("menuitem", { name: "پروفایل حساب" })).toHaveAttribute(
      "href",
      "/profile",
    );
    expect(screen.getByRole("menuitem", { name: "اتصال به پیام‌رسان‌ها" })).toHaveAttribute(
      "href",
      "/messengers",
    );
    // Feature 203: guides and support live in one «راهنما و پشتیبانی» sub-menu.
    expect(screen.queryByRole("menuitem", { name: "پشتیبانی و ارتباط با ما" })).toBeNull();
    expect(screen.getByRole("menuitem", { name: "راهنما و پشتیبانی" })).toBeInTheDocument();
    expect(screen.queryByRole("menuitem", { name: "پنل مدیریت" })).not.toBeInTheDocument();
    // Feature 213: the release version moved here from under the home composer.
    expect(screen.getByTestId("account-menu-release")).toHaveAttribute("href", "/releases");
    expect(screen.getByTestId("account-menu-release")).toHaveTextContent(
      /^نسخهٔ \d+\.\d+\.\d+ · تاریخچهٔ نسخه‌ها$/,
    );
    expect(screen.getByText("۶۶۴ از ۲٬۶۰۰")).toBeInTheDocument();
    // The credit row leads to the account page (plan, expiry, purchases, top-up guidance).
    expect(screen.getByRole("menuitem", { name: /اعتبار هوش مصنوعی/ })).toHaveAttribute(
      "href",
      "/profile",
    );
    expect(screen.getAllByText("user@example.com").length).toBeGreaterThan(0);

    fireEvent.click(screen.getByRole("menuitem", { name: "خروج از حساب" }));
    expect(onSignOut).toHaveBeenCalledTimes(1);
  });

  // Feature 203 FR-3: one sub-menu with the same groups as the phone hub; options, hedge and funds guides are new.
  it("opens the «راهنما و پشتیبانی» sub-menu with every guide and support", async () => {
    summary.mockResolvedValue({ unreadCount: 0 });
    renderMenu();
    await screen.findByTestId("router-ready");
    fireEvent.keyDown(screen.getByRole("button", { name: "منوی حساب: حساب کاربری" }), {
      key: "Enter",
    });
    const trigger = await screen.findByRole("menuitem", { name: "راهنما و پشتیبانی" });
    fireEvent.keyDown(trigger, { key: "ArrowLeft" });

    const expected: [string, string][] = [
      ["راهنمای ساپیو", "/guide?source=desktop"],
      ["نمونه پرسش‌ها و پاسخ‌ها", "/market-guide?source=desktop"],
      ["راهنمای اختیار معامله", "/options-guide?source=desktop"],
      ["راهنمای پوشش ریسک", "/hedge-guide"],
      ["راهنمای انواع صندوق‌ها", "/funds-guide"],
      ["پشتیبانی و ارتباط با ما", "/support?source=desktop"],
    ];
    for (const [name, href] of expected) {
      expect(await screen.findByRole("menuitem", { name })).toHaveAttribute("href", href);
    }
    expect(screen.getByRole("group", { name: "شروع کار" })).toBeInTheDocument();
    expect(screen.getByRole("group", { name: "آموزش بازار" })).toBeInTheDocument();
    // Practice is off in this render.
    expect(screen.queryByRole("menuitem", { name: "تمرین اختیار معامله" })).toBeNull();
  });

  it.each(["full", "rail"] as const)(
    "shows a quiet unread badge in the %s account menu",
    async (variant) => {
      summary.mockResolvedValue({ unreadCount: 100 });
      renderMenu(variant);
      const trigger = await screen.findByRole("button", { name: /پیام خوانده‌نشده/ });
      fireEvent.keyDown(trigger, { key: "Enter" });
      expect(await screen.findByRole("menuitem", { name: /پیام‌ها/ })).toHaveAttribute(
        "href",
        "/messages",
      );
      expect(screen.getByText("۹۹+")).toBeInTheDocument();
      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    },
  );
});
