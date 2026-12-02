import { useServerFn } from "@tanstack/react-start";
import { useMemo, type ReactNode } from "react";
import {
  OptionAnswerRefreshScopeContext,
  type OptionAnswerRefreshScope,
} from "@/components/app/option-answer-refresh-context";
import { refreshOptionAnswer } from "@/lib/chat.functions";
import { useChatCapabilityAvailability } from "@/lib/chat/use-capability-availability";

/**
 * Change 168 «option-answer-refresh»: gives the option cards of one conversation their refresh. The API decides
 * whether it is offered and how long a card waits between two refreshes; while that is unknown, off, or the API is
 * older, the cards get nothing and show no button.
 */
export function OptionAnswerRefreshScopeProvider({
  threadId,
  children,
}: {
  threadId: string;
  children: ReactNode;
}) {
  const {
    optionAnswerRefresh,
    optionAnswerRefreshGapSeconds,
    optionComparison,
    optionContractAnalysis,
    optionVolatility,
    optionScreen,
    optionScenario,
  } = useChatCapabilityAvailability();
  const refreshAnswer = useServerFn(refreshOptionAnswer);
  const scope = useMemo<OptionAnswerRefreshScope | null>(
    () =>
      optionAnswerRefresh
        ? {
            refresh: (messageId) => refreshAnswer({ data: { threadId, messageId } }),
            gapSeconds: optionAnswerRefreshGapSeconds,
            capabilities: {
              optionComparison,
              optionContractAnalysis,
              optionVolatility,
              optionScreen,
              optionScenario,
            },
          }
        : null,
    [
      optionAnswerRefresh,
      optionAnswerRefreshGapSeconds,
      optionComparison,
      optionContractAnalysis,
      optionVolatility,
      optionScreen,
      optionScenario,
      refreshAnswer,
      threadId,
    ],
  );
  return (
    <OptionAnswerRefreshScopeContext.Provider value={scope}>
      {children}
    </OptionAnswerRefreshScopeContext.Provider>
  );
}
