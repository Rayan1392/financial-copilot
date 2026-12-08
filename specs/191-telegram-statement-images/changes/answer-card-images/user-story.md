# User Story: The other answer cards as images in Telegram

## Feature Folder

`191-telegram-statement-images/changes/answer-card-images`

## Layers / Area

Layers: backend | frontend
Area: Telegram

## Priority

P1

## Complexity

L

## Depends On

`191-telegram-statement-images/changes/valuation-gauge-images` (merged into develop, PR 70)

## References

- `specs/191-telegram-statement-images/changes/answer-card-images/design-proposal.md` (Gate A approved 2026-12-08)
- `src/frontend/src/components/app/message-list.tsx` (share pictures), `src/frontend/src/lib/chat/assistant-block-mapper.ts` (parsers)
- `src/frontend/src/telegram-image/answer-picture.tsx`, `src/backend/FinancialCopilot.Infrastructure/Authentication/TelegramFinancialStatementImageRenderer.cs`
- `src/backend/FinancialCopilot.Infrastructure/Authentication/TelegramAssistantResponseRenderer.cs`

## Story

As a Telegram user, when I ask for a fund portfolio, the funds holding a share, major shareholders, a holder's stocks,
buyers of all-green shares, the all-green ranking or a fund category list, I get the same picture the web «دانلود تصویر»
button makes, so the answer is readable and looks like the web.

## Scope

- Seven cards: `FundPortfolioCard`, `FundHoldersCard`, `MajorShareholdersCard`, `ShareholderHoldingsCard`,
  `GreenValueBuyersCard`, `GreenValuationRankingCard`, `FundCategoryListCard`.
- The picture is what the web share button draws when the answer first opens: the opening month (fund portfolio), the
  opening view and period (major shareholders, list or changes), the first holder (holdings), the by-share view (green
  buyers), this page without buttons (ranking), the first page (category list). Light theme.
- Caption: «📊 title» + the card's date line; for holdings with more holders, one line with how many others matched;
  then usage and suggested actions.
- Failure → the current text answer, unchanged, with a warning naming the card kind.

## Out of Scope

- Instagram post/story pictures of major shareholders; markdown-table pictures (industry comparison, product mix);
  the production/sales trend (has its own picture); turning on file delivery for tall pictures.

## Acceptance Criteria

- [ ] AC1: Each of the seven answers in Telegram is one photo equal to the web share picture of the opening state
      (same component, width 560, Sapio name line), light theme.
- [ ] AC2: Major shareholders: the asked view (list or changes) and period; never a poster.
- [ ] AC3: Holdings with several holders: the first holder's picture; the caption says how many other holders matched.
- [ ] AC4: Caption = title + date line (+ usage, suggestions, so the ranking's next-page suggestion stays), ≤ 1024 chars.
- [ ] AC5: Any failure (bundle missing, browser busy or timed out, parser rejects the card, too tall with files off)
      logs a warning with the card kind and sends today's text.
- [ ] AC6: The web share buttons draw the same pictures as before (existing tests pass).
- [ ] AC7: Gauge and statement pictures keep working; the page loads nothing from the network.

## Assumptions

- The card JSON the API sends to the web is what the page receives, and the web parsers accept the C# serialization
  (checked per card by the opt-in real-browser test).
- Card switches (for example the ranking's) are unchanged: the picture is used only when the card is in the response.
