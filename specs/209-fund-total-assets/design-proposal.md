# Design Proposal: Fund total assets in chat (one fund, and the sum of a fund category)

Status: Gate A: Approved by Kamran on 2026-12-15 (Gate B approved the same day)

## Feature Folder

`209-fund-total-assets`

## Layers / Area

Layers: backend | frontend
Area: AI | FinancialData

## Problem

The owner asked (2026-12-15): how can a user ask Sapio chat for the total assets of one fund, or the sum of the total assets
of a fund type («جمع دارایی صندوق‌های اهرمی / طلا / بخشی / سهامی»)?

## What exists today (discovery, develop 277641b)

- «پرتفوی صندوق X» / «دارایی صندوق X» → Feature 179 fund portfolio card. Its first line «کل دارایی‌ها» is
  `FundPortfolioReports.TotalAssetsAmount` of the latest Codal monthly report (`FundPortfolioTextComposer`). Only funds with
  stored monthly portfolios.
- «فهرست صندوق‌های اهرمی» → Feature 187 `fund_category_list` (gate routed, switch `FundCategories:ChatEnabled`). Rows carry
  «ارزش بازار» = last price × `TradingInstruments.TotalShares` (`FundCategoryMember.MarketValue`); no sum.
- A sum question («جمع دارایی صندوق‌های اهرمی») matches neither rule: «جمع»/«دارایی» are not framing words of
  `FundCategoryIntentRules`, so it falls to the model and gets a generic answer.
- Finding: `TotalShares` of fund units looks like the registered capacity, not the issued units (اهرم: exactly 5.5e9 units →
  67,822 bn toman, while Codal total assets on 1405/08/30 = 48,099 bn toman). The owner did not take the list fix into this
  feature (Gate A option chosen without it); recorded in `specs/backlog.md`.

## Design (approved)

1. **Category sum.** «جمع/مجموع/کل دارایی صندوق‌های X», «دارایی صندوق‌های اهرمی چقدر است؟», «ارزش کل صندوق‌های طلا» →
   the same `fund_category_list` capability in an *assets view*: the card gets a summary (sum of the latest Codal total
   assets of the category's funds, how many funds are in the sum out of the category total, the report month), and rows are
   ordered by total assets with each fund's share of the sum. No new capability, route, switch or table.
2. **One fund, short answer.** «جمع/کل دارایی صندوق اهرم», «ارزش صندوق اهرم چقدر است؟», «اندازهٔ صندوق اهرم» → one or two
   sentences: total assets, report month, and a suggestion to open the full portfolio. «دارایی صندوق X» / «دارایی‌های
   صندوق X» alone keeps the portfolio card (it means holdings as often as size).
3. Source is Codal monthly reports only; the answer always states the month and the coverage («۹ از ۹ صندوق»). Funds without
   a stored report are named as not in the sum.
