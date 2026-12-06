# Tasks: Fair-Use Limit For Fund Questions

Status: Gate B: Approved by Kamran on 2026-12-06 (decision card «تأیید با تغییر»: daily limits Free 2, Plus 5, Pro 10, 3 credits per answer past the limit, Max unlimited with no deduction)

## Feature Folder

`185-fund-fair-use`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] The features in `Depends On` are done (their `tasks.md` definition of done is ticked).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

One PR to `develop`, Mode `Off` by default, so merging changes nothing until the switch is set.

### 1. Billing policy (domain, no I/O)

- [x] `FinancialCopilot.Billing/FairUse/FundFairUsePolicy.cs`: `CountedStatuses`, `CapabilityCode =
      "FundQuestions.FairUseDaily"`, `FundFairUseMode` (Off/Shadow/Enforced), `Decide(countToday, limit?, multiplier,
      fixedCredits)` → `FundFairUseDecision(Ordinal, Limit, Multiplied, Credits, NoteKind)`; validation 1 ≤ m ≤ 10.
- [x] Persian note composer (near-limit / last / over-limit), Persian digits, numbers from the decision.
- [x] Shared Tehran-day helper (`TehranCalendarDay.Range(utcNow)`) in Billing; `TelegramMembershipService.GetTehranDay`
      uses it (no behaviour change).

### 2. Port and adapter (Infrastructure)

- [x] Port `IFundFairUseCounter` in Billing: `CountTodayAsync(accountId, utcNow)` and `GetDailyLimitAsync(account)`.
- [x] EF adapter: one query on `billing_usage_ledger_entries` (Charge, status in set, Tehran day, no Refund with
      `RelatedEntryId` = id); limit via `PlanCapabilityService.GetLimitAsync` (effective plan incl. TahlilApp windows).
- [x] `FundFairUseOptions` (`Billing:FundFairUse:Mode`, `Multiplier`), validated on start, logged at startup; env
      variables documented in `docker-compose.yml` / deployment docs with default Off.

### 3. Hold before execution

- [x] `FinancialCopilotWorkflowDefinition`: for `fund_portfolio` / `fund_holders` frames with a fund/symbol slot, when
      Enforced and count ≥ limit, raise the hold to `1 × m` (same block shape as the gauge hold). Fail open on count
      errors.

### 4. Settlement

- [x] `AiFacadeBillingHook.FinalizeAsync`: after the fixed fund amount, apply the decision (Enforced: multiply +
      `AuditDescription`; Shadow: log `FundFairUseWouldMultiply`); pass `AuditDescription` through
      `UsageCommitCommand` to the ledger row.
- [x] `UsageAccountingResult.FundFairUseNote` (optional) set in Enforced only.
- [x] Count failure → normal price, warning log + counter `fund_fair_use_count_failed`.

### 5. Plan limits seed

- [x] `PlanCapabilityRow` seed: Free 2, Plus 5, Pro 10 (`v1`), no Max row; migration `Feature185FundFairUseLimits`
      (data only) on `BillingDbContext`.
- [~] Check the admin plan-features form shows and saves the new rows (no UI change expected): the rows use the existing admin upsert path; not clicked through in a browser.

### 6. Presentation

- [x] Telegram `AppendUsage`: note on its own line after the usage line.
- [x] Web/phone: map `usage.fundFairUseNote` in `lib/chat/assistant-block-mapper.ts`; muted note under the fund
      portfolio and fund holders cards (`/chat` and `/m`).
- [x] Month-chip endpoint: Information log with actor and fund id.

### 7. Docs

- [x] `docs/billing-and-credits-domain.md`: "Fund fair use" section; `docs/authorization-and-plan-entitlements.md`: the
      new plan feature.
- [~] `specs/README.md` entry done; `CHANGELOG.md` `[Unreleased]` Persian line — held back until Mode is Enforced in
      production (Shadow is invisible to users).
- [x] `specs/backlog.md`: tiered multiplier, sidebar counter, Max hard cap.

## Tests

- [x] Unit: `FundFairUsePolicy` table tests (limit null, n < limit−1, n = limit−1, n = limit, n > limit, m bounds),
      note texts, Tehran day edges (23:59 / 00:01, AC-5).
- [x] Unit: catalog consistency (AC-12).
- [x] Unit: `AiFacadeBillingHook` Off / Shadow / Enforced settlement, audit description, fail-open (AC-1, 2, 9, 10).
- [x] Integration (PostgreSQL): counter query with refunds, free statuses, other accounts, day boundary (AC-3, 4, 5);
      Max without row (AC-7); hold raise with short balance → insufficient credit, no charge (AC-6).
- [x] Telegram renderer and frontend Vitest for the note (AC-11).

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [x] `dotnet ef migrations has-pending-model-changes --context BillingDbContext` reports no pending model changes.
- [x] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no type error beyond `specs/test-baseline.md`.
- [x] Acceptance criteria AC-1 to AC-12 checked; AC-13 is the owner's after release.
- [x] Reference docs updated.
- [~] CHANGELOG line added when Enforced is turned on (see §7).
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.

## Implementation Notes (2026-12-06)

- Deviation: `FundFairUsePolicy` lives in `FinancialCopilot.Application` (`AI/Orchestration/FundFairUse/`) next to the
  fund billing policies whose statuses it counts, not in `FinancialCopilot.Billing`, which does not reference the
  Application layer. `TehranCalendarDay` is in Billing; the reader and options are in Infrastructure (`Billing/FundFairUse.cs`).
- A multiplied charge whose hold was not raised in time (two fund turns at once) raises it at settlement without
  releasing the reservation; on a short balance the answer keeps its normal price (logged).
- Verification: unit 185 tests (21) and integration 185 tests (7) green; full `dotnet test` Release: no failure outside
  the failures of a clean `origin/develop` worktree run in the same container (44 environment failures, same set);
  architecture tests 45/45; `has-pending-model-changes` clean for `BillingDbContext`; Vitest: the 3 failing tests
  (quarterly table, product trend, fa-terminology) and 3 browser suites fail identically on develop; typecheck 37 errors
  = baseline; ESLint clean on touched files.
