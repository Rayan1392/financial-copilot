import { financialCopilotApi } from "./api-client";
import type { AdminConversationLogUser } from "./admin-client";

// Feature 194 change admin-review: read-only admin review of help-assistant questions.

export const helpReviewResults = [
  "answered",
  "notInGuide",
  "askMainChat",
  "offTopic",
  "limit",
  "failure",
] as const;
export type HelpReviewResult = (typeof helpReviewResults)[number];
export type HelpReviewFeedback = "up" | "down" | "none";
export type HelpReviewChannel = "web" | "mobile" | "telegram-support";
export type HelpReviewPageSize = 20 | 50 | 100;
export type HelpReviewGapReason = "notInGuide" | "disliked" | "both";

export type HelpReviewQuery = {
  fromUtc: string;
  toUtc: string;
  page?: number;
  pageSize?: HelpReviewPageSize;
  q?: string;
  user?: string;
  result?: HelpReviewResult;
  feedback?: HelpReviewFeedback;
  channel?: HelpReviewChannel;
  slow?: boolean;
};

export type HelpReviewItem = {
  id: string;
  createdAtUtc: string;
  user: AdminConversationLogUser | null;
  question: string;
  result: HelpReviewResult;
  helpful: boolean | null;
  channel: string;
  latencyMilliseconds: number;
  /** A starter question answered with its fixed text (no model call). */
  fixedAnswer?: boolean;
};

export type HelpReviewChips = { down: number; notInGuide: number; failures: number; slow: number };

export type HelpReviewPage = {
  items: HelpReviewItem[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  chips: HelpReviewChips;
};

export type HelpReviewDetail = {
  id: string;
  createdAtUtc: string;
  user: AdminConversationLogUser | null;
  channel: string;
  question: string;
  answer: string;
  result: HelpReviewResult;
  outcome: string;
  disposition: string | null;
  failureReason: string | null;
  helpful: boolean | null;
  provider: string | null;
  model: string | null;
  usedFallback: boolean;
  attempts: number;
  inputTokens: number;
  cachedInputTokens: number;
  outputTokens: number;
  latencyMilliseconds: number;
  historyCount: number;
  corpusHash: string;
  pages: { path: string; label: string | null }[];
  otherQuestions: {
    id: string;
    createdAtUtc: string;
    question: string;
    result: HelpReviewResult;
  }[];
};

export type HelpReviewCount = { key: string; label: string | null; count: number };

export type HelpReviewSummary = {
  questions: number;
  previousPeriodQuestions: number;
  users: number;
  answered: number;
  up: number;
  down: number;
  medianLatencyMilliseconds: number;
  p95LatencyMilliseconds: number;
  inputTokens: number;
  cachedInputTokens: number;
  outputTokens: number;
  fallbacks: number;
  retried: number;
  daily: { day: string; result: HelpReviewResult; count: number }[];
  results: HelpReviewCount[];
  pages: HelpReviewCount[];
  models: HelpReviewCount[];
  /** Feature 197: questions and tokens per channel. */
  channels?: HelpReviewChannelUsage[];
};

export type HelpReviewChannelUsage = {
  channel: string;
  questions: number;
  inputTokens: number;
  outputTokens: number;
};

// Feature 197: Telegram support chats (@SapioAI_Support) on the «پشتیبانی تلگرام» tab.
export type SupportConversationState = "active" | "pausedByHumanReply" | "pausedByAdmin";

export type SupportConversation = {
  id: string;
  displayName: string | null;
  state: SupportConversationState;
  pausedUntilUtc: string | null;
  needsHuman: boolean;
  lastCustomerMessageAtUtc: string | null;
  lastHumanReplyAtUtc: string | null;
  updatedAtUtc: string;
  answersToday: number;
  /** Change answer-on-resume: a customer text waits since the pause; resume answers it if fresh. */
  hasWaitingQuestion?: boolean;
};

/** What resume did with the question that waited during the pause; the chat is resumed in every case. */
export type SupportResumeOutcome =
  | "answered"
  | "nothing_waiting"
  | "too_old"
  | "limited"
  | "disabled"
  | "superseded"
  | "send_failed";

export type SupportConversationPage = {
  items: SupportConversation[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  needsHumanCount: number;
  enabled: boolean;
};

export type SupportConversationQuery = {
  page?: number;
  pageSize?: 20 | 50;
  state?: "active" | "paused";
  needsHuman?: boolean;
};

export type HelpReviewGap = {
  question: string;
  count: number;
  users: number;
  reason: HelpReviewGapReason;
  lastAtUtc: string;
  sampleId: string;
};

export type HelpReviewGaps = { groups: HelpReviewGap[]; recentGroups: number; truncated: boolean };

export type HelpReviewStatus = {
  enabled: boolean;
  provider: string;
  baseHost: string;
  model: string;
  fallbackProvider: string | null;
  fallbackModel: string | null;
  productGuideUsesHelpEngine: boolean;
  breaker: string;
  dailyLimitPerUser: number;
  globalDailyLimit: number;
  retentionDays: number;
  corpusHash: string;
  corpusCharacters: number;
  questionsToday: number;
  modelCallsToday: number;
  usersAtDailyLimitToday: number;
  /** BUG-171: the AI egress path probe; absent on an API older than this change. */
  egress?: HelpReviewEgress;
};

/** BUG-171: `reason` starts with the failing step (proxy_connect, socks_connect, tls). */
export type HelpReviewEgress = {
  state: "direct" | "reachable" | "unreachable" | "unknown";
  reason: string | null;
  checkedAtUtc: string | null;
  latencyMilliseconds: number | null;
};

const base = "/api/v1/admin/help-assistant";

function search(query: Record<string, string | number | boolean | undefined>) {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query)) {
    if (value !== undefined && value !== "" && value !== false) params.set(key, String(value));
  }
  return params.toString();
}

export const helpReviewApi = {
  interactions: (query: HelpReviewQuery, signal?: AbortSignal) =>
    financialCopilotApi<HelpReviewPage>(`${base}/interactions?${search(query)}`, { signal }),
  interaction: (id: string, signal?: AbortSignal) =>
    financialCopilotApi<HelpReviewDetail>(`${base}/interactions/${encodeURIComponent(id)}`, {
      signal,
    }),
  summary: (fromUtc: string, toUtc: string, signal?: AbortSignal) =>
    financialCopilotApi<HelpReviewSummary>(`${base}/summary?${search({ fromUtc, toUtc })}`, {
      signal,
    }),
  gaps: (fromUtc: string, toUtc: string, signal?: AbortSignal) =>
    financialCopilotApi<HelpReviewGaps>(`${base}/gaps?${search({ fromUtc, toUtc })}`, { signal }),
  status: (signal?: AbortSignal) =>
    financialCopilotApi<HelpReviewStatus>(`${base}/status`, { signal }),
  telegramConversations: (query: SupportConversationQuery, signal?: AbortSignal) =>
    financialCopilotApi<SupportConversationPage>(
      `${base}/telegram-conversations?${search(query)}`,
      { signal },
    ),
  pauseTelegramConversation: (id: string) =>
    financialCopilotApi<void>(`${base}/telegram-conversations/${encodeURIComponent(id)}/pause`, {
      method: "POST",
    }),
  resumeTelegramConversation: (id: string) =>
    financialCopilotApi<{ outcome: SupportResumeOutcome }>(
      `${base}/telegram-conversations/${encodeURIComponent(id)}/resume`,
      { method: "POST" },
    ),
};
