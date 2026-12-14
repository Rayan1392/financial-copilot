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
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import type { ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import { historyToSend, type HelpMessage } from "@/lib/help-assistant/conversation";

const api = vi.hoisted(() => ({ status: vi.fn(), ask: vi.fn(), feedback: vi.fn() }));
vi.mock("@/integrations/financial-copilot/help-assistant", () => ({ helpAssistantApi: api }));
const scope = vi.hoisted(() => ({ value: "tenant:user" as string | null }));
vi.mock("@/integrations/financial-copilot/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/integrations/financial-copilot/auth")>()),
  getStoredAuthenticatedUser: () => (scope.value ? { tenantId: "tenant", userId: "user" } : null),
}));

import { HelpAssistantConversation } from "@/components/app/help-assistant/help-assistant-conversation";
import {
  HelpAssistantEmbed,
  HelpAssistantLauncher,
} from "@/components/app/help-assistant/help-assistant-entry";

// Feature 194: the help assistant panel (AC-1, AC-5, AC-11 behaviour).

function Draft() {
  const state = useLocation().state as { prefillQuestion?: string };
  return <p data-testid="draft">{state.prefillQuestion ?? ""}</p>;
}

function renderAt(node: ReactNode) {
  const root = createRootRoute({ component: () => <Outlet /> });
  const home = createRoute({ getParentRoute: () => root, path: "/", component: () => <>{node}</> });
  const chat = createRoute({ getParentRoute: () => root, path: "/chat", component: Draft });
  const guide = createRoute({
    getParentRoute: () => root,
    path: "/options-guide",
    component: () => <p>options guide</p>,
  });
  const auth = createRoute({
    getParentRoute: () => root,
    path: "/auth",
    component: () => <p>sign in</p>,
  });
  const router = createRouter({
    routeTree: root.addChildren([home, chat, guide, auth]),
    history: createMemoryHistory({ initialEntries: ["/"] }),
  });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  );
  return router;
}

beforeEach(() => {
  sessionStorage.clear();
  scope.value = "tenant:user";
  api.status.mockReset().mockResolvedValue({ enabled: true, remainingToday: 30 });
  api.ask.mockReset();
  api.feedback.mockReset().mockResolvedValue(undefined);
});

describe("historyToSend", () => {
  it("sends the newest six real turns, starting with the user, without local texts", () => {
    const messages: HelpMessage[] = [];
    for (let index = 1; index <= 5; index++) {
      messages.push({ id: `u${index}`, role: "user", text: `q${index}` });
      messages.push({
        id: `a${index}`,
        role: "assistant",
        text: `a${index}`,
        links: [],
        disposition: "Answered",
        interactionId: `i${index}`,
        question: `q${index}`,
        feedback: null,
        local: index === 5,
      });
    }

    const turns = historyToSend(messages);

    expect(turns.map((turn) => turn.text)).toEqual(["q3", "a3", "q4", "a4", "q5"]);
    expect(turns[0].role).toBe("user");
  });
});

const STARTERS = [
  "برای اختیار معامله (آپشن) کدام قسمت ساپیو بروم؟",
  "چطور تلگرام را به حسابم وصل کنم؟",
  "اعتبار چطور کم می‌شود و از کجا اعتبار بخرم؟",
];

describe("HelpAssistantConversation", () => {
  it("answers a starter question with page chips and rates it", async () => {
    api.ask.mockResolvedValue({
      interactionId: "i1",
      answer: "راهنمای اختیار معامله را ببینید.",
      disposition: "Answered",
      links: [{ label: "راهنمای اختیار معامله", path: "/options-guide" }],
      remainingToday: 29,
      limit: null,
    });
    renderAt(
      <HelpAssistantConversation
        channel="web"
        scope="tenant:user"
        remainingToday={30}
        starters={STARTERS}
      />,
    );

    fireEvent.click(await screen.findByRole("button", { name: /اختیار معامله \(آپشن\)/ }));

    expect(await screen.findByText("راهنمای اختیار معامله را ببینید.")).toBeTruthy();
    expect(api.ask).toHaveBeenCalledWith(
      expect.stringContaining("آپشن"),
      [],
      "web",
      expect.anything(),
    );
    expect(screen.getByRole("link", { name: "راهنمای اختیار معامله" }).getAttribute("href")).toBe(
      "/options-guide",
    );
    fireEvent.click(screen.getByRole("button", { name: "مفید نبود" }));
    expect(api.feedback).toHaveBeenCalledWith("i1", false);
    expect(JSON.parse(sessionStorage.getItem("sapio.help-assistant.v1")!).messages).toHaveLength(2);
  });

  it("opens the TahlilApp plans link in a new tab, outside the router", async () => {
    api.ask.mockResolvedValue({
      interactionId: "i9",
      answer: "پلن را در صفحهٔ ساپیو در تحلیل‌اپ انتخاب کنید.",
      disposition: "Answered",
      links: [
        { label: "پلن‌ها و خرید اشتراک در تحلیل‌اپ", path: "https://tahlilapp.com/sapio#pricing" },
        { label: "پروفایل حساب", path: "/profile" },
      ],
      remainingToday: 29,
      limit: null,
    });
    renderAt(
      <HelpAssistantConversation
        channel="web"
        scope="tenant:user"
        remainingToday={30}
        starters={STARTERS}
      />,
    );

    fireEvent.click(await screen.findByRole("button", { name: /از کجا اعتبار بخرم/ }));

    const plans = await screen.findByRole("link", { name: "پلن‌ها و خرید اشتراک در تحلیل‌اپ" });
    expect(plans.getAttribute("href")).toBe("https://tahlilapp.com/sapio#pricing");
    expect(plans.getAttribute("target")).toBe("_blank");
    expect(plans.getAttribute("rel")).toBe("noopener noreferrer");
    expect(screen.getByRole("link", { name: "پروفایل حساب" }).getAttribute("href")).toBe(
      "/profile",
    );
  });

  it("sends an analysis question to the main chat pre-filled, not sent", async () => {
    api.ask.mockResolvedValue({
      interactionId: "i2",
      answer: "این را در چت اصلی بپرسید.",
      disposition: "AskMainChat",
      links: [],
      remainingToday: 3,
      limit: null,
    });
    const router = renderAt(
      <HelpAssistantConversation channel="web" scope="tenant:user" remainingToday={30} />,
    );

    const box = await screen.findByLabelText("پرسش از دستیار راهنما");
    fireEvent.change(box, { target: { value: "قیمت فولاد چنده؟" } });
    fireEvent.keyDown(box, { key: "Enter" });
    fireEvent.click(await screen.findByRole("button", { name: "پرسیدن در چت اصلی" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/chat"));
    expect(screen.getByTestId("draft").textContent).toBe("قیمت فولاد چنده؟");
    expect(api.ask).toHaveBeenCalledTimes(1);
  });

  it("shows the remaining count when low and a fixed text on a rate limit", async () => {
    api.ask.mockRejectedValue(new FinancialCopilotApiError("too many", 429));
    renderAt(
      <HelpAssistantConversation
        channel="mobile"
        scope="tenant:user"
        remainingToday={2}
        starters={STARTERS}
      />,
    );

    expect(await screen.findByText(/امروز ۲ پرسش رایگان دیگر دارید/)).toBeTruthy();
    fireEvent.click(screen.getAllByRole("button", { name: /تلگرام/ })[0]);

    expect(await screen.findByText(/کمی آهسته‌تر/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "مفید بود" })).toBeNull();
  });

  it("shows no sample buttons when the server sends none", async () => {
    renderAt(<HelpAssistantConversation channel="web" scope="tenant:user" remainingToday={30} />);

    expect(await screen.findByText("هر پرسشی دربارهٔ کار با ساپیو دارید بپرسید.")).toBeTruthy();
    expect(screen.queryByRole("button", { name: /تلگرام/ })).toBeNull();
  });
});

describe("entry points", () => {
  it("hides the launcher while the helper is off and shows it when on", async () => {
    api.status.mockResolvedValue({ enabled: false, remainingToday: 0 });
    renderAt(<HelpAssistantLauncher />);
    await waitFor(() => expect(api.status).toHaveBeenCalled());
    expect(screen.queryByRole("button", { name: "دستیار راهنمای ساپیو" })).toBeNull();
  });

  it("opens the panel from the launcher with the server's sample questions", async () => {
    api.status.mockResolvedValue({ enabled: true, remainingToday: 30, starters: STARTERS });
    renderAt(<HelpAssistantLauncher />);
    fireEvent.click(await screen.findByRole("button", { name: "دستیار راهنمای ساپیو" }));
    expect(await screen.findByLabelText("پرسش از دستیار راهنما")).toBeTruthy();
    expect(screen.getByRole("button", { name: /تلگرام را به حسابم وصل کنم/ })).toBeTruthy();
  });

  it("asks a guest to sign in on the guide page", async () => {
    scope.value = null;
    api.status.mockResolvedValue({ enabled: true, remainingToday: 0 });
    renderAt(<HelpAssistantEmbed mobile={false} returnTo="/guide" />);
    const link = await screen.findByRole("link", {
      name: "برای پرسیدن از دستیار راهنما وارد شوید",
    });
    expect(link.getAttribute("href")).toContain("/auth");
    expect(screen.queryByLabelText("پرسش از دستیار راهنما")).toBeNull();
  });
});
