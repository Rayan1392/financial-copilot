import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
  Outlet,
  RouterProvider,
  useLocation,
} from "@tanstack/react-router";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { OptionsGuidePage } from "@/components/app/options-guide/options-guide-page";
import { OPTIONS_GUIDE_GLOSSARY, OPTIONS_GUIDE_TEXT } from "@/lib/options-guide/content";
import { parseOptionsGuideSearch } from "@/lib/options-guide/navigation";

const auth = vi.hoisted(() => ({ isAuthenticated: vi.fn(async () => true) }));
vi.mock("@/integrations/financial-copilot/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/integrations/financial-copilot/auth")>()),
  isAuthenticated: auth.isAuthenticated,
}));

// Feature 173: the public guide page — static content, workspace return, anchors, glossary search and sample questions.

function DraftProbe({ name }: { name: string }) {
  const location = useLocation();
  const state = location.state as { prefillQuestion?: string };
  return (
    <div>
      <h1>{name}</h1>
      <p data-testid="draft">{state.prefillQuestion ?? ""}</p>
    </div>
  );
}

function renderGuide(initialEntries: string[]) {
  const rootRoute = createRootRoute({ component: () => <Outlet /> });
  const guide = createRoute({
    getParentRoute: () => rootRoute,
    path: "/options-guide",
    validateSearch: parseOptionsGuideSearch,
    component: function Guide() {
      return <OptionsGuidePage source={guide.useSearch().source} />;
    },
  });
  const chat = createRoute({
    getParentRoute: () => rootRoute,
    path: "/chat",
    component: () => <DraftProbe name="chat" />,
  });
  const mobile = createRoute({
    getParentRoute: () => rootRoute,
    path: "/m",
    component: () => <DraftProbe name="mobile" />,
  });
  const signIn = createRoute({
    getParentRoute: () => rootRoute,
    path: "/auth",
    validateSearch: (search: Record<string, unknown>) => ({ redirect: search.redirect as string }),
    component: () => <h1>auth</h1>,
  });
  const history = createMemoryHistory({ initialEntries });
  const router = createRouter({
    routeTree: rootRoute.addChildren([guide, chat, mobile, signIn]),
    history,
  });
  render(<RouterProvider router={router} />);
  return { router, history };
}

const guideHeading = () =>
  screen.findByRole(
    "heading",
    { level: 1, name: "راهنما و آموزش اختیار معامله" },
    { timeout: 10_000 },
  );

beforeEach(() => {
  auth.isAuthenticated.mockResolvedValue(true);
  vi.stubGlobal("fetch", vi.fn());
  // jsdom has no scrolling; the router scrolls to the address's anchor itself.
  Element.prototype.scrollIntoView = vi.fn();
  document.cookie = "sapio_experience=; max-age=0; path=/";
});

afterEach(() => {
  vi.unstubAllGlobals();
});

// The page renders 22 sections (21 before Feature 188 part B added «protective-put») and 10 diagrams; under a full parallel run each render takes a few seconds.
describe("options guide page", { timeout: 30_000 }, () => {
  it("shows the whole guide without calling the server", async () => {
    renderGuide(["/options-guide"]);
    await guideHeading();

    expect(screen.getAllByTestId("options-guide-section")).toHaveLength(22);
    expect(screen.getAllByRole("heading", { level: 2 }).map((h) => h.textContent)).toEqual([
      "مبتدی",
      "متوسط",
      "پیشرفته",
      OPTIONS_GUIDE_TEXT.glossary,
      OPTIONS_GUIDE_TEXT.faq,
    ]);
    expect(screen.getByText(OPTIONS_GUIDE_TEXT.closing)).toBeTruthy();
    expect(screen.getByText(/این صفحه آموزشی است و توصیهٔ سرمایه‌گذاری نیست/)).toBeTruthy();
    expect(screen.getAllByTestId("options-guide-question")).toHaveLength(22);
    // Long call is drawn twice (calls and puts, then payoffs); every diagram is an image with a text alternative.
    const diagrams = document.querySelectorAll('[data-testid^="options-guide-diagram-"]');
    expect(diagrams).toHaveLength(10);
    for (const diagram of diagrams) {
      const image = within(diagram as HTMLElement).getByRole("img");
      const description = document.getElementById(image.getAttribute("aria-describedby")!);
      expect(image.getAttribute("aria-labelledby")).toBeTruthy();
      expect(description?.textContent?.length).toBeGreaterThan(60);
    }
    expect(fetch).not.toHaveBeenCalled();
  });

  it("searches the glossary", async () => {
    renderGuide(["/options-guide"]);
    await guideHeading();
    const glossary = screen.getByTestId("options-guide-glossary");
    expect(within(glossary).getAllByRole("term")).toHaveLength(OPTIONS_GUIDE_GLOSSARY.length);

    fireEvent.change(screen.getByLabelText(OPTIONS_GUIDE_TEXT.glossarySearch), {
      target: { value: "theta" },
    });
    expect(within(glossary).getAllByRole("term")[0].textContent).toContain("تتا");

    fireEvent.change(screen.getByLabelText(OPTIONS_GUIDE_TEXT.glossarySearch), {
      target: { value: "xyzzy" },
    });
    expect(within(glossary).queryAllByRole("term")).toHaveLength(0);
    expect(screen.getByText(OPTIONS_GUIDE_TEXT.glossaryEmpty)).toBeTruthy();
  });

  it("goes back to the answer the reader came from", async () => {
    const { router } = renderGuide(["/chat", "/options-guide?source=desktop#black-scholes"]);
    await guideHeading();
    fireEvent.click(screen.getByRole("link", { name: /بازگشت به ساپیو/ }));
    await screen.findByRole("heading", { name: "chat" });
    expect(router.state.location.pathname).toBe("/chat");
  });

  it.each([
    ["mobile", "/m", "mobile"],
    ["desktop", "/chat", "chat"],
  ])(
    "returns to the %s workspace when the guide was opened directly",
    async (source, path, name) => {
      const { router } = renderGuide([`/options-guide?source=${source}`]);
      await guideHeading();
      const back = screen.getByRole("link", { name: /بازگشت به ساپیو/ });
      expect(back.getAttribute("href")).toBe(path);
      fireEvent.click(back);
      await screen.findByRole("heading", { name });
      expect(router.state.location.pathname).toBe(path);
    },
  );

  it("ignores an unknown workspace value", async () => {
    renderGuide(["/options-guide?source=https%3A%2F%2Fother.invalid"]);
    await guideHeading();
    expect(screen.getByRole("link", { name: /بازگشت به ساپیو/ }).getAttribute("href")).toBe(
      "/chat",
    );
  });

  it("opens at the section in the address and focuses its heading", async () => {
    renderGuide(["/options-guide?source=mobile#greeks"]);
    await guideHeading();
    const section = document.getElementById("greeks")!;
    await waitFor(() =>
      expect(document.activeElement).toBe(section.querySelector("[data-guide-heading]")),
    );
  });

  it("moves to a section from the index without adding a history entry", async () => {
    const { router, history } = renderGuide(["/chat", "/options-guide?source=desktop"]);
    await guideHeading();
    const index = screen.getAllByRole("navigation", { name: OPTIONS_GUIDE_TEXT.index })[0];
    const length = history.length;

    fireEvent.click(within(index).getByRole("link", { name: /یونانی‌ها/ }));

    await waitFor(() => expect(router.state.location.hash).toBe("greeks"));
    expect(router.state.location.search).toEqual({ source: "desktop" });
    expect(history.length).toBe(length);
    expect(document.activeElement).toBe(
      document.getElementById("greeks")!.querySelector("[data-guide-heading]"),
    );
  });

  it("opens and closes the phone index", async () => {
    renderGuide(["/options-guide"]);
    await guideHeading();
    const toggle = screen.getByRole("button", { name: OPTIONS_GUIDE_TEXT.index });
    const panel = document.getElementById("options-guide-index-mobile")!;
    expect(toggle.getAttribute("aria-expanded")).toBe("false");
    expect(panel.hidden).toBe(true);

    fireEvent.click(toggle);
    expect(toggle.getAttribute("aria-expanded")).toBe("true");
    fireEvent.click(within(panel).getByRole("link", { name: /سناریو/ }));
    expect(panel.hidden).toBe(true);
  });

  it("opens a sample question as an editable draft, out of the address", async () => {
    const { router } = renderGuide(["/options-guide?source=mobile#greeks"]);
    await guideHeading();
    const greeks = document.getElementById("greeks")!;
    const question = within(greeks).getByTestId("options-guide-question").textContent!;

    fireEvent.click(within(greeks).getByRole("button", { name: OPTIONS_GUIDE_TEXT.open }));

    await screen.findByRole("heading", { name: "mobile" });
    expect(screen.getByTestId("draft").textContent).toBe(question);
    expect(router.state.location.href).toBe("/m");
    expect(decodeURIComponent(router.state.location.href)).not.toContain(question);
  });

  it("sends a guest to sign in and back to the same section", async () => {
    auth.isAuthenticated.mockResolvedValue(false);
    const { router } = renderGuide(["/options-guide?source=desktop"]);
    await guideHeading();
    const scenarios = document.getElementById("scenarios")!;

    fireEvent.click(within(scenarios).getByRole("button", { name: OPTIONS_GUIDE_TEXT.open }));

    await screen.findByRole("heading", { name: "auth" });
    expect(router.state.location.search).toEqual({
      redirect: "/options-guide?source=desktop#scenarios",
    });
  });

  it("copies a sample question", async () => {
    const writeText = vi.fn(async () => {});
    Object.defineProperty(navigator, "clipboard", { value: { writeText }, configurable: true });
    renderGuide(["/options-guide"]);
    await guideHeading();
    const section = document.getElementById("screening")!;

    await act(async () => {
      fireEvent.click(within(section).getByRole("button", { name: OPTIONS_GUIDE_TEXT.copy }));
    });

    expect(writeText).toHaveBeenCalledWith(
      within(section).getByTestId("options-guide-question").textContent,
    );
    expect(within(section).getByRole("status").textContent).toBe(OPTIONS_GUIDE_TEXT.copied);
  });
});
