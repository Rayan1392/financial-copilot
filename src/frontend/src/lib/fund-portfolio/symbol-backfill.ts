import type {
  FundInstrumentRef,
  FundSymbolBackfillReport,
  FundSymbolChoice,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";

// Change 179 «unresolved-backfill»: labels and the CSV of the report of «تطبیق اقلام بی‌نماد».

export const BACKFILL_RULE_LABELS: Record<string, string> = {
  "saved-mapping": "نگاشت ذخیره‌شده",
  "linked-name": "پیوند به نام اصلی",
  "parenthesized-symbol": "نماد داخل پرانتز",
  "exact-name": "نام یکسان",
  "fund-unit": "واحد صندوق",
  "bond-numbers": "اعداد اوراق",
  rights: "حق تقدم",
  manual: "انتخاب دستی",
  "needs-review": "نیاز به بررسی",
};

export const BACKFILL_REASON_LABELS: Record<string, string> = {
  "no-candidate": "نامزدی پیدا نشد",
  "several-candidates": "بیش از یک نامزد",
  "fund-without-instrument": "صندوق ثبت‌شده نماد ندارد",
  "no-number": "نام اوراق عدد ندارد",
  "rights-row-missing": "نماد حق تقدم در جدول نمادها نیست",
  "retired-symbol": "نماد قدیمی حذف‌شده",
  "mapping-points-to-share": "نگاشت ذخیره‌شده حق تقدم را به خود سهم وصل کرده",
  "preferred-unit": "واحد ممتاز صندوق؛ واحد معاملاتی نیست",
};

/** The rule counts in a fixed order, «نیاز به بررسی» last. */
export function ruleCountRows(
  report: FundSymbolBackfillReport,
): { rule: string; label: string; count: number }[] {
  const order = Object.keys(BACKFILL_RULE_LABELS);
  return Object.entries(report.ruleCounts)
    .sort(([a], [b]) => rank(order, a) - rank(order, b))
    .map(([rule, count]) => ({ rule, label: BACKFILL_RULE_LABELS[rule] ?? rule, count }));
}

function rank(order: string[], rule: string): number {
  const index = order.indexOf(rule);
  return index < 0 ? order.length : index;
}

/** One CSV field: quoted when it holds a comma, quote or line break; a leading «=+-@» is neutralised for spreadsheets. */
export function csvField(value: string | number): string {
  let text = String(value);
  if (/^[=+\-@]/.test(text)) text = `'${text}`;
  return /[",\r\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
}

/**
 * The report as CSV: UTF-8 with a BOM so Excel shows Persian; columns نام، قاعده، نماد، تعداد ردیف، نامزدها، دلیل،
 * جزئیات نامزدها (symbol · name · ISIN of each candidate, separated by « | »).
 * Matched names first, then the names that need review.
 */
export function backfillCsv(report: FundSymbolBackfillReport): string {
  const header = ["نام", "قاعده", "نماد", "تعداد ردیف", "نامزدها", "دلیل", "جزئیات نامزدها"];
  const rows: (string | number)[][] = [
    ...report.matched.map((item) => [
      item.name,
      BACKFILL_RULE_LABELS[item.rule] ?? item.rule,
      item.symbol,
      item.lines,
      "",
      "",
      "",
    ]),
    ...report.needsReview.map((item) => [
      item.name,
      BACKFILL_RULE_LABELS["needs-review"],
      "",
      item.lines,
      item.candidates.join("، "),
      BACKFILL_REASON_LABELS[item.reason] ?? item.reason,
      (item.candidateDetails ?? []).join(" | "),
    ]),
  ];
  return "﻿" + [header, ...rows].map((row) => row.map(csvField).join(",")).join("\r\n") + "\r\n";
}

// ---- Change manual-choices ----

/** The admin's pick for one «نیاز به بررسی» name. */
export type ManualChoice = { kind: "instrument"; instrument: FundInstrumentRef } | { kind: "none" };

/** At most this many choices go in one request (the API refuses more). */
export const MAX_CHOICES = 1000;

export const CHOICE_REJECTION_LABELS: Record<string, string> = {
  "invalid-choice": "انتخاب نامعتبر",
  "duplicate-name": "نام تکراری",
  "unknown-instrument": "نماد در کاتالوگ نیست",
  "already-mapped": "قبلاً نماد یا «نماد بورسی ندارد» گرفته",
  "rights-to-share": "برای حق تقدم باید نماد حق تقدم (…ح) انتخاب شود",
};

/** The request body for the picks, in name order; at most {@link MAX_CHOICES}. */
export function choicesPayload(choices: ReadonlyMap<string, ManualChoice>): FundSymbolChoice[] {
  return [...choices.entries()]
    .sort(([a], [b]) => a.localeCompare(b, "fa"))
    .slice(0, MAX_CHOICES)
    .map(([name, choice]) =>
      choice.kind === "none"
        ? { name, tradingInstrumentId: null, noListedSymbol: true }
        : {
            name,
            tradingInstrumentId: choice.instrument.tradingInstrumentId,
            noListedSymbol: false,
          },
    );
}

/** The picks with «نماد بورسی ندارد» set on every name in {@link names} (a symbol already picked is replaced). */
export function markNoListedSymbol(
  choices: ReadonlyMap<string, ManualChoice>,
  names: Iterable<string>,
): Map<string, ManualChoice> {
  const next = new Map(choices);
  for (const name of names) next.set(name, { kind: "none" });
  return next;
}
