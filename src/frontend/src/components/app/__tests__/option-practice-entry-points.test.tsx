import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import {
  createMemoryHistory,
  createRootRoute,
  createRouter,
  RouterProvider,
} from "@tanstack/react-router";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { ReactNode } from "react";

// Feature 174: the ways into the practice are hidden until the API says the feature is on.

const state = vi.hoisted(() => ({
  signedIn: true,
  availability: vi.fn(),
}));

vi.mock("@/lib/chat.functions", () => ({ getChatCapabilityAvailability: state.availability }));
vi.mock("@/components/mobile/mobile-screen", () => ({
  MobileScreen: ({ children }: { children: ReactNode }) => <main>{children}</main>,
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
  getStoredAuthenticatedUser: () => (state.signedIn ? { tenantId: "t", userId: "u" } : null),
  subscribeToAuthChanges: () => () => {},
}));

const { AccountMenu } = await import("../account-menu");
const { OptionPracticeGuideLink } = await import("../option-practice/option-practice-guide-link");
const { Route: accountRoute } = await import("@/routes/m.account.index");
const MobileAccount = accountRoute.options.component!;
const { Route: helpRoute } = await import("@/routes/m.account.help");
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

const menu = (showPractice?: boolean) => (
  <AccountMenu variant="full" showAdmin={false} showPractice={showPractice} onSignOut={() => {}} />
);
const openMenu = () =>
  fireEvent.keyDown(screen.getByRole("button", { name: /منوی حساب/ }), { key: "Enter" });
// Feature 203: the practice sits in the «راهنما و پشتیبانی» sub-menu.
const openHelpSubMenu = async () =>
  fireEvent.keyDown(await screen.findByRole("menuitem", { name: "راهنما و پشتیبانی" }), {
    key: "ArrowLeft",
  });

beforeEach(() => {
  state.signedIn = true;
  state.availability.mockReset().mockResolvedValue({ optionPractice: true });
});

describe("entry points while the practice is on", () => {
  it("is in the account menu", async () => {
    await show(menu(true));
    openMenu();
    await openHelpSubMenu();
    const item = await screen.findByRole("menuitem", { name: "تمرین اختیار معامله" });
    expect(item).toHaveAttribute("href", "/option-practice");
  });

  it("is on the phone's «راهنما و پشتیبانی» page, not on the account page", async () => {
    await show(<MobileAccount />);
    await vi.waitFor(() =>
      expect(screen.getByRole("link", { name: /راهنما و پشتیبانی/ })).toBeTruthy(),
    );
    expect(screen.queryByRole("link", { name: "تمرین اختیار معامله" })).toBeNull();
    cleanup();
    await show(<MobileHelpHub />);
    const link = await screen.findByRole("link", { name: /تمرین اختیار معامله/ });
    expect(link).toHaveAttribute("href", "/m/option-practice");
  });

  it.each([
    [undefined, "/option-practice"],
    ["desktop", "/option-practice"],
    ["mobile", "/m/option-practice"],
  ] as const)("is at the end of the guide opened from %s", async (source, href) => {
    await show(<OptionPracticeGuideLink source={source} />);
    const link = await screen.findByRole("link", { name: "تمرین اختیار معامله" });
    expect(link).toHaveAttribute("href", href);
  });
});

describe.each([
  ["is off", () => Promise.resolve({ optionPractice: false })],
  ["is unknown to an older API", () => Promise.resolve({})],
  ["cannot be read", () => Promise.reject(new Error("x"))],
])("entry points while the practice %s", (_name, answer) => {
  beforeEach(() => void state.availability.mockImplementation(answer));

  it("shows none", async () => {
    await show(
      <>
        {menu()}
        <MobileAccount />
        <MobileHelpHub />
        <OptionPracticeGuideLink />
      </>,
    );
    await vi.waitFor(() => expect(state.availability).toHaveBeenCalled());
    expect(screen.queryByRole("link", { name: /تمرین اختیار معامله/ })).toBeNull();
    openMenu();
    expect(await screen.findByRole("menuitem", { name: "پروفایل حساب" })).toBeTruthy();
    await openHelpSubMenu();
    expect(await screen.findByRole("menuitem", { name: "راهنمای ساپیو" })).toBeTruthy();
    expect(screen.queryByRole("menuitem", { name: "تمرین اختیار معامله" })).toBeNull();
  });
});

it("asks nothing for a guest of the public guide", async () => {
  state.signedIn = false;
  await show(<OptionPracticeGuideLink />);
  expect(screen.queryByRole("link")).toBeNull();
  expect(state.availability).not.toHaveBeenCalled();
});
