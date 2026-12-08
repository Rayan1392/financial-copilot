# Tasks: Admin review page for help-assistant questions

Status: Gate A: Approved by Kamran on 2026-12-08 — Gate B: Approved by Kamran on 2026-12-08 (card «تأیید برنامه، ساخت و PR»)

## Feature Folder

`194-help-assistant/changes/admin-review`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] `194-help-assistant` is done (released v1.84.0–v1.86.0).
- [x] Read `user-story.md`, the Feature 164 admin log code it references.
- [x] No open question blocks this spec (Gate A answered Q1–Q3).

## Implementation Tasks

### 1. Store the review columns (backend + database)

- [x] `HelpAssistantInteraction` gains `UserId`, `PagePaths`, `Attempts`, `FailureReason`; `AskHelpAssistant.FinishAsync` fills
      them. `HelpModelCalls.CompleteAsync` reports the number of calls made; the fallback call adds to it.
- [x] Row + configuration + migration `AddHelpAssistantInteractionReviewColumns` (index `(UserId, CreatedAt)`).
- [x] The F186 help-engine path stores nothing new (it does not write interactions today; unchanged).

### 2. Admin queries (Application port, Infrastructure EF Core)

- [x] `HelpReviewResult` mapping (outcome + disposition → result) in one Application class, with unit tests.
- [x] `IAdminHelpAssistantReviewQueries`: `GetPageAsync`, `GetDetailAsync`, `GetSummaryAsync`, `GetGapsAsync`,
      query rules (range ≤ 90 days, page size 20/50/100, text ≤ 200) with validation tests.
- [x] EF Core implementation: user matching reused from Feature 164 (`MaximumMatchedUsers`), chip counts, percentiles and
      daily Tehran buckets in SQL, gap normalization in SQL (`translate`/`regexp_replace`) mirrored by a C# normalizer
      used in tests.
- [x] Status query: today's usage and users who hit the daily limit counted from the table (survives restarts), breaker state from `HelpAssistantBreaker`, provider fields.

### 3. API

- [x] `AdminHelpAssistantReviewController` (`api/v1/admin/help-assistant`, AdminUsersRead, AuthenticatedActor rate limit),
      HTTP contracts, 400 problem details for bad filters and too-broad user search.

### 4. Frontend

- [x] `admin-client.ts` types and calls.
- [x] `/admin` route `validateSearch` for `section` and `tab` (URL is `/admin?section=help-assistant&tab=…`); nav item «دستیار راهنما» (users.read).
- [x] `components/admin/help-assistant/`: page with `Tabs` (overview, questions, gaps, settings), labels file, drawer
      (Sheet: side on desktop, bottom on phone), chart with the existing `chart.tsx` (Recharts).
- [x] Filters reuse `JalaliDateFilter` and Tehran day range helpers; quick chips; card list below `md`.

### 5. Docs

- [x] `specs/194-help-assistant/user-story.md` note that phase-2 admin page is done; `specs/backlog.md` items for the
      out-of-scope list; `docs/handoff.md` state line; CHANGELOG `[Unreleased]` Added line (admin-facing, Persian).

## Tests

- [x] Unit: result mapping, query rules, normalizer, `HelpModelCalls` attempt count, `AskHelpAssistant` stores new fields.
- [x] Integration (PostgreSQL): list filters and chip counts, detail, summary numbers, gaps grouping, 400/403 paths,
      migration applies on a table with old rows.
- [x] Vitest: tabs keep URL, filters build the query, drawer renders old rows with «—».

## Definition Of Done

- [x] `dotnet test` green outside `specs/test-baseline.md` (cloud env baseline: the known pre-existing failures).
- [x] `dotnet ef migrations has-pending-model-changes --context ConversationDbContext` clean.
- [x] `npm run lint`, `npm run test`, `npm run build` green; typecheck adds no new error.
- [x] Acceptance criteria checked; screenshots (4 tabs desktop, questions + drawer at 390 px) in the PR.
- [x] One PR into develop.

## Notes

- `docs/handoff.md` has no per-feature state line for F194; left unchanged.
- Screenshots: `src/frontend/scripts/help-assistant-review.browser.mjs` (fixture data, dev server).
- Shared admin user filter extracted to `AdminUserLookup` (F164 conversation logs use it too, behavior unchanged).
- Cloud env: backend unit 79/79 help tests, PostgreSQL 9/9 (F194 review + F164), endpoint 8/8; vitest 4 failures + 3 browser files are pre-existing on develop; typecheck 37 errors = develop baseline.
