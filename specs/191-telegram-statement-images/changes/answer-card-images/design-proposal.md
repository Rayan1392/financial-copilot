# Design proposal: the other answer cards as images in Telegram

Status: Gate A: Approved by Kamran on 2026-12-08 (with the three recommendations)

## Feature Folder

`191-telegram-statement-images/changes/answer-card-images`

## Ask

Kamran, 2026-12-08, after the gauge change merged (PR 70): «برای بقیه موارد هم انجام بشه.» — the other answers the web
shows as a card with «دانلود تصویر» should reach Telegram as that picture, not as text.

## Scope: seven cards

| Answer | Web card (share width) | Picture Telegram would send | Caption date |
|---|---|---|---|
| Fund portfolio (F179) | `FundPortfolioCard` (560) | the month the answer opens on | report month end |
| Funds holding a share (F180) | `FundHoldersCard` (560) | the card | last month end |
| Major shareholders (F182) | `MajorShareholdersCard` (560) | the view and period the answer opens on (list or changes) | as-of day |
| A holder's stocks (change 182 «holder-holdings») | `ShareholderHoldingsCard` (560) | the first holder, as the web opens | holder's as-of day |
| Buyers of all-green shares (F184) | `GreenValueBuyersCard` (560) | the by-share view, as on the web | valuation day |
| All-green ranking (F190) | `GreenValuationRankingCard` (560) | this page, without buttons | valuation day |
| Fund category list (F187) | `FundCategoryListCard` (560) | the first page | prices as-of day |

Not in scope: the Instagram post/story pictures of major shareholders, the markdown-table pictures (industry comparison,
product mix), and the monthly production/sales trend (it already has its own Telegram picture).

## Design (extends the gauge change; no new mechanism)

1. **Web, one owner per picture.** The `answer-pictures.js` bundle gets one kind per card. The page receives the card
   exactly as the API sends it to the web (`fundPortfolioCard`, … serialized with the API's web JSON) and runs the web's
   own parser (`parseFundPortfolioCard`, … from `assistant-block-mapper.ts`) and the same card component with the same
   width the share button uses. The share content and width per card move out of `message-list.tsx` into one shared
   function, so the button and Telegram cannot drift. A card the parser rejects is a typed `NotRenderable` error.
2. **API.** The gauge renderer becomes a general answer-picture renderer (`ITelegramAnswerPictureRenderer`, input = the
   kind and the typed card). Same headless Chromium, slots, timeouts, photo/file limits and switch; light theme.
3. **Telegram.** For each of the seven cards: one photo, caption = «📊 title» + the card's date line (+ usage and
   suggested actions, so paging suggestions such as the ranking's next page stay). Any failure → the current text,
   unchanged, with a logged warning naming the card kind.
4. **Size.** At 2x a 560 px card is 1120 px wide, so a photo can be up to about 8800 px tall. A taller card (long fund
   list) is a PNG file only when `TelegramStatementImages:DocumentDeliveryEnabled` is on (it is off); otherwise the
   text goes out.

## Decisions for the owner

1. Major shareholders: send the picture of the view and period the answer opens on (recommended), or always the full
   list?
2. A holder's stocks with several matching holders: the first holder's picture as the web opens (recommended), plus a
   caption line naming how many other holders matched?
3. Caption: title and the card's date only (recommended, as for statements and gauges)?

## Risks

- The bundle grows (seven more cards); it loads once per picture from local disk, so the cost is parse time (~100 ms).
- A card whose C# JSON differs from what the web parser expects would fall back to text; the opt-in real-browser test
  draws each card from a C# result to catch this.
- Each answer now takes 1–2 s more in Telegram (the gauge picture took about 2 s here).
