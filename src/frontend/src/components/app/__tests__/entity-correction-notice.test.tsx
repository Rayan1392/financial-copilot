import { describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { ReactElement } from "react";
import { MessageList } from "../message-list";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import type { AssistantChatBlock, ChatMessage } from "@/lib/chat.functions";

// Feature 178: a mistyped symbol that was corrected is named with the answer, and "did you mean" candidates are
// the existing suggested-action buttons.

function renderMessageList(ui: ReactElement) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>);
}

function block(overrides: Partial<AssistantChatBlock>): AssistantChatBlock {
  return {
    message: "روند فروش ماهانه نماد ثبهساز",
    intent: "MonthlyActivityTrend",
    replyLanguage: "fa",
    creditsUsed: 1,
    suggestedQuestions: [],
    suggestedActions: [],
    filters: [],
    citations: [],
    ...overrides,
  } as AssistantChatBlock;
}

function messagesOf(content: AssistantChatBlock): ChatMessage[] {
  return [{ id: "a1", role: "assistant", content, created_at: "2026-12-02T00:00:00Z" }];
}

describe("Feature 178 answer block", () => {
  it("says what a mistyped symbol was read as, before the answer", () => {
    renderMessageList(
      <MessageList
        messages={messagesOf(
          block({
            entityCorrection: {
              typed: "ثبهسار",
              symbol: "ثبهساز",
              companyName: "بهساز کاشانه تهران",
            },
          }),
        )}
        loading={false}
        streaming={false}
        onSuggested={vi.fn()}
      />,
    );

    expect(screen.getByTestId("entity-correction-notice")).toHaveTextContent(
      "«ثبهسار» را «ثبهساز» در نظر گرفتم.",
    );
  });

  it("shows no notice when nothing was corrected", () => {
    renderMessageList(
      <MessageList
        messages={messagesOf(block({}))}
        loading={false}
        streaming={false}
        onSuggested={vi.fn()}
      />,
    );

    expect(screen.queryByTestId("entity-correction-notice")).toBeNull();
  });

  it("sends the corrected question when a did-you-mean button is chosen", () => {
    const onSuggested = vi.fn();
    renderMessageList(
      <MessageList
        messages={messagesOf(
          block({
            message: "نماد «فولادد» را پیدا نکردم. منظورتان یکی از این نمادهاست؟",
            outcome: "DisambiguationNeeded",
            suggestedActions: [
              {
                id: "entity:1",
                kind: "ChooseEntity",
                label: "فولاد — فولاد مبارکه اصفهان",
                message: "روند فروش فولاد رو میخوام",
                capabilityCode: "monthly_activity_trend",
                relevanceReason: "entity_ambiguity",
                registryVersion: 1,
              },
            ],
          }),
        )}
        loading={false}
        streaming={false}
        onSuggested={onSuggested}
      />,
    );

    fireEvent.click(screen.getByRole("button", { name: "فولاد — فولاد مبارکه اصفهان" }));

    expect(onSuggested).toHaveBeenCalledWith("روند فروش فولاد رو میخوام", "entity:1");
  });

  it("carries the correction from the API answer into the block", () => {
    const mapped = mapAssistantBlock(
      {
        intent: "MonthlyActivityTrend",
        clarificationRequired: false,
        textAnswer: "پاسخ",
        entityCorrection: { typed: "ثبهسار", symbol: "ثبهساز", companyName: "بهساز کاشانه تهران" },
      },
      "پاسخ",
    );

    expect(mapped.entityCorrection).toEqual({
      typed: "ثبهسار",
      symbol: "ثبهساز",
      companyName: "بهساز کاشانه تهران",
    });
  });
});
