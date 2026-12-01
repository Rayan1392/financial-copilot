# Replace the obsolete Free-credit cooldown promise

Status: Gate A: Approved by the owner on 2026-12-01

## Discovery

The frontend function `formatSubscriptionCooldownDeniedMessage` currently formats the cooldown end as a Jalali date and Tehran time, then says that the Free plan will activate with the configured Free-credit allowance. Its unit test locks in that copy. Feature 139's current policy grants Free credits once, so the message can promise a new grant that the user is not eligible to receive.

The API already returns a typed subscription-cooldown denial; no billing rule, API contract, or credit eligibility behavior needs to change. The correction belongs in the shared frontend denial-message formatter.

## Proposed design

Replace the scheduled Free-plan activation claim with a fixed Persian explanation that the expired subscription prevents sending questions and directs the user to the SapioAI pricing page for subscription purchase or extra credits:

> اشتراک شما به پایان رسیده است و در حال حاضر نمی‌توانید پرسشی ارسال کنید. برای خرید اشتراک یا تهیه اعتبار اضافه، [مشاهده طرح‌ها و خرید](https://tahlilapp.com/sapio#pricing).

Do not include the cooldown date/time or a future Free-credit amount in this denial message. Keep the existing cooldown error classification and API response unchanged. Use a Markdown link so the existing chat renderer presents a clickable destination.

## Scope

- Frontend only: update `src/frontend/src/lib/subscription-cooldown.ts` and align the existing focused expectations in `src/frontend/src/lib/__tests__/subscription-cooldown.test.ts` with the approved copy.
- Record the defect as BUG-076 in `specs/bugs.md`.
- No backend, database, billing-policy, or URL configuration changes.

## Acceptance criteria

- A subscription-cooldown denial no longer says the Free plan will activate or displays a future credit allowance/date.
- The denial provides the pricing link `https://tahlilapp.com/sapio#pricing` with clear wording for subscription purchase and extra-credit purchase.
- The denial remains identifiable as a subscription-cooldown message by existing frontend recovery logic.
- Invalid or missing cooldown timestamps do not change the purchase guidance.

## Implementation and verification plan

After Gate A approval, prepare the concise implementation task list. After Gate B approval, update the formatter, align the existing focused copy expectations, and inspect the resulting Persian copy and Markdown link. No test or type-check run is included in this request.

## Deviation found before the release (2026-12-01)

The Markdown link would not have worked: `ChatErrorNotice` (desktop) and `ChatErrorCard` (mobile) show the denial as plain text, so the user would have read the raw `[…](https://…)`. The owner was asked and chose «لینک را درست کن، بعد منتشر کن». The text now ends with «طرح‌ها را ببینید.» without an address, and both components show a real link «مشاهده طرح‌ها و خرید» to `https://tahlilapp.com/sapio#pricing` for this denial only. Decision D-Q6 of Feature 153 (text-only purchase guidance) stays for every other message.

## Risks and open questions

- The link opens the SapioAI pricing section; checkout availability depends on the destination page.
- None identified for the API or credit ledger because this proposal changes presentation only.
