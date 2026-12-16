import type { ComponentType, ReactNode } from "react";
import { fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalogFixture } from "@/lib/chat/__tests__/question-catalog-fixture";

// Feature 183, AC-13 and AC-15: the `/m` home and the `/m/c/$threadId` page wire the catalog sheet to their own
// send function. Everything the pages do not own is a stand-in.
const THREAD_ID = "0f8b6c1e-2d3a-4b5c-9d8e-7f6a5b4c3d2e";
const startChat = vi.hoisted(() => ({
  submit: vi.fn(),
  pendingMessage: null,
  isPending: false,
  failure: null,
  clearFailure: vi.fn(),
}));
const thread = vi.hoisted(() => ({ submit: vi.fn() }));
const online = vi.hoisted(() => ({ value: true }));

vi.mock("@tanstack/react-router", () => ({
  createFileRoute: () => (options: Record<string, unknown>) => ({
    ...options,
    useParams: () => ({ threadId: "0f8b6c1e-2d3a-4b5c-9d8e-7f6a5b4c3d2e" }),
  }),
  useRouter: () => ({ navigate: vi.fn() }),
  Link: ({ children }: { children: ReactNode }) => <a href="/">{children}</a>,
}));
vi.mock("@tanstack/react-start", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@tanstack/react-start")>()),
  useServerFn: (fn: unknown) => fn,
}));
vi.mock("@/lib/metadata.functions", () => ({ searchSymbolMetadata: vi.fn() }));
vi.mock("@/lib/chat/use-start-chat", () => ({ useStartChat: () => startChat }));
vi.mock("@/lib/chat/new-chat-intent", () => ({
  useNewChatIntent: () => {},
  useOpenNewChat: () => ({ askAbout: vi.fn() }),
}));
vi.mock("@/lib/chat/use-question-catalog", () => ({
  useQuestionCatalog: () => ({ data: catalogFixture, isError: false, refetch: vi.fn() }),
}));
vi.mock("@/lib/chat/use-chat-thread", () => ({
  useChatThread: () => ({
    messages: [],
    isLoading: false,
    loadError: null,
    refetchMessages: vi.fn(),
    followedSymbols: new Set<string>(),
    isPending: false,
    pendingMessage: null,
    failure: null,
    clearFailure: vi.fn(),
    submit: thread.submit,
    changeScannerPage: vi.fn(),
    changeDisclosurePage: vi.fn(),
    recheck: vi.fn(),
    analysisHint: null,
    analysisHintMessageId: null,
    analysisChoice: null,
    setAnalysisChoice: vi.fn(),
  }),
}));
vi.mock("@/lib/workspace/queries", () => ({
  useWatchlistWithNames: () => ({
    join: { rows: [{ symbol: "شگل", latestPrice: 4250, changePercent: 2.91 }] },
    followed: [{ symbol: "شگل", followedAtUtc: "2026-11-01T10:00:00Z" }],
  }),
  useFollowedSymbols: () => ({ data: { symbols: [] } }),
  useConversations: () => ({ data: [] }),
  useDeleteConversation: () => ({ mutate: vi.fn(), isPending: false, isError: false }),
}));
vi.mock("@/hooks/use-online-status", () => ({ useOnlineStatus: () => online.value }));
vi.mock("@/lib/pwa/install", () => ({ markAnswered: vi.fn() }));
vi.mock("@/components/mobile/mobile-screen", () => ({
  MobileScreen: ({ children, footer }: { children: ReactNode; footer?: ReactNode }) => (
    <div>
      <main>{children}</main>
      {footer}
    </div>
  ),
}));
// The vaul drawer is not what these tests are about; render an open sheet's content in place.
vi.mock("@/components/mobile/bottom-sheet", () => ({
  BottomSheet: ({
    open,
    title,
    children,
  }: {
    open: boolean;
    title: string;
    children: ReactNode;
  }) =>
    open ? (
      <div role="dialog" aria-label={title}>
        {children}
      </div>
    ) : null,
  SheetAction: ({ children }: { children: ReactNode }) => <button type="button">{children}</button>,
}));
vi.mock("@/components/mobile/symbol-sheet", () => ({ SymbolSheet: () => null }));
vi.mock("@/components/mobile/install-card", () => ({ InstallCard: () => null }));
vi.mock("@/components/mobile/confirm-sheet", () => ({ ConfirmSheet: () => null }));
vi.mock("@/components/release-notes/release-version-link", () => ({
  ReleaseVersionLink: () => null,
}));
vi.mock("@/components/app/message-list", () => ({ MessageList: () => null }));
vi.mock("@/components/app/analysis-settings", () => ({ AnalysisSettingsBar: () => null }));

const Home = ((await import("@/routes/m.index")).Route as unknown as { component: ComponentType })
  .component;
const Conversation = (
  (await import("@/routes/m.c.$threadId")).Route as unknown as { component: ComponentType }
).component;

const TITLE = "پرسش‌هایی که الان پاسخ می‌دهم";

beforeEach(() => {
  startChat.submit.mockReset();
  thread.submit.mockReset();
  online.value = true;
});

describe("the /m home", () => {
  it("shows the headline block and the watchlist strip, and no starter list", () => {
    const { container } = render(<Home />);

    expect(
      screen.getByRole("heading", { level: 1, name: "دربارهٔ هر سهم، صندوق یا کل بازار بپرس" }),
    ).toBeInTheDocument();
    expect(screen.getByTestId("question-catalog-summary")).toHaveTextContent("۷ پرسش در ۴ موضوع");
    expect(screen.getByRole("heading", { name: "دیده‌بان من" })).toBeInTheDocument();
    expect(container.querySelector("[data-starters]")).toBeNull();
    expect(screen.queryByText("چه چیزی را بررسی کنیم؟")).not.toBeInTheDocument();
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("opens the catalog sheet from the headline block and from the composer button", () => {
    render(<Home />);

    fireEvent.click(screen.getByRole("button", { name: "دیدن پرسش‌ها" }));
    expect(screen.getByRole("dialog", { name: TITLE })).toBeInTheDocument();

    // A question without a slot is sent as a new chat, and the sheet closes.
    fireEvent.click(screen.getByRole("button", { name: /رتبه‌بندی گزارش‌های ماهانه/ }));
    expect(startChat.submit).toHaveBeenCalledWith("رتبه‌بندی گزارش‌های ماهانه را نشان بده");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "چه بپرسم؟" }));
    expect(screen.getByRole("dialog", { name: TITLE })).toBeInTheDocument();
  });

  it("fills the composer for a contract question and sends nothing", () => {
    render(<Home />);
    fireEvent.click(screen.getByRole("button", { name: "چه بپرسم؟" }));

    fireEvent.click(screen.getByRole("button", { name: /سود و زیان قرارداد در سررسید/ }));

    const field = screen.getByRole("textbox") as HTMLTextAreaElement;
    expect(field).toHaveValue("سود و زیان ضمخا۹۰۲۱ در سررسید");
    expect(field.value.slice(field.selectionStart, field.selectionEnd)).toBe("ضمخا۹۰۲۱");
    expect(startChat.submit).not.toHaveBeenCalled();
  });

  it("disables the rows offline", () => {
    online.value = false;
    render(<Home />);
    fireEvent.click(screen.getByRole("button", { name: "دیدن پرسش‌ها" }));

    expect(screen.getByRole("button", { name: /رتبه‌بندی گزارش‌های ماهانه/ })).toBeDisabled();
  });
});

describe("the /m/c/$threadId page", () => {
  it("sends a chosen catalog question in this conversation", () => {
    render(<Conversation />);

    fireEvent.click(screen.getByRole("button", { name: "چه بپرسم؟" }));
    fireEvent.click(screen.getByRole("button", { name: /رتبه‌بندی گزارش‌های ماهانه/ }));

    expect(thread.submit).toHaveBeenCalledWith("رتبه‌بندی گزارش‌های ماهانه را نشان بده");
    expect(startChat.submit).not.toHaveBeenCalled();
    expect(screen.queryByRole("dialog", { name: TITLE })).not.toBeInTheDocument();
  });

  it("fills this conversation's composer for a fund question", () => {
    render(<Conversation />);

    fireEvent.click(screen.getByRole("button", { name: "چه بپرسم؟" }));
    fireEvent.click(screen.getByRole("button", { name: /پرتفوی صندوق/ }));

    expect(screen.getByRole("textbox")).toHaveValue("پرتفوی اهرم");
    expect(thread.submit).not.toHaveBeenCalled();
  });
});
