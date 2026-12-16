import type { ComponentType } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeAll, beforeEach, describe, expect, it, vi } from "vitest";
import { catalogFixture } from "@/lib/chat/__tests__/question-catalog-fixture";

// Feature 183: the `/chat` route wires the catalog, the composer and the symbol picker. Everything the page does
// not own is a stand-in.
const startChat = vi.hoisted(() => ({
  submit: vi.fn(),
  pendingMessage: null as string | null,
  isPending: false,
  failure: null,
}));
const intent = vi.hoisted(() => ({
  handler: null as null | ((intent: { submitQuestion?: string; prefillQuestion?: string }) => void),
}));
const catalogQuery = vi.hoisted(() => ({
  current: { data: undefined as unknown, isError: false, refetch: vi.fn() },
}));

vi.mock("@tanstack/react-router", () => ({
  createFileRoute: () => (options: unknown) => options,
  useNavigate: () => vi.fn(),
}));
vi.mock("@tanstack/react-start", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@tanstack/react-start")>()),
  useServerFn: (fn: unknown) => fn,
}));
vi.mock("@/lib/metadata.functions", () => ({ searchSymbolMetadata: vi.fn() }));
vi.mock("@/lib/chat/use-start-chat", () => ({ useStartChat: () => startChat }));
vi.mock("@/lib/chat/new-chat-intent", () => ({
  useNewChatIntent: (_path: string, handler: typeof intent.handler) => {
    intent.handler = handler;
  },
}));
vi.mock("@/lib/chat/use-question-catalog", () => ({
  useQuestionCatalog: () => catalogQuery.current,
}));
vi.mock("@/lib/workspace/queries", () => ({
  useFollowedSymbols: () => ({
    data: { symbols: [{ symbol: "شگل", followedAtUtc: "2026-11-01T10:00:00Z" }] },
  }),
}));
vi.mock("@/components/app/message-list", () => ({
  MessageList: ({ messages }: { messages: unknown[] }) => (
    <div data-testid="message-list">{messages.length}</div>
  ),
}));
vi.mock("@/components/app/chat-error-notice", () => ({ ChatErrorNotice: () => null }));
vi.mock("@/components/app/assisted-query-dialog", () => ({ AssistedQueryDialog: () => null }));

const { Route } = await import("@/routes/_app.chat");
const RoutePage = (Route as unknown as { component: ComponentType }).component;

// The symbol picker searches through React Query.
function Page() {
  return (
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <RoutePage />
    </QueryClientProvider>
  );
}

// Feature 213: «همهٔ پرسش‌ها» under the headline opens the catalog.
const HEADLINE = "همهٔ پرسش‌ها";

beforeAll(() => {
  // cmdk measures its list and scrolls the highlighted row into view; jsdom has neither.
  globalThis.ResizeObserver ??= class {
    observe() {}
    unobserve() {}
    disconnect() {}
  };
  Element.prototype.scrollIntoView ??= () => {};
});

beforeEach(() => {
  startChat.submit.mockReset();
  startChat.pendingMessage = null;
  startChat.isPending = false;
  catalogQuery.current = { data: catalogFixture, isError: false, refetch: vi.fn() };
});

describe("the /chat page", () => {
  it("shows the headline, the catalog size, the composer, the chips and the fine print, and no card grid", () => {
    render(<Page />);

    expect(screen.getByRole("button", { name: HEADLINE })).toBeInTheDocument();
    expect(screen.getByTestId("question-catalog-summary")).toHaveTextContent("۷ پرسش در ۴ موضوع");
    expect(screen.getByRole("textbox")).toBeInTheDocument();
    expect(screen.getByRole("navigation", { name: "موضوع‌ها" })).toBeInTheDocument();
    expect(screen.getByText(/توصیه سرمایه‌گذاری نیستند/)).toBeInTheDocument();
    // Feature 213: the release version moved to the account menu.
    expect(screen.queryByText(/تاریخچهٔ نسخه‌ها/)).not.toBeInTheDocument();
    expect(screen.queryByTestId("starter-card-grid")).not.toBeInTheDocument();
    expect(screen.queryByText("دستیار هوشمند بازار سرمایه")).not.toBeInTheDocument();
  });

  it("sends a question without a slot, and the question of a picked symbol", () => {
    render(<Page />);
    fireEvent.click(screen.getByRole("button", { name: HEADLINE }));

    fireEvent.click(screen.getByRole("button", { name: /رتبه‌بندی گزارش‌های ماهانه/ }));
    expect(startChat.submit).toHaveBeenLastCalledWith("رتبه‌بندی گزارش‌های ماهانه را نشان بده");

    fireEvent.click(screen.getByRole("button", { name: /روند فروش ماهانه نماد/ }));
    // The picker offers the watchlist symbol first.
    fireEvent.click(screen.getByRole("option", { name: "شگل" }));
    expect(startChat.submit).toHaveBeenLastCalledWith("روند فروش ماهانه شگل را نشان بده");
    expect(startChat.submit).toHaveBeenCalledTimes(2);
  });

  it("fills the composer for a fund question, with the example selected, and sends nothing", () => {
    render(<Page />);
    fireEvent.click(screen.getByRole("button", { name: HEADLINE }));

    fireEvent.click(screen.getByRole("button", { name: /پرتفوی صندوق/ }));

    const field = screen.getByRole("textbox") as HTMLTextAreaElement;
    expect(field).toHaveValue("پرتفوی اهرم");
    expect(field.value.slice(field.selectionStart, field.selectionEnd)).toBe("اهرم");
    expect(startChat.submit).not.toHaveBeenCalled();
  });

  // AC-12: a symbol row of the market column still reaches the page.
  it("submits or prefills a question that comes from the market column", () => {
    render(<Page />);

    act(() => intent.handler!({ submitQuestion: "گیج‌های ارزش‌گذاری فولاد" }));
    expect(startChat.submit).toHaveBeenCalledWith("گیج‌های ارزش‌گذاری فولاد");

    act(() => intent.handler!({ prefillQuestion: "مقایسه فولاد با " }));
    const field = screen.getByRole("textbox") as HTMLTextAreaElement;
    expect(field).toHaveValue("مقایسه فولاد با ");
    expect(field.selectionStart).toBe("مقایسه فولاد با ".length);
  });

  it("keeps the composer usable when the catalog failed", () => {
    catalogQuery.current = { data: undefined, isError: true, refetch: vi.fn() };
    render(<Page />);

    fireEvent.change(screen.getByRole("textbox"), { target: { value: "روند فروش فولاد" } });
    fireEvent.click(screen.getByRole("button", { name: "ارسال" }));
    expect(startChat.submit).toHaveBeenCalledWith("روند فروش فولاد");

    fireEvent.click(screen.getByRole("button", { name: HEADLINE }));
    fireEvent.click(screen.getByRole("button", { name: "تلاش دوباره" }));
    expect(catalogQuery.current.refetch).toHaveBeenCalledTimes(1);
  });

  it("shows the pending exchange and the docked composer with the first question", () => {
    startChat.pendingMessage = "روند فروش فولاد";
    startChat.isPending = true;
    render(<Page />);

    expect(screen.getByTestId("message-list")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: HEADLINE })).not.toBeInTheDocument();
    expect(screen.getByRole("textbox")).toBeInTheDocument();
  });
});
