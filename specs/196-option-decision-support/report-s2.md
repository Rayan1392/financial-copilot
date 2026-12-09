# Report S2: option selection (Feature 196)

Status: S2 implemented on `claude/project-thread-b13v9n`, PR into `feature/196-option-decision-support` (never
`develop`). Switches off by default: `OptionAnswers:SelectionEnabled=false` (`OPTION_ANSWERS_SELECTION_ENABLED`),
`SemanticIntent:Mode=Off`. Date: 2026-12-09. Gate B addition G7.

## What S2 delivers

- Domain engine `Domain/Financial/Options/Selection`: per-side formulas (break-even, effective cost, exercise cash,
  expiry P&L) with their fee/tax bases (C3); candidates with data status (stale book, no ask/bid, IV not converging, no
  HV, missing OI) shown and labeled, never dropped or filled; relative risk groups by |Δ| and break-even σ within the
  expiry plus absolute risk labels (C2); objective leaders; fit line only with a stated goal and quantitative criteria;
  `BudgetFill` over the book with capital, allocation, max loss, position limit and shares held (C8), naming the binding
  limit; hypothetical allocation rows from capital (never sizing); acquisition with exercise cash; settlement terms
  versioned and validated (empty → acquisition never executable, G6).
- Snapshot store (`OptionSelectionSnapshots`, owner-only, 30 days, compressed JSON) and the selection use case.
- Chat: capability `option_selection` (GateRoutedOnly, reached through the options pack plan), payload v8
  `OptionSelectionAnalysis` v1, Persian text answer (Telegram uses the same text), 3 credits when a contract was
  compared, free otherwise; not-run plan steps announced with their reason.
- Recalculation: `POST api/ai/v1/conversations/{c}/messages/{m}/option-selection/recalculate` (owner only; snapshot id
  from the message, never from the client; allocation/move/price bounded; old snapshot = simulation, `executable=false`;
  expired = 410; own rate limit; inputs never logged) (C4).
- Web card: answer, understood parts, neutrality line, groups and leaders per expiry, fit line, scenario grid with HV
  reference, budget analysis (or the reason no row was sized), acquisition terms, not-run parts, excluded counts,
  collapsed full list, guide link; allocation field, scenario chips and slider with 300 ms debounced recalculation
  (last response wins) and «تغییر کرد» marks.
- Admin and docs: turn log `SemanticIntentTurns` (codes, counts, tokens, cost, hash; 90 days) behind the tab
  «درک پرسش اختیار» (daily split by entry and single vs chunked; turn list) and the conversation-log filter (C7);
  `docs/ai-semantic-intent-layer.md`, guide section `/options-guide#contract-selection`, `staging-checklist.md`.

## Tests run (cloud, .NET 10, PostgreSQL 16 local for the SQL tests)

| Suite | Result |
|---|---|
| `OptionSelection196Tests` (formula goldens per side, fills, property test 2,000 runs, engine fixtures, settlement) | green |
| `OptionSelection196UseCaseTests` / `ChatTests` / `RecalculationTests` / `OptionFeeCandidate196Tests` (77) | green |
| `OptionSelection196RecalculateEndpointTests` (integration: status codes, rate limit, body not logged) | green |
| `SemanticIntentTurnLog196Tests` (unit) + `SemanticIntentTurnLog196PostgreSqlTests` (summary split, retention, log filter) | green |
| Existing `AdminConversationLog164PostgreSqlTests` with the new filter | green |
| Full .NET solution | see "Full run" below |
| Frontend vitest: `option-selection-card.test.tsx` (17), `semantic-intent-panel.test.tsx` (4), options guide (51) | green |
| `npm run test:option-selection-browser` (1280/390/360 px, light/dark, 12 cases; evidence in `evidence/browser/`) | green |
| `npm run build`; eslint on changed files; `tsc` adds no error in changed files | green |
| `dotnet ef migrations has-pending-model-changes` (ConversationDbContext) | clean |

### Full run

`dotnet test src/backend/FinancialCopilot.sln --configuration Release` with a local PostgreSQL 16:

- Unit: 7,928 passed, 4 failed, all known (2 × `Feature141DeveloperUatAuthorizationTests` in `specs/test-baseline.md`,
  2 × `TelegramAssistantResponseRenderer089Tests`, failing on develop in the cloud env too).
- Architecture: 61 passed. Solver oracle: 39 passed.
- Integration: 1,496 passed, 73 failed, 121 skipped. The same 73 failing classes were run on the base
  `feature/196-option-decision-support` (2c97dd77) with the same database: they fail there too (billing options validation
  in the cloud config, `ObjectDisposedException` hosts, two flaky `FundPortfolioAdminEndpointTests` /
  `FoundationEndpointTests` cases that alternate between runs). No failure is new.
- Frontend `npx vitest run`: 1,619 passed, 5 failed, all outside this change (quarterly table/png browser scripts,
  markdown quarterly table, monthly trend message, Persian glossary in old files and CHANGELOG). The help-assistant
  corpus was regenerated (`npm run help-corpus`) for the new guide section.

## Acceptance criteria (S2 part)

| AC | Status |
|---|---|
| AC-01 sample question, capital as capital | met in tests (gate test routes to `option_selection`, capital 10,000,000,000 rial, allocation null; hypothetical rows + allocation question). Owner check on staging. |
| AC-03 calls and puts | met (per-side goldens, put chain by |Δ|). |
| AC-04 relative vs absolute risk | met (near-expiry chain fixture). |
| AC-05 no scenario leader without a move; HV labeled | met. |
| AC-06 fit only under its conditions; banned words | met (text, card and browser check). |
| AC-07 sizing goldens from a production chain | **open**: synthetic goldens green; production chain export still needed from the owner. |
| AC-08 exercise cash; unverified settlement → not executable | met. |
| AC-09 recalculation over the whole snapshot, leader change | met. |
| AC-10 data completeness fixtures | met. |
| AC-16 / AC-25 telemetry, admin tab split by entry and chunking | met (turn log + tab + PostgreSQL test). |
| AC-18 web desktop + 360 px light/dark; Telegram text; credits | met with fixtures; Telegram uses the text composer. |
| AC-19 staging test by the owner | **open** (`staging-checklist.md`). |
| AC-22 simulation, 404 for another user, no client snapshot id, no inputs in logs | met. |
| AC-26 random limit combinations | met (property test). |
| AC-27 thresholds as validated options | met (`OptionSelectionOptions`, `SemanticIntentOptions`). |

## LLM cost and latency

S2 adds no model call: selection, sizing and recalculation are deterministic. The layer's cost and latency per turn are
now visible per day in the admin tab; the live eval (≤ 50 questions, `SAPIO_LIVE_INTENT_EVAL=1`) still needs a key and
was not run from the cloud.

## Deviations

- Retention services run in the API host (not the Worker); the turn-log writer is registered with the infrastructure,
  so it runs wherever the layer runs.
- Not-run plan steps are listed with their reason, not as send-chips (a card cannot send a chat turn today).
- The conversation-log filter pairs a layer record with a question by conversation and time (records carry no message
  id, because the exchange is stored after the answer).

## Follow-up after the PR opened (2026-12-09)

- Task 3.4: a stated move beyond 3σ (configurable `OptionSelection:UnusualMoveSigmas`) is computed and marked
  «فراتر از دامنهٔ معمول نوسان» per expiry (engine, payload `statedMoveInSigmas`/`statedMoveUnusual`, text, card).
- G2: a sized call acquisition carries `afterExercise` (shares, cash invested, effective price, worst case = all cash
  invested, value change at the grid and the user's scenario, before later selling costs) apart from the option's own
  max loss. Only visible once settlement terms are confirmed (G6); tested with test-only confirmed terms.
- Tests: OptionSelection196 84 green; option + semantic intent unit filter 1,645 with one timing-sensitive worker test
  (`OptionPractice174WorkerTests.EndOfDay_Failing_DoesNotStopTheLoop`) failing once under load and green 3/3 alone;
  architecture 61 green; card vitest 19 green; browser check green.

- Task 5.4 / G6 (2026-12-09): the owner confirmed the fee table as official; the confirmed settlement version is the
  code default, so acquisition through exercise is sized and shows the risk after exercise. Trade fee 0.103% comes from
  BUG-137 on develop.

## Remaining items

- AC-07: production option-chain export for real-chain goldens.
- Task 1.4: the old hedge/comparison rules still use their own parsers (unchanged on purpose).
- Live eval (AC-15/AC-23) with a key; staging test (AC-19); staging location is still unknown.
- The guide section `contract-selection` is public once deployed even while the switch is off; hold the deploy of the
  guide or turn the switch on together.
