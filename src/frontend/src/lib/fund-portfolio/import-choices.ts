import type {
  FundImportMappingChoice,
  FundImportUnresolvedLine,
  FundInstrumentRef,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";

// Feature 179 — the admin's choice for each name of a monthly disclosure that has no symbol yet.

export type LineChoice =
  | { mode: "symbol"; instrument: FundInstrumentRef | null }
  | { mode: "link"; linkedName: string }
  // BUG-095: «نماد بورسی ندارد» (gold bars, deposit certificates); saved so later imports do not ask again.
  | { mode: "none" };

/** «بیمه زندگی کاریزما50%تادیه» → «بیمه زندگی کاریزما»: a guess at the main line of a partly paid one (OQ-310). */
export function guessMainName(name: string): string {
  return name.replace(/\s*\(?\s*[0-9۰-۹]+\s*[%٪]\s*تادیه\s*\)?\s*$/u, "").trim();
}

function isPartlyPaid(name: string): boolean {
  return /تادیه/u.test(name);
}

/**
 * Partly paid lines start as a link to their main name; lines the server marks (commodity certificates, BUG-095)
 * start as «نماد بورسی ندارد»; every other line starts with the symbol picker.
 */
export function initialChoices(unresolved: FundImportUnresolvedLine[]): Record<string, LineChoice> {
  return Object.fromEntries(
    unresolved.map((line): [string, LineChoice] => [
      line.normalizedName,
      isPartlyPaid(line.rawName)
        ? { mode: "link", linkedName: guessMainName(line.rawName) }
        : line.noListedSymbolByDefault
          ? { mode: "none" }
          : { mode: "symbol", instrument: null },
    ]),
  );
}

/** A choice the admin has actually made: a picked symbol, a non-empty main name, or «نماد بورسی ندارد». */
export function hasValue(choice: LineChoice | undefined): choice is LineChoice {
  if (!choice) return false;
  if (choice.mode === "none") return true;
  return choice.mode === "symbol" ? choice.instrument !== null : choice.linkedName.trim() !== "";
}

/**
 * BUG-093: the starting choices of a (new) preview, with the earlier choices carried over by normalized name. Only
 * names that are still unresolved take a choice; a name the server now matches by itself drops it.
 */
export function restoreChoices(
  unresolved: FundImportUnresolvedLine[],
  earlier: Record<string, LineChoice>,
): { choices: Record<string, LineChoice>; restored: number } {
  const choices = initialChoices(unresolved);
  let restored = 0;
  for (const line of unresolved) {
    const choice = earlier[line.normalizedName];
    if (!hasValue(choice)) continue;
    choices[line.normalizedName] = choice;
    restored++;
  }
  return { choices, restored };
}

/** The mappings sent with confirm: one per unresolved line that has a choice with a value. */
export function buildMappings(
  unresolved: FundImportUnresolvedLine[],
  choices: Record<string, LineChoice>,
): FundImportMappingChoice[] {
  return unresolved.flatMap((line): FundImportMappingChoice[] => {
    const choice = choices[line.normalizedName];
    if (!choice) return [];
    if (choice.mode === "none")
      return [
        {
          rawName: line.rawName,
          tradingInstrumentId: null,
          linkedName: null,
          noListedSymbol: true,
        },
      ];
    if (choice.mode === "symbol")
      return choice.instrument
        ? [
            {
              rawName: line.rawName,
              tradingInstrumentId: choice.instrument.tradingInstrumentId,
              linkedName: null,
            },
          ]
        : [];
    const linkedName = choice.linkedName.trim();
    return linkedName ? [{ rawName: line.rawName, tradingInstrumentId: null, linkedName }] : [];
  });
}
