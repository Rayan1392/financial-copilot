# Tasks: Same-user token refresh keeps the page (BUG-150)

Status: Gate A: Approved by Kamran on 2026-12-13 — Gate B: Approved by Kamran on 2026-12-13 — implemented

## Feature Folder

`031-frontend-authenticated-api-bridge/changes/same-user-token-refresh`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Read `user-story.md` and BUG-129 in `specs/bugs.md`.

## Implementation Tasks

### 1. Auth module (`src/frontend/src/integrations/financial-copilot/auth.ts`)

- [x] Add `sessionIdentityKey(token)` (user id, tenant id, sorted roles, sorted permissions; `null` without a valid token).
- [x] `applySession` / `clearSession` compute the key before and after and dispatch the auth-changed event as a
      `CustomEvent` with `detail: { identityChanged: boolean }`.
- [x] `subscribeToAuthChanges(listener)` passes `{ identityChanged }` to the listener; an event without detail (other
      dispatchers, old tests) counts as changed.

### 2. AuthSync (`src/frontend/src/components/app/auth-sync.tsx`)

- [x] Return early when `identityChanged` is false; otherwise keep `resetQueries()` + `router.invalidate()`.
- [x] Update the doc comment with the reason (BUG-150).

## Tests

- [x] `auth-sync.test.tsx`: same-identity event keeps cached data and does not refetch; identity-changed event still
      resets (existing two cases unchanged).
- [x] `auth.ts` unit test: refresh with same claims → `identityChanged: false`; different user, sign-out, no previous
      token, changed role → `true`.

## Definition Of Done

- [x] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type
      error beyond `specs/test-baseline.md`.
- [x] Acceptance criteria in `user-story.md` all checked.
- [x] `specs/bugs.md` BUG-150 status updated.
- [x] Persian line under `## [Unreleased]` → `Fixed` in `CHANGELOG.md`.
