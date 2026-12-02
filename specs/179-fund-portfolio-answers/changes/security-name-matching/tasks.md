# Tasks: Fund Import Security Name Matching (BUG-092)

Status: Gate A and Gate B: Approved by Kamran on 2026-12-02

## Feature Folder

`179-fund-portfolio-answers/changes/security-name-matching`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (Feature 179 released in v1.48.0).
- [x] Read `user-story.md`, requirement 10 of Feature 179 and the catalog adapter.
- [x] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

### 1. Matching rule

- [x] 1.1 `FundSecurityName.CompactKey` in the Domain.
- [x] 1.2 `FundSecurityMatchIndex` in the Application: steps, one-security grouping, preferred row.
- [x] 1.3 `IFundSecurityCatalog.MatchExactAsync` renamed `MatchAsync`; the use case calls it.
- [x] 1.4 `EfCoreFundSecurityCatalog` loads active rows plus inactive ordinary-share rows with their market code and delegates matching; the picker still searches active rows only.
- [~] 1.5 Findings of the owner's second query recorded in `user-story.md`, and the rule adjusted if they show another cause. *Deferred: released without the query on the owner's decision (2026-12-02); AC-05 decides whether it is still needed.*

### 2. Records

- [x] 2.1 BUG-092 in `specs/bugs.md`; requirement 10 of `specs/179-fund-portfolio-answers/user-story.md` points to this change.
- [x] 2.2 `CHANGELOG.md` line under `[Unreleased]` → `### Fixed`.

## Tests

- [x] Unit: `FundSecurityMatch092Tests` (production rows, Ahrom names, boards, ambiguity, inactive rows, company names, compact key).
- [x] Existing Feature 179 unit and integration tests green.

## Definition Of Done

- [~] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`. *2026-12-02: unit 5,925/5,931 and architecture 41/41. Outside the baseline only timeouts on a loaded machine that change between runs: a regex timeout in `TelegramMonthlyReportRecognizer133Tests` and the PNG render of `TelegramAssistantResponseRenderer089Tests` (1 min 17 s); neither touches the fund import.*
- [x] Acceptance criteria AC-01 – AC-04 checked; AC-05 by the owner after release.
- [x] Reference docs updated (Feature 179 requirement 10).
- [x] `CHANGELOG.md` line under `[Unreleased]`.
