# Tasks: Screener answer table — one shell, no sideways scroll, pages of 10

Status: Gate A: Approved by Kamran on 2026-12-16 — Gate B: Approved by Kamran on 2026-12-16 05:44 UTC (OQ-558–OQ-560 as proposed)

## Feature Folder

`210-screener-answer-table`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [ ] The features in `Depends On` are done.
- [ ] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] OQ-558–OQ-560 answered (as proposed, Gate B card).

## Implementation Tasks

Slice 1 — the shell (frontend only, shippable alone)

- [ ] 1.1 `src/frontend/src/components/app/screener-table/` — `ScreenerShell`, `SymbolCell`, `FollowIconButton`
      (wraps `FollowSymbolButton` logic), `GrowthBadge`, `CoverageChip`; container-query layouts; no `.mono` on text.
- [ ] 1.2 Column definitions per answer: sales growth (month names, billion toman, growth badge), P/E-P/S, expression
      screen (max 4 data columns; extra values on a second line); Jalali `formatPeriod`.
- [ ] 1.3 `ScannerResultTable` uses the shell; filter chips move into the card header for these answers.
- [ ] 1.4 Technical screen card: shell header/footer, its row layout kept.
- [ ] 1.5 Vitest: column formatting, company hiding, Jalali periods, units, growth sign/colour.
- [ ] 1.6 Playwright overflow test (300–1000 px, every answer type, light and dark) added to the frontend test scripts.

Slice 2 — paging (backend + database + frontend)

- [ ] 2.1 Domain/Application: `ScreenResultSnapshot` (rows, order, as-of, expiry, pages opened) and
      `IScreenResultSnapshotStore` port; `ScreenPagingPolicy` (page size 10, 2 credits per further page, 500-row cap, 7 days).
- [ ] 2.2 Infrastructure: `ScreenResultSnapshotRow` + configuration + EF store in `ConversationDbContext`; migration
      `Feature210ScreenResultSnapshots`; bounded expired-row cleanup.
- [ ] 2.3 Save the snapshot when a scanner / sales-growth / expression / technical screen answer has more than 10 rows;
      first answer returns 10 rows and the total.
- [ ] 2.4 Use case `OpenNextScreenPage` + endpoint `POST /api/v1/conversations/{conversationId}/messages/{messageId}/screen-pages`
      (owner check, reserve 2 credits, read 10 rows, mark page opened, commit charge; release on failure). Timeouts and
      idempotency key so a double tap charges once.
- [ ] 2.5 Message read model returns opened pages so a reload shows them.
- [ ] 2.6 Frontend: footer button with credit, append rows, loading / insufficient credit / expired / error states;
      remove the re-send in `changeScannerPage` for these answers.
- [ ] 2.7 Credits for the first page per OQ-558 (`MarketScreenBillingPolicy`, `TechnicalScreenBillingPolicy`, scanner tariff).

Slice 3 — answer text

- [ ] 3.1 `BuildSalesGrowthExplanation`: one-sentence web text; Telegram renderer keeps coverage/basis lines.

## Tests

- [ ] Unit: paging policy, snapshot payload round trip, expiry, cap, credit amounts, explanation text.
- [ ] Integration: page endpoint (owner only, charge once per idempotency key, insufficient credit, expired, failure
      releases hold), migration applies, reload shows opened pages.
- [ ] Architecture tests stay green (ports in Application, EF in Infrastructure).
- [ ] Frontend: Vitest for shell and paging states; Playwright overflow test.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green, no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes --context ConversationDbContext` reports none.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no new error.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] `specs/README.md` index entry; `docs/` billing/credits section updated for paging.
- [ ] CHANGELOG `[Unreleased]` Persian lines (new table look; «۱۰ نماد بعدی» paging and its credits).
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
