import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import {
  createMemoryHistory,
  createRootRoute,
  createRouter,
  RouterProvider,
} from "@tanstack/react-router";
import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { ChatThread } from "@/lib/chat.functions";

const now = Date.now();
const iso = (daysAgo: number) => new Date(now - daysAgo * 86_400_000).toISOString();
const threads: ChatThread[] = [
  { id: "1", title: "فروش ماهانه · فولاد", created_at: iso(0), updated_at: iso(0), kind: "Symbol" },
  {
    id: "2",
    title: "فیلتر: سهم‌های ارزان",
    created_at: iso(3),
    updated_at: iso(3),
    kind: "Screener",
  },
  { id: "3", title: "تماوند", created_at: iso(30), updated_at: iso(30), kind: null },
];
const options = vi.hoisted(() => ({ last: undefined as unknown }));

vi.mock("@tanstack/react-start", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@tanstack/react-start")>()),
  useServerFn: () => vi.fn(),
}));
vi.mock("@/lib/workspace/queries", () => ({
  useConversations: (value: unknown) => {
    options.last = value;
    return { data: threads };
  },
  useUsage: () => ({
    data: undefined,
    isLoading: false,
    isError: false,
    isFetching: false,
    refetch: vi.fn(),
  }),
  useDeleteConversation: () => ({
    mutate: vi.fn(),
    reset: vi.fn(),
    isPending: false,
    isError: false,
  }),
}));

const { ConversationSidebar } = await import("../sidebar");

function renderSidebar() {
  const router = createRouter({
    routeTree: createRootRoute({
      component: () => (
        <>
          <span data-testid="router-ready" />
          <ConversationSidebar collapsed={false} onToggle={() => {}} />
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

describe("ConversationSidebar list (Feature 213)", () => {
  it("loads 50 conversations and groups them by day with a kind icon each", async () => {
    renderSidebar();
    await screen.findByTestId("router-ready");

    expect(options.last).toMatchObject({ limit: 50 });
    expect(screen.getByRole("heading", { name: "امروز" })).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "۷ روز گذشته" })).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "قدیمی‌تر" })).toBeInTheDocument();
    expect(screen.getAllByTestId("conversation-kind-icon")).toHaveLength(3);
  });

  it("filters by title and focuses the search with Ctrl K", async () => {
    renderSidebar();
    await screen.findByTestId("router-ready");
    const search = screen.getByRole("searchbox", { name: "جست‌وجو در گفتگوها" });

    fireEvent.keyDown(window, { key: "k", ctrlKey: true });
    expect(search).toHaveFocus();

    fireEvent.change(search, { target: { value: "فولاد" } });
    expect(screen.getByText("فروش ماهانه · فولاد")).toBeInTheDocument();
    expect(screen.queryByText("تماوند")).not.toBeInTheDocument();

    fireEvent.change(search, { target: { value: "ناموجود" } });
    expect(screen.getByRole("status")).toHaveTextContent("گفتگویی با این عنوان پیدا نشد.");

    fireEvent.keyDown(search, { key: "Escape" });
    expect(screen.getByText("تماوند")).toBeInTheDocument();
  });
});
