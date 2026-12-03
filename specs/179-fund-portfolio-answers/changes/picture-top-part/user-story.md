# User Story: Fund Card Picture Shows The Top Part And The Change Boxes

## Feature Folder

`179-fund-portfolio-answers/changes/picture-top-part`

## Layers / Area

Layers: frontend
Area: FinancialData

## Priority

P2

## Complexity

S

## Depends On

179-fund-portfolio-answers and its change `changes-board` (released in v1.49.0).

## References

- `specs/179-fund-portfolio-answers/user-story.md` — the card and its picture.
- `specs/179-fund-portfolio-answers/changes/changes-board/user-story.md` — counters, boxes, details.
- Code: `src/frontend/src/components/app/fund-portfolio-card.tsx`, `fund-portfolio-changes.tsx` (`FILTERS`, `FilteredColumn`, `BoardColumn`, `Flow`), `answer-picture.tsx` (`useIsAnswerPicture`).

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a user sharing a fund portfolio answer,
I want the copied picture to hold the card's top part and the four change boxes only,
so that the picture is short enough to read and send, instead of a long strip with every holding.

## Business Context

The owner's request (2026-12-03): the picture of the Ahrom card holds all 101 holdings under the changes and is too long. He wants the top part (header, tiles, asset mix, change counters) and the boxes that a click on «ورود», «خروج», «افزایش» and «کاهش» opens.

## Scope

- What the answer picture of the fund portfolio card draws. The card on screen does not change.

## Out Of Scope

- The card on screen, the payload, the server.
- The Feature 180 card (its picture already shows only the asked list).

## Functional Requirements

1. **Kept.** Header (fund, month; month chips as plain labels), the four tiles, the asset mix, the four change counters (as plain labels, no buttons), the bonus-shares note, the footer (source line, unresolved note, previous-month note).
2. **Boxes.** Under the counters, the boxes «ورود»، «خروج»، «افزایش» and «کاهش» in this order, each drawn as the box a click opens on screen (`FilteredColumn`): icon, word and count in the title, every symbol of that kind in two columns with its figure (weight for entries, sale amount for exits, share-count change for increases and decreases). A kind with no symbol has no box.
3. **Left out.** The entries and exits board (its symbols are in the first two boxes), «بیشترین خرید و فروش ماه», and «ده نماد اول / همهٔ نمادها».
4. **No controls.** No buttons, no details panel, no month switch, as now.

## Acceptance Criteria

- [x] AC-01: The picture of a card with 5 entries, 7 exits, 41 increases and 47 decreases has the four boxes with 5, 7, 41 and 47 symbols, and no holdings list, no «بیشترین خرید و فروش ماه» and no board.
- [x] AC-02: A kind with no symbol has no box.
- [x] AC-03: The picture has no buttons; the card on screen is unchanged (the existing card tests pass).
- [ ] AC-04: On a phone, the copied picture of the Ahrom card holds the top part and the four boxes and is readable (owner's check).

## Assumptions

- Every symbol of each kind is drawn, as in the box on screen. With about 90 increases and decreases the two lower boxes are about 45 rows of two columns; the owner asked for the boxes as they appear on click, so no limit is set. If the picture is still too long, a limit per box is a follow-up.
