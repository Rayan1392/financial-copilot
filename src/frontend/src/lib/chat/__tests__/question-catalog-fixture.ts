import type { CatalogQuestion, QuestionCatalog } from "../question-catalog";

/** A catalog in the shape `GET /api/ai/v1/questions/catalog` returns. Test data only. */
export const SLOT = "{slot}";

function question(
  id: string,
  display: string,
  extra: Partial<Omit<CatalogQuestion, "id" | "display">> = {},
): CatalogQuestion {
  return {
    id,
    display,
    question: display,
    slot: "none",
    example: null,
    detail: null,
    isFixedExample: false,
    isNew: false,
    ...extra,
  };
}

export const fundHolders = question("fund-holders", `کدام صندوق‌ها ${SLOT} دارند؟`, {
  slot: "symbol",
  example: "فولاد",
  isNew: true,
});
export const fundPortfolio = question("fund-portfolio", `پرتفوی ${SLOT}`, {
  slot: "fund",
  example: "اهرم",
  isNew: true,
});
export const valuationGauges = question("valuation-gauges", `گیج‌های ارزش‌گذاری ${SLOT}`, {
  slot: "symbol",
  example: "گدنا",
  detail: "P/E · P/S · قیمت تعادلی",
});
export const monthlySales = question("monthly-sales", `روند فروش ماهانه ${SLOT}`, {
  question: `روند فروش ماهانه ${SLOT} را نشان بده`,
  slot: "symbol",
  example: "کگهر",
});
export const salesMix = question("sales-mix", "ترکیب فروش محصولات کگهر", {
  question: "ترکیب فروش محصولات کگهر را بررسی کن",
  isFixedExample: true,
});
export const ranking = question("ranking", "رتبه‌بندی گزارش‌های ماهانه", {
  question: "رتبه‌بندی گزارش‌های ماهانه را نشان بده",
});
export const optionScenario = question("option-scenario", `سود و زیان ${SLOT} در سررسید`, {
  slot: "contract",
  example: "ضمخا۹۰۲۱",
});

export const FUNDS_EXPERIMENTAL_NOTE =
  "پرتفوی همه‌ی صندوق‌ها هنوز وارد ساپیو نشده و پاسخ‌ها ممکن است کامل نباشند.";

export const catalogFixture: QuestionCatalog = {
  questionCount: 7,
  topicCount: 4,
  newQuestionCount: 2,
  slotToken: SLOT,
  topics: [
    {
      id: "funds",
      title: "صندوق‌ها",
      isNew: true,
      experimentalNote: FUNDS_EXPERIMENTAL_NOTE,
      questions: [fundHolders, fundPortfolio],
    },
    {
      id: "valuation",
      title: "ارزش‌گذاری",
      isNew: false,
      experimentalNote: null,
      questions: [valuationGauges],
    },
    {
      id: "production-sales",
      title: "تولید و فروش",
      isNew: false,
      experimentalNote: null,
      questions: [monthlySales, salesMix, ranking],
    },
    {
      id: "options",
      title: "اختیار معامله",
      isNew: false,
      experimentalNote: null,
      questions: [optionScenario],
    },
  ],
};
