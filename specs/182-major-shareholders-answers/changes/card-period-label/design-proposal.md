# Design Proposal: Name the change period on the major shareholders card (BUG-103)

Status: Gate A: Approved by Kamran on 2026-12-04 (together with Gate B, on the decision card in the project thread)

## Change Folder

`182-major-shareholders-answers/changes/card-period-label`

## Problem

The owner chose «۳۰ روز» in the «تغییرها» tab for «اخابر» and copied the «کل کارت» picture. The picture shows the
buy/sell/enter/exit tiles and a change pill on holder 4 («خرید ۵۵۴٫۲۶ میلیون سهم»), all for the last 30 days, but no
text on the picture says so. The header only says «پس از معاملات ۲۵ آبان ۱۴۰۵», so a reader takes the changes for that
session.

## Cause (checked 2026-12-04, `develop` `cd2dd05`)

`MajorShareholdersCard` (`src/frontend/src/components/app/major-shareholders-card.tsx`) renders the tiles and the row
pills for the selected window (`changeSetOf(data, window)`) in both views, but names the window only inside
`ChangesView`: the chips on screen, the «تغییر سهامداران عمده — ۳۰ روز اخیر» title in a picture, and `baseLine`
(«نسبت به فهرست …»). The «همهٔ سهامداران» view (`AllHolders`) has neither, so:

- the «کل کارت» picture (`majorShareholdersPictures`, view `list`) shows period-dependent numbers with no period;
- on screen, the «همهٔ سهامداران» tab has the same gap (the chips sit in the other tab).

The other surfaces already name the period: the «فقط تغییرها» picture (title + base line), the Instagram post and story
(`MajorShareholdersPoster`, «تغییر سهامداران عمده · ۳۰ روز اخیر»), and the chat text
(`MajorShareholdersTextComposer`, «تغییر خالص در ۳۰ روز اخیر (نسبت به فهرست …)»). The admin page (181) has no window
choice. Chat cards and the copied picture are the same component, so fixing the card fixes both.

## Proposed Correction (no material design change)

- In the «همهٔ سهامداران» view, on screen and in the picture, show one muted line right above the tiles that names the
  period and the base list, for example «تغییرها در ۳۰ روز اخیر · نسبت به فهرست ۲۵ مهر ۱۴۰۵». It reuses `windowTitle`
  and `baseLine`, so a partial period keeps «… که پایش این نماد از آن شروع شد». For the latest window it reads
  «تغییرها در آخرین روز معاملاتی · نسبت به فهرست …»; when the latest session brought no change (version 2) it reads
  «تغییرها در آخرین روز معاملاتی» (the header already says «بدون تغییر از …»). A version 1 card's latest window reads
  «آخرین تغییر · نسبت به فهرست …».
- The «تغییرها» view is unchanged: its chips (screen) or title (picture) and base line already name the period.
- One helper in `lib/chat/major-shareholders.ts` builds the line, so its wording has one owner.

## Verification

- Vitest: the line appears in the list view for d7/d30/d90/latest, partial and unchanged-latest cases, and in the
  «کل کارت» picture; it is absent from the «تغییرها» view.
- Browser check `scripts/major-shareholders.browser.mjs` (including the BUG-098 one-line step), `-c Release` backend
  tests unaffected (frontend-only change) but run for the definition of done.
- CHANGELOG `[Unreleased]` with a Persian note.

## Out Of Scope

- Moving the window chips out of the «تغییرها» tab, or a period column header in the wide table.

## Risks

- One more line in the card; on a 375 px phone it wraps rather than overflowing (not `whitespace-nowrap`, so BUG-098's
  fixed-size clone issue does not apply to a full-width block).

## Implementation Plan (for Gate B)

1. `lib/chat/major-shareholders.ts`: add `periodLine(card, set)`; unit tests in `lib/chat/__tests__/major-shareholders.test.ts`.
2. `components/app/major-shareholders-card.tsx`: render it above the tiles when the view is `list`
   (`data-testid="major-shareholders-period"`); tests in `components/app/__tests__/major-shareholders-card.test.tsx`.
3. `scripts/major-shareholders.browser.mjs`: assert the line in the «همهٔ سهامداران» tab and the «کل کارت» picture;
   run the whole script, including the BUG-098 step.
4. Frontend lint, type check and Vitest; backend `dotnet test -c Release` (fakes only).
5. `tasks.md`, `specs/bugs.md` status, CHANGELOG `[Unreleased]` with a Persian note; PR to `develop`.
