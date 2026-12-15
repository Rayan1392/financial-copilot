# Tasks: Sales-growth list for a named month (Feature 116 change)

Status: Gate A: Approved by Kamran on 2026-12-15 (card «تأیید، پایه پیش‌فرض: آبان پارسال») — Gate B: Approved by Kamran on 2026-12-15 (card «تأیید Gate B، پیاده کن»)

## Feature Folder

`116-ai-sales-growth-symbol-scanner/changes/named-month-top-growth`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On: none.
- [x] Read `user-story.md` and the code it lists.
- [x] OQ-550 answered (same month last year stays the default).

## Implementation Tasks

### 1. Month value and parsing (Application, Scanner)

- [x] `SalesGrowthRequestedMonth` reader: Jalali month name (reuse `IntentValueParsers.JalaliMonths`), optional year (Persian/Latin digits, «امسال», «پارسال»), cue rule for «مهر/تیر/دی»; resolves to a `SalesGrowthEvaluationPeriod` against today's Tehran Jalali date from `TimeProvider`.
- [x] `LlmScannerQueryParser.TryBuildFeature116SalesGrowthPlan` sets `TargetCommonPeriod` from it (first day of the Jalali month as stored, same convention as `SalesGrowthEvaluationPeriod.FirstDay`).

### 2. Routing (Application, AI orchestration)

- [x] `SalesGrowthSymbolScannerIntentRules`: superlative terms («بیشترین», «بالاترین», «بیشتر از همه», «top», «highest») count as the list shape only when no other word is left after removing sales/growth/basis/month/stop words (so «بیشترین رشد فروش فولاد» stays single-symbol).
- [x] Month words and superlatives are not taken as company text in the V2 interpreter when the sales-growth list wins.

### 3. Coverage and answer (Infrastructure executor, Application explanation)

- [x] `EfCoreScannerExecutionService`: for a named month, status = Available only when its coverage ≥ `MinimumCommonPeriodCoveragePercent`; else Partial (rows kept, marked) or Unavailable (no rows); metadata carries the newest complete month for the chip.
- [x] `ExplainableAnswerServices.BuildSalesGrowthExplanation`: Persian month names («آبان ۱۴۰۵ نسبت به آبان ۱۴۰۴»), not-fully-reported sentence with counts.
- [x] Suggestion chips: «نسبت به ماه قبل» when the basis was inferred; newest complete month when the named month is partial/unavailable (existing suggestion contract, web + Telegram).

## Tests

- [x] Unit: routing cases of AC 1 (`SalesGrowthNamedMonthTests`, V2 interpreter like `SalesGrowthListRoutingBug156Tests`).
- [x] Unit: month reader cases of AC 3 with a fixed `TimeProvider`.
- [x] Unit: parser builds `TargetCommonPeriod` and baseline (AC 2, AC 5).
- [x] Unit/integration: executor coverage statuses for a named month (AC 4) using the existing in-memory/SQLite scanner fixtures.
- [x] Unit: explanation text (AC 6). Existing F116 + BUG-156 tests green (AC 7).

## Definition Of Done

- [x] Tests green outside known environment failures (cloud container, 2026-12-15): unit 8988 passed, 4 failed that fail identically on clean develop (2 `Feature141DeveloperUatAuthorizationTests`, 2 `TelegramAssistantResponseRenderer089Tests`); architecture 64/64; integration scanner/AI facade subset 88 passed, 2 failed identically on clean develop (`TahlilAppTopUpEndpointTests`, `AiFacadeEndpointTests.AiQuery_WithWebAppUser_ChargesIndividualCustomerAccount`); `SalesGrowthScannerIntegrationTests` 9/9. Full integration suite needs PostgreSQL and was not run here; CI runs it.
- [x] Acceptance criteria in `user-story.md` all checked.
- [x] `specs/bugs.md` BUG-157 row updated; `specs/README.md` index entry for the change.
- [x] CHANGELOG `[Unreleased]` Persian line (Added: «فهرست بیشترین رشد فروش برای ماهِ نام‌برده»; Fixed: BUG-157).
- [x] PR into develop.

## Notes

- Suggested questions are rendered as chips on the web (`suggestedFollowUpQuestions`); Telegram shows the coverage and month sentences in the text only.
- Restore in a fresh container fails with NU1902/NU1903 (Identity 10.0.13 advisories, warnings as errors); local runs used `-p:NuGetAudit=false`. Not part of this change.
