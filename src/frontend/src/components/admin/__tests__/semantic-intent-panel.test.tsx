import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { SemanticIntentPanel } from "../semantic-intent-panel";
import { AiConversationLogsPanel } from "../ai-conversation-logs-panel";
import { semanticIntentTotals } from "../semantic-intent-format";
import type {
  AdminSemanticIntentDay,
  AdminSemanticIntentTurn,
} from "@/integrations/financial-copilot/admin-client";

// Feature 196 task 10.1: the admin tab «درک پرسش اختیار» and the conversation-log filter.

const api = vi.hoisted(() => ({
  semanticIntentSummary: vi.fn(),
  semanticIntentTurns: vi.fn(),
  aiConversationLogs: vi.fn(),
}));
vi.mock("@/integrations/financial-copilot/admin-client", async (importOriginal) => {
  const actual =
    await importOriginal<typeof import("@/integrations/financial-copilot/admin-client")>();
  return {
    ...actual,
    adminApi: new Proxy(api as Record<string, unknown>, {
      get: (target, key: string) => target[key] ?? (() => new Promise(() => {})),
    }),
  };
});

const day = (overrides: Partial<AdminSemanticIntentDay> = {}): AdminSemanticIntentDay => ({
  day: "2026-12-08",
  entry: "Detector",
  chunked: false,
  shadow: false,
  turns: 10,
  llmCalls: 8,
  failedCalls: 1,
  fallbacks: 2,
  fastPaths: 2,
  latencyP50Milliseconds: 900,
  latencyP95Milliseconds: 2100,
  inputTokens: 4000,
  outputTokens: 800,
  costUsd: 0.012,
  turnsWithoutCost: 0,
  hallucinatedFields: 0,
  ...overrides,
});

const turn = (overrides: Partial<AdminSemanticIntentTurn> = {}): AdminSemanticIntentTurn => ({
  id: "t1",
  turnStartedAt: "2026-12-08T08:00:00Z",
  conversationId: "c1",
  correlationId: "corr-1",
  queryHash: "abc",
  mode: "Primary",
  shadow: false,
  packCode: "options",
  entry: "Handover",
  outcome: "Planned",
  path: "LlmChunked",
  llmCalls: 3,
  failedCalls: 0,
  chunks: 3,
  inputTokens: 1500,
  outputTokens: 300,
  estimatedCostUsd: 0.004,
  latencyMilliseconds: 2400,
  schemaValid: true,
  hallucinatedFields: 0,
  intentsAsked: 3,
  intentsExecuted: 1,
  primaryIntent: "contract_selection",
  primaryCapability: "option_selection",
  fallbackReason: null,
  lowConfidence: false,
  ...overrides,
});

describe("SemanticIntentPanel", () => {
  beforeEach(() => {
    api.semanticIntentSummary.mockReset();
    api.semanticIntentTurns.mockReset();
    api.aiConversationLogs.mockReset();
  });

  it("shows the daily split by entry and chunking with totals", async () => {
    api.semanticIntentSummary.mockResolvedValue({
      mode: "Shadow",
      canaryPercent: 0,
      fromDay: "2026-11-25",
      toDay: "2026-12-08",
      days: [
        day(),
        day({ entry: "Handover", chunked: true, turns: 2, llmCalls: 6, turnsWithoutCost: 1 }),
      ],
    });
    render(<SemanticIntentPanel />);

    expect(await screen.findAllByTestId("semantic-intent-day")).toHaveLength(2);
    expect(screen.getByText("تحویل از تفسیر عمومی", { selector: "td" })).toBeTruthy();
    expect(screen.getByText("چندتکه", { selector: "td" })).toBeTruthy();
    expect(screen.getByText(/نوبت بی‌قیمت/)).toBeTruthy();
    expect(screen.getByText(/Shadow/)).toBeTruthy();

    fireEvent.change(screen.getByLabelText("ورودی"), { target: { value: "Handover" } });
    await waitFor(() =>
      expect(api.semanticIntentSummary).toHaveBeenLastCalledWith(
        expect.objectContaining({ entry: "Handover" }),
        expect.anything(),
      ),
    );
  });

  it("lists turns with their path and filters by fallback", async () => {
    api.semanticIntentSummary.mockResolvedValue({
      mode: "Off",
      canaryPercent: 0,
      fromDay: "",
      toDay: "",
      days: [],
    });
    api.semanticIntentTurns.mockResolvedValue({
      items: [turn()],
      page: 1,
      pageSize: 50,
      totalCount: 1,
    });
    render(<SemanticIntentPanel />);

    fireEvent.mouseDown(screen.getByRole("tab", { name: "نوبت‌ها" }));
    fireEvent.click(screen.getByRole("tab", { name: "نوبت‌ها" }));
    expect(await screen.findByTestId("semantic-intent-turn")).toBeTruthy();
    expect(screen.getByText("مدل (چندتکه)", { selector: "span" })).toBeTruthy();
    expect(screen.getByText("1/3 run")).toBeTruthy();

    fireEvent.change(screen.getByLabelText("بازگشت به قطعی"), { target: { value: "yes" } });
    await waitFor(() =>
      expect(api.semanticIntentTurns).toHaveBeenLastCalledWith(
        expect.objectContaining({ fallback: true, page: 1 }),
        expect.anything(),
      ),
    );
  });

  it("adds up the tiles", () => {
    const totals = semanticIntentTotals([day(), day({ chunked: true, turns: 5, costUsd: 0.5 })]);
    expect(totals.turns).toBe(15);
    expect(totals.chunkedTurns).toBe(5);
    expect(totals.costUsd).toBeCloseTo(0.512);
  });

  it("the conversation log sends the layer filter", async () => {
    api.aiConversationLogs.mockResolvedValue({
      items: [],
      page: 1,
      pageSize: 20,
      totalCount: 0,
      totalPages: 0,
    });
    render(<AiConversationLogsPanel />);
    await waitFor(() => expect(api.aiConversationLogs).toHaveBeenCalled());

    fireEvent.change(screen.getByLabelText("درک پرسش اختیار"), { target: { value: "llm" } });
    fireEvent.submit(screen.getByRole("form", { name: "فیلتر پرسش‌ها" }));
    await waitFor(() =>
      expect(api.aiConversationLogs).toHaveBeenLastCalledWith(
        expect.objectContaining({ semanticIntent: "llm" }),
        expect.anything(),
      ),
    );
  });
});
