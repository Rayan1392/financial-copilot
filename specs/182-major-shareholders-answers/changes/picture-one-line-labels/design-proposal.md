# Design Proposal: One-line labels in the major shareholders pictures (BUG-098)

Status: Gate A: Approved by Kamran on 2026-12-04 (together with Gate B)

## Change Folder

`182-major-shareholders-answers/changes/picture-one-line-labels`

## Problem

The owner's «کل کارت» picture of «سهامداران عمده خزامیا» (v1.51.0) shows short texts broken onto a second line: in the
legend under the ownership bar «۴۹٪» sits on its own line, and holder 2's «۸٫۷ میلیارد سهم» puts «سهم» on a second line
that is drawn over the holder's bar. On screen the same card is correct.

## Cause (checked 2026-12-04)

`renderNodeToPngBlob` (`src/frontend/src/lib/chat/answer-image.ts`) draws the picture with `modern-screenshot` 4.7.0,
which clones the node into an SVG `foreignObject` and copies each element's computed style, including its size, as fixed
values. For the legend span the clone carries `width: 112.969px; height: 21.797px`; for the share count
`width: 90.406px; height: 19.797px`. An element sized to its own text (a flex item, a grid `auto` column, an
`inline-flex` pill) is exactly as wide as its text, so when the browser that draws the SVG lays the text out a fraction
wider, the text wraps inside the fixed width and spills out of the fixed height. Desktop Chrome draws the Khazamia
picture correctly (reproduced with the real renderer); the owner's picture came from another browser. Feature 182's
browser check screenshotted the DOM, not the PNG, so it could not see this.

## Proposed Correction (no material design change)

- Mark every short label of the card and the Instagram poster that is sized to its own text as one line
  (`whitespace-nowrap`): the two legend parts under the ownership bar, the share count of each holder row and of a
  holder that left, the percent and «زیر ۱٪» of a row, the change pill, the tile label and figure with its unit, the
  change group heading, the two parts of a change row's second line, and the poster's tile label, row figure and
  row meta line. A fraction of a pixel then overflows invisibly instead of breaking the line.
- Texts that may need several lines (holder names, notes, the source lines) keep wrapping. They sit in full-width
  blocks or `minmax(0, 1fr)` columns, so they are not sized to their own text.
- The look on screen does not change; the layout already fits these labels on one line at 375 px (the browser check
  asserts no sideways scroll).

## Verification

- A Vitest test asserts the one-line class on these labels, so a later edit cannot drop it unnoticed.
- The browser check (`scripts/major-shareholders.browser.mjs`) gains a step that draws the PNG through the real
  `renderNodeToPngBlob` with a slightly wider text layout in the clone (to stand in for another browser) and asserts that
  no one-line label of the clone takes more than one line.

## Out Of Scope

- A renderer-wide change for all answer pictures (for example removing fixed sizes from text elements in the clone with
  `onCloneEachNode`): it touches seven other answers. Recorded in `specs/backlog.md`.
- Long holder names: they wrap in a fixed-width column; a name that wraps one line more on another browser can still
  overflow its fixed height. Not seen so far; covered by the same backlog row.

## Risks

- A label made one-line that does not fit on a very narrow screen would overflow. The labels chosen are short and the
  existing 375 px check (no sideways scroll) stays in the browser script.
