# Tasks: Same-user token refresh keeps the page (BUG-150)

Status: Gate A: Approved by Kamran on 2026-12-13 — plan proposed, Gate B not approved

## Feature Folder

`031-frontend-authenticated-api-bridge/changes/same-user-token-refresh`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] Read `user-story.md` and BUG-129 in `specs/bugs.md`.

## Implementation Tasks

### 1. Auth module (`src/frontend/src/integrations/financial-copilot/auth.ts`)

- [ ] Add `sessionIdentityKey(token)` (user id, tenant id, sorted roles, sorted permissions; `null` without a valid token).
- [ ] `applySession` / `clearSession` compute the key before and after and dispatch the auth-changed event as a
      `CustomEvent` with `detail: { identityChanged: boolean }`.
- [ ] `subscribeToAuthChanges(listener)` passes `{ identityChanged }` to the listener; an event without detail (other
      dispatchers, old tests) counts as changed.

### 2. AuthSync (`src/frontend/src/components/app/auth-sync.tsx`)

- [ ] Return early when `identityChanged` is false; otherwise keep `resetQueries()` + `router.invalidate()`.
- [ ] Update the doc comment with the reason (BUG-150).

## Tests

- [ ] `auth-sync.test.tsx`: same-identity event keeps cached data and does not refetch; identity-changed event still
      resets (existing two cases unchanged).
- [ ] `auth.ts` unit test: refresh with same claims → `identityChanged: false`; different user, sign-out, no previous
      token, changed role → `true`.

## Definition Of Done

- [ ] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type
      error beyond `specs/test-baseline.md`.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] `specs/bugs.md` BUG-150 status updated.
- [ ] Persian line under `## [Unreleased]` → `Fixed` in `CHANGELOG.md`.
