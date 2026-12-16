# Tasks: IME company products

Status: Gate A approved by Kamran 2026-12-16 19:55 UTC; Gate B: pending

## Feature Folder

`214-ime-company-products`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On: 205 and 208 released and switched on in prod (owner, 2026-12-16); 156 and 212 released (v1.121.0/2.x).
- [ ] Read `user-story.md`, `design-proposal.md`, `docs/ime-physical-trades.md`.
- [x] No open question blocks this spec (OQ-586..591 answered at Gate A).

## Implementation Tasks

### Slice A — card, Telegram, MCP (switch `ImeCompanyProducts__Enabled`, off)

- [ ] A1 Domain/Application: `ImeCompanyProductsCalculator` (pure) over 208 trades: totals, previous-window change, sold ÷ offered (dominant unit), per-group rows with grades, buckets (cash/credit/forward/export) so the client can filter; reuse `ImeProductPriceCalculator` for prices, competition and demand ÷ supply.
- [ ] A2 `GetImeCompanyProductsUseCase` (company by symbol via active mapping, window 30/90/365 days, one trades read of window + previous window); measure AC-14 on PostgreSQL.
- [ ] A3 Intent: extend `ImeProductPriceIntentRules` list wording with window words and «چه می‌فروشد»; when the switch is on, list wording routes to capability `ime_company_products` (1 credit, free empty states), else to today's 208 list. Non-regression with 205 C and 208 wordings.
- [ ] A4 Payload `ime-company-products/v1` + Persian text composer (top 8 rows) + Telegram/Bale caption; old 208 list payload still renders.
- [ ] A5 Web card `ime-company-products-card.tsx`: KPI strip, segment filter, window switch, rows with share bar, grades expand, «نمایش همه», product tap → 208 question; phone + desktop, light/dark; picture copy as other cards.
- [ ] A6 Telegram picture through `src/frontend/src/telegram-image/` answer-picture entry; check `build:telegram-image` locally (PR 235 lesson).
- [ ] A7 Data tool + MCP `get_ime_company_products`; catalog count updates.
- [ ] A8 Config: `IME_COMPANY_PRODUCTS_ENABLED` in compose/.env.example, availability message, docs/ime-physical-trades.md section.

### Slice B — entry points

- [ ] B1 `SymbolAnswerScope`: add `imeCompanies` (symbols with an active IME mapping and trades in 90 days); API + `symbol-answer-scope.ts`.
- [ ] B2 `symbol-prompts.ts`: item «محصولات X در بورس کالا» for shares in `imeCompanies` when the capability is available (desktop menu + mobile sheet).
- [ ] B3 «بورس کالا» row: reader on `ImeCompanyMonthlySales` + main product price (time-boxed, failure = no row) for the 156 symbol card and the 212 comparison column; Telegram text line.
- [ ] B4 Chips: «محصولات X در بورس کالا» first in `ImeProductPriceFollowUps` output while on; Telegram list limit unchanged (8).
- [ ] B5 Askable catalog question (hidden while off), guide paragraph and CHANGELOG line held in the PR body until the owner turns the switch on.

## Tests

- [ ] Unit: calculator (fixture with cash/credit/forward/export, unsold offers, two units, two producers, matching rows), window parsing, intent non-regression, billing (1 / free cases), text composer, scope list, chips order.
- [ ] Integration (PostgreSQL): use case on a fixture, AC-14 timing, answer-scope endpoint.
- [ ] Architecture tests green.
- [ ] Frontend (Vitest): card (filters, window switch, show-all, product tap), symbol prompts item, snapshot/comparison row; both frontend builds.

## Definition of Done

- [ ] Build green, tests green with no failure outside `specs/test-baseline.md`, no new warnings.
- [ ] AC-1..AC-15 met; screenshots of the real card (phone/desktop, light/dark) in the PR.
- [ ] docs/ime-physical-trades.md updated; CHANGELOG line held until the switch is on.
