# Tasks: Sales-growth list for a named month (Feature 116 change)

Status: Gate A: Approved by Kamran on 2026-12-15 (card «تأیید، پایه پیش‌فرض: آبان پارسال») — plan proposed, Gate B not approved

## Feature Folder

`116-ai-sales-growth-symbol-scanner/changes/named-month-top-growth`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On: none.
- [x] Read `user-story.md` and the code it lists.
- [x] OQ-550 answered (same month last year stays the default).

## Implementation Tasks

### 1. Month value and parsing (Application, Scanner)

- [ ] `SalesGrowthRequestedMonth` reader: Jalali month name (reuse `IntentValueParsers.JalaliMonths`), optional year (Persian/Latin digits, «امسال», «پارسال»), cue rule for «مهر/تیر/دی»; resolves to a `SalesGrowthEvaluationPeriod` against today's Tehran Jalali date from `TimeProvider`.
- [ ] `LlmScannerQueryParser.TryBuildFeature116SalesGrowthPlan` sets `TargetCommonPeriod` from it (first day of the Jalali month as stored, same convention as `SalesGrowthEvaluationPeriod.FirstDay`).

### 2. Routing (Application, AI orchestration)

- [ ] `SalesGrowthSymbolScannerIntentRules`: superlative terms («بیشترین», «بالاترین», «بیشتر از همه», «top», «highest») count as the list shape only when no other word is left after removing sales/growth/basis/month/stop words (so «بیشترین رشد فروش فولاد» stays single-symbol).
- [ ] Month words and superlatives are not taken as company text in the V2 interpreter when the sales-growth list wins.

### 3. Coverage and answer (Infrastructure executor, Application explanation)

- [ ] `EfCoreScannerExecutionService`: for a named month, status = Available only when its coverage ≥ `MinimumCommonPeriodCoveragePercent`; else Partial (rows kept, marked) or Unavailable (no rows); metadata carries the newest complete month for the chip.
- [ ] `ExplainableAnswerServices.BuildSalesGrowthExplanation`: Persian month names («آبان ۱۴۰۵ نسبت به آبان ۱۴۰۴»), not-fully-reported sentence with counts.
- [ ] Suggestion chips: «نسبت به ماه قبل» when the basis was inferred; newest complete month when the named month is partial/unavailable (existing suggestion contract, web + Telegram).

## Tests

- [ ] Unit: routing cases of AC 1 (`SalesGrowthNamedMonthTests`, V2 interpreter like `SalesGrowthListRoutingBug156Tests`).
- [ ] Unit: month reader cases of AC 3 with a fixed `TimeProvider`.
- [ ] Unit: parser builds `TargetCommonPeriod` and baseline (AC 2, AC 5).
- [ ] Unit/integration: executor coverage statuses for a named month (AC 4) using the existing in-memory/SQLite scanner fixtures.
- [ ] Unit: explanation text (AC 6). Existing F116 + BUG-156 tests green (AC 7).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] `specs/bugs.md` BUG-157 row updated; `specs/README.md` index entry for the change.
- [ ] CHANGELOG `[Unreleased]` Persian line (Added: «فهرست بیشترین رشد فروش برای ماهِ نام‌برده»; Fixed: BUG-157).
- [ ] PR into develop.
