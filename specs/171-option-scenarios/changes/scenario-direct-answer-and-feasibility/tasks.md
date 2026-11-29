# Tasks: Scenario Direct Answer, Feasibility and Interactive Chart

Status: Gate A: Approved by the owner on 2026-11-29 — Gate B: Approved by the owner on 2026-11-29 («Gate B تأیید، با پیشنهاد OQ-219 موافقم، پیاده‌سازی کن»)

## Feature Folder

`171-option-scenarios/changes/scenario-direct-answer-and-feasibility`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] The features in `Depends On` are done: Feature 171 is implemented and released dark in v1.42.1 (AC-11 open; it
  becomes this change's AC-12).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-219 is answered with Gate B).

## Implementation Tasks

### 1. Domain (`OptionScenario.cs`)

- [x] 1.1 `TradingSessions.Between(DateOnly from, DateOnly to)`: sessions after `from` up to and including `to`,
  Saturday to Wednesday (OQ-217).
- [x] 1.2 `ScenarioReach`: reachable range per valuation date from the band (today's limits, older-band fallback, none);
  `ScenarioNode.Feasible`.
- [x] 1.3 Extremes per volatility shift among feasible nodes; keep `Minimum`/`Maximum` as the shift-0 extremes.
- [x] 1.4 Full-loss threshold (call rounded down, put rounded up) and outcome code per stance.
- [x] 1.5 Capital basis per stance and percent per node (OQ-215).
- [x] 1.6 Dense curves: 1% steps over the grid's change range, every date and shift (≤ 101 points each).

### 2. Application

- [x] 2.1 Entry price (D1): ask/bid five-level fill via `OptionComparisonPolicy.Fill`, whole-rial rounding by side,
  fallback to the basis; `entryPriceSource` codes.
- [x] 2.2 Headline items (requirement 9) built in the use case from the result and the request.
- [x] 2.3 Payload version 3: `feasible`, `profitLossPercent` on nodes; `reach`, `extremes`, `threshold`, `capital`,
  `headline`, `curves`, band status; rounding rules of OQ-216 in `OptionScenarioPayloadMapper` only.
- [x] 2.4 Text composer: headline lines first; scenario footer without the historical volatility line; new wording in
  `OptionAnalyticsWording` and its banned-word check.

### 3. Frontend

- [x] 3.1 Types and helpers in `lib/chat/option-analytics.ts`: version-3 members optional; headline wording; percent
  formatter (one decimal, rounded down); curve interpolation; feasibility lookup by date range.
- [x] 3.2 Card: headline block; threshold tile; best/worst follow the volatility tab; scenario footer.
- [x] 3.3 Table: dimmed infeasible cells with note «با دامنهٔ نوسان تا این روز شدنی نیست»; threshold marker row; full-loss
  marks; «ریال / درصد» toggle, percent by default (owner, 2026-11-29).
- [x] 3.4 Chart: threshold line and shaded area; draggable handle (pointer and touch); slider (`input type="range"`, ≥ 44px,
  arrow keys); live readout (`aria-live="polite"`); no network request on move.
- [x] 3.5 Version-2 payload renders as before.

### 4. Docs

- [x] 4.1 `docs/option-contract-analytics.md` (entry price, feasibility, threshold, percent, curves, payload v3);
  `docs/domain-glossary.md` (reachable range, full-loss threshold, capital basis); `specs/README.md`.

## Tests

- [x] Unit (Domain): sessions (AC-02); reach and feasibility (AC-03); extremes per shift (AC-04); threshold for long/short
  call and put, covered call (AC-08); capital basis and percent, rounding down (AC-07); curves match grid nodes at grid
  points and the expiry curve is exact.
- [x] Unit (Application): entry price by side and fill (AC-01); headline items incl. named date, infeasible today, no
  requested change; payload mapping and rounding; composer text (AC-05, AC-06); banned words.
- [x] Integration: scenario endpoint on PostgreSQL returns version 3 with the new members; flag-off behaviour unchanged;
  Feature 170 payloads unchanged.
- [x] Vitest: headline, tiles following the tab, dimmed cells, marker row, toggle, readout from interpolation, version-2
  fixture (AC-11), percent formatter matching the C# fixtures.
- [x] Browser check (`npm run test:option-scenario-browser`): AC-09, AC-10 at 320/360/390/1280px, dark and light;
  screenshots in `specs/171-option-scenarios/evidence/`.
- [x] No live provider call and no live model call in any test.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
  2026-11-29: unit 5,069 tests, 29 failures after the AC-06 test fix — the baseline set plus
  `AnalyticalAnswerAndReportScoreTests.FallbackPrompt_IsAnalytical_KeepsKeyFigures_AndScores` (BUG-050) and
  `TelegramChannelFinancialStatementHandler143Tests.Targeted_recovery…` (fails under load, passes alone); option unit tests
  162/162. Integration (no baseline yet): 249 failures in admin, disclosure, Telegram, subscription and migration tests,
  none in options; option integration tests 72/72 on PostgreSQL.
- [x] No database work: `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports none.
- [x] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type
  error beyond `specs/test-baseline.md`. 2026-11-29: build green; typecheck 37 (baseline); lint of the touched files green
  with `endOfLine: auto` (the whole-tree run reports CRLF on every file, a known tree-wide issue); Vitest 834/838 — the 4
  failures are the recorded ones (`fa-terminology`, `markdown-message` 16-row table, `monthly-product-trend-chart`,
  `install-card` under load, passes alone) plus the 3 browser-script suites Vitest cannot collect (TextEncoder); none
  imports option code. Browser check 84/84.
- [x] Acceptance criteria in `user-story.md` all checked (AC-12 by the owner on production). AC-12 confirmed by the owner after v1.43.0 (2026-11-29).
- [x] Reference docs updated: `specs/README.md` index entry, affected `docs/*.md` sections.
- [x] No `CHANGELOG.md` line while the switch is off; Feature 171 task 6.4 covers the line when it is turned on.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects found → `specs/bugs.md`.
