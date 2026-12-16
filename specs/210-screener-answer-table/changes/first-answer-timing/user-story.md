# Change: first-answer timing in the admin log

## Feature Folder   `210-screener-answer-table/changes/first-answer-timing`
## Layers / Area    backend · frontend · AI · Administration
## Priority         P2
## Complexity       S
## Depends On       164-admin-ai-conversation-logs, 199-technical-analysis, 210-screener-answer-table
## References       docs/architecture.md, specs/164-*/ (admin conversation log), design-proposal.md in this folder

## Story
As the owner, I want to see how long each stage of a chat answer took in the admin conversation log, so that I can
see why the first answer of a filter question («سهم‌های با P/E زیر ۷ و P/S زیر ۱٫۱») is slow before choosing a cache.

## Context
Owner 2026-12-16: the first answer is slow, «۱۰ نماد بعدی» is fast. The log stores the question and the answer at
the same instant and the turns used no model, so the time could not be placed.

## Scope
- A scoped `TurnStageTimer` (Application) records: billing_reserve, report_discussion, gate, memory, execute,
  results, side_effects, persist, and inside the technical/valuation lists valuation_read, snapshots_read,
  screen_match, names_read; «total» is the time since the timer started.
- The timings are stored in the answer payload's usage (`Usage.StageTimings`, no migration) just before the exchange
  is saved (persist itself is in the log line only), and one structured log line per turn lists all stages.
- Admin log: the turn detail shows «زمان: کل … · مسیریابی … · …»; the list shows a «زمان پاسخ» column from the stored
  total.

## Out of scope
- The daily cache (Part 2): a separate Gate after the numbers.
- Showing timings to users or in the chat API response.

## Acceptance criteria
1. A V2 turn stores `Usage.StageTimings` ending with «total»; older answers show «—».
2. A valuation list records valuation_read, snapshots_read, screen_match and names_read.
3. The admin list returns `answerMilliseconds` from the stored total (PostgreSQL), malformed payloads give null.
4. The chat response never carries the timings (explicit mapper).
5. A timing failure never fails an answer (the timer ignores bad input and has a stage cap of 24).

## Assumptions
- OQ-A (proposed): timings only in the admin log. OQ-B (proposed): kept for Telegram and API-client turns too.
