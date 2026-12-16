import { useQuery } from "@tanstack/react-query";
import { getChatCapabilityAvailability } from "@/lib/chat.functions";

export const CHAT_CAPABILITY_AVAILABILITY_QUERY_KEY = ["chat-capability-availability"] as const;

/**
 * Feature 159 change «standalone-valuation-gauge-cards»: whether the optional chat shortcuts are offered. The API is
 * the only owner of the decision (flag, source mapping, V2 routing). While the answer is loading, or when the request
 * fails, every optional shortcut stays hidden, so a rollback or an outage never shows a shortcut that would not work.
 */
export function useChatCapabilityAvailability(): {
  valuationGaugeCards: boolean;
  optionComparison: boolean;
  /** The new-chat option card; typed option questions and the symbol menu follow `optionComparison` only. */
  optionComparisonStarterCard: boolean;
  /** Features 170 and 172: the option analytics cards a refresh may be offered on. */
  optionContractAnalysis: boolean;
  optionVolatility: boolean;
  optionScreen: boolean;
  optionScenario: boolean;
  productionSalesTrend: boolean;
  optionPractice: boolean;
  /** Change 168 «option-answer-refresh»: option cards offer «به‌روزرسانی», and the seconds between two refreshes. */
  optionAnswerRefresh: boolean;
  optionAnswerRefreshGapSeconds: number;
  /** Feature 179: the fund card's month chips load other months. */
  fundPortfolio: boolean;
  /** Feature 182: the symbol menu offers «سهامداران عمده». */
  majorShareholders: boolean;
  /** Feature 188 part B: the symbol menu offers «پوشش ریسک X» (with listed puts). */
  optionHedge: boolean;
  /** Change «symbol-card-enrich»: the symbol menu offers «تحلیل تکنیکال X». */
  technicalOverview: boolean;
} {
  const { data } = useQuery({
    queryKey: CHAT_CAPABILITY_AVAILABILITY_QUERY_KEY,
    queryFn: () => getChatCapabilityAvailability(),
    staleTime: 5 * 60_000,
    retry: false,
    throwOnError: false,
    refetchOnWindowFocus: false,
  });
  return {
    valuationGaugeCards: data?.valuationGaugeCards === true,
    optionComparison: data?.optionComparison === true,
    optionComparisonStarterCard: data?.optionComparisonStarterCard === true,
    optionContractAnalysis: data?.optionContractAnalysis === true,
    optionVolatility: data?.optionVolatility === true,
    optionScreen: data?.optionScreen === true,
    optionScenario: data?.optionScenario === true,
    productionSalesTrend: data?.productionSalesTrend === true,
    optionPractice: data?.optionPractice === true,
    // Without a positive gap from the API there is no button: an older API has no refresh route.
    optionAnswerRefresh:
      data?.optionAnswerRefresh === true && (data.optionAnswerRefreshGapSeconds ?? 0) > 0,
    optionAnswerRefreshGapSeconds: data?.optionAnswerRefreshGapSeconds ?? 0,
    fundPortfolio: data?.fundPortfolio === true,
    majorShareholders: data?.majorShareholders === true,
    optionHedge: data?.optionHedge === true,
    technicalOverview: data?.technicalOverview === true,
  };
}
