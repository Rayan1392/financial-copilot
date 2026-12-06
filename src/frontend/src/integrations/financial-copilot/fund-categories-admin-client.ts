import { financialCopilotApi } from "./api-client";

// Feature 187 — «دسته‌بندی صندوق‌ها» admin tab (DataAdmin policy). Categories are codes («fixed-income»).

export interface FundCategoryAdminRow {
  key: string;
  symbol: string | null;
  name: string;
  category: string;
  categoryLabel: string;
  suggested: string | null;
  source: string;
  evidence: string;
  reviewedBy: string | null;
  reviewReason: string | null;
  updatedAtUtc: string;
}

export interface FundCategoryCountRow {
  category: string;
  label: string;
  count: number;
}

export interface FundCategoryAdminOverview {
  universe: number;
  classified: number;
  notYetClassified: number;
  categories: FundCategoryCountRow[];
  sources: { source: string; count: number }[];
  rows: FundCategoryAdminRow[];
  totalRows: number;
}

export interface FundCategoryChange {
  key: string;
  symbol: string | null;
  name: string;
  fromCategory: string | null;
  toCategory: string;
  suggested: string | null;
  source: string;
  evidence: string;
}

export interface FundCategoryRunResult {
  applied: boolean;
  universe: number;
  added: number;
  changed: number;
  unchanged: number;
  keptAdminDecisions: number;
  providerTitlesSeen: number;
  providerTitlesMapped: number;
  categoriesAfter: FundCategoryCountRow[];
  sourcesAfter: { source: string; count: number }[];
  changes: FundCategoryChange[];
}

const json = (method: string, body?: unknown): RequestInit => ({
  method,
  headers: { "Content-Type": "application/json" },
  body: body === undefined ? undefined : JSON.stringify(body),
});

export const fundCategoriesAdminApi = {
  get: (query: { category?: string; source?: string; page?: number; pageSize?: number }) => {
    const params = new URLSearchParams();
    if (query.category) params.set("category", query.category);
    if (query.source) params.set("source", query.source);
    params.set("page", String(query.page ?? 1));
    params.set("pageSize", String(query.pageSize ?? 50));
    return financialCopilotApi<FundCategoryAdminOverview>(
      `/api/v1/admin/fund-categories?${params.toString()}`,
    );
  },
  /** Writes nothing: what an apply would change. */
  dryRun: () =>
    financialCopilotApi<FundCategoryRunResult>(
      "/api/v1/admin/fund-categories/dry-run",
      json("POST"),
    ),
  apply: () =>
    financialCopilotApi<FundCategoryRunResult>("/api/v1/admin/fund-categories/apply", json("POST")),
  /** The admin's choice; a reason is required and the change is audited. */
  override: (key: string, category: string, reason: string) =>
    financialCopilotApi<FundCategoryAdminRow>(
      `/api/v1/admin/fund-categories/${encodeURIComponent(key)}`,
      json("PUT", { category, reason }),
    ),
};
