import type { SymbolScope } from "@/lib/chat/symbol-answer-scope";

/**
 * Symbol-analysis prompt templates (Feature 153 decision D-Q1). This module is their only owner; every frontend
 * surface that offers symbol prompts (watchlist, market movers, later surfaces) reuses it. They follow the
 * phrasing of prompts the assistant already answers well.
 */
export interface SymbolPrompt {
  id:
    | "monthly-sales"
    | "production-sales"
    | "quarterly-report"
    | "balance-sheet"
    | "industry-comparison"
    | "valuation-gauges"
    | "technical-overview"
    | "option-calls"
    | "option-puts"
    | "option-hedge"
    | "major-shareholders"
    | "fund-portfolio";
  text: string;
}

export interface SymbolPromptOptions {
  /**
   * Feature 159 change «standalone-valuation-gauge-cards» (OQ-132): offered only when the API says the gauge cards
   * are available to this user. The shortcut sends the same phrase a user can type.
   */
  valuationGauges?: boolean;
  /**
   * Feature 168: offered only when option answers are available and the symbol has listed options. The shortcut
   * sends the same phrase a user can type.
   */
  optionCalls?: boolean;
  /**
   * Feature 188 part A: the Feature 168 put view, offered only when option answers are available and the symbol has
   * at least one unexpired listed put (AC-A04).
   */
  optionPuts?: boolean;
  /**
   * Feature 188 part B: «پوشش ریسک X», offered only when the hedge answer is available and the symbol has at least one
   * unexpired listed put. The shortcut sends the same phrase a user can type; the holding is asked once, free.
   */
  optionHedge?: boolean;
  /** Change «symbol-card-enrich»: «تحلیل تکنیکال X», offered only when the API says the technical overview is on. */
  technicalOverview?: boolean;
  /** Change 077: offered only when the API says production and sales quantity answers are available. */
  productionSales?: boolean;
  /** Feature 182: offered only when the API says major shareholders answers are available. */
  majorShareholders?: boolean;
  /**
   * BUG-145: what makes sense for this symbol. A fund gets «پرتفوی X», its option items and shareholders when traded;
   * a share gets today's items, the industry comparison only when it has one. Undefined (loading or failed): today's items.
   */
  scope?: SymbolScope;
  /** Feature 179: «پرتفوی X» is offered for a fund only when the API says fund portfolio answers are available. */
  fundPortfolio?: boolean;
}

export function symbolAnalysisPrompts(
  symbol: string,
  options: SymbolPromptOptions = {},
): SymbolPrompt[] {
  const ticker = symbol.trim();
  if (options.scope?.kind === "fund") return fundPrompts(ticker, options, options.scope.isEtf);
  const industryComparison = options.scope?.kind !== "share" || options.scope.industryComparable;
  return [
    { id: "monthly-sales", text: `روند فروش ماهانه ${ticker} را نشان بده` },
    ...(options.productionSales
      ? [{ id: "production-sales" as const, text: `روند تولید و فروش ${ticker}` }]
      : []),
    { id: "quarterly-report", text: `گزارش فصلی ${ticker}` },
    { id: "balance-sheet", text: `ترازنامه ${ticker}` },
    ...(industryComparison
      ? [{ id: "industry-comparison" as const, text: `${ticker} را با صنعت خودش مقایسه کن` }]
      : []),
    ...(options.valuationGauges
      ? [{ id: "valuation-gauges" as const, text: `گیج‌های ارزش‌گذاری ${ticker}` }]
      : []),
    ...(options.technicalOverview
      ? [{ id: "technical-overview" as const, text: `تحلیل تکنیکال ${ticker}` }]
      : []),
    ...(options.optionCalls
      ? [{ id: "option-calls" as const, text: `اختیار خرید ${ticker}` }]
      : []),
    ...(options.optionPuts ? [{ id: "option-puts" as const, text: `اختیار فروش ${ticker}` }] : []),
    ...(options.optionHedge ? [{ id: "option-hedge" as const, text: `پوشش ریسک ${ticker}` }] : []),
    ...(options.majorShareholders
      ? [{ id: "major-shareholders" as const, text: `سهامداران عمده ${ticker}` }]
      : []),
  ];
}

/** BUG-145: a fund's menu; company-only questions (sales, statements, gauges, industry) do not apply to a fund. */
function fundPrompts(ticker: string, options: SymbolPromptOptions, isEtf: boolean): SymbolPrompt[] {
  return [
    ...(options.fundPortfolio ? [{ id: "fund-portfolio" as const, text: `پرتفوی ${ticker}` }] : []),
    ...(options.optionCalls
      ? [{ id: "option-calls" as const, text: `اختیار خرید ${ticker}` }]
      : []),
    ...(options.optionPuts ? [{ id: "option-puts" as const, text: `اختیار فروش ${ticker}` }] : []),
    ...(options.optionHedge ? [{ id: "option-hedge" as const, text: `پوشش ریسک ${ticker}` }] : []),
    ...(options.majorShareholders && isEtf
      ? [{ id: "major-shareholders" as const, text: `سهامداران عمده ${ticker}` }]
      : []),
  ];
}

/** Composer prefill for «پرسش دیگری درباره …», ending with a space so the user can type straight on. */
export function symbolQuestionPrefill(symbol: string): string {
  return `${symbol.trim()} `;
}
