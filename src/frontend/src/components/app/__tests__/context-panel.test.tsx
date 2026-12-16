import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
  Outlet,
  RouterProvider,
  useLocation,
} from "@tanstack/react-router";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";

const asOf = new Date().toISOString();
const watch = vi.hoisted(() => ({ extra: [] as Array<Record<string, unknown>> }));
/** Feature 213 fields merged into the summary by a test; empty means an API without them. */
const market = vi.hoisted(() => ({ extra: {} as Record<string, unknown> }));

vi.mock("@/lib/workspace/queries", () => ({
  useMarketSummary: () => ({
    data: {
      indices: [{ symbol: "TEDPIX", name: "شاخص کل", value: 2_500_000, changePercent: 1.12 }],
      topGainers: [
        {
          symbol: "فولاد",
          name: "فولاد مبارکه اصفهان",
          latestPrice: 5_000,
          changePercent: 4.5,
          asOf,
          isStale: false,
        },
      ],
      topLosers: [
        {
          symbol: "شپنا",
          name: "پالایش نفت اصفهان",
          latestPrice: 7_000,
          changePercent: -3.25,
          asOf,
          isStale: false,
        },
      ],
      topByValue: [
        {
          symbol: "فملی",
          name: "ملی صنایع مس ایران",
          latestPrice: 9_000,
          changePercent: 0.5,
          asOf,
          isStale: false,
          tradeValue: 4_000_000_000_000,
        },
        {
          symbol: "فولاد",
          name: "فولاد مبارکه اصفهان",
          latestPrice: 5_000,
          changePercent: 4.5,
          asOf,
          isStale: false,
          tradeValue: 3_000_000_000_000,
        },
      ],
      asOf,
      ...market.extra,
    },
    isLoading: false,
    isError: false,
  }),
  useWatchlistWithNames: () => ({
    join: {
      rows: [
        {
          symbol: "خودرو",
          latestPrice: 2_100,
          changePercent: -1.12,
          asOf,
          isStale: false,
          externalCompanyId: "c-1",
          companyName: "ایران خودرو",
        },
        ...watch.extra,
      ],
      unmatchedSymbols: [],
      ambiguousSymbols: [],
    },
    asOf,
    followed: [],
    isLoading: false,
    isError: false,
    isFetching: false,
    refetch: vi.fn(),
  }),
}));

const { ContextPanel } = await import("../context-panel");

function ChatProbe() {
  const state = useLocation({ select: (location) => location.state });
  return (
    <output data-testid="chat-intent">
      {state.submitQuestion ?? ""}|{state.prefillQuestion ?? ""}
    </output>
  );
}

function renderPanel() {
  const rootRoute = createRootRoute({
    component: () => (
      <>
        <span data-testid="router-ready" />
        <ContextPanel collapsed={false} onToggle={() => {}} />
        <Outlet />
      </>
    ),
  });
  const routeTree = rootRoute.addChildren([
    createRoute({ getParentRoute: () => rootRoute, path: "/", component: () => null }),
    createRoute({ getParentRoute: () => rootRoute, path: "/chat", component: ChatProbe }),
  ]);
  const router = createRouter({
    routeTree,
    history: createMemoryHistory({ initialEntries: ["/"] }),
  });
  render(
    <QueryClientProvider client={new QueryClient()}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  );
  return router;
}

function rowButton(symbol: string) {
  return screen.getAllByRole("button").find((button) => within(button).queryByText(symbol))!;
}

describe("ContextPanel (expanded desktop market column)", () => {
  it("shows the company name and a ▲/▼ change with the sign isolated left-to-right", async () => {
    renderPanel();
    await screen.findByTestId("router-ready");

    const row = rowButton("خودرو");
    expect(within(row).getByText("ایران خودرو")).toBeInTheDocument();
    expect(within(row).getByText("▼")).toBeInTheDocument();
    const percent = within(row).getByText("-۱٫۱۲٪");
    expect(percent.tagName).toBe("BDI");
    expect(percent).toHaveAttribute("dir", "ltr");

    const indexChange = screen.getByText("+۱٫۱۲٪");
    expect(indexChange.tagName).toBe("BDI");
    expect(indexChange).toHaveAttribute("dir", "ltr");
  });

  it("spells «به‌روزرسانی» like the mobile screens", async () => {
    renderPanel();
    await screen.findByTestId("router-ready");

    expect(screen.queryByText(/بروزرسانی/)).not.toBeInTheDocument();
    expect(screen.getAllByText(/به‌روزرسانی/).length).toBe(2);
  });

  it("opens on the highest value traded, then switches to gainers and losers (Feature 213)", async () => {
    renderPanel();
    await screen.findByTestId("router-ready");

    expect(screen.getByRole("button", { name: "پرارزش‌ترین" })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
    expect(rowButton("فملی")).toBeDefined();
    expect(rowButton("فولاد")).toBeDefined();

    fireEvent.click(screen.getByRole("button", { name: "بیشترین رشد" }));

    expect(rowButton("فولاد")).toBeDefined();
    expect(screen.queryByText("فملی")).not.toBeInTheDocument();
    expect(screen.queryByText("شپنا")).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "بیشترین افت" }));

    expect(rowButton("شپنا")).toBeDefined();
    expect(screen.queryByText("فولاد")).not.toBeInTheDocument();
  });

  it("starts a conversation about the clicked watchlist symbol on /chat", async () => {
    const router = renderPanel();
    await screen.findByTestId("router-ready");

    fireEvent.keyDown(rowButton("خودرو"), { key: "Enter" });
    fireEvent.click(await screen.findByRole("menuitem", { name: /روند فروش ماهانه خودرو/ }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/chat"));
    expect(screen.getByTestId("chat-intent")).toHaveTextContent(
      "روند فروش ماهانه خودرو را نشان بده|",
    );
  });

  it("seeds the composer when asking another question about a symbol", async () => {
    const router = renderPanel();
    await screen.findByTestId("router-ready");

    fireEvent.keyDown(rowButton("فولاد"), { key: "Enter" });
    fireEvent.click(await screen.findByRole("menuitem", { name: /پرسش دیگری درباره/ }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/chat"));
    expect(screen.getByTestId("chat-intent")).toHaveTextContent("|فولاد");
  });

  it("shows at most five watchlist rows without an inner scroll box, then a link to the whole list (Feature 213)", async () => {
    watch.extra = ["شگل", "اخابر", "فاذر", "فولاد", "شستا", "شپنا"].map((symbol) => ({
      symbol,
      latestPrice: 1_000,
      changePercent: 1,
      asOf,
      isStale: false,
      externalCompanyId: symbol,
      companyName: symbol,
    }));
    try {
      renderPanel();
      await screen.findByTestId("router-ready");
      const heading = screen
        .getAllByRole("heading")
        .find((h) => h.textContent?.startsWith("دیده‌بان"));
      expect(heading?.textContent?.replace(/\s+/g, " ")).toBe("دیده‌بان (۷)");
      expect(screen.queryByText("شستا")).not.toBeInTheDocument();
      expect(screen.getByRole("link", { name: /همهٔ ۷ نماد/ })).toHaveAttribute(
        "href",
        "/followed-symbols",
      );
    } finally {
      watch.extra = [];
    }
  });

  describe("market summary of Feature 213", () => {
    afterEach(() => {
      market.extra = {};
    });

    it("shows the session badge in place of the update line, and the index points with a sparkline", async () => {
      market.extra = {
        session: { state: "Open", lastDataAtUtc: asOf, lastTradingDate: null, isLagging: true },
        indices: [
          {
            symbol: "TEDPIX",
            name: "شاخص کل",
            value: 2_500_000,
            changePercent: 1.12,
            changeValue: 27_690.4,
            history: [2_400_000, 2_450_000, 2_500_000],
          },
        ],
      };
      renderPanel();
      await screen.findByTestId("router-ready");

      const badge = screen.getByTestId("market-session-badge");
      expect(badge).toHaveAttribute("data-tone", "lagging");
      expect(badge.textContent).toMatch(/^باز، داده /);
      // Only the watchlist keeps its own update line.
      expect(screen.getAllByText(/به‌روزرسانی/).length).toBe(1);
      const change = screen.getByTestId("index-change");
      expect(change.textContent).toBe("▲۲۷٬۶۹۰(۱٫۱۲٪)افزایش");
      expect(screen.getByTestId("sparkline")).toHaveAttribute("aria-hidden", "true");
    });

    it("shows value traded against its average and the breadth, and the limit line", async () => {
      market.extra = {
        session: { state: "Closed", lastDataAtUtc: asOf, lastTradingDate: null, isLagging: false },
        activity: {
          tradingDate: "2000-01-01",
          tradeValue: 110_000_000_000_000,
          tradeValueAverage: 100_000_000_000_000,
          advancing: 300,
          declining: 200,
          unchanged: 50,
        },
        gainersAtLimit: 12,
      };
      renderPanel();
      await screen.findByTestId("router-ready");

      const tile = screen.getByTestId("trade-value-tile");
      expect(tile).toHaveTextContent("۱۱٬۰۰۰ میلیارد تومان");
      expect(tile).toHaveTextContent("▲ ۱۰٪ از میانگین ۲۰ روز");
      expect(screen.getByTestId("breadth-tile")).toHaveTextContent("۳۰۰ / ۲۰۰");
      expect(screen.queryByTestId("sparkline")).not.toBeInTheDocument();

      fireEvent.click(screen.getByRole("button", { name: "بیشترین رشد" }));
      expect(screen.getByTestId("movers-limit-line")).toHaveTextContent("۱۲ نماد در سقف دامنه");
    });
  });
});
