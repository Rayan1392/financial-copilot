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

const AMOUNT_UNITS: ReadonlyArray<{ size: number; unit: string }> = [
  { size: 1e9, unit: "میلیارد تومان" },
  { size: 1e6, unit: "میلیون تومان" },
  { size: 1e3, unit: "هزار تومان" },
];

/**
 * Change portfolio-accuracy (BUG-107): rial → toman in the largest unit of «میلیارد», «میلیون», «هزار» that is at
 * least one; below 10 with two decimals, below 100 with one, else whole. A non-zero amount is never «۰». The same
 * rules as `FundAmountFormat` on the server; both are tested against `tests/fixtures/fund-amount-format.json`.
 */
export function formatFundAmount(rial: number | null | undefined): { value: string; unit: string } {
  if (rial === null || rial === undefined || !Number.isFinite(rial))
    return { value: "—", unit: "" };
  if (rial === 0) return { value: "۰", unit: "تومان" };
  const toman = rial / 10;
  const magnitude = Math.abs(toman);
  const sign = toman < 0 ? "−" : "";
  const number = (value: number) =>
    formatNumber(value, { maximumFractionDigits: value < 10 ? 2 : value < 100 ? 1 : 0 });
  for (const { size, unit } of AMOUNT_UNITS)
    if (magnitude >= size) return { value: sign + number(magnitude / size), unit };
  return magnitude < 1
    ? { value: "کمتر از ۱", unit: "تومان" }
    : { value: sign + number(magnitude), unit: "تومان" };
}

/** Rial → «۳٫۵۵ میلیارد تومان». */
export function fundAmountText(rial: number | null | undefined): string {
  const { value, unit } = formatFundAmount(rial);
  return unit ? `${value} ${unit}` : value;
}

/** A fraction of total assets (0.149) → «۱۴٫۹٪»; a positive weight below 0.1% → «کمتر از ۰٫۱٪». */
export function fundWeightText(fraction: number | null | undefined): string {
  if (fraction === null || fraction === undefined || !Number.isFinite(fraction)) return "—";
  if (fraction > 0 && fraction < 0.001) return "کمتر از ۰٫۱٪";
  return weightPercent(fraction);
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
