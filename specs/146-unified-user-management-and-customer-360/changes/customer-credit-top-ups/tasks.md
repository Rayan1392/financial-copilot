# Tasks: Purchased top-ups on the admin user credit card

Status: Gate A: Approved by Kamran on 2026-12-17 — plan proposed, Gate B not approved

## Feature Folder

`146-unified-user-management-and-customer-360/changes/customer-credit-top-ups`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] Depends On features are done.
- [ ] Read `user-story.md` and its references.

## Implementation Tasks

### 1. Backend

- [ ] Add `AdminCustomerTopUpView` and `ActiveTopUpCredits` / `TopUps` to `AdminCustomerCreditView` (Application contracts, additive, defaults for existing callers).
- [ ] In `EfCoreAdminUserQueries.ReadCreditSectionAsync`, read the account's top-ups (left join purchase for `InvoiceId`, newest first, take 50), derive the effective status (Expired when past `ExpiresAtUtc`), sum active remainder, compute next expiry over periods + top-ups.

### 2. Frontend

- [ ] Extend `AdminCustomerCredits` type in `admin-client.ts`.
- [ ] In the «اعتبارها» card add the field and the paged top-up rows with Persian status labels (small helper for the label, unit-tested).

## Tests

- [ ] PostgreSQL integration test (Feature146 customer-360 suite): active, used-up and expired top-ups; invoice id; active sum; next expiry; spendable unchanged.
- [ ] Vitest: credit card renders field, rows and labels; empty case.

## Definition Of Done

- [ ] Backend Release build and the touched test classes green; no failure outside `specs/test-baseline.md`.
- [ ] `npm run lint`, `npm run test`, `npm run build` green in `src/frontend`; typecheck adds no new error.
- [ ] Acceptance criteria all checked.
- [ ] `specs/README.md` change entry; CHANGELOG `[Unreleased]` Persian line (admin-visible change).
- [ ] PR to `develop`.
