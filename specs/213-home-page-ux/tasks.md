# Tasks: Home page UI/UX pass

Status: Gate A: Approved by Kamran on 2026-12-16 (OQ-576–579 as recommended). Gate B: Approved by Kamran on 2026-12-16 15:24 UTC (card «تأیید پلن، شروع از بخش A»).

## Feature Folder

`213-home-page-ux`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On: none.
- [x] Read `user-story.md`, `design-proposal.md` and the referenced code.
- [x] No open question blocks this spec (OQ-576–579 answered).

One PR per slice to `develop`, in the order A → C → D → B (OQ-579). No release tag.

## Implementation Tasks

### Slice A — frontend quick wins (PR 1)

- [x] A1 `TOPIC_ICONS`: add `technical: CandlestickChart`; test that every topic id in the catalog fixture has an icon.
- [x] A2 `prompt-input.tsx`: auto-grow textarea (1–6 rows), send button states, desktop hint line; keep Enter/Shift+Enter.
- [x] A3 Rotating placeholder hook (`use-rotating-example.ts`): catalog examples × watchlist symbols, 8 s, pause on focus/text, reduced motion off; unit tests with fake timers.
- [x] A4 Move `ReleaseVersionLink` from the home footer into `account-menu.tsx` (desktop + phone); remove `showVersion`.
- [x] A5 `context-panel.tsx`: watchlist cap 5 rows, «دیده‌بان (N)», «همهٔ N نماد ←»; title «بازار»; index type sizes.
- [x] A6 `credit-progress.ts` thresholds 20/10; sidebar card and `components/mobile/credit-summary.tsx` new layout with «افزایش».
- [x] A7 `styles.css` market tokens (light/dark) + Tailwind colors; switch `SignedChange`, `ChangePill`, breadth bars; contrast check script output in the PR.
- [x] A8 Screenshots light/dark 1440/1024 (`screens/slice-a-*.png`, rendered from the real components; phone credit card covered by tests); CHANGELOG Changed line.

### Slice C — market summary (PR 2)

- [x] C1 Move session resolution to Domain (`TehranMarketSession.Resolve(now, hours)`) used by `MarketPulseCalculator` and the summary; unit tests for each state incl. F207 13:00 close.
- [x] C2 `MarketSummary` contract: `Session`, index `ChangeValue` + `History`, `TradeValue`, `TradeValueAverage20`, `Breadth`, `TopByValue`, `GainersAtLimit`, `LosersAtLimit` (all optional).
- [x] C3 `MarketSummaryService`: previous value + 20-session history per named index (one query); latest-session `TotalCapital` sums and 20-session average over the mover universe; breadth from latest quotes; holiday downgrade when no quote is from today.
- [x] C4 `MarketMoverRanking`: value list, tie-break by trade value, limit counts (price band from F199 band periods, else session max change).
- [~] C5 Timing check on the local prod restore (< 500 ms cache fill), SQL cross-check of trade value and breadth for one session.
- [x] C6 Frontend types + `context-panel.tsx`: session badge, abs change, sparkline component, two tiles, three tabs, limit line; rail tooltip text; `/m/market` reads new fields where it shows the same items.
- [x] C7 Tests (xUnit ranking/session/summary with SQLite or in-memory fixtures as existing tests do; Vitest for badge text and sparkline); screenshots; CHANGELOG line.

Slice C notes (deviations, recorded at implementation):
- C1: the resolver is `TehranMarketSession.PhaseAt(moment)` + `WithoutTradesToday(phase)`; the states are PreOpen, Open, AfterClose (to 17:00, Wednesday 20:00), Closed, Holiday. A trading day with no quote of the day counts as a holiday only 60 minutes after the open; before that the feed is shown as lagging.
- C2: trade value and breadth travel in one `Activity` object (`TradingDate`, `TradeValue`, `TradeValueAverage`, `Advancing`, `Declining`, `Unchanged`); limit counts are `GainersAtLimit` / `LosersAtLimit`.
- C3: a session stored by two providers counts once (the larger value), so sums do not double. While the session runs the tile says «تا این لحظه» instead of comparing a part day with full-day averages.
- C4: no F199 price-band lookup; the limit count is the number of companies within 0.01 percentage points of the top (or bottom) change of the session, the spec's fallback.
- C5 not done here: the cloud session has no prod restore. Timing and the SQL cross-check are to be run on the local restore (SQL in the PR).
- UI: the badge joins its parts with «،», not «·», which reads as a Persian zero next to digits.

### Slice D — conversation list (PR 3)

- [x] D1 Application `ConversationTitle` + `ConversationKind` rules from intent and subject; replace both `BuildConversationTitle` copies; unit tests on sample questions from the screenshot.
- [x] D2 Mark greeting/capability-help exchanges as non-substantive (F121 assistant-help route and guide answers); first substantive exchange sets title/kind/flag.
- [x] D3 `ConversationRow` columns + configuration + migration `Feature213ConversationKind` with the data step (normalized F121 phrases, `MessageCount ≤ 2`); `has-pending-model-changes` clean.
- [x] D4 Dry-run count: read-only SQL in the PR description and run on the local prod restore; report the number to the owner before merge (OQ-578).
- [x] D5 List API: `kind`, `includeId`, hide non-substantive; contract tests.
- [x] D6 Desktop sidebar: search + `Ctrl K`, Tehran-date groups, kind icons, limit 50; phone `/m/history` grouping/icons/search.
- [x] D7 Tests + screenshots + CHANGELOG line.

Slice D notes (deviations, recorded at implementation):
- D1: titles come from the answered intent and the resolved symbol slot only; fund answers have no fund-name slot, so they keep the question (cut to 60 characters at a word boundary). Questions are not substantive when the F121 rules match the wording or the answer took the assistant-help route.
- D3: the data step compares a compacted title (lower case, Arabic yeh/kaf, no spaces/ZWNJ/punctuation) with the F121 greeting, introduction and capability phrases frozen in the migration. Tested on PostgreSQL 16 (seven sample rows); `has-pending-model-changes` clean.
- D4: owner ran the count on the local prod restore on 2026-12-16: 4 conversations of 3 users are hidden (OQ-578).
- D6: groups use the device time zone (the existing phone helper), not a fixed Tehran zone; for users in Iran they are the same. Search spelling «جست‌وجو» per the terminology glossary.
- Sidebar credit line joins «از … ، تا …» with «،» (the «·» read as a Persian zero there too).

### Slice B — headline and «تازه» (PR 4)

- [x] B1 `AskableQuestionCatalog.IsNew`: 14 days, max 2 topics by newest question; unit tests with fixed dates; update F183 docs/OQ-349 note.
- [x] B2 `QUESTION_HEADLINE` → new text; «همهٔ پرسش‌ها» link opens the catalog (focus/Escape tests kept); summary «۱۴ روز اخیر»; phone headline text.
- [x] B3 Check Telegram/Bale question menus still render with the new flag; screenshots; CHANGELOG line.

Slice B notes: the old headline wording stays in the F121 capability phrases, so typing it still answers with the question list. Telegram/Bale menus read the same catalog view (their tests pass with the new flag).

## Tests

- [ ] Unit / integration tests per slice as listed.
- [ ] Frontend Vitest for UI logic per slice.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release`: no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes` clean for the conversation DbContext (Slice D).
- [ ] `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error beyond the baseline.
- [ ] Acceptance criteria AC-1…AC-17 checked.
- [ ] `specs/README.md` entry updated; `docs/` sections touched (market summary contract, conversations) updated.
- [ ] Persian user-facing lines under `## [Unreleased]` in `CHANGELOG.md`.
- [ ] Real-money flow / queues and `@` autocomplete recorded in `specs/backlog.md`.
