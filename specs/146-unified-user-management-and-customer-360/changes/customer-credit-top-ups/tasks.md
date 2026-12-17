# Tasks: Purchased top-ups on the admin user credit card

Status: Gate B: Approved by Kamran on 2026-12-17

## Feature Folder

`146-unified-user-management-and-customer-360/changes/customer-credit-top-ups`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On features are done.
- [x] Read `user-story.md` and its references.

## Implementation Tasks

### 1. Backend

- [x] Add `AdminCustomerTopUpView` and `ActiveTopUpCredits` / `TopUps` to `AdminCustomerCreditView` (Application contracts, additive, defaults for existing callers).
- [x] In `EfCoreAdminUserQueries.ReadCreditSectionAsync`, read the account's top-ups (left join purchase for `InvoiceId`, newest first, take 50), derive the effective status (Expired when past `ExpiresAtUtc`), sum active remainder, compute next expiry over periods + top-ups.

### 2. Frontend

- [x] Extend `AdminCustomerCredits` type in `admin-client.ts`.
- [x] In the «اعتبارها» card add the field and the paged top-up rows with Persian status labels (small helper for the label, unit-tested).

## Deviations

- Spent top-ups are listed with status `UsedUp` (decided in the backend, one owner of the rule); the stored row stays Active.
- The active top-up sum is taken over the 50 newest top-ups listed.

## Tests

- [x] PostgreSQL integration test (Feature146 customer-360 suite): active, used-up and expired top-ups; invoice id; active sum; next expiry; spendable unchanged.
- [x] Vitest: credit card renders field, rows and labels; empty case.

## Definition Of Done

- [x] Backend Release build and the touched test classes green; no failure outside `specs/test-baseline.md`.
- [x] `npm run lint`, `npm run test`, `npm run build` green in `src/frontend`; typecheck adds no new error.
- [x] Acceptance criteria all checked.
- [x] `specs/README.md` change entry; CHANGELOG `[Unreleased]` Persian line (admin-visible change).
- [ ] PR to `develop`.
