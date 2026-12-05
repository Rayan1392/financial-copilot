import type {
  FundRebuildResult,
  FundReprocessResult,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { toPersianNumerals } from "@/lib/format/persian";

// Change portfolio-accuracy (BUG-107): labels and the CSV of «بازپردازش گزارش‌های ذخیره‌شده».

export const REPROCESS_FIELD_LABELS: Record<string, string> = {
  kind: "نوع دارایی",
  instrument: "نماد",
  capitalIncrease: "افزایش سرمایه",
  reconciliation: "اختلاف تطبیق",
};

export const REPROCESS_REASON_LABELS: Record<string, string> = {
  "workbook-missing": "فایل اصلی گزارش ذخیره نشده",
  "workbook-unreadable": "فایل اصلی گزارش خوانده نشد",
  "source-differs": "ردیف فایل با ردیف ذخیره‌شده یکی نیست",
  "mapping-conflict": "نگاشت ذخیره‌شده با قاعدهٔ نماد تعارض دارد",
  "instrument-differs": "نماد ذخیره‌شده با نتیجهٔ امروز فرق دارد",
  "blocked-today": "فایل با خوانندهٔ فعلی هم خطای مانع ثبت دارد",
  "period-or-fund-differs": "ماه یا صندوق فایل با گزارش ذخیره‌شده یکی نیست",
};

const KIND_LABELS: Record<string, string> = {
  OrdinaryEquity: "سهم",
  PreemptiveRight: "حق تقدم",
  InvestmentFundUnit: "واحد صندوق",
  Unresolved: "نامشخص",
  Option: "اختیار معامله",
  FixedIncomeSecurity: "اوراق با درآمد ثابت",
  CommodityCertificate: "گواهی کالایی",
};

/** A before/after value for display: kinds in Persian, numbers in Persian digits, an empty value as «—». */
export function reprocessValue(field: string, value: string | null): string {
  if (value === null || value === "") return "—";
  if (field === "kind") return KIND_LABELS[value] ?? value;
  if (field === "instrument") return value;
  return toPersianNumerals(value);
}

/** One CSV field: quoted when it holds a comma, quote or line break; a leading «=+-@» is neutralised for spreadsheets. */
export function csvField(value: string | number | null): string {
  let text = value === null ? "" : String(value);
  if (/^[=+\-@]/.test(text)) text = `'${text}`;
  return /[",\r\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
}

/**
 * The run as CSV, UTF-8 with a BOM so Excel shows Persian.
 * Changes first (one row per changed field), then the rows that need review. Raw values, no Persian digits.
 */
export function reprocessCsv(result: FundReprocessResult): string {
  const header = ["صندوق", "ماه", "شیت", "ردیف", "نام", "فیلد", "قبل", "بعد", "نیاز به بررسی"];
  const rows: (string | number | null)[][] = [
    ...result.changes.map((change) => [
      change.fundName,
      change.month,
      change.sheet,
      change.row,
      change.name,
      REPROCESS_FIELD_LABELS[change.field] ?? change.field,
      change.before,
      change.after,
      "",
    ]),
    ...result.needsReview.map((item) => [
      item.fundName,
      item.month,
      item.sheet,
      item.row,
      item.name,
      "",
      "",
      "",
      REPROCESS_REASON_LABELS[item.reason] ?? item.reason,
    ]),
  ];
  return "﻿" + [header, ...rows].map((row) => row.map(csvField).join(",")).join("\r\n") + "\r\n";
}

/** BUG-110: «بازخوانی کامل» as CSV (UTF-8 with a BOM): one row per report, then the reports that need review. */
export function rebuildCsv(result: FundRebuildResult): string {
  const header = [
    "صندوق",
    "ماه",
    "ردیف قبل",
    "ردیف بعد",
    "ارزش قبل (ریال)",
    "ارزش بعد (ریال)",
    "سپرده قبل",
    "سپرده بعد",
    "شیت‌های اضافه‌شده",
    "خطاهای جدید",
    "نیاز به بررسی",
  ];
  const rows: (string | number | null)[][] = [
    ...result.items.map((item) => [
      item.fundName,
      item.month,
      item.linesBefore,
      item.linesAfter,
      item.valueBefore,
      item.valueAfter,
      item.depositsBefore,
      item.depositsAfter,
      item.sheetsAdded.join(" / "),
      item.newIssueCodes.join(" / "),
      "",
    ]),
    ...result.needsReview.map((item) => [
      item.fundName,
      item.month,
      null,
      null,
      null,
      null,
      null,
      null,
      "",
      "",
      REPROCESS_REASON_LABELS[item.reason] ?? item.reason,
    ]),
  ];
  return (
    "\uFEFF" + [header, ...rows].map((row) => row.map(csvField).join(",")).join("\r\n") + "\r\n"
  );
}
