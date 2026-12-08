# User Story: Valuation gauge answers as images in Telegram

## Feature Folder

`191-telegram-statement-images/changes/valuation-gauge-images`

## Layers / Area

Layers: backend | frontend
Area: Telegram

## Priority

P1

## Complexity

M

## Depends On

191-telegram-statement-images

## References

- `specs/191-telegram-statement-images/changes/valuation-gauge-images/design-proposal.md` (approved at Gate A)
- Web picture: `src/frontend/src/components/app/message-list.tsx` (`gaugeImage`), `answer-share-frame.tsx`
  (`AnswerSharePicture`), `lib/chat/answer-image.ts` (`renderNodeToPngBlob`), `valuation-gauge-cards.tsx`
- Contract: `ValuationGaugeCardsResult` (`FinancialData/ValuationGauges/ValuationGaugeContracts.cs`)
- Telegram: `TelegramAssistantResponseRenderer` (gauge branch, `ValuationGaugeTextComposer`), Feature 191 renderer

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user in Telegram,
I want «گیج‌های ارزش‌گذاری X» as the same picture the web answer's share button makes,
so that I read the three gauges at a glance instead of a long text.

## Scope

- Valuation gauge answers (P/E, P/S, equilibrium band; one or several cards) with displayable data.
- The picture is the web share picture: `AnswerSharePicture` + `ValuationGaugeCards`, same width rule (800 px for
  several cards, 480 px for one), captured with the web's `renderNodeToPngBlob`, light theme.
- Caption: «📊 گیج‌های ارزش‌گذاری {نماد}» and the data date, then usage and suggestions.
- On any failure the current gauge text is sent unchanged.

## Out Of Scope

Other share-picture cards (fund portfolio, fund holders, major shareholders, holder holdings, all-green buyers and
ranking, fund category list): a later change. Web UI changes.

## Acceptance Criteria

- [ ] AC1: «گیج‌های ارزش‌گذاری گدنا» in Telegram sends one photo with the three gauge cards as the web share picture
      shows them in the light theme (same components, width, Sapio name line).
- [ ] AC2: A one-card answer (for example only P/E) gives the 480 px picture.
- [ ] AC3: The caption holds the title line and data date only (then usage and suggestions), at most 1024 characters.
- [ ] AC4: When the picture cannot be made (bundle missing, browser busy or timed out, capture error), a warning is logged
      with the kind and reason and the current gauge text is sent.
- [ ] AC5: The web share button gives the same picture as before (existing tests pass).
- [ ] AC6: The page loads nothing from the network (CSP `default-src 'none'`, script, CSS and fonts inline).
- [ ] AC7: The Feature 191 statement pictures keep working.

## Assumptions

- The gauge JSON the API sends to the web (enum names as strings via `JsonStringEnumConverter`) is what the page receives.
- `modern-screenshot` captures inside headless Chromium as it does in a desktop browser.
