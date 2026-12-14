# Tasks: Help assistant purchase guidance (BUG-153)

Status: Gate A: Approved by Kamran on 2026-12-14; Gate B: Approved by Kamran on 2026-12-14 (one card «تأیید طرح و پلن (Gate A و B)»)

## Feature Folder

`194-help-assistant/changes/purchase-guidance`

## Implementation Tasks

- [x] `TahlilAppPurchase` (Application/AI/ProductGuide): plans URL, label, plans as on the live page 2026-12-14, steps,
      `NotHere` sentence.
- [x] `ProductGuideRoutes.External` + `IsExternal`; `IsKnown` accepts it; route-file test unchanged (`Known` only).
- [x] `ProductGuideContent`: section `credit` rewritten (AC-1), Telegram/Bale Mini App lines use `NotHere`; version 2026-12-14.
- [x] `HelpAssistantPrompt`: purchase rule naming the plans URL; Parse allows that URL in text, rejects others (AC-2).
- [x] `HelpFixedAnswers`: buy-credit answer with steps and plans, paths [plans URL, /profile] (AC-3).
- [x] `TelegramHelpAnswerRenderer`: outside link kept as is; web panel and `/guide` open it in a new tab (AC-4).
- [x] Tests: `HelpPurchaseGuidanceTests` (5), `TelegramMiniApp200Tests` updated, vitest `help-assistant.test.tsx`.
- [x] `specs/bugs.md` BUG-153, CHANGELOG Fixed line.

## Definition Of Done

- [x] Unit tests green except the known baseline (Feature141 ×2) and `TelegramAssistantResponseRenderer089` ×2, which
      fail on clean develop in the cloud environment too.
- [x] Frontend: vitest green for touched files; `tsc` error count unchanged from develop (37, pre-existing).
