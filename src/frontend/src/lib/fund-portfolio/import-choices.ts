import type {
  FundImportUnresolvedLine,
  FundInstrumentRef,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";

// Feature 179 — the admin's choice for each name of a monthly disclosure that has no symbol yet.

export type LineChoice =
  | { mode: "symbol"; instrument: FundInstrumentRef | null }
  | { mode: "link"; linkedName: string };

/** «بیمه زندگی کاریزما50%تادیه» → «بیمه زندگی کاریزما»: a guess at the main line of a partly paid one (OQ-310). */
export function guessMainName(name: string): string {
  return name.replace(/\s*\(?\s*[0-9۰-۹]+\s*[%٪]\s*تادیه\s*\)?\s*$/u, "").trim();
}

function isPartlyPaid(name: string): boolean {
  return /تادیه/u.test(name);
}

/** Partly paid lines start as a link to their main name; every other line starts with the symbol picker. */
export function initialChoices(unresolved: FundImportUnresolvedLine[]): Record<string, LineChoice> {
  return Object.fromEntries(
    unresolved.map((line): [string, LineChoice] => [
      line.normalizedName,
      isPartlyPaid(line.rawName)
        ? { mode: "link", linkedName: guessMainName(line.rawName) }
        : { mode: "symbol", instrument: null },
    ]),
  );
}
