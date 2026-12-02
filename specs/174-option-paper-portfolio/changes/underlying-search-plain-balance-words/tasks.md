# Tasks: Underlying search with company names, and plain balance words

Status: Gate A and Gate B: Approved together by the owner on 2026-12-02 («تایید میکنم، شروع کن», after the design and
plan with «قدرت خرید» / «قفل‌شده در سفارش‌ها» and filtering in the browser)

## Feature Folder

`174-option-paper-portfolio/changes/underlying-search-plain-balance-words`

## Before Starting

- [x] This file's `Status:` line records the owner's approval of both gates.
- [x] `Depends On`: the broker-style terminal is implemented and pushed (its owner items 1.5 and AC-14 do not touch this).
- [x] Read `user-story.md`, `docs/option-practice.md` and the glossary.
- [x] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

### 1. Names in the underlyings answer

- [x] 1.1 `PracticeUnderlyings.Names`; `EfCorePracticeMarketReader` reads the names of the listed symbols (company's
  name, else the instrument's).
- [x] 1.2 `OptionPracticeUnderlyingsResponse.Names`; frontend schema `names` defaulting to `{}`.

### 2. The underlying box

- [x] 2.1 `suggestUnderlyings` in `lib/option-practice/chain.ts` (two letters, ranking, eight at most).
- [x] 2.2 `UnderlyingSearch` (`practice-underlying-search.tsx`) replaces the underlying select and the search form;
  contract lookup kept.

### 3. Plain balance words

- [x] 3.1 Strip, order rows, ticket and refusal texts (requirement 7).
- [x] 3.2 `docs/domain-glossary.md` and `docs/option-practice.md`.

## Tests

- [x] PostgreSQL: names from a company and from an instrument, only listed symbols, trimmed.
- [x] Endpoint: `names` keyed by the symbol as it is.
- [x] Vitest: AC-01 to AC-05, AC-07; the practice suites updated to the box and the words.
- [x] Browser: AC-08.
  *2026-12-02, local API and vite with temporary rows (four underlyings, removed after): 1366, 768, 375, 320px; one
  letter no list, «ای» and «ایران» list by name, «ملت» + arrow + Enter chose وبملت, a click chose اخابر, ضخابر1004 +
  Enter opened its ticket, Escape gave the chosen one back; page sideways 0px at every width, list inside the window;
  axe none at 1366 (list open) and 320; strip shows «قدرت خرید» and «قفل‌شده در سفارش‌ها»; no console error.*

## Definition Of Done

- [x] Backend: build green; option practice unit, integration and architecture tests green.
  *2026-12-02 in a clean worktree at ac6794a0 plus this change: build green; unit (OptionPractice) 166 of 166;
  integration (OptionPractice174) 62 of 62 (a first run lost one connection to the local Postgres after 30 minutes
  under load; the rerun passed all); architecture 41 of 41.*
- [x] No migration (`OptionPracticeDbContext` untouched; `FinancialIngestionDbContext` read only).
- [x] Frontend: lint of the changed files, practice tests and build green; no new type error.
  *Practice suites 143 of 143 (chain 26), build green, no type error in a practice file.*
- [x] Acceptance criteria checked.
- [x] `specs/README.md` entry, CHANGELOG line under `[Unreleased]`.
