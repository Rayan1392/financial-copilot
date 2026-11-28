# User Story: Option Comparison Card Without Sideways Scroll

## Feature Folder   `168-option-comparison-answers/changes/option-card-no-sideways-scroll`
## Layers / Area    frontend · AI
## Priority         P2
## Complexity       S
## Depends On       168-option-comparison-answers
## References       `src/frontend/src/components/app/option-comparison-card.tsx`, `src/frontend/src/components/app/industry-comparison/industry-comparison.tsx` (Feature 125 container-query pattern), `docs/option-comparison-answers.md`, [design](design-proposal.md)

## Story

As a user reading an option comparison on a phone, I want every contract's figures to fit the screen, so that I
can compare contracts by scrolling down only, never sideways.

## Scope

- Layout of the option comparison card: table at a card width ≥ 40rem; one card per contract below that and
  always in the phone workspace; the stale-book view keeps a four-column table at every width.

## Out Of Scope

- Backend, API, figures, wording of notes, tabs, row order, Telegram.
- Answer image share (the option card has none).

## Acceptance Criteria

- [x] AC-01: At 320, 360 and 390px, in both themes and both fixtures (current and stale book), neither the page nor the card scrolls sideways, and every contract's figures are readable.
- [x] AC-02: In the phone workspace every current-book view shows contract cards with the three main figures and all other figures of that view; nothing that the table shows is missing.
- [x] AC-03: The stale-book view shows a four-column table without sideways scroll at every width.
- [x] AC-04: At a card width ≥ 40rem the table is shown, with no inner sideways scroll.
- [x] AC-05: Badges, the requested-contract mark, tabs and the collapsed group behave as before; text contrast stays ≥ 4.5:1.

## Assumptions

- The desktop chat column is wide enough (≥ 40rem) for the table; narrower windows get the contract cards.
