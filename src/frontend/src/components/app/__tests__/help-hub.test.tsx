import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
  Outlet,
  RouterProvider,
} from "@tanstack/react-router";
import { fireEvent, render, screen, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";

// Feature 203: the phone «راهنما و پشتیبانی» row and page, and BUG-146's back link.

const state = vi.hoisted(() => ({
  availability: vi.fn(),
  helpStatus: vi.fn(),
}));

vi.mock("@/lib/chat.functions", () => ({ getChatCapabilityAvailability: state.availability }));
vi.mock("@/integrations/financial-copilot/help-assistant", () => ({
  helpAssistantApi: { status: state.helpStatus },
}));
vi.mock("@/components/mobile/mobile-screen", () => ({
  MobileScreen: ({ children, title }: { children: ReactNode; title: string }) => (
    <main aria-label={title}>{children}</main>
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

const { Route: accountRoute } = await import("@/routes/m.account.index");
const { Route: helpRoute } = await import("@/routes/m.account.help");
const { GuideBackLink } = await import("../guide-back-link");
const MobileAccount = accountRoute.options.component!;
const MobileHelpHub = helpRoute.options.component!;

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

beforeEach(() => {
  state.availability.mockReset().mockResolvedValue({ optionPractice: true });
  state.helpStatus
    .mockReset()
    .mockResolvedValue({ enabled: true, remainingToday: 5, starters: [] });
});

describe("phone account page", () => {
  it("has one «راهنما و پشتیبانی» row instead of the four help rows", async () => {
    await show(<MobileAccount />);
    expect(await screen.findByRole("link", { name: /راهنما و پشتیبانی/ })).toHaveAttribute(
      "href",
      "/m/account/help",
    );
    for (const old of [
      "راهنمای ساپیو",
      "پشتیبانی و ارتباط با ما",
      "راهنمای تحلیل و رصد بازار",
      "نمونه پرسش‌ها و پاسخ‌ها",
      "تمرین اختیار معامله",
    ]) {
      expect(screen.queryByRole("link", { name: old })).toBeNull();
    }
    // The messenger row is unchanged (Feature 202 renames it later).
    expect(screen.getByRole("link", { name: "اتصال تلگرام" })).toHaveAttribute(
      "href",
      "/telegram-link",
    );
  });
});

describe("phone «راهنما و پشتیبانی» page", () => {
  it("lists every guide, the practice and support in three groups", async () => {
    await show(<MobileHelpHub />);
    const href = async (testId: string) =>
      (await screen.findByTestId(`help-hub-${testId}`)).getAttribute("href");
    expect(await href("product-guide")).toBe("/guide?source=mobile");
    expect(await href("market-guide")).toBe("/market-guide?source=mobile");
    expect(await href("options-guide")).toBe("/options-guide?source=mobile");
    expect(await href("hedge-guide")).toBe("/hedge-guide");
    expect(await href("funds-guide")).toBe("/funds-guide");
    expect(await href("practice")).toBe("/m/option-practice");
    expect(await href("support")).toBe("/support?source=mobile");

    const learn = screen.getByRole("region", { name: "آموزش بازار" });
    expect(within(learn).getAllByRole("link")).toHaveLength(4);
    expect(screen.getByRole("region", { name: "شروع کار" })).toBeInTheDocument();
    expect(screen.getByRole("region", { name: "پشتیبانی" })).toBeInTheDocument();
    expect(
      await screen.findByRole("button", { name: /از دستیار راهنما بپرسید/ }),
    ).toBeInTheDocument();
  });

  it("hides the practice and the assistant while they are off", async () => {
    state.availability.mockResolvedValue({ optionPractice: false });
    state.helpStatus.mockResolvedValue({ enabled: false, remainingToday: 0, starters: [] });
    await show(<MobileHelpHub />);
    await screen.findByTestId("help-hub-support");
    await vi.waitFor(() => expect(state.availability).toHaveBeenCalled());
    await vi.waitFor(() => expect(state.helpStatus).toHaveBeenCalled());
    expect(screen.queryByTestId("help-hub-practice")).toBeNull();
    expect(screen.queryByRole("button", { name: /از دستیار راهنما بپرسید/ })).toBeNull();
  });
});

describe("BUG-146 guide back link", () => {
  function routerWith(initialEntries: string[]) {
    const root = createRootRoute({ component: () => <Outlet /> });
    const page = (path: string, body: ReactNode) =>
      createRoute({ getParentRoute: () => root, path, component: () => <>{body}</> });
    const router = createRouter({
      routeTree: root.addChildren([
        page("/m", <p>خانه</p>),
        page("/m/account", <p>حساب</p>),
        page("/guide", <GuideBackLink fallback="/m/account" />),
      ]),
      history: createMemoryHistory({ initialEntries }),
    });
    render(<RouterProvider router={router} />);
    return router;
  }

  it("goes one step back when the reader came from inside Sapio, so account ↔ guide cannot loop", async () => {
    const router = routerWith(["/m", "/m/account", "/guide"]);
    fireEvent.click(await screen.findByRole("link", { name: "بازگشت به ساپیو" }));
    await vi.waitFor(() => expect(router.state.location.pathname).toBe("/m/account"));
    // The account page's own back button also goes back: it now reaches Home, not the guide.
    router.history.back();
    await vi.waitFor(() => expect(router.state.location.pathname).toBe("/m"));
  });

  it("replaces the guide with the fallback when opened directly", async () => {
    const router = routerWith(["/guide"]);
    const link = await screen.findByRole("link", { name: "بازگشت به ساپیو" });
    expect(link).toHaveAttribute("href", "/m/account");
    fireEvent.click(link);
    await vi.waitFor(() => expect(router.state.location.pathname).toBe("/m/account"));
    expect(router.history.canGoBack()).toBe(false);
  });
});
