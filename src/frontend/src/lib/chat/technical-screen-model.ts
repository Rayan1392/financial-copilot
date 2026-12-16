import type { ScreenerTableModel, Tone } from "@/lib/chat/screener-table-model";
import { LABEL_FA, shamsiDate, type TechnicalLabel } from "@/lib/chat/technical-overview";
import type { TechnicalScreenCard } from "@/lib/chat/technical-screen";

/*
 * Feature 210: the F199 technical screen in the same table shell as the other filter answers. One value column (the
 * technical summary), the explain-why lines under each symbol, the conditions as chips and the left-out count as a note.
 */

const SUMMARY_KEY = "technical-summary";

const TONE: Record<TechnicalLabel, Tone> = {
  StrongPositive: "up",
  Positive: "up",
  Neutral: "neutral",
  Negative: "down",
  StrongNegative: "down",
};

export function buildTechnicalScreenModel(card: TechnicalScreenCard): ScreenerTableModel {
  const combined = card.fundamentalConditions.length > 0;
  const chips = [
    ...card.fundamentalConditions.map((label) => ({
      label: combined ? `بنیادی: ${label}` : label,
      tone: "filter" as const,
    })),
    ...card.conditions.map((label) => ({
      label: combined ? `تکنیکال: ${label}` : label,
      tone: "filter" as const,
    })),
  ];
  const notes =
    card.ineligible > 0
      ? [
          `${card.ineligible.toLocaleString("fa-IR")} نماد کم‌معامله یا متوقف هم شرط‌ها را داشتند و کنار گذاشته شدند.`,
        ]
      : [];
  return {
    title: card.titleFa,
    subtitle: `پس از معاملات ${shamsiDate(card.asOf)}`,
    chips,
    columns: [{ key: SUMMARY_KEY, label: "خلاصهٔ تکنیکال", shortLabel: "خلاصه" }],
    rows: card.rows.map((row, index) => ({
      key: `${row.symbol}-${index}`,
      symbol: row.symbol,
      company: row.name && row.name !== row.symbol ? row.name : undefined,
      values: {
        [SUMMARY_KEY]: row.summaryLabel
          ? { text: LABEL_FA[row.summaryLabel], tone: TONE[row.summaryLabel] }
          : undefined,
      },
      extra: row.explanations.length > 0 ? row.explanations.join(" · ") : undefined,
    })),
    notes,
    isSalesGrowth: false,
    total: card.total,
    wrapExtra: true,
  };
}
