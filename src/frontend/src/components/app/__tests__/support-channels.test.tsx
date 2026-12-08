import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
  Outlet,
  RouterProvider,
  useLocation,
} from "@tanstack/react-router";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { SupportPage } from "@/components/app/support/support-page";
import {
  SignInSupportLinks,
  SupportChannelStrip,
  SupportInboxEmpty,
} from "@/components/app/support/support-channels";
import { INSTAGRAM_SUPPORT, TELEGRAM_SUPPORT } from "@/lib/support/channels";
import { placePath } from "@/lib/product-guide/guide";

const auth = vi.hoisted(() => ({ isAuthenticated: vi.fn(async () => true) }));
vi.mock("@/integrations/financial-copilot/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/integrations/financial-copilot/auth")>()),
  isAuthenticated: auth.isAuthenticated,
}));

// Feature 192: the support channels (user-story acceptance criteria).

function LocationProbe({ name }: { name: string }) {
  const location = useLocation();
  return (
    <div>
      <h1>{name}</h1>
      <p data-testid="search">{JSON.stringify(location.search)}</p>
    </div>
  );
}

function renderSupport(initialEntry: string) {
  const rootRoute = createRootRoute({ component: () => <Outlet /> });
  const support = createRoute({
    getParentRoute: () => rootRoute,
    path: "/support",
    validateSearch: (search: Record<string, unknown>) => ({
      source:
        search.source === "mobile" || search.source === "desktop"
          ? (search.source as "mobile" | "desktop")
          : undefined,
    }),
    component: function Support() {
      return <SupportPage source={support.useSearch().source} />;
    },
  });
  const probe = (path: string, name: string) =>
    createRoute({
      getParentRoute: () => rootRoute,
      path,
      component: () => <LocationProbe name={name} />,
    });
  const router = createRouter({
    routeTree: rootRoute.addChildren([
      support,
      probe("/messages", "desktop-messages"),
      probe("/m/account/messages", "phone-messages"),
      probe("/auth", "auth"),
      probe("/guide", "guide"),
    ]),
    history: createMemoryHistory({ initialEntries: [initialEntry] }),
  });
  render(
    <QueryClientProvider client={new QueryClient()}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  );
  return router;
}

const expectExternal = (link: HTMLElement, href: string) => {
  expect(link).toHaveAttribute("href", href);
  expect(link).toHaveAttribute("target", "_blank");
  expect(link).toHaveAttribute("rel", "noopener noreferrer");
};

describe("support page", () => {
  beforeEach(() => auth.isAuthenticated.mockReset().mockResolvedValue(true));

  it("shows the three official channels, the guide link and the safety note to a guest", async () => {
    auth.isAuthenticated.mockResolvedValue(false);
    renderSupport("/support");

    expect(
      await screen.findByRole("heading", { level: 1, name: "پشتیبانی و ارتباط با ما" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("article", { name: "پیام در ساپیو" })).toHaveTextContent("پیشنهاد ما");
    expectExternal(screen.getByRole("link", { name: /پیام در تلگرام/ }), TELEGRAM_SUPPORT.url);
    expectExternal(screen.getByRole("link", { name: /ارسال دایرکت/ }), INSTAGRAM_SUPPORT.directUrl);
    expectExternal(screen.getByRole("link", { name: "دیدن صفحه" }), INSTAGRAM_SUPPORT.pageUrl);
    expect(screen.getByText("@SapioAI_Support")).toHaveAttribute("dir", "ltr");
    expect(screen.getByText("@sapioai.ir")).toHaveAttribute("dir", "ltr");
    expect(screen.getByRole("link", { name: /راهنمای ساپیو/ })).toHaveAttribute("href", "/guide");
    expect(screen.getByText(/هرگز گذرواژه، کد تأیید/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /بازگشت به ساپیو/ })).toHaveAttribute("href", "/");
  });

  it("goes back to the account page on the phone and to the chat on desktop", async () => {
    renderSupport("/support?source=mobile");
    expect(await screen.findByRole("link", { name: /بازگشت به ساپیو/ })).toHaveAttribute(
      "href",
      "/m/account",
    );
  });

  it("opens the new-request dialog target for a signed-in user", async () => {
    renderSupport("/support?source=desktop");
    fireEvent.click(await screen.findByRole("button", { name: /ثبت درخواست/ }));
    expect(await screen.findByRole("heading", { name: "desktop-messages" })).toBeInTheDocument();
    expect(screen.getByTestId("search")).toHaveTextContent('{"new":1}');
  });

  it("uses the phone messages page from the phone", async () => {
    renderSupport("/support?source=mobile");
    fireEvent.click(await screen.findByRole("button", { name: /ثبت درخواست/ }));
    expect(await screen.findByRole("heading", { name: "phone-messages" })).toBeInTheDocument();
  });

  it("sends a guest to sign in first and back to the new request", async () => {
    auth.isAuthenticated.mockResolvedValue(false);
    renderSupport("/support?source=desktop");
    fireEvent.click(await screen.findByRole("button", { name: /ثبت درخواست/ }));
    expect(await screen.findByRole("heading", { name: "auth" })).toBeInTheDocument();
    await waitFor(() =>
      expect(screen.getByTestId("search")).toHaveTextContent('"redirect":"/messages?new=1"'),
    );
  });

  it("maps the guide's /support place to the phone page", () => {
    expect(placePath("/support", true)).toBe("/support?source=mobile");
    expect(placePath("/support", false)).toBe("/support");
  });
});

describe("support chips", () => {
  it("links both social channels from the inbox strip and the empty inbox", () => {
    const { unmount } = render(<SupportChannelStrip />);
    expectExternal(
      screen.getByRole("link", { name: "پشتیبانی ساپیو در تلگرام: @SapioAI_Support" }),
      TELEGRAM_SUPPORT.url,
    );
    expectExternal(
      screen.getByRole("link", { name: "پشتیبانی ساپیو در دایرکت اینستاگرام: @sapioai.ir" }),
      INSTAGRAM_SUPPORT.directUrl,
    );
    unmount();

    render(<SupportInboxEmpty />);
    expect(
      screen.getByRole("heading", { name: "از تیم پشتیبانی ساپیو بپرسید" }),
    ).toBeInTheDocument();
    expect(screen.getAllByRole("link")).toHaveLength(2);
  });

  it("offers Telegram and Instagram under the sign-in form", () => {
    render(<SignInSupportLinks />);
    const box = screen.getByText(/مشکل ورود دارید؟/).parentElement!;
    expect(within(box).getByRole("link", { name: /تلگرام/ })).toHaveAttribute(
      "href",
      TELEGRAM_SUPPORT.url,
    );
    expect(within(box).getByRole("link", { name: /اینستاگرام/ })).toHaveAttribute(
      "href",
      INSTAGRAM_SUPPORT.directUrl,
    );
  });
});
