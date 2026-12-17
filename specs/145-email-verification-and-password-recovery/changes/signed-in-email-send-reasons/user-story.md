# User Story: Clear Persian reason when a signed-in email request sends nothing

## Feature Folder

`145-email-verification-and-password-recovery/changes/signed-in-email-send-reasons`

## Layers / Area

Layers: backend | frontend
Area: Authentication

## Priority

P1

## Complexity

S

## Depends On

None

## References

- `src/backend/FinancialCopilot.Infrastructure/Authentication/OwnedIdentityService.cs` (`EnrollEmailAsync`, `RequestEmailChangeAsync`, `IssueEmailTokenAndSendAsync`)
- `src/backend/FinancialCopilot.API/Controllers/AuthController.cs` (`POST credentials/email`, `POST credentials/email/change`, `ProblemFor`)
- `src/frontend/src/components/app/profile-panel.tsx` (`EmailEnrollmentCard`, `enrollmentFailure`)
- `src/frontend/src/components/app/profile-editor.tsx` («تغییر ایمیل», `failureText`)
- `tests/FinancialCopilot.IntegrationTests/NativeEnrollmentIntegrationTests.cs`
- Related: `specs/139-tahlilapp-session-exchange` (enrollment), `specs/200-telegram-mini-app`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a signed-in Sapio user (TahlilApp, Telegram Mini App or web),
I want to be told in Persian why a verification link was not sent,
so that I do not wait for an email that will never arrive.

## Business Context

2026-12-17 the owner entered an address in «تأیید نشانی ایمیل» from his Telegram-linked account and saw
«در صورت امکان استفاده از این نشانی، پیام تأیید ارسال شد…», but nothing was sent: prod logs showed
"Email enrollment request was not eligible" twice because the address already belonged to his separate web
account. SMTP (Zoho) worked. The generic answer exists to stop address enumeration, but on these two endpoints the
caller is already signed in and rate-limited, so the owner decided at Gate A (2026-12-17, card option
"Signed-in forms only") to show the real reason there, and keep the public forms (sign-up, resend verification,
forgot password) generic.

## Scope

- `POST /api/v1/auth/credentials/email` (enrollment) and `POST /api/v1/auth/credentials/email/change` return a
  problem response instead of the generic 202 when nothing is sent:
  - address already belongs to another account → 409 `email-already-registered` (existing code);
  - same address requested again inside the cooldown or over the hourly limit → 429 `email-request-throttled`;
  - SMTP delivery failed → 503 `email-delivery-failed`.
- The profile forms show a Persian text for each code.

## Out Of Scope

- Sign-up, resend verification and forgot-password stay generic (anti-enumeration).
- Merging two accounts that share a person (owner decision, not asked here).
- Email change to the account's own current address (stays a silent 202).
- The other user's "email field disabled" report (needs a screenshot/device first).

## Functional Requirements

1. `IssueEmailTokenAndSendAsync` reports what happened (sent, throttled, delivery failed, skipped) instead of
   returning nothing; public callers keep ignoring it.
2. `EnrollEmailAsync` and `RequestEmailChangeAsync` turn "address owned by another account", "throttled" and
   "delivery failed" into `OwnedIdentityException`s with the codes above. The existing log lines stay (no address
   in logs).
3. A delivery failure keeps the stored token row (so a retry within 60 s answers "throttled", not a second send).
4. Frontend texts:
   - `email-already-registered`: «این نشانی به حساب دیگری وصل است. با همان ایمیل و گذرواژه‌اش وارد شوید یا نشانی دیگری وارد کنید.»
   - `email-request-throttled` / any 429: «برای درخواست دوباره کمی صبر کنید و بعد دوباره تلاش کنید.»
   - `email-delivery-failed`: «ارسال ایمیل الان انجام نشد. چند دقیقه بعد دوباره تلاش کنید.»
   - `email-delivery-unavailable` (feature off): unchanged «ارسال ایمیل در حال حاضر در دسترس نیست.»
5. The success text stays as today but only appears when a message was actually handed to SMTP; it changes to
   «پیوند تأیید به این نشانی ارسال شد. پوشه‌های ناخواسته را نیز بررسی کنید.»

## Data / Schema

None. No migration, no configuration change.

## Acceptance Criteria

- [ ] AC-1 Signed-in enrollment of an address owned by another account → 409 `email-already-registered`, nothing stored or sent; the card shows the Persian text of FR-4.
- [ ] AC-2 Second enrollment of the same address inside 60 s → 429 `email-request-throttled`, no second message; Persian text shown.
- [ ] AC-3 SMTP failure → 503 `email-delivery-failed`; Persian text shown; the warning log stays.
- [ ] AC-4 Same three cases on «تغییر ایمیل».
- [ ] AC-5 Register, resend-verification and forgot-password responses are unchanged for all three cases.
- [ ] AC-6 Successful send still returns 202 and shows the new success text.

## Assumptions

- The rate limiter (`PublicAuthentication` / `AuthenticatedActor`) is enough protection against using these signed-in endpoints to probe addresses.
