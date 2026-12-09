import { useServerFn } from "@tanstack/react-start";
import { useMemo, type ReactNode } from "react";
import {
  OptionAnswerRefreshScopeContext,
  OptionSelectionRecalculateContext,
  type OptionAnswerRefreshScope,
  type OptionSelectionRecalculate,
} from "@/components/app/option-answer-refresh-context";
import { recalculateOptionSelection, refreshOptionAnswer } from "@/lib/chat.functions";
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
  // Feature 196: a selection card exists only when the switch was on; the API refuses (503) once it is off again.
  const recalculateSelection = useServerFn(recalculateOptionSelection);
  const recalculate = useMemo<OptionSelectionRecalculate>(
    () => (messageId, input) => recalculateSelection({ data: { threadId, messageId, ...input } }),
    [recalculateSelection, threadId],
  );
  return (
    <OptionAnswerRefreshScopeContext.Provider value={scope}>
      <OptionSelectionRecalculateContext.Provider value={recalculate}>
        {children}
      </OptionSelectionRecalculateContext.Provider>
    </OptionAnswerRefreshScopeContext.Provider>
  );
}
