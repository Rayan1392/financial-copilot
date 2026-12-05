# User Story: «آزمایشی» mark for the funds topic

## Feature Folder   `183-askable-question-catalog/changes/funds-experimental-mark`
## Layers / Area    backend|frontend · AI
## Priority         P2
## Complexity       S
## Depends On       183-askable-question-catalog
## References       specs/183-askable-question-catalog/user-story.md, src/backend/FinancialCopilot.Application/AI/Orchestration/AskableQuestions/, src/frontend/src/components/app/new-chat-home.tsx, src/frontend/src/components/mobile/question-catalog-sheet.tsx

## Story

As a user of the empty chat page, I want to see that the funds questions are experimental, so that I do not take a
fund answer as complete while not every fund's portfolio is in Sapio yet.

## Scope

- An optional experimental note on a catalog topic; the funds topic has one.
- The catalog API returns it per topic.
- Web `/chat` chip row, the opened catalog, and the phone catalog sheet show «آزمایشی» and the note.

## Out Of Scope

Telegram `/ask`, the help reply, the phone sheet's jump chips, any per-fund coverage figure.

## Acceptance Criteria

- [x] AC-01: The funds topic, and only it, carries the note «پرتفوی همه‌ی صندوق‌ها هنوز وارد ساپیو نشده و پاسخ‌ها ممکن است کامل نباشند.»; a blank note is rejected.
- [x] AC-02: `GET /api/ai/v1/questions/catalog` returns `experimentalNote` on every topic (string for funds, null otherwise).
- [x] AC-03: On `/chat` the funds chip shows «تازه» inline and a small «آزمایشی» tag on its top edge, inside the chip's width and within the row gap.
- [x] AC-04: In the opened catalog and the phone sheet the funds title shows «آزمایشی» and the note under it; no other topic does.
- [x] AC-05: Text contrast stays >= 4.5:1 in both themes; nothing is clipped and there is no horizontal scroll at 1440/1024/768/375 (desktop) and 430/375/360/320 (phone).

## Assumptions

- Removing the mark when all portfolios are imported is a one-line content change, released like any other.
