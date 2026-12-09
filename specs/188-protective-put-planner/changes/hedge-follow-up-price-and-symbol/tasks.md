# Tasks: Hedge follow-up reads «روی قیمت» and the hedge's own symbol (BUG-139)

Status: Gate A and Gate B approved by Kamran on 2026-12-09 (one approval, «تایید», for the concise fix below; no design change to Feature 188)

## Feature Folder

`188-protective-put-planner/changes/hedge-follow-up-price-and-symbol`

## Layers / Area

backend · AI / Options

## Discovery

Production, 2026-12-09 11:01–11:03 Tehran, one user:

1. «پوشش ریسک اخابر» → the holding question (correct).
2. «2000000 سهم روی قیمت 99 تومان» → «همهٔ عددهای پیام خوانده نشد». `OptionHedgeIntentRules.Read` placed a money amount as the
   entry price only after `EntryCues` («میانگین»، «ورود»، «خرید»). With a holding already read, «۹۹ تومان» fell to the
   unplaced-number branch. «روی» was not a filler either.
3. «2 میلیون سهم اخابر قیمت خرید 99 تومان» → a TahlilApp post. Not a hedge question by itself (no hedge, put or loss-target
   word); `TryMatchFollowUp` needs zero leftover tokens and «اخابر» was left over; `TryMatchSymbolAnswer` only applies when
   the active hedge has no underlying.

## Fix (no design change)

- A money amount right after «قیمت» / «price», once a holding is read, is the entry price. Without a holding the old reading
  (the amount is the holding) stays.
- «روی» is a filler.
- `OptionHedgeIntentRules.TryMatchFollowUpNaming(message, underlying)`: a follow-up whose leftover is exactly the active
  hedge's underlying (by `PersianSymbolNormalizer`) is a follow-up; another symbol, or no hedge input, is not. The dialogue
  gate (`TryMatchHedgeFollowUpAsync`) uses it when the plain follow-up does not match.

## Acceptance Criteria

- AC-01 «2000000 سهم روی قیمت 99 تومان» as a follow-up reads 2,000,000 shares and entry price 99 toman, no problem.
- AC-02 «قیمت ۵۰ میلیون تومان» without a holding is still the holding amount.
- AC-03 «2 میلیون سهم اخابر قیمت خرید 99 تومان» after a hedge on اخابر is a follow-up with both inputs.
- AC-04 The same message naming another symbol, «نوسان اخابر» and «اخابر» alone are not follow-ups of that hedge.

## Implementation Tasks

- [x] 1. Entry price after «قیمت» with a holding; «روی» filler (`OptionHedgeChat.cs`).
- [x] 2. `TryMatchFollowUpNaming` and its use in the dialogue gate (`ConversationTaskStateContracts.cs`).
- [x] 3. Unit tests for AC-01..AC-04 (`OptionHedge188UseCaseAndChatTests`).
- [x] 4. `specs/bugs.md` row BUG-139.
- [x] 5. «صندوق» is a filler, so «۷۵۰۰۰ واحد صندوق اهرم خریدم به قیمت ۱۱۵۰۰۰ میخوام بیمه کنم» names اهرم (owner approved
      2026-12-09, «بله اضافه کن»).

## Definition Of Done

- [x] Hedge unit tests green except the pre-existing CRLF failure of `TheText_OpensWithTheVerdict_ThenThePlanAndTheDrops_WithoutTheZeroPriceLoss`
      (fails the same way without this change in a Windows worktree: the composed text ends lines with `\r`).
- [x] Full unit suite (Release, Windows worktree): 7,732 passed, 10 failed; all failures are outside hedge parsing
      (141 UAT authorization, Telegram 088/143/191/197, Telegram channel monthly report, and the CRLF case above). The same
      tests fail without this change, 7 to 10 of them per run (order/time dependent), so none is caused by this fix.
- [ ] Not released; the owner decides the release.
