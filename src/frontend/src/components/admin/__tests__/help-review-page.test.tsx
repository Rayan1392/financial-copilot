import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { HelpReviewPage } from "../help-assistant/help-review-page";
import {
  dailyRows,
  defaultQuestionFilters,
  matchesReason,
  toHelpReviewTab,
  toQuestionQuery,
  toSupportConversationQuery,
} from "../help-assistant/help-review-model";
import {
  helpReviewApi,
  type HelpReviewDetail,
  type HelpReviewGaps,
  type HelpReviewPage as ReviewPage,
  type HelpReviewStatus,
  type HelpReviewSummary,
  type SupportConversationPage,
} from "@/integrations/financial-copilot/help-assistant-review-client";

vi.mock("@/integrations/financial-copilot/help-assistant-review-client", async (importOriginal) => {
  const actual =
    await importOriginal<
      typeof import("@/integrations/financial-copilot/help-assistant-review-client")
    >();
  return {
    ...actual,
    helpReviewApi: {
      interactions: vi.fn(),
      interaction: vi.fn(),
      summary: vi.fn(),
      gaps: vi.fn(),
      status: vi.fn(),
      telegramConversations: vi.fn(),
      pauseTelegramConversation: vi.fn(),
      resumeTelegramConversation: vi.fn(),
    },
  };
});

const status: HelpReviewStatus = {
  enabled: true,
  provider: "OpenAI",
  baseHost: "api.openai.com",
  model: "gpt-6-luna",
  fallbackProvider: null,
  fallbackModel: null,
  productGuideUsesHelpEngine: true,
  breaker: "closed",
  dailyLimitPerUser: 30,
  globalDailyLimit: 3000,
  retentionDays: 90,
  corpusHash: "a91f03c2",
  corpusCharacters: 55000,
  questionsToday: 190,
  modelCallsToday: 182,
  usersAtDailyLimitToday: 2,
  egress: {
    state: "unreachable",
    reason: "socks_connect: timed out",
    checkedAtUtc: "2026-12-18T15:10:00Z",
    latencyMilliseconds: 10000,
  },
};

const summary: HelpReviewSummary = {
  questions: 3,
  previousPeriodQuestions: 2,
  users: 2,
  answered: 2,
  up: 1,
  down: 1,
  medianLatencyMilliseconds: 2300,
  p95LatencyMilliseconds: 5100,
  inputTokens: 1000,
  cachedInputTokens: 800,
  outputTokens: 100,
  fallbacks: 0,
  retried: 1,
  daily: [
    { day: "2026-12-08", result: "answered", count: 2 },
    { day: "2026-12-08", result: "notInGuide", count: 1 },
  ],
  results: [
    { key: "answered", label: null, count: 2 },
    { key: "notInGuide", label: null, count: 1 },
  ],
  pages: [{ key: "/options-guide", label: "راهنمای آپشن", count: 2 }],
  models: [{ key: "OpenAI · gpt-6-luna", label: null, count: 3 }],
};

const gaps: HelpReviewGaps = {
  groups: [
    {
      question: "چطور اشتراکم رو منتقل کنم؟",
      count: 3,
      users: 2,
      reason: "both",
      lastAtUtc: "2026-12-08T10:00:00Z",
      sampleId: "gap-1",
    },
  ],
  recentGroups: 1,
  truncated: false,
};

const page: ReviewPage = {
  items: [
    {
      id: "row-1",
      createdAtUtc: "2026-12-08T10:00:00Z",
      user: null,
      question: "چطور اشتراکم رو منتقل کنم؟",
      result: "notInGuide",
      helpful: false,
      channel: "web",
      latencyMilliseconds: 2400,
    },
  ],
  page: 1,
  pageSize: 20,
  totalCount: 1,
  totalPages: 1,
  chips: { down: 1, notInGuide: 1, failures: 0, slow: 0 },
};

// A row written before the review columns existed: no user, pages, attempts or reason.
const legacyDetail: HelpReviewDetail = {
  id: "row-1",
  createdAtUtc: "2026-12-08T10:00:00Z",
  user: null,
  channel: "web",
  question: "چطور اشتراکم رو منتقل کنم؟",
  answer: "این موضوع در راهنما نیامده است.",
  result: "notInGuide",
  outcome: "answered",
  disposition: "NotInGuide",
  failureReason: null,
  helpful: false,
  provider: "OpenAI",
  model: "gpt-6-luna",
  usedFallback: false,
  attempts: 0,
  inputTokens: 0,
  cachedInputTokens: 0,
  outputTokens: 0,
  latencyMilliseconds: 2400,
  historyCount: 0,
  corpusHash: "a91f03c2",
  pages: [],
  otherQuestions: [],
};

const supportPage: SupportConversationPage = {
  items: [
    {
      id: "11111111-1111-1111-1111-111111111111",
      displayName: "سارا",
      state: "active",
      pausedUntilUtc: null,
      needsHuman: true,
      lastCustomerMessageAtUtc: "2026-12-09T07:30:00Z",
      lastHumanReplyAtUtc: null,
      updatedAtUtc: "2026-12-09T07:30:00Z",
      answersToday: 3,
    },
    {
      id: "22222222-2222-2222-2222-222222222222",
      displayName: null,
      state: "pausedByHumanReply",
      pausedUntilUtc: "2026-12-09T19:30:00Z",
      needsHuman: false,
      lastCustomerMessageAtUtc: "2026-12-09T07:00:00Z",
      lastHumanReplyAtUtc: "2026-12-09T07:30:00Z",
      updatedAtUtc: "2026-12-09T07:30:00Z",
      answersToday: 1,
      hasWaitingQuestion: true,
    },
  ],
  page: 1,
  pageSize: 20,
  totalCount: 2,
  totalPages: 1,
  needsHumanCount: 1,
  enabled: false,
};

beforeEach(() => {
  window.matchMedia ??= ((query: string) => ({
    matches: false,
    media: query,
    addEventListener: () => {},
    removeEventListener: () => {},
  })) as unknown as typeof window.matchMedia;
  globalThis.ResizeObserver ??= class {
    observe() {}
    unobserve() {}
    disconnect() {}
  } as unknown as typeof ResizeObserver;
  vi.mocked(helpReviewApi.status).mockResolvedValue(status);
  vi.mocked(helpReviewApi.summary).mockResolvedValue(summary);
  vi.mocked(helpReviewApi.gaps).mockResolvedValue(gaps);
  vi.mocked(helpReviewApi.interactions).mockResolvedValue(page);
  vi.mocked(helpReviewApi.interaction).mockResolvedValue(legacyDetail);
  vi.mocked(helpReviewApi.telegramConversations).mockResolvedValue(supportPage);
  vi.mocked(helpReviewApi.pauseTelegramConversation).mockResolvedValue(undefined);
  vi.mocked(helpReviewApi.resumeTelegramConversation).mockResolvedValue({ outcome: "answered" });
});

describe("help assistant review page (F194 admin-review)", () => {
  it("shows the sections as tabs and reports tab changes for the URL", async () => {
    const onTabChange = vi.fn();
    const { rerender } = render(<HelpReviewPage tab="overview" onTabChange={onTabChange} />);

    const tabs = screen.getByRole("tablist", { name: "بخش‌های دستیار راهنما" });
    expect(
      within(tabs)
        .getAllByRole("tab")
        .map((tab) => tab.textContent),
    ).toEqual([
      "نمای کلی",
      "پرسش‌ها",
      expect.stringContaining("کمبودهای راهنما"),
      expect.stringContaining("پشتیبانی تلگرام"),
      "وضعیت و تنظیمات",
    ]);
    expect(await screen.findByText("رضایت (👍)")).toBeInTheDocument();
    // Only the open tab is rendered: the questions table is not stacked under the overview.
    expect(
      screen.queryByRole("form", { name: "فیلتر پرسش‌های دستیار راهنما" }),
    ).not.toBeInTheDocument();

    fireEvent.mouseDown(within(tabs).getByRole("tab", { name: "پرسش‌ها" }));
    expect(onTabChange).toHaveBeenCalledWith("questions");

    rerender(<HelpReviewPage tab="questions" onTabChange={onTabChange} />);
    expect(
      await screen.findByRole("form", { name: "فیلتر پرسش‌های دستیار راهنما" }),
    ).toBeInTheDocument();
  });

  it("opens a legacy row in the drawer with dashes for the missing values", async () => {
    render(<HelpReviewPage tab="questions" />);

    fireEvent.click(await screen.findByRole("button", { name: "چطور اشتراکم رو منتقل کنم؟" }));

    const drawer = await screen.findByRole("dialog", { name: "جزئیات پرسش" });
    expect(await within(drawer).findByText("این موضوع در راهنما نیامده است.")).toBeInTheDocument();
    expect(within(drawer).getByText("کاربر نامشخص")).toBeInTheDocument();
    expect(within(drawer).getByText("تعداد تماس").nextSibling).toHaveTextContent("—");
    expect(within(drawer).getByText("دلیل خطا").nextSibling).toHaveTextContent("—");
    expect(within(drawer).getByText("پرسش دیگری نیست.")).toBeInTheDocument();
  });

  it("a quick chip narrows the request", async () => {
    render(<HelpReviewPage tab="questions" />);
    await waitFor(() => expect(helpReviewApi.interactions).toHaveBeenCalled());

    fireEvent.click(screen.getByRole("button", { name: /👎 ناراضی/ }));

    await waitFor(() =>
      expect(vi.mocked(helpReviewApi.interactions).mock.calls.at(-1)![0]).toMatchObject({
        feedback: "down",
        page: 1,
      }),
    );
  });

  it("shows the read-only settings and today's usage", async () => {
    render(<HelpReviewPage tab="settings" />);

    expect(await screen.findByText("پیکربندی فعلی")).toBeInTheDocument();
    expect(screen.getByText("با همین موتور")).toBeInTheDocument();
    expect(screen.getByRole("progressbar")).toHaveAttribute("aria-valuenow", "6");
    // BUG-171: a stuck tunnel is visible with the failing step.
    expect(screen.getByText("قطع یا گیر کرده")).toBeInTheDocument();
    expect(screen.getByText("socks_connect: timed out")).toBeInTheDocument();
  });
});

describe("telegram support tab (F197)", () => {
  it("lists chats with state chips, the off notice and a needs-human badge on the tab", async () => {
    render(<HelpReviewPage tab="telegram" />);

    expect((await screen.findAllByText("سارا")).length).toBeGreaterThan(0);
    expect(screen.getAllByText("کاربر تلگرام").length).toBeGreaterThan(0);
    expect(screen.getByText(/پاسخ خودکار پشتیبانی تلگرام خاموش است/)).toBeInTheDocument();
    expect(screen.getByLabelText("۱ گفت‌وگو نیاز به همکار")).toBeInTheDocument();
    expect(screen.getAllByText("مکث (پاسخ همکار)").length).toBeGreaterThan(0);
  });

  it("the needs-human chip narrows the request and actions pause or resume", async () => {
    render(<HelpReviewPage tab="telegram" />);
    await screen.findAllByText("سارا");

    fireEvent.click(screen.getByRole("button", { name: /^نیاز به همکار/ }));
    await waitFor(() =>
      expect(vi.mocked(helpReviewApi.telegramConversations).mock.calls.at(-1)![0]).toMatchObject({
        needsHuman: true,
        page: 1,
      }),
    );

    fireEvent.click(screen.getAllByRole("button", { name: "توقف پاسخ خودکار برای سارا" })[0]);
    await waitFor(() =>
      expect(helpReviewApi.pauseTelegramConversation).toHaveBeenCalledWith(
        "11111111-1111-1111-1111-111111111111",
      ),
    );
    fireEvent.click(
      screen.getAllByRole("button", { name: "ادامهٔ پاسخ خودکار برای این گفت‌وگو" })[0],
    );
    await waitFor(() =>
      expect(helpReviewApi.resumeTelegramConversation).toHaveBeenCalledWith(
        "22222222-2222-2222-2222-222222222222",
      ),
    );
  });

  it("shows the waiting-message chip and what resume did with it (answer-on-resume)", async () => {
    vi.mocked(helpReviewApi.resumeTelegramConversation).mockResolvedValue({ outcome: "too_old" });
    render(<HelpReviewPage tab="telegram" />);
    await screen.findAllByText("سارا");

    expect(screen.getAllByText("پیام منتظر").length).toBeGreaterThan(0);
    fireEvent.click(
      screen.getAllByRole("button", { name: "ادامهٔ پاسخ خودکار برای این گفت‌وگو" })[0],
    );
    expect(await screen.findByRole("status")).toHaveTextContent("قدیمی‌تر از ۶۰ دقیقه");
  });

  it("maps the state filter onto the request", () => {
    expect(toSupportConversationQuery("all", false, 2, 50)).toEqual({
      page: 2,
      pageSize: 50,
      state: undefined,
      needsHuman: undefined,
    });
    expect(toSupportConversationQuery("paused", true, 1, 20)).toMatchObject({
      state: "paused",
      needsHuman: true,
    });
  });
});

describe("help review model", () => {
  it("maps quick chips onto the request and keeps the Tehran range", () => {
    const filters = {
      ...defaultQuestionFilters(),
      fromDay: "2026-12-02",
      toDay: "2026-12-08",
      quick: "slow" as const,
    };

    expect(toQuestionQuery(filters, 2, 50)).toEqual({
      fromUtc: "2026-12-01T20:30:00.000Z",
      toUtc: "2026-12-08T20:30:00.000Z",
      page: 2,
      pageSize: 50,
      q: undefined,
      user: undefined,
      result: undefined,
      feedback: undefined,
      channel: undefined,
      slow: true,
    });
    expect(
      toQuestionQuery({ ...filters, quick: "failures", result: "answered" }, 1, 20).result,
    ).toBe("failure");
  });

  it("fills empty days and falls back to the overview tab", () => {
    const rows = dailyRows(summary, "2026-12-06", "2026-12-08");

    expect(rows.map((row) => row.day)).toEqual(["2026-12-06", "2026-12-07", "2026-12-08"]);
    expect(rows[0].answered).toBe(0);
    expect(rows[2]).toMatchObject({ answered: 2, notInGuide: 1 });
    expect(toHelpReviewTab("nope")).toBe("overview");
    expect(toHelpReviewTab("gaps")).toBe("gaps");
  });

  it("a gap with both reasons shows under either reason filter", () => {
    expect(matchesReason(gaps.groups[0], "disliked")).toBe(true);
    expect(matchesReason({ ...gaps.groups[0], reason: "notInGuide" }, "disliked")).toBe(false);
  });
});
