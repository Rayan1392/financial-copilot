# Tasks: Fair-Use Limit For Fund Questions

Status: Gate B: Approved by Kamran on 2026-12-06 (decision card «تأیید با تغییر»: daily limits Free 2, Plus 5, Pro 10, 3 credits per answer past the limit, Max unlimited with no deduction)

## Feature Folder

`185-fund-fair-use`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [ ] The features in `Depends On` are done (their `tasks.md` definition of done is ticked).
- [ ] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [ ] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

One PR to `develop`, Mode `Off` by default, so merging changes nothing until the switch is set.

### 1. Billing policy (domain, no I/O)

- [ ] `FinancialCopilot.Billing/FairUse/FundFairUsePolicy.cs`: `CountedStatuses`, `CapabilityCode =
      "FundQuestions.FairUseDaily"`, `FundFairUseMode` (Off/Shadow/Enforced), `Decide(countToday, limit?, multiplier,
      fixedCredits)` → `FundFairUseDecision(Ordinal, Limit, Multiplied, Credits, NoteKind)`; validation 1 ≤ m ≤ 10.
- [ ] Persian note composer (near-limit / last / over-limit), Persian digits, numbers from the decision.
- [ ] Shared Tehran-day helper (`TehranCalendarDay.Range(utcNow)`) in Billing; `TelegramMembershipService.GetTehranDay`
      uses it (no behaviour change).

### 2. Port and adapter (Infrastructure)

- [ ] Port `IFundFairUseCounter` in Billing: `CountTodayAsync(accountId, utcNow)` and `GetDailyLimitAsync(account)`.
- [ ] EF adapter: one query on `billing_usage_ledger_entries` (Charge, status in set, Tehran day, no Refund with
      `RelatedEntryId` = id); limit via `PlanCapabilityService.GetLimitAsync` (effective plan incl. TahlilApp windows).
- [ ] `FundFairUseOptions` (`Billing:FundFairUse:Mode`, `Multiplier`), validated on start, logged at startup; env
      variables documented in `docker-compose.yml` / deployment docs with default Off.

### 3. Hold before execution

- [ ] `FinancialCopilotWorkflowDefinition`: for `fund_portfolio` / `fund_holders` frames with a fund/symbol slot, when
      Enforced and count ≥ limit, raise the hold to `1 × m` (same block shape as the gauge hold). Fail open on count
      errors.

### 4. Settlement

- [ ] `AiFacadeBillingHook.FinalizeAsync`: after the fixed fund amount, apply the decision (Enforced: multiply +
      `AuditDescription`; Shadow: log `FundFairUseWouldMultiply`); pass `AuditDescription` through
      `UsageCommitCommand` to the ledger row.
- [ ] `UsageAccountingResult.FundFairUseNote` (optional) set in Enforced only.
- [ ] Count failure → normal price, warning log + counter `fund_fair_use_count_failed`.

### 5. Plan limits seed

- [ ] `PlanCapabilityRow` seed: Free 2, Plus 5, Pro 10 (`v1`), no Max row; migration `Feature185FundFairUseLimits`
      (data only) on `BillingDbContext`.
- [ ] Check the admin plan-features form shows and saves the new rows (no UI change expected).

### 6. Presentation

- [ ] Telegram `AppendUsage`: note on its own line after the usage line.
- [ ] Web/phone: map `usage.fundFairUseNote` in `lib/chat/assistant-block-mapper.ts`; muted note under the fund
      portfolio and fund holders cards (`/chat` and `/m`).
- [ ] Month-chip endpoint: Information log with actor and fund id.

### 7. Docs

- [ ] `docs/billing-and-credits-domain.md`: "Fund fair use" section; `docs/authorization-and-plan-entitlements.md`: the
      new plan feature.
- [ ] `specs/README.md` entry; `CHANGELOG.md` `[Unreleased]` Persian line — held back until Mode is Enforced in
      production (Shadow is invisible to users).
- [ ] `specs/backlog.md`: tiered multiplier, sidebar counter, Max hard cap.

## Tests

- [ ] Unit: `FundFairUsePolicy` table tests (limit null, n < limit−1, n = limit−1, n = limit, n > limit, m bounds),
      note texts, Tehran day edges (23:59 / 00:01, AC-5).
- [ ] Unit: catalog consistency (AC-12).
- [ ] Unit: `AiFacadeBillingHook` Off / Shadow / Enforced settlement, audit description, fail-open (AC-1, 2, 9, 10).
- [ ] Integration (PostgreSQL): counter query with refunds, free statuses, other accounts, day boundary (AC-3, 4, 5);
      Max without row (AC-7); hold raise with short balance → insufficient credit, no charge (AC-6).
- [ ] Telegram renderer and frontend Vitest for the note (AC-11).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes --context BillingDbContext` reports no pending model changes.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no type error beyond `specs/test-baseline.md`.
- [ ] Acceptance criteria AC-1 to AC-12 checked; AC-13 is the owner's after release.
- [ ] Reference docs updated.
- [ ] CHANGELOG line added when Enforced is turned on (see §7).
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
