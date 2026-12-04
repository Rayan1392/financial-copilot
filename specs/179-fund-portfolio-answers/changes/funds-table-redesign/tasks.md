# Tasks: funds-table-redesign

Status: Gate B: Approved by Kamran on 2026-12-04 (decision card «تأیید طرح و برنامه», which approved the design and the plan together).

- [x] 1. Application: `CodalFetchRun` gains `CurrentCodalSymbol`, `CurrentPeriodEndJalali`, `SymbolsTotal`, `SymbolsDone`;
  `CodalFetchProgress` and `ICodalFetchStore.MarkProgressAsync`; `CodalFetchRunner.ExecuteAsync` marks each symbol and
  letter and the end; unit test with the fakes.
- [x] 2. Infrastructure: row columns and configuration, migration `Change179CodalRunProgress`, `EfCoreCodalFetchStore`
  (`MarkProgressAsync`; `FinishAsync` and `AbandonExpiredAsync` clear the current symbol and month). The run DTO is the
  record itself, so the API returns the new fields.
- [x] 3. Frontend: client types; `lib/fund-portfolio/funds-table.ts` (search, sort, pages, per-fund run state);
  `lib/fund-portfolio/codal-outcomes.ts` (outcome wording shared with the panel); `fund-portfolio-funds-table.tsx`;
  `CodalFetchPanel.onProgress`; page wiring and reload per stored report.
- [x] 4. Tests: `CodalFundPortfolioFetchTests.Run_ReportsTheSymbolAndMonthItIsReading_AndEndsWithAllSymbolsDone`;
  Vitest `funds-table.test.ts`, `fund-portfolio-funds-table.test.tsx`, `fund-portfolio-admin-page-codal-live.test.tsx`.
- [x] 5. CHANGELOG `[Unreleased]`; this change folder.
- [ ] 6. After release: the owner checks AC-04 and AC-05 during a real run.

## Definition of Done

- [x] Backend Release build green; unit tests green.
- [x] Admin Vitest green; ESLint and Prettier clean on the touched files; no new type errors.
- [ ] AC-04/AC-05 seen in production.
