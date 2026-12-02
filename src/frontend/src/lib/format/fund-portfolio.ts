import { formatNumber, toPersianNumerals } from "./persian";

// Feature 179 — number and date wording of the fund portfolio admin page and chat card.

const JALALI_MONTHS = [
  "فروردین",
  "اردیبهشت",
  "خرداد",
  "تیر",
  "مرداد",
  "شهریور",
  "مهر",
  "آبان",
  "آذر",
  "دی",
  "بهمن",
  "اسفند",
];

/** Rial → «میلیارد تومان» (1 billion toman = 10^10 rial), Persian digits, no decimals above 100. */
export function billionToman(rial: number | null | undefined): string {
  if (rial === null || rial === undefined || !Number.isFinite(rial)) return "—";
  const value = rial / 1e10;
  return formatNumber(value, { maximumFractionDigits: Math.abs(value) >= 100 ? 0 : 1 });
}

/** A fraction of total assets (0.149) → «۱۴٫۹٪». */
export function weightPercent(fraction: number | null | undefined, digits = 1): string {
  if (fraction === null || fraction === undefined || !Number.isFinite(fraction)) return "—";
  return `${toPersianNumerals((fraction * 100).toFixed(digits))}٪`;
}

/** «1405/08/30» → «آبان ۱۴۰۵». Anything else is returned with Persian digits. */
export function jalaliMonthLabel(jalali: string | null | undefined): string {
  if (!jalali) return "—";
  const match = /^(\d{4})\/(\d{1,2})\/\d{1,2}$/.exec(jalali);
  if (!match) return toPersianNumerals(jalali);
  const month = JALALI_MONTHS[Number(match[2]) - 1];
  return month ? `${month} ${toPersianNumerals(match[1])}` : toPersianNumerals(jalali);
}

export function persianCount(value: number): string {
  return formatNumber(value, { maximumFractionDigits: 0 });
}

/** File size in «کیلوبایت» / «مگابایت». */
export function fileSize(bytes: number): string {
  return bytes >= 1024 * 1024
    ? `${toPersianNumerals((bytes / 1024 / 1024).toFixed(1))} مگابایت`
    : `${persianCount(Math.round(bytes / 1024))} کیلوبایت`;
}
