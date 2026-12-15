# Tasks: IME product price trend

Status: Gate A approved by Kamran 2026-12-15; Gate B approved by Kamran 2026-12-15 04:47 UTC («تأیید، شروع از بخش A»; Slice B after the owner checks Slice A numbers)

## Feature Folder

`208-ime-product-price-trend`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On: 205 Slice A/A2 released (v1.110.0), 129 exists.
- [x] Read `user-story.md`, `design-proposal.md`, `docs/ime-physical-trades.md`.
- [x] No open question blocks this spec (OQ-543..547 answered at Gate A).

## Implementation Tasks

### Slice A — read model, admin, MCP (no user surface)

- [x] A1 Domain: `ImeProductPriceCalculator` (pure): daily/monthly volume-weighted price, competition, demand ÷ supply, tonnage, min/max; cash vs credit vs forward vs export buckets; unit split; toman-per-ton conversion.
- [x] A2 Domain: `ImeGoodsNameRules` normalise + group by head word, match user product text (contains → token overlap), grades list.
- [x] A3 Application: `IImeProductPriceReader` port + `GetImeProductPriceTrendUseCase` (company by symbol via active mapping, as 205 C; window; product resolution; product list).
- [x] A4 Infrastructure: `EfCoreImeProductPriceReader` on `ImeTrades` (`ResolvedCompanyId, TradeDate` index; projection of needed columns only). Measure AC-9 on PostgreSQL; add a monthly product aggregate only if too slow (would need a migration and a short note to the owner).
- [x] A5 Admin API `GET /api/v1/admin/ime/product-prices?companyId=&goods=&from=&to=` and `GET …/product-prices/goods?companyId=`; tab «قیمت محصولات» (company picker, product chips, chart, monthly table), compact per the admin UI rule.
- [x] A6 Data tool + MCP `get_ime_product_prices(symbol, product?, from?, to?, granularity)`; catalog count updates.
- [ ] A7 Cross-check: on prod after deploy, compare 3 products (گندله کگهر، کاتد فملی، one steel product) with ime.co.ir; record in docs.

Slice A notes:

- A4 measured < 2 s on 340k rows (local PostgreSQL): no aggregate table, no migration.
- The admin endpoint takes a symbol as well as a company id (the tab starts from a symbol).
- Product text matches the head word before an exact name, so «گندله» gets every گندله grade; a grade is asked by its full name.

### Slice B — chat answer (switch `ImeProductPrice__Enabled`, off)

- [x] B1 Intent rules (price/rate/نرخ/قیمت + product + company + «بورس کالا»; product list wording), capability `ime_product_price_trend`, executor, billing (2 credits; list free), availability, non-regression with 129 and 205 C wordings.
- [x] B2 Codal overlay: match company's Codal product titles/units (`MonthlyReportLineItems`) to the goods group; monthly sale rate per point.
- [x] B3 Payload + Persian text composer + Telegram text; workflow threading as in 205 C.
- [x] B4 Web card with chart (RTL, light/dark, phone), product/grade chips (free re-ask), product list card.
- [x] B5 Catalog question (hidden while off), docs, `.env.example`/compose `IME_PRODUCT_PRICE_ENABLED`; CHANGELOG line held in the PR body until the switch is on.

Slice B notes:

- Started on the owner's go 2026-12-15 10:03 UTC («بخش B را شروع کن»), before A7 was recorded.
- Grade and product chips ask a new question (a trend is 2 credits, the list free); no separate free re-ask path.
- The Codal overlay reuses `IMonthlyProductTrendQueryUseCase` with the product label; an ambiguous Codal product shows
  the note instead of a guess.
- No Telegram picture: Telegram gets the text (`ImeProductPriceTextComposer`).

## Change «ime-price-follow-ups» (owner, 2026-12-15)

Owner asked (13:07 UTC) for «روند قیمت {محصول} {نماد} در بورس کالا» suggestions under the sales answers, one per product
the company offered on IME; clarified (13:17 UTC) that they come from IME data (the Codal product mix may miss products)
and stay apart from the Codal «روند فروش {محصول}» suggestions. Card answered 13:20 UTC «مورد تایید است» with the
recommended option (Gate A+B for this change): up to 4 after the answer's own, at most 8 in all.

- [x] F1 `ImeProductPriceFollowUps` + `IImeFollowUpProductSource` (sold products of the last 12 months by value): after
  the monthly sales chart, product revenue mix, production and sales chart and Codal product trend (same product first);
  only while `ImeProductPrice:Enabled`; each text must route back through `ImeProductPriceIntentRules`; a failed read
  drops the buttons only.
- [x] F2 `FollowUpSuggestionPipeline` appends them (duplicates of own texts skipped); Telegram text list up to 8.
- [x] F3 Unit tests `Ime208PriceFollowUpTests`; Telegram limit test updated to 8.

## Tests

- [ ] Unit: calculator (fixture day/month, unsold offers, credit/forward/export buckets, unit split, conversion), goods-name rules, intent rules + non-regression, billing.
- [ ] Integration (PostgreSQL): reader on a fixture, admin endpoints authz, AC-9 timing.
- [ ] Architecture tests unchanged green.
- [ ] Frontend (Vitest): admin tab, chat card, chips.

## Definition Of Done

- [ ] `dotnet test` green except `specs/test-baseline.md`.
- [ ] No pending model changes (or the one planned aggregate migration).
- [ ] Frontend lint/test/build green.
- [ ] Acceptance criteria AC-1..AC-9 checked.
- [ ] `specs/README.md` index entry, `docs/ime-physical-trades.md` section.
- [ ] CHANGELOG line when the switch is turned on.
