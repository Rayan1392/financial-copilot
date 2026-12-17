import type { AssistantContentResponse } from "@/lib/chat.functions";
import { financialCopilotApi, financialCopilotBlob } from "./api-client";

export type AdminUser = {
  userId: string;
  email: string;
  isEnabled: boolean;
  isLockedOut: boolean;
  roles: string[];
  tenantIds: string[];
};
export type AdminSection<T> = {
  status: "available" | "unavailable" | "not_authorized";
  data: T | null;
  reason?: string | null;
};
export type AdminUserDirectoryQuery = {
  pageSize?: number;
  cursor?: string | null;
  search?: string;
  status?: "any" | "enabled" | "disabled" | "locked";
  acquisitionSource?: "native" | "tahlilapp" | "unknown";
  linkedProvider?: "tahlilapp" | "telegram";
  externalProvider?: "tahlilapp";
  externalUserId?: string;
  registeredFromUtc?: string;
  registeredToUtc?: string;
  lastLoginFromUtc?: string;
  lastLoginToUtc?: string;
  sort?: string;
  includeUsage?: boolean;
  questionFromUtc?: string;
  questionToUtc?: string;
  minQuestions?: number;
  maxQuestions?: number;
  currentPlanCode?: string;
};
export type AdminUserDirectoryItem = {
  userId: string;
  email: string | null;
  displayName: string | null;
  isEnabled: boolean;
  isLockedOut: boolean;
  status: string;
  acquisitionSourceCode: string;
  registeredAtUtc: string | null;
  lastSuccessfulLoginAtUtc: string | null;
  lastLoginProviderCode: string | null;
  linkedProviderCodes: string[];
  subscription: AdminSection<AdminUserSubscriptionSummary>;
  credits: AdminSection<AdminUserCreditSummary>;
  customerAccountId?: string | null;
  recordedUsage?: {
    questionCount: number;
    lastQuestionAtUtc: string | null;
    currentPlanCode: string | null;
    creditsChargedBeforeRefunds: number | null;
  };
};
export type AdminUserDirectoryPage = {
  items: AdminUserDirectoryItem[];
  nextCursor: string | null;
  hasMore: boolean;
  asOfUtc: string;
};
export type AdminSubscriptionUsersQuery = {
  pageSize?: number;
  cursor?: string | null;
};
export type AdminSubscriptionUserItem = {
  userId: string;
  customerAccountId: string;
  email: string | null;
  displayName: string | null;
  isEnabled: boolean;
  isLockedOut: boolean;
  planCode: string;
  effectiveFromUtc: string | null;
  effectiveToUtc: string | null;
  /** Where the plan comes from: "tahlilapp" (sold in TahlilApp) or "manual" (set on the account). */
  source: string;
  /** Last successful TahlilApp sync of this user; null for manual plans or a user never synchronised. */
  lastExternalSyncAtUtc: string | null;
};
export type AdminSubscriptionUsersPage = {
  items: AdminSubscriptionUserItem[];
  nextCursor: string | null;
  hasMore: boolean;
  asOfUtc: string;
};
/** One non-empty combination of analytics dimensions and its user count (no per-user data). */
export type AdminUserAnalyticsCell = {
  acquisitionSource: string;
  /** Plan code, "none" (no active subscription) or "restricted" (caller cannot read subscriptions). */
  plan: string;
  status: string;
  activity: string;
  /** Registration day (yyyy-MM-dd) in the reporting time zone; null when unknown. */
  registeredOn: string | null;
  users: number;
};
export type AdminUserAnalyticsCube = {
  cells: AdminUserAnalyticsCell[];
  plans: { code: string; name: string }[];
  subscriptionBreakdownAvailable: boolean;
  reportingTimeZone: string;
  asOfUtc: string;
  /** Users per current plan and plan source ("tahlilapp" | "manual"); empty without subscription permission. */
  planSources: AdminUserAnalyticsPlanSource[];
};
export type AdminUserAnalyticsPlanSource = { plan: string; source: string; users: number };
export type AdminCreditBuckets = { zero: number; low: number; medium: number; high: number };
export type AdminCreditReportTotals = {
  users: number;
  unlimitedUsers: number;
  remainingCredits: number;
  averageCredits: number | null;
  medianCredits: number | null;
  usersWithoutCredit: number;
  expiringWithin7Days: number;
  loggedInWithin30Days: number;
  tahlilAppUsers: number;
  manualUsers: number;
  buckets: AdminCreditBuckets;
};
export type AdminCreditPlanRow = Omit<AdminCreditReportTotals, "unlimitedUsers"> & {
  planCode: string;
  planName: string;
  isUnlimited: boolean;
};
/** Remaining credit per plan (unlimited plans are counted as users but left out of every credit figure). */
export type AdminCreditReport = {
  asOfUtc: string;
  reportingTimeZone: string;
  totals: AdminCreditReportTotals;
  plans: AdminCreditPlanRow[];
  unlimitedPlanCodes: string[];
};
export type AdminCreditBucket = "zero" | "low" | "medium" | "high" | "unlimited";
export type AdminCreditSort =
  | "credit-asc"
  | "credit-desc"
  | "lastLogin-desc"
  | "lastLogin-asc"
  | "lastQuestion-desc"
  | "lastQuestion-asc"
  | "activation-desc";
export type AdminCreditUsersQuery = {
  pageSize?: number;
  cursor?: string | null;
  plan?: string;
  source?: string;
  creditBucket?: AdminCreditBucket | "";
  lastLogin?: string;
  search?: string;
  sort?: AdminCreditSort;
};
export type AdminCreditUserItem = {
  userId: string;
  customerAccountId: string | null;
  email: string | null;
  displayName: string | null;
  status: string;
  planCode: string;
  planSource: string | null;
  isUnlimited: boolean;
  hasWallet: boolean;
  remainingCredits: number | null;
  planCredits: number;
  topUpCredits: number;
  nextExpiryUtc: string | null;
  lastSuccessfulLoginAtUtc: string | null;
  lastLoginProviderCode: string | null;
  lastQuestionAtUtc: string | null;
  planEffectiveFromUtc: string | null;
  lastExternalSyncAtUtc: string | null;
};
export type AdminCreditUsersPage = {
  items: AdminCreditUserItem[];
  nextCursor: string | null;
  hasMore: boolean;
  totalMatches: number;
  asOfUtc: string;
};
export type AdminUserSubscriptionSummary = {
  customerAccountId: string;
  accountType: string;
  planCode: string | null;
  effectiveFromUtc: string | null;
  effectiveToUtc: string | null;
  revision: number;
  isActive: boolean;
  creditQuotaMode: "Finite" | "Unlimited";
  capabilityCodes: string[];
  sourceSystem: string;
  asOfUtc: string;
};
export type AdminUserCreditSummary = {
  spendableCredits: number | null;
  reservedCredits: number | null;
  approvedCreditLine: number | null;
  activeSubscriptionCredits: number;
  nextExpiryUtc: string | null;
  sourceSystem: string;
  asOfUtc: string;
};
export type AdminProviderLink = {
  providerCode: string;
  status: string;
  maskedExternalId: string;
  displayMetadata: string | null;
  linkedAtUtc: string;
  revokedAtUtc: string | null;
  lastAuthenticatedAtUtc: string | null;
  profileSyncedAtUtc: string | null;
};
export type AdminCustomer360 = {
  userId: string;
  tenantId: string;
  isEnabled: boolean;
  isLockedOut: boolean;
  acquisitionSourceCode: string;
  registeredAtUtc: string | null;
  lastSuccessfulLoginAtUtc: string | null;
  lastLoginProviderCode: string | null;
  hasNativeCredential: boolean;
  emailConfirmed: boolean;
  activeRefreshSessions: number;
  tenantMemberships: string[];
  linkedProviders: AdminProviderLink[];
  subscription: AdminSection<AdminCustomerSubscription>;
  credits: AdminSection<AdminCustomerCredits>;
  purchases: AdminSection<AdminCustomerPurchases>;
  asOfUtc: string;
  creditAdjustmentAccountId?: string | null;
};
export type AdminCustomerSubscription = {
  customerAccountId: string;
  accountType: string;
  planCode: string | null;
  planName: string | null;
  effectiveFromUtc: string | null;
  effectiveToUtc: string | null;
  revision: number;
  isActive: boolean;
  creditQuotaMode: "Finite" | "Unlimited";
  capabilities: { code: string; isEnabled: boolean; limit: number | null; policyVersion: string }[];
  externalSyncStatus: string | null;
  externalLastSyncedAtUtc: string | null;
  sourceSystem: string;
  asOfUtc: string;
};
export type AdminCustomerCredits = {
  spendableCredits: number | null;
  reservedCredits: number | null;
  approvedCreditLine: number | null;
  activeSubscriptionCredits: number;
  nextExpiryUtc: string | null;
  activePeriods: {
    id: string;
    planCode: string;
    grantedCredits: number;
    remainingCredits: number;
    startsAtUtc: string;
    expiresAtUtc: string;
    status: string;
  }[];
  sourceSystem: string;
  asOfUtc: string;
  /** Remaining credits of active, unexpired purchased top-ups (part of spendable credits). */
  activeTopUpCredits?: number;
  /** Purchased top-ups, newest first (at most 50). */
  topUps?: AdminCustomerTopUp[] | null;
};
export type AdminCustomerTopUp = {
  id: string;
  grantedCredits: number;
  remainingCredits: number;
  purchasedAtUtc: string;
  expiresAtUtc: string;
  invoiceId: string | null;
  /** Active, UsedUp, Expired, or another stored status such as Forfeited. */
  status: string;
};
export type AdminPurchaseHistoryItem = {
  checkoutIntentId: string;
  createdAtUtc: string;
  productType: string;
  productCode: string;
  productDisplayName: string;
  status: string;
  amount: number;
  currency: string;
  channel: string;
  providerName: string | null;
  paymentReference: string;
  receiptSubmittedAtUtc: string | null;
  reviewedAtUtc: string | null;
  fulfilledAtUtc: string | null;
  financialTransactionId: string | null;
  financialTransactionType: string | null;
  financialTransactionOccurredAtUtc: string | null;
  reconciliationState: string | null;
};
export type AdminCustomerPurchases = {
  completedLocalPurchaseCount: number | null;
  recentLocalPurchases: AdminPurchaseHistoryItem[];
  externalEntitlementsStatus: string;
  sourceSystem: string;
  asOfUtc: string;
};
export type AdminCreditHistoryItem = {
  id: string;
  occurredAtUtc: string;
  recordType: string;
  entryType: string | null;
  operationCode: string | null;
  credits: number;
  allocationSource: string | null;
  expiresAtUtc: string | null;
  relatedEntryId: string | null;
  status: string;
  customerAccountId: string;
  remainingCredits: number | null;
  grantLedgerEntryId: string | null;
  auditDescription?: string | null;
};
export type AdminCreditHistoryPage = {
  items: AdminCreditHistoryItem[];
  nextCursor: string | null;
  hasMore: boolean;
  asOfUtc: string;
};
export type AdminPurchaseHistoryPage = {
  items: AdminPurchaseHistoryItem[];
  nextCursor: string | null;
  hasMore: boolean;
  asOfUtc: string;
};
export type AdminChatHistoryPage = {
  items: AdminChatHistoryItem[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};
export type AdminChatHistoryItem = {
  turnId: string;
  conversationId: string;
  conversationTitle: string | null;
  questionSummary: string;
  answerSummary: string | null;
  questionCreatedAtUtc: string;
  answerCreatedAtUtc: string | null;
  hasAnswer: boolean;
};
export type AdminChatHistoryTurn = {
  turnId: string;
  conversationId: string;
  conversationTitle: string | null;
  question: string;
  questionCreatedAtUtc: string;
  answers: {
    messageId: string;
    content: string;
    createdAtUtc: string;
    structuredPayload: unknown | null;
  }[];
};
// Feature 164: cross-user AI conversation logs.
export const adminConversationLogStatuses = [
  "Answered",
  "PartialAnswer",
  "ClarificationNeeded",
  "DisambiguationNeeded",
  "NoData",
  "Unsupported",
  "TemporarilyUnavailable",
  "Failed",
  "NoResponse",
] as const;
export type AdminConversationLogStatus = (typeof adminConversationLogStatuses)[number];
export type AdminConversationLogChannel = "Web" | "Telegram";
export type AdminConversationLogPageSize = 20 | 50 | 100;
export type AdminConversationLogQuery = {
  page?: number;
  pageSize?: AdminConversationLogPageSize;
  q?: string;
  user?: string;
  fromUtc?: string;
  toUtc?: string;
  status?: AdminConversationLogStatus;
  /** Feature 196: only turns the option question layer took part in, by its part. */
  semanticIntent?: AdminSemanticIntentLogFilter;
};
/** Query string of the set values (empty strings and undefined are left out). */
function adminSearchParams(query: Record<string, string | number | boolean | undefined | null>) {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query)) {
    if (value !== undefined && value !== null && value !== "") params.set(key, String(value));
  }
  return params;
}
export type AdminSemanticIntentLogFilter = "any" | "fast_path" | "llm" | "fallback" | "shadow";
/** Feature 196 task 10.1: one day × entry × chunked × shadow group of the option question layer's turn log. */
export type AdminSemanticIntentDay = {
  day: string;
  entry: "Detector" | "Handover" | "FollowUp" | string;
  chunked: boolean;
  shadow: boolean;
  turns: number;
  llmCalls: number;
  failedCalls: number;
  fallbacks: number;
  fastPaths: number;
  latencyP50Milliseconds: number | null;
  latencyP95Milliseconds: number | null;
  inputTokens: number;
  outputTokens: number;
  costUsd: number;
  turnsWithoutCost: number;
  hallucinatedFields: number;
};
export type AdminSemanticIntentSummary = {
  mode: string;
  canaryPercent: number;
  fromDay: string;
  toDay: string;
  days: AdminSemanticIntentDay[];
};
export type AdminSemanticIntentTurn = {
  id: string;
  turnStartedAt: string;
  conversationId: string | null;
  correlationId: string;
  queryHash: string;
  mode: string;
  shadow: boolean;
  packCode: string | null;
  entry: string;
  outcome: string;
  path: string;
  llmCalls: number;
  failedCalls: number;
  chunks: number;
  inputTokens: number | null;
  outputTokens: number | null;
  estimatedCostUsd: number | null;
  latencyMilliseconds: number;
  schemaValid: boolean | null;
  hallucinatedFields: number;
  intentsAsked: number;
  intentsExecuted: number;
  primaryIntent: string | null;
  primaryCapability: string | null;
  fallbackReason: string | null;
  lowConfidence: boolean;
};
export type AdminSemanticIntentTurnsPage = {
  items: AdminSemanticIntentTurn[];
  page: number;
  pageSize: number;
  totalCount: number;
};
export type AdminSemanticIntentSummaryQuery = {
  fromDay?: string;
  toDay?: string;
  entry?: string;
  shadow?: boolean;
};
export type AdminSemanticIntentTurnsQuery = {
  page?: number;
  pageSize?: number;
  entry?: string;
  path?: string;
  outcome?: string;
  shadow?: boolean;
  fallback?: boolean;
};
/** What the actor ID resolves to in the active tenant; omitted by APIs older than this change. */
export type AdminConversationLogActorKind = "User" | "ApiClient" | "Unknown";
export type AdminConversationLogUser = {
  /** The conversation's actor ID, also when it is not a user account. */
  userId: string;
  displayName: string | null;
  email: string | null;
  maskedMobile: string | null;
  hasUserAccount?: boolean;
  actorKind?: AdminConversationLogActorKind;
  apiClientName?: string | null;
};
export type AdminConversationLogItem = {
  turnId: string;
  conversationId: string;
  conversationTitle: string | null;
  user: AdminConversationLogUser;
  questionPreview: string;
  answerPreview: string | null;
  questionCreatedAtUtc: string;
  answerCreatedAtUtc: string | null;
  status: AdminConversationLogStatus;
  channel: AdminConversationLogChannel;
  /** Change «first-answer-speed»: the stored total answer time; null for older answers. */
  answerMilliseconds?: number | null;
};
export type AdminConversationLogPage = {
  items: AdminConversationLogItem[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};
export type AdminConversationLogUsage = {
  providerName: string | null;
  modelName: string | null;
  promptTokens: number | null;
  completionTokens: number | null;
  totalTokens: number | null;
  creditsCharged: number;
  completionStatus: string;
  executionRoute: string | null;
  /** Change «first-answer-speed»: how long each stage of the answer took; null for older answers. */
  stageTimings?: AdminConversationLogStageTiming[] | null;
};
export type AdminConversationLogStageTiming = { stage: string; milliseconds: number };
export type AdminConversationLogAnswer = {
  messageId: string;
  content: string;
  createdAtUtc: string;
  status: AdminConversationLogStatus;
  outcomeReasonCode: string | null;
  usage: AdminConversationLogUsage | null;
  /** The stored answer, mapped as the chat's messages endpoint maps it (without plan, usage and memory). */
  assistantContent: AssistantContentResponse | null;
};
export type AdminConversationLogTurn = {
  turnId: string;
  conversationId: string;
  conversationTitle: string | null;
  channel: AdminConversationLogChannel;
  user: AdminConversationLogUser;
  question: string;
  questionCreatedAtUtc: string;
  status: AdminConversationLogStatus;
  answers: AdminConversationLogAnswer[];
};
export type AdminRole = { roleId: string; name: string; isEnabled: boolean; permissions: string[] };
export type AdminTenant = { tenantId: string; name: string };
export type AdminTenantMember = {
  userId: string;
  email: string | null;
  isDefault: boolean;
  displayName: string | null;
  isTahlilAppConnected: boolean;
};
export type AdminPlan = {
  code: string;
  name: string;
  includedCredits: number;
  pricingPolicyVersion: string;
  quotaMode: "Finite" | "Unlimited";
};
export type AdminCapability = {
  capabilityCode: string;
  policyVersion: string;
  isEnabled: boolean;
  limit: number | null;
};
export type AdminSubscription = {
  customerAccountId: string;
  tenantId: string;
  accountType: string;
  billingMode: string;
  planCode: string | null;
  effectiveFrom: string | null;
  effectiveTo: string | null;
  revision: number;
  creditQuotaMode: "Finite" | "Unlimited";
  subscriptionExpiresAtUtc: string | null;
};
export type AdminUsageLedger = {
  id: string;
  operationCode: string;
  entryType: string;
  credits: number;
  occurredAt: string;
  completionStatus: string | null;
  auditDescription: string | null;
  creditQuotaMode: "Finite" | "Unlimited";
  sourceSubscriptionId: string | null;
  subscriptionExpiresAtUtc: string | null;
  correlationId?: string;
};
export type AdminCreditAdjustment = {
  ledgerEntryId: string;
  credits: number;
  updatedBalance: number;
  reservedAmount: number;
  alreadyApplied: boolean;
};
export type AdminAudit = {
  auditId?: string;
  id?: string;
  occurredAt: string;
  actorId: string;
  permissionCode?: string;
  actionCode: string;
  targetType: string;
  targetId: string;
  reason: string | null;
  correlationId: string;
  before: string | null;
  after: string | null;
};
export type TahlilAppTopUpReconciliation = {
  purchases: {
    invoiceId: string;
    legacyPaymentId: string | null;
    externalUserId: string;
    customerAccountId: string;
    creditsPurchased: number;
    status: string;
    planSlug: string | null;
    planStartsAtUtc: string | null;
    planExpiresAtUtc: string | null;
    paidAtUtc: string;
    receivedAtUtc: string;
    grantId: string | null;
    grantedAtUtc: string | null;
  }[];
  identityConflicts: {
    occurredAtUtc: string;
    receiptId: string;
    invoiceId: string;
    conflictCode: string;
    existingIdentity: string;
    incomingIdentity: string;
  }[];
  generatedAtUtc: string;
};
export type FundPortfolioRun = {
  id: string;
  triggerType: string;
  providerName: string;
  status: string;
  discoveredCount: number;
  importedCount: number;
  duplicateCount: number;
  partialCount: number;
  failedCount: number;
  startedAtUtc: string;
  completedAtUtc: string | null;
  correlationId: string;
};
export type FundPortfolioReport = {
  reportId: string;
  fundId: string;
  providerName: string;
  originalFileName: string;
  parseStatus: string;
  sourceRevision: number;
  periodEndDate: string | null;
  importedAtUtc: string;
  sheetCount: number;
  issueCount: number;
  errorCount: number;
  hasReconciliationIssues: boolean;
};
export type FundPortfolioReview = {
  id: string;
  reportId: string;
  mappingType: string;
  rawValue: string;
  normalizedValue: string;
  candidateJson: string;
  status: string;
  resolutionJson: string | null;
  resolvedByActorId: string | null;
  resolvedAtUtc: string | null;
  version: number;
};

function queryString(query: Record<string, unknown>) {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query)) {
    if (value !== undefined && value !== null && value !== "") params.set(key, String(value));
  }
  return params.toString();
}

const json = (method: string, body?: unknown): RequestInit => ({
  method,
  headers: body === undefined ? undefined : { "Content-Type": "application/json" },
  body: body === undefined ? undefined : JSON.stringify(body),
});

export const adminApi = {
  userAnalytics: () => financialCopilotApi<AdminUserAnalyticsCube>("/api/v1/admin/users/analytics"),
  creditReport: () =>
    financialCopilotApi<AdminCreditReport>("/api/v1/admin/users/analytics/credits"),
  creditUsers: (query: AdminCreditUsersQuery = {}) =>
    financialCopilotApi<AdminCreditUsersPage>(
      `/api/v1/admin/users/analytics/credits/users?${queryString(query)}`,
    ),
  /** The filtered credit list as CSV (at most 10,000 rows), fetched with the admin's token. */
  creditUsersCsv: (query: AdminCreditUsersQuery = {}) =>
    financialCopilotBlob(
      `/api/v1/admin/users/analytics/credits/users.csv?${queryString({ ...query, cursor: null })}`,
    ),
  subscriptionUsers: (planCode: string, query: AdminSubscriptionUsersQuery = {}) => {
    const params = new URLSearchParams();
    for (const [key, value] of Object.entries(query)) {
      if (value !== undefined && value !== null && value !== "") params.set(key, String(value));
    }
    return financialCopilotApi<AdminSubscriptionUsersPage>(
      `/api/v1/admin/users/subscriptions/${encodeURIComponent(planCode)}?${params}`,
    );
  },
  users: (search = "") =>
    financialCopilotApi<AdminUser[]>(
      `/api/v1/admin/users?search=${encodeURIComponent(search)}&limit=50`,
    ),
  userDirectory: (query: AdminUserDirectoryQuery = {}) => {
    const params = new URLSearchParams();
    for (const [key, value] of Object.entries(query)) {
      if (value !== undefined && value !== null && value !== "") params.set(key, String(value));
    }
    return financialCopilotApi<AdminUserDirectoryPage>(`/api/v1/admin/users/directory?${params}`);
  },
  customer360: (id: string) =>
    financialCopilotApi<AdminCustomer360>(`/api/v1/admin/users/${id}/customer-360`),
  customerChatHistory: (id: string, page = 1) =>
    financialCopilotApi<AdminChatHistoryPage>(
      `/api/v1/admin/users/${id}/chat-history?page=${page}`,
    ),
  customerChatHistoryTurn: (id: string, turnId: string) =>
    financialCopilotApi<AdminChatHistoryTurn>(`/api/v1/admin/users/${id}/chat-history/${turnId}`),
  aiConversationLogs: (query: AdminConversationLogQuery = {}, signal?: AbortSignal) => {
    const params = new URLSearchParams();
    for (const [key, value] of Object.entries(query)) {
      if (value !== undefined && value !== null && value !== "") params.set(key, String(value));
    }
    return financialCopilotApi<AdminConversationLogPage>(
      `/api/v1/admin/ai-conversation-logs?${params}`,
      { signal },
    );
  },
  semanticIntentSummary: (query: AdminSemanticIntentSummaryQuery = {}, signal?: AbortSignal) =>
    financialCopilotApi<AdminSemanticIntentSummary>(
      `/api/v1/admin/ai/semantic-intent/summary?${adminSearchParams(query)}`,
      { signal },
    ),
  semanticIntentTurns: (query: AdminSemanticIntentTurnsQuery = {}, signal?: AbortSignal) =>
    financialCopilotApi<AdminSemanticIntentTurnsPage>(
      `/api/v1/admin/ai/semantic-intent/turns?${adminSearchParams(query)}`,
      { signal },
    ),
  aiConversationLogTurn: (turnId: string) =>
    financialCopilotApi<AdminConversationLogTurn>(
      `/api/v1/admin/ai-conversation-logs/${encodeURIComponent(turnId)}`,
    ),
  customerCreditHistory: (id: string, pageSize = 10, cursor?: string | null) => {
    const params = new URLSearchParams({ pageSize: String(pageSize) });
    if (cursor) params.set("cursor", cursor);
    return financialCopilotApi<AdminCreditHistoryPage>(
      `/api/v1/admin/users/${id}/customer-360/credits?${params}`,
    );
  },
  customerPurchaseHistory: (id: string, pageSize = 10, cursor?: string | null) => {
    const params = new URLSearchParams({ pageSize: String(pageSize) });
    if (cursor) params.set("cursor", cursor);
    return financialCopilotApi<AdminPurchaseHistoryPage>(
      `/api/v1/admin/users/${id}/customer-360/purchases?${params}`,
    );
  },
  user: (id: string) => financialCopilotApi<AdminUser>(`/api/v1/admin/users/${id}`),
  setUserStatus: (id: string, isEnabled: boolean, unlock: boolean, reason: string) =>
    financialCopilotApi<AdminUser>(
      `/api/v1/admin/users/${id}/status`,
      json("PATCH", { isEnabled, unlock, reason }),
    ),
  revokeSessions: (id: string, reason: string) =>
    financialCopilotApi<number>(
      `/api/v1/admin/users/${id}/sessions/revoke`,
      json("POST", { reason }),
    ),
  setUserRoles: (id: string, roleIds: string[], reason: string) =>
    financialCopilotApi<AdminUser>(
      `/api/v1/admin/users/${id}/roles`,
      json("PUT", { roleIds, reason }),
    ),
  roles: () => financialCopilotApi<AdminRole[]>("/api/v1/admin/roles"),
  createRole: (name: string, reason: string) =>
    financialCopilotApi<AdminRole>("/api/v1/admin/roles", json("POST", { name, reason })),
  updateRole: (id: string, name: string, isEnabled: boolean, reason: string) =>
    financialCopilotApi<AdminRole>(
      `/api/v1/admin/roles/${id}`,
      json("PATCH", { name, isEnabled, reason }),
    ),
  permissions: () => financialCopilotApi<string[]>("/api/v1/admin/permissions"),
  setRolePermissions: (id: string, permissionCodes: string[], reason: string) =>
    financialCopilotApi<AdminRole>(
      `/api/v1/admin/roles/${id}/permissions`,
      json("PUT", { permissionCodes, reason }),
    ),
  tenants: () => financialCopilotApi<AdminTenant[]>("/api/v1/admin/tenants"),
  tenantMembers: (id: string) =>
    financialCopilotApi<AdminTenantMember[]>(`/api/v1/admin/tenants/${id}/members?limit=100`),
  setTenantMember: (tenantId: string, userId: string, isDefault: boolean, reason: string) =>
    financialCopilotApi<void>(
      `/api/v1/admin/tenants/${tenantId}/members/${userId}`,
      json("PUT", { isDefault, reason }),
    ),
  removeTenantMember: (tenantId: string, userId: string, reason: string) =>
    financialCopilotApi<void>(
      `/api/v1/admin/tenants/${tenantId}/members/${userId}`,
      json("DELETE", { reason }),
    ),
  plans: () => financialCopilotApi<AdminPlan[]>("/api/v1/admin/plans"),
  publishPlan: (body: {
    code: string;
    name: string;
    includedCredits: number;
    pricingPolicyVersion: string;
    reason: string;
  }) => financialCopilotApi<AdminPlan>("/api/v1/admin/plans", json("POST", body)),
  updatePlanIncludedCredits: (
    code: string,
    body: { includedCredits: number; pricingPolicyVersion: string; reason: string },
  ) =>
    financialCopilotApi<AdminPlan>(
      `/api/v1/admin/plans/${encodeURIComponent(code)}/included-credits`,
      json("PATCH", body),
    ),
  capabilities: (code: string) =>
    financialCopilotApi<AdminCapability[]>(
      `/api/v1/admin/plans/${encodeURIComponent(code)}/capabilities`,
    ),
  publishCapabilities: (code: string, capabilities: AdminCapability[], reason: string) =>
    financialCopilotApi<void>(
      `/api/v1/admin/plans/${encodeURIComponent(code)}/capabilities`,
      json("PUT", { capabilities, reason }),
    ),
  subscription: (id: string) =>
    financialCopilotApi<AdminSubscription>(`/api/v1/admin/customers/${id}/subscription`),
  setSubscription: (
    id: string,
    body: {
      planCode: string | null;
      effectiveFrom: string | null;
      effectiveTo: string | null;
      expectedRevision: number;
      reason: string;
    },
  ) =>
    financialCopilotApi<AdminSubscription>(
      `/api/v1/admin/customers/${id}/subscription`,
      json("PUT", body),
    ),
  ledger: (id: string) =>
    financialCopilotApi<AdminUsageLedger[]>(`/api/v1/admin/customers/${id}/usage-ledger?limit=50`),
  adjustCredits: (id: string, credits: number, reason: string, idempotencyKey: string) =>
    financialCopilotApi<AdminCreditAdjustment>(
      `/api/v1/admin/customers/${id}/credit-adjustments`,
      json("POST", { credits, reason, idempotencyKey }),
    ),
  securityAudits: () => financialCopilotApi<AdminAudit[]>("/api/v1/admin/audits/security?limit=50"),
  billingAudits: () => financialCopilotApi<AdminAudit[]>("/api/v1/admin/audits/billing?limit=50"),
  tahlilAppTopUpReconciliation: (limit = 50) =>
    financialCopilotApi<TahlilAppTopUpReconciliation>(
      `/api/v1/admin/billing/top-ups/reconciliation?limit=${limit}`,
    ),
  fundPortfolioRuns: () =>
    financialCopilotApi<{ items: FundPortfolioRun[]; totalCount: number }>(
      "/api/v1/admin/fund-portfolio-reports/runs?page=1&pageSize=20",
    ),
  fundPortfolioReports: () =>
    financialCopilotApi<{ items: FundPortfolioReport[]; totalCount: number }>(
      "/api/v1/admin/fund-portfolio-reports?page=1&pageSize=20",
    ),
  fundPortfolioReviews: () =>
    financialCopilotApi<{ items: FundPortfolioReview[]; totalCount: number }>(
      "/api/v1/admin/fund-portfolio-mapping-reviews?page=1&pageSize=20&status=Pending",
    ),
  fundPortfolioSourceStatus: (provider = "ConfiguredLocalStorage") =>
    financialCopilotApi<{
      providerName: string;
      available: boolean;
      unavailableReason: string | null;
    }>(`/api/v1/admin/fund-portfolio-reports/source-status/${encodeURIComponent(provider)}`),
  fundPortfolioHealth: () =>
    financialCopilotApi<{
      sourceAvailable: boolean;
      sourceReason: string | null;
      totalRuns: number;
      queuedItems: number;
      retryableItems: number;
      pendingReviews: number;
      lastRunAtUtc: string | null;
    }>("/api/v1/admin/fund-portfolio-reports/health"),
  fundPortfolioUpload: (file: File, fundName?: string) => {
    const form = new FormData();
    form.append("file", file);
    if (fundName) form.append("fundName", fundName);
    return financialCopilotApi<{
      runId: string;
      itemCount: number;
      status: string;
      correlationId: string;
    }>("/api/v1/admin/fund-portfolio-reports/uploads", { method: "POST", body: form });
  },
  fundPortfolioReprocess: (reportId: string) =>
    financialCopilotApi<void>(
      `/api/v1/admin/fund-portfolio-reports/${reportId}/reprocess`,
      json("POST", { confirm: true }),
    ),
  fundPortfolioResolveReview: (
    review: FundPortfolioReview,
    approve: boolean,
    resolutionJson: string,
  ) =>
    financialCopilotApi<void>(
      `/api/v1/admin/fund-portfolio-mapping-reviews/${review.id}/resolve`,
      json("POST", {
        expectedVersion: review.version,
        approve,
        resolutionJson,
        resolvedByActorId: review.resolvedByActorId ?? "console",
      }),
    ),
};
