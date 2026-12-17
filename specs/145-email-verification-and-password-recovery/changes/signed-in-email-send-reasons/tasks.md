# Tasks: Clear Persian reason when a signed-in email request sends nothing

Status: Gate A: Approved by Kamran on 2026-12-17 (option "Signed-in forms only") — Gate B: Approved by Kamran on 2026-12-17 (card "Approve plan (Gate B)") — implemented

## Feature Folder

`145-email-verification-and-password-recovery/changes/signed-in-email-send-reasons`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Read `user-story.md` and its references.

## Implementation Tasks

### 1. Backend

- [x] `EmailSendOutcome` (Sent, Throttled, DeliveryFailed, Skipped) returned by `IssueEmailTokenAndSendAsync`; register / resend / forgot-password ignore it.
- [x] `EnrollEmailAsync`: owned address → throw `EmailAlreadyRegistered()` (409); Throttled → `email-request-throttled` (429); DeliveryFailed → `email-delivery-failed` (503).
- [x] `RequestEmailChangeAsync`: same mapping (own current address stays silent 202).
- [x] `AuthController`: no change beyond what `ProblemFor` already does (status + `errors/<code>` type); keep the 202 body.

### 2. Frontend

- [x] `profile-panel.tsx` `enrollmentFailure`: map 409/429/503 codes to the FR-4 texts; success text of FR-5.
- [x] `profile-editor.tsx` `failureText` / change-email success: same texts (shared constants in one module, not duplicated).

## Tests

- [x] `NativeEnrollmentIntegrationTests`: rewrite `Enrollment_ForAnotherAccountsAddress_…` (now 409, still nothing stored/sent) and `Enrollment_RepeatedInsideCooldown_…` (now 429); add SMTP-failure → 503 with the fake sender throwing `EmailDeliveryException`.
- [x] Email-change endpoint: 409 / 429 / 503 cases.
- [x] Public flows unchanged: register and forgot-password for an owned address still 202.
- [x] Vitest for the profile cards' messages per problem code.

## Definition Of Done

- [x] Touched integration/unit suites green (cloud container per `docs/handoff.md`; full solution run on owner's PC if needed); no failure outside `specs/test-baseline.md`.
- [x] `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; typecheck adds no error.
- [x] Acceptance criteria checked (AC-5 sign-up was already 409 before; forgot-password stays 202).
- [x] `CHANGELOG.md` `[Unreleased]` Persian «Changed» line.
- [x] PR to `develop`.

## Notes

- Deviation: enrolling the account's own unconfirmed address sends a fresh link (instead of 409 "another account"); own confirmed address stays a silent 202. Unreachable for most users (the card shows only while unconfirmed).
- Re-registering an owned address already answered 409 before this change (public register was never generic); not changed here.
- Verified: integration NativeEnrollment/ClosedRegistration/OwnedIdentityEndpoint 38/38, unit TelegramMiniApp 34/34, frontend vitest (new + account-enrollment) 22/22, eslint on touched files, `npm run build` green. Full solution not run (cloud container).
