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
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ProductGuidePage } from "@/components/app/product-guide/product-guide-page";
import type { ProductGuide } from "@/lib/product-guide/guide";
import { placePath } from "@/lib/product-guide/guide";

const auth = vi.hoisted(() => ({ isAuthenticated: vi.fn(async () => true) }));
vi.mock("@/integrations/financial-copilot/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/integrations/financial-copilot/auth")>()),
  isAuthenticated: auth.isAuthenticated,
}));
const api = vi.hoisted(() => ({ getProductGuide: vi.fn() }));
vi.mock("@/lib/product-guide.functions", () => ({ getProductGuide: api.getProductGuide }));

// Feature 186: the public Sapio guide page (AC-8).

const GUIDE: ProductGuide = {
  version: "2026-12-06",
  title: "راهنمای ساپیو",
  intro: "ساپیو دستیار هوشمند بازار سرمایهٔ ایران است.",
  sections: [
    {
      id: "options",
      title: "اختیار معامله (آپشن) در چت",
      summary: "تحلیل قراردادهای اختیار معامله را در چت بپرسید.",
      places: [
        { label: "چت", path: "/chat" },
        { label: "راهنما و آموزش اختیار معامله", path: "/options-guide" },
      ],
      steps: ["پرسش را در چت بنویسید."],
      examples: [],
      notSupported: ["ثبت سفارش واقعی اختیار معامله در کارگزاری"],
      audience: "signed-in",
      catalogTopicId: "options",
    },
    {
      id: "option-practice",
      title: "تمرین اختیار معامله",
      summary: "با موجودی مجازی تمرین کنید.",
      places: [{ label: "تمرین اختیار معامله", path: "/option-practice" }],
      steps: [],
      examples: [],
      notSupported: [],
      audience: "signed-in",
      catalogTopicId: null,
    },
  ],
  catalog: {
    questionCount: 1,
    topicCount: 1,
    newQuestionCount: 0,
    slotToken: "{slot}",
    topics: [
      {
        id: "options",
        title: "اختیار معامله",
        isNew: false,
        experimentalNote: null,
        questions: [
          {
            id: "option-calls",
            display: "اختیار خرید {slot}",
            question: "اختیار خرید {slot}",
            slot: "symbol",
            example: "اخابر",
            detail: null,
            isFixedExample: false,
            isNew: false,
          },
        ],
      },
    ],
  },
  notSupported: ["تحلیل تکنیکال (سیگنال، اندیکاتور و الگوهای نموداری)"],
};

function DraftProbe({ name }: { name: string }) {
  const state = useLocation().state as { prefillQuestion?: string };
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
    path: "/guide",
    validateSearch: (search: Record<string, unknown>) => ({
      source: search.source === "mobile" ? ("mobile" as const) : undefined,
    }),
    component: function Guide() {
      return <ProductGuidePage source={guide.useSearch().source} />;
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
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  );
  return { router, history };
}

const placeLinks = () =>
  screen
    .getAllByRole("link")
    .map((link) => link.getAttribute("href"))
    .filter((href) => href && !href.startsWith("#"));

beforeEach(() => {
  auth.isAuthenticated.mockResolvedValue(true);
  api.getProductGuide.mockReset();
  document.cookie = "sapio_experience=; max-age=0; path=/";
});

describe("product guide page", { timeout: 30_000 }, () => {
  it("shows the sections, their places, the catalog questions and the not-supported list", async () => {
    api.getProductGuide.mockResolvedValue(GUIDE);
    renderGuide(["/guide"]);

    expect(
      await screen.findByRole("heading", { level: 2, name: "اختیار معامله (آپشن) در چت" }),
    ).toBeTruthy();
    expect(screen.getByRole("heading", { level: 1, name: "راهنمای ساپیو" })).toBeTruthy();
    expect(placeLinks()).toContain("/option-practice");
    expect(screen.getByRole("button", { name: "پرسیدن در چت: اختیار خرید اخابر" })).toBeTruthy();
    expect(screen.getByText("تحلیل تکنیکال (سیگنال، اندیکاتور و الگوهای نموداری)")).toBeTruthy();
    expect(screen.getByText(/ثبت سفارش واقعی اختیار معامله در کارگزاری/)).toBeTruthy();
  });

  it("opens the chat with the question in the composer", async () => {
    api.getProductGuide.mockResolvedValue(GUIDE);
    renderGuide(["/guide"]);

    fireEvent.click(await screen.findByRole("button", { name: "پرسیدن در چت: اختیار خرید اخابر" }));

    expect(await screen.findByRole("heading", { name: "chat" })).toBeTruthy();
    expect(screen.getByTestId("draft").textContent).toBe("اختیار خرید اخابر");
  });

  it("sends a guest to sign in and back to the guide", async () => {
    auth.isAuthenticated.mockResolvedValue(false);
    api.getProductGuide.mockResolvedValue(GUIDE);
    const { history } = renderGuide(["/guide?source=mobile"]);

    fireEvent.click(await screen.findByRole("button", { name: "پرسیدن در چت: اختیار خرید اخابر" }));

    expect(await screen.findByRole("heading", { name: "auth" })).toBeTruthy();
    expect(history.location.search).toContain(encodeURIComponent("/guide?source=mobile"));
  });

  it("uses the phone pages from the phone", async () => {
    api.getProductGuide.mockResolvedValue(GUIDE);
    renderGuide(["/guide?source=mobile"]);

    await screen.findByRole("heading", { level: 2, name: "تمرین اختیار معامله" });
    expect(placeLinks()).toContain("/m/option-practice");
    expect(placeLinks()).not.toContain("/option-practice");
    expect(placePath("/options-guide", true)).toBe("/options-guide");
  });

  it("offers a retry when the guide cannot be read", async () => {
    api.getProductGuide.mockRejectedValueOnce(new Error("down")).mockResolvedValue(GUIDE);
    renderGuide(["/guide"]);

    fireEvent.click(await screen.findByRole("button", { name: "تلاش دوباره" }));

    await waitFor(() =>
      expect(
        screen.getByRole("heading", { level: 2, name: "اختیار معامله (آپشن) در چت" }),
      ).toBeTruthy(),
    );
  });

  it("shows each step's picture in both themes and scrolls to the section the address names", async () => {
    const telegram: ProductGuide["sections"][number] = {
      id: "telegram",
      title: "تلگرام",
      summary: "ربات تلگرام ساپیو.",
      places: [{ label: "اتصال تلگرام", path: "/telegram-link" }],
      steps: ["منوی حساب را باز کنید.", "«اتصال تلگرام» را انتخاب کنید."],
      examples: [],
      notSupported: [],
      audience: "signed-in",
      catalogTopicId: null,
      images: [
        {
          step: 2,
          path: "/guide/telegram/menu-light.webp",
          darkPath: "/guide/telegram/menu-dark.webp",
          alt: "منوی حساب",
        },
      ],
    };
    api.getProductGuide.mockResolvedValue({ ...GUIDE, sections: [...GUIDE.sections, telegram] });
    const scrolled: string[] = [];
    const original = Element.prototype.scrollIntoView;
    Element.prototype.scrollIntoView = vi.fn(function (this: HTMLElement) {
      scrolled.push(this.id);
    });
    window.location.hash = "#telegram";
    try {
      renderGuide(["/guide"]);

      await screen.findByRole("heading", { level: 2, name: "تلگرام" });
      const pictures = screen.getAllByRole("img", { name: "منوی حساب" });
      expect(pictures.map((picture) => picture.getAttribute("src"))).toEqual([
        "/guide/telegram/menu-dark.webp",
        "/guide/telegram/menu-light.webp",
      ]);
      expect(pictures[0].closest("li")?.textContent).toContain("«اتصال تلگرام» را انتخاب کنید.");
      await waitFor(() => expect(scrolled).toContain("telegram"));
      expect(screen.getByRole("button", { name: "کپی پیوند بخش «تلگرام»" })).toBeTruthy();
    } finally {
      Element.prototype.scrollIntoView = original;
      window.location.hash = "";
    }
  });

  it("ignores an address hash that names no section", async () => {
    const original = Element.prototype.scrollIntoView;
    const scrollIntoView = vi.fn();
    Element.prototype.scrollIntoView = scrollIntoView;
    api.getProductGuide.mockResolvedValue(GUIDE);
    window.location.hash = "#nowhere";
    try {
      renderGuide(["/guide"]);
      await screen.findByRole("heading", { level: 2, name: "تمرین اختیار معامله" });
      expect(scrollIntoView).not.toHaveBeenCalled();
    } finally {
      Element.prototype.scrollIntoView = original;
      window.location.hash = "";
    }
  });
});
