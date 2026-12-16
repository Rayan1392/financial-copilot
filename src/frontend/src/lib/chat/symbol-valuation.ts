import type { SymbolSnapshotRatio, SymbolSnapshotResult } from "@/lib/chat.functions";
import { EQUILIBRIUM_POSITION_TEXT } from "@/lib/chat/valuation-gauges";
import { formatNumber, toPersianDigits } from "@/lib/format/persian";

/**
 * Change «card-v2» (owner 2026-12-16): the valuation lines of the symbol card and the comparison card, worded as the
 * backend text («P/E: ۵٫۹ (۱۸٪ زیر میانگین)», «۳٬۲۰۰ تا ۳٬۹۰۰ ریال (میانه ۳٬۵۵۰)»).
 */
const toNumber = (value?: string | null) => {
  const number = value ? Number(value) : Number.NaN;
  return Number.isFinite(number) ? number : null;
};

/** The section when it is there, else null (older answers, gauges off, a failed read). */
export function availableValuation(data: SymbolSnapshotResult) {
  return data.valuation?.status === "Available" ? data.valuation : null;
}

/** A ratio with at most two decimals, or null when the value is not a number. */
export function ratioText(ratio?: SymbolSnapshotRatio | null): string | null {
  const value = toNumber(ratio?.current);
  return value === null ? null : formatNumber(value, { maximumFractionDigits: 2 });
}

/** «۱۸٪ زیر میانگین» / «۵٫۳٪ بالای میانگین», and whether it is below; null at zero or without a distance. */
export function distanceToAverage(
  ratio?: SymbolSnapshotRatio | null,
): { text: string; below: boolean } | null {
  const distance = toNumber(ratio?.distanceToAveragePercent);
  if (distance === null || distance === 0) return null;
  const magnitude = toPersianDigits(Math.abs(distance).toFixed(1).replace(/\.0$/, "")).replace(".", "٫");
  return { text: `${magnitude}٪ ${distance < 0 ? "زیر میانگین" : "بالای میانگین"}`, below: distance < 0 };
}

export interface EquilibriumLine {
  range: string;
  midpoint: string;
  position: string | null;
}

/** The equilibrium range in whole rials and where the price sits; null when the range is missing. */
export function equilibriumLine(data: SymbolSnapshotResult): EquilibriumLine | null {
  const range = availableValuation(data)?.equilibrium;
  const lower = toNumber(range?.lower);
  const upper = toNumber(range?.upper);
  const midpoint = toNumber(range?.midpoint);
  if (!range || lower === null || upper === null || midpoint === null) return null;
  const position =
    range.position && range.position in EQUILIBRIUM_POSITION_TEXT
      ? (range.position as keyof typeof EQUILIBRIUM_POSITION_TEXT)
      : null;
  return {
    range: `${formatNumber(Math.round(lower))} تا ${formatNumber(Math.round(upper))}`,
    midpoint: formatNumber(Math.round(midpoint)),
    position: position ? EQUILIBRIUM_POSITION_TEXT[position] : null,
  };
}
