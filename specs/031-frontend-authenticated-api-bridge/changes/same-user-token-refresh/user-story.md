# Same-user token refresh keeps the page (BUG-150)

## Feature Folder   `031-frontend-authenticated-api-bridge/changes/same-user-token-refresh`
## Layers / Area    frontend · Authentication
## Priority         P1
## Complexity       S
## Depends On       None
## References       `specs/bugs.md` (BUG-129, BUG-150), `src/frontend/src/components/app/auth-sync.tsx`, `src/frontend/src/integrations/financial-copilot/auth.ts`, `src/backend/FinancialCopilot.Infrastructure/Authentication/OwnedIdentityOptions.cs` (`AccessTokenMinutes` = 15)

## Story

As a signed-in user who leaves Sapio open, I want the page to stay as it is when my sign-in is renewed in the
background, so that what I am reading does not disappear and reload every few minutes.

## Context

The access token lives 15 minutes. A request made in the last 30 seconds of its life (the 60-second in-app message
poll is enough) refreshes it from the cookie. `applySession` then fires `financial-copilot-auth-changed`, and
`AuthSync` runs `queryClient.resetQueries()` and `router.invalidate()`: every cached result is dropped, every
section goes back to its loading state and all route data is read again. About every 14.5 minutes the whole page
looks like it reloaded (owner report 2026-12-13). The service worker and the «نسخه جدید آماده است» prompt are not
involved; they reload only after the user presses the button.

## Scope

- The auth-changed event says whether the session's identity changed. Identity = user id, tenant id, roles and
  permissions read from the token (no token = signed out).
- `AuthSync` resets queries and invalidates the router only when the identity changed: sign-in, sign-out, another
  account, or changed roles/permissions. A refresh for the same identity does nothing.
- BUG-129 behaviour stays: on a real identity change a query in flight still gets its data.

## Out Of Scope

- Token lifetime, refresh timing, polling intervals, service worker and update prompt.

## Acceptance Criteria

- [x] A token refresh that returns the same user, tenant, roles and permissions leaves cached query data in place and
      does not refetch the queries on screen or invalidate the router.
- [x] Sign-in (no token → token), sign-out (token → none) and a different user still drop the previous session's
      cached results (existing `auth-sync.test.tsx` cases keep passing).
- [x] A change of roles or permissions for the same user still resets.
- [x] The first refresh in a new tab (no token in this tab yet) still counts as sign-in.

## Assumptions

- Data shown to a user depends only on the identity above; a same-identity refresh needs no reread. Plan/credit data
  already has its own refetch paths (polls, focus refetch).
