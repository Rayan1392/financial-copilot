# User Story: Help assistant sends buyers to TahlilApp's Sapio plans (BUG-153)

## Feature Folder

`194-help-assistant/changes/purchase-guidance`

## Layers / Area

Layers: backend | frontend
Area: AI | Telegram | Billing

## Priority

P1

## Complexity

S

## Depends On

194-help-assistant, 197-telegram-support-assistant, 186-product-guide

## References

- `specs/194-help-assistant/changes/purchase-guidance/design-proposal.md` (approved 2026-12-14)
- `src/backend/FinancialCopilot.Application/AI/ProductGuide/ProductGuideContent.cs` (section `credit`)
- `src/backend/FinancialCopilot.Application/AI/HelpAssistant/HelpAssistantPrompt.cs`, `HelpFixedAnswers.cs`
- `src/backend/FinancialCopilot.Application/AI/HelpAssistant/TelegramSupport/TelegramHelpAnswerRenderer.cs`
- `src/frontend/src/lib/external-links.ts` (D-Q6 in spec 153: purchase link waited for a confirmed destination)
- Live plans: https://tahlilapp.com/sapio#pricing (read 2026-12-14)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user who wants to buy credit,
I want the help assistant (web panel and @SapioAI_Support on Telegram) to tell me where and how to buy and which plans exist,
so that I reach TahlilApp's Sapio plans instead of a Sapio profile page where nothing can be bought.

## Context

On 2026-12-14 a user wrote «خواستم اعتبار بخرم» to @SapioAI_Support and was told to buy from «پروفایل حساب»
(sapioai.ir/profile). The owner: purchases happen on https://tahlilapp.com/sapio, by choosing a plan, paying, then
signing in to Sapio; the answer must introduce the plans.

## Scope

- One owner `TahlilAppPurchase` (plans URL, label, four plans, steps).
- Guide section `credit` rewritten; Telegram/Bale Mini App sections point to it.
- The plans URL is the one outside address the guide and helper may link (`ProductGuideRoutes.External`).
- Fixed starter answer for buying credit rewritten.
- Telegram renderer, web help panel and `/guide` open that link as an outside page.

## Out Of Scope

- Any purchase flow inside Sapio; the chat (F186) guide answer's text-only links; reconciling the Free plan's credits
  (page 25, code seed 250) — the guide states what the page says.

## Acceptance Criteria

- AC-1: Guide section `credit` lists the four steps (TahlilApp Sapio page, «پلن‌ها و قیمت», pay, sign in with the
  TahlilApp account) and every plan with price and credits; it no longer says purchases are in «پروفایل حساب».
- AC-2: The helper corpus knows `https://tahlilapp.com/sapio#pricing` with label «پلن‌ها و خرید اشتراک در تحلیل‌اپ»;
  the prompt tells the model to link it first for purchase questions; Parse keeps it in pagePaths and still rejects
  any other address.
- AC-3: The fixed answer «اعتبار چطور کم می‌شود و از کجا اعتبار بخرم؟» gives the steps and plans and links the plans
  page first.
- AC-4: Telegram renders the plans link as itself (not prefixed with sapioai.ir); the web panel and `/guide` open it in
  a new tab.

## Assumptions

- Prices change rarely; when they do, `TahlilAppPurchase.Plans` is the one place to edit.
