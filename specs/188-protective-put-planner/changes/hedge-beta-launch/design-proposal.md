# Change: protective put hedge as a «تازه / آزمایشی» feature at 3 credits (Feature 188)

Status: **Approved** — Gates A and B together, by the owner on 2026-12-08 (card «تأیید طرح و برنامه»); OQ-434 as proposed.

## Feature Folder   `188-protective-put-planner/changes/hedge-beta-launch`
## Layers / Area    backend · frontend · Billing · AI (question catalog)
## Priority         P1
## Complexity       S
## Depends On       188-protective-put-planner (part B, investor-centric answer, released in v1.71.0)
## References       src/backend/FinancialCopilot.Application/AI/Orchestration/AskableQuestions/*, src/backend/FinancialCopilot.Application/AI/Orchestration/OptionAnalytics/OptionAnalyticsCapabilityExecutors.cs (OptionAnalyticsBillingPolicy), src/frontend/src/components/app/new-chat-home.tsx, src/frontend/src/components/mobile/question-catalog-sheet.tsx, src/frontend/src/lib/options-guide/content.ts, specs/open-questions.md (OQ-196, OQ-350)

## Request (Kamran, 2026-12-08)

«بخش پوشش ریسک اختیار را هم بعنوان امکان تازه با تگ آزمایشی اضافه کن. در تغییرات نسخه بیار. اعتباری که برای این
بخش کسر میشه از 1 اعتبار به 3 اعتبار افزایش بده» and «در طراحی موبایل هم متناسب اضافه کن» (with a screenshot of the
desktop topic chips «صندوق‌ها آزمایشی تازه», «سهامداران تازه», …).

## Findings

- The new-chat topic chips (desktop) and the question sheet (mobile) come from the askable question catalog
  (Feature 183). «تازه» is per question (`addedOn`, 30 days); «آزمایشی» is per topic (`experimentalNote`).
- The hedge is not in the catalog. Its natural topic «اختیار معامله» is hidden in prod: all its questions follow
  `OptionAnswers:StarterCardEnabled` (OQ-350), which is off. Marking that topic would also mark the other option
  answers as experimental.
- Billing: `OptionAnalyticsBillingPolicy` charges 1 credit for every option analytics answer, the hedge included
  (status `OptionHedgeAnswered`, only when a hedge with contracts exists).
- Mobile: the question sheet already shows «تازه» and «آزمایشی» beside each topic heading, but the sticky jump chips at
  the top of the sheet show titles only.

## Design

- **D1 Catalog.** A new topic `hedge`, «پوشش ریسک», ordered right after «صندوق‌ها», with the «آزمایشی» note
  «موتور پوشش ریسک تازه است؛ ارقام برای روز سررسید است و پیش از خرید، دفتر سفارش را ببینید.» One question
  «پوشش ریسک سهام [نماد] با اختیار فروش» (slot: symbol, example وبملت, `addedOn` 2026-12-08, so «تازه» for 30 days).
  It follows only the hedge switch (`OptionAnalytics:HedgeEnabled`), not the option starter card.
- **D2 Desktop.** Icon `ShieldCheck` and the gold tone for the new topic; the chip then shows «پوشش ریسک تازه» with the
  «آزمایشی» badge like «صندوق‌ها» in the screenshot.
- **D3 Mobile.** The sheet's jump chips get the same marks in compact form: a small «تازه» word and the gold
  «آزمایشی» badge inside the chip; the topic heading keeps its marks and the note.
- **D4 Credits.** A hedge answer costs **3 credits** (other option answers stay 1). Clarifications and answers
  without a hedge stay free. The charge stays one fixed tier, so the hold is raised to 3 before settling.
- **D5 Release notes.** CHANGELOG `[Unreleased]` Added line: the hedge as a new experimental feature, with the
  3-credit price. The options guide's «در ساپیو» paragraph is updated to the v2 answer and states the price.

## Out of scope

Symbol-menu badge on «پوشش ریسک X», Telegram help text, any engine or answer change.

## Open questions

| OQ | Question | Proposal |
|---|---|---|
| OQ-434 | Where the hedge appears as «تازه/آزمایشی» | a separate «پوشش ریسک» topic (D1), not the hidden «اختیار معامله» topic |

## Acceptance criteria

- AC-1 With the hedge switch on, the catalog lists topic `hedge` with the experimental note and one question marked new; with it off, the topic is absent.
- AC-2 Desktop chip and mobile jump chip show «تازه» and «آزمایشی» for the topic (component tests).
- AC-3 A hedge answer settles at 3 credits; option contract/volatility/scenario/screen answers stay at 1 (unit tests).
- AC-4 CHANGELOG `[Unreleased]` has the Persian Added line.

## Plan

1. Backend: topic + question in `AskableQuestionCatalogContent`; `OptionAnalyticsBillingPolicy` hedge tier 3; tests (catalog, billing, executor settle).
2. Frontend: icon/tone, mobile jump-chip marks, guide paragraph; tests.
3. CHANGELOG, docs (`docs/option-hedge-optimizer.md` billing), run hedge/catalog/billing unit tests and frontend tests.
4. PR into develop; merge on your pick; ships in the release after v1.74.0.
