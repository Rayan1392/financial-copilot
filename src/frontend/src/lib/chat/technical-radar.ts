/*
 * Feature 199 phase 1 H: «رادار تکنیکال بازار», today's counts per signal family. The server owns the counts, the
 * anomaly notes and the question that opens each list; this module only validates the payload.
 */

export interface TechnicalRadarFamily {
  code: string;
  titleFa: string;
  questionFa: string;
  count: number;
  averageCount: number | null;
  anomalyFa: string | null;
}

export interface TechnicalRadarCard {
  asOf: string;
  eligible: number;
  families: TechnicalRadarFamily[];
  disclaimer: string;
}

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isString = (value: unknown): value is string => typeof value === "string";

function parseFamily(value: unknown): TechnicalRadarFamily | null {
  if (
    !isRecord(value) ||
    !isString(value.code) ||
    !isString(value.titleFa) ||
    !isString(value.questionFa) ||
    typeof value.count !== "number"
  ) {
    return null;
  }
  return {
    code: value.code,
    titleFa: value.titleFa,
    questionFa: value.questionFa,
    count: value.count,
    averageCount: typeof value.averageCount === "number" ? value.averageCount : null,
    anomalyFa: isString(value.anomalyFa) ? value.anomalyFa : null,
  };
}

export function parseTechnicalRadarCard(value: unknown): TechnicalRadarCard | null {
  if (
    !isRecord(value) ||
    !isString(value.asOf) ||
    !isString(value.disclaimer) ||
    !Array.isArray(value.families)
  ) {
    return null;
  }
  const families = value.families.map(parseFamily);
  if (families.length === 0 || families.some((family) => family === null)) return null;
  return {
    asOf: value.asOf,
    eligible: typeof value.eligible === "number" ? value.eligible : 0,
    families: families as TechnicalRadarFamily[],
    disclaimer: value.disclaimer,
  };
}
