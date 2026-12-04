# User Story: One-line labels in the major shareholders pictures (BUG-098)

## Feature Folder

`182-major-shareholders-answers/changes/picture-one-line-labels`

## Layers / Area

Layers: frontend
Area: AI

## Priority

P1

## Complexity

S

## Depends On

182-major-shareholders-answers

## References

- `specs/182-major-shareholders-answers/changes/picture-one-line-labels/design-proposal.md` (approved at Gate A)
- `specs/182-major-shareholders-answers/user-story.md` requirements 18 and 19 (card and pictures)
- `specs/bugs.md` BUG-098
- `src/frontend/src/lib/chat/answer-image.ts` (`renderNodeToPngBlob`, `modern-screenshot`)

## Story

As someone who shares the major shareholders card as a picture, I want every short label to stay on one line in the
picture, as it does on screen, so the picture looks right whichever phone or browser made it.

## Scope

- One-line short labels in `major-shareholders-card.tsx` and `major-shareholders-poster.tsx`.
- A Vitest guard and a browser check of the real PNG path with a wider text layout.

## Out Of Scope

- Other answer pictures and a renderer-wide change (backlog).

## Acceptance Criteria

- AC-01: In the card's picture modes and the posters, the legend parts, the share counts, the percent and «زیر ۱٪»
  cells, the change pills, the tile labels and figures, the change group headings, the change row's second-line parts
  and the poster's tile labels, figures and meta lines carry `white-space: nowrap` (Vitest).
- AC-02: In the picture library's clone (`domToForeignObjectSvg` of `modern-screenshot`, the step `renderNodeToPngBlob`
  draws), laid out wider than on screen with 2 px and 4 px extra word spacing, no short label (two to seven words, not a
  holder name) takes more than one line, for the two card pictures and both posters, with the Khazamia case and the
  other fixtures (browser check). The Khazamia pictures are also drawn through `renderNodeToPngBlob` and saved.
- AC-03: On screen at 375 px the card still has no sideways scroll; the existing browser check passes unchanged.
- AC-04: The owner takes «کل کارت» of «سهامداران عمده خزامیا» on the device that showed the defect and sees «۴۹٪» and
  «۸٫۷ میلیارد سهم» on one line (owner check after release).

## Assumptions

- The wider layout in the browser check stands in for the browser that drew the owner's picture; the exact device is
  not known.
