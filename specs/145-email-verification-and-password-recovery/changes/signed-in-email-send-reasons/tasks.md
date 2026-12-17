# Tasks: Clear Persian reason when a signed-in email request sends nothing

Status: Gate A: Approved by Kamran on 2026-12-17 (option "Signed-in forms only") — plan proposed, Gate B not approved

## Feature Folder

`145-email-verification-and-password-recovery/changes/signed-in-email-send-reasons`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] Read `user-story.md` and its references.

## Implementation Tasks

### 1. Backend

- [ ] `EmailSendOutcome` (Sent, Throttled, DeliveryFailed, Skipped) returned by `IssueEmailTokenAndSendAsync`; register / resend / forgot-password ignore it.
- [ ] `EnrollEmailAsync`: owned address → throw `EmailAlreadyRegistered()` (409); Throttled → `email-request-throttled` (429); DeliveryFailed → `email-delivery-failed` (503).
- [ ] `RequestEmailChangeAsync`: same mapping (own current address stays silent 202).
- [ ] `AuthController`: no change beyond what `ProblemFor` already does (status + `errors/<code>` type); keep the 202 body.

### 2. Frontend

- [ ] `profile-panel.tsx` `enrollmentFailure`: map 409/429/503 codes to the FR-4 texts; success text of FR-5.
- [ ] `profile-editor.tsx` `failureText` / change-email success: same texts (shared constants in one module, not duplicated).

## Tests

- [ ] `NativeEnrollmentIntegrationTests`: rewrite `Enrollment_ForAnotherAccountsAddress_…` (now 409, still nothing stored/sent) and `Enrollment_RepeatedInsideCooldown_…` (now 429); add SMTP-failure → 503 with the fake sender throwing `EmailDeliveryException`.
- [ ] Email-change endpoint: 409 / 429 / 503 cases.
- [ ] Public flows unchanged: register and forgot-password for an owned address still 202.
- [ ] Vitest for the profile cards' messages per problem code.

## Definition Of Done

- [ ] Touched integration/unit suites green (cloud container per `docs/handoff.md`; full solution run on owner's PC if needed); no failure outside `specs/test-baseline.md`.
- [ ] `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; typecheck adds no error.
- [ ] Acceptance criteria checked.
- [ ] `CHANGELOG.md` `[Unreleased]` Persian «Changed» line.
- [ ] PR to `develop`.
