# User Story: Fund Portfolio Answers

## Feature Folder

`179-fund-portfolio-answers`

## Layers / Area

Layers: backend | database | frontend
Area: FinancialData | AI | Administration

## Priority

P1

## Complexity

L (three slices; this story covers slices 1 and 2, slice 3 is outlined and planned separately)

## Depends On

None to be finished first. Reuses the tables of `100` and `102` and the `TradingInstruments` / `Companies` catalogs of `064`; it does not need their task lists to be complete.

## References

- `specs/179-fund-portfolio-answers/design-proposal.md` (approved at Gate A by Kamran on 2026-12-02)
- `docs/1405-08 پرتفوی آبان اهرم.xlsx`: the sample workbook (monthly disclosure template, Aban 1405, fund «اهرم»)
- `docs/domain-glossary.md` terms used: total shares, fund unit; new terms added by this feature (task 7.2)
- Data model, `FinancialProviderDbContext`: `InvestmentFunds`, `FundPortfolioReports`, `FundPortfolioReportSheets`, `FundPortfolioExtractionIssues`, `FundPortfolioGovernedMappings`, `FundEquityPositionSnapshots`, `FundEquityPeriodActivities`, `FundEquitySectionTotals`, `FundBankDepositPositions`, `FundAssetAllocationSnapshots`
- Data model, `FinancialIngestionDbContext`: `TradingInstruments`, `Companies` (read only)
- Pattern specs: `specs/168-option-comparison-answers/` (deterministic V2 capability, typed card, free refresh), `specs/POLICY-V1-FREEZE.md`
- Existing code reused: `XlsxFundPortfolioWorkbookParser` (safe xlsx reading), `IFundPortfolioValueNormalizer`
- Open questions: OQ-305 – OQ-312 in `specs/open-questions.md`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a market user of the app,
I want to type a fund's name («اهرم», «موج», «اطلس») and see its latest monthly portfolio and what changed since the month before,
so that I can follow what large funds bought, sold, entered and left without opening their Excel disclosures.

As a DataAdmin,
I want to import a fund's monthly portfolio workbook by hand, check it before it is saved, and fix symbol names once,
so that the chat answers come from a verified copy of the fund's own disclosure.

## Business Context

Funds publish a monthly portfolio disclosure («گزارش افشای پرتفوی ماهانه») as an Excel workbook. Users follow the large leveraged and equity funds closely, but the files are long, in rial, keyed by company name, and spread over many sheets. No provider API supplies them yet, so the admin imports each file by hand.

The disclosure already holds the start of the month next to its end, so the first import of a fund can already show the month's changes.

## Scope

Slice 1 — import (admin):

- A parser profile for the monthly disclosure template (`iran-fund-monthly-disclosure-v2`): cover, equity sheet (shares, rights and options), fund units, fixed-income securities and bank deposits.
- Fund identity: link a fund to its trading symbol, with aliases.
- Security name → symbol mapping, saved once and reused.
- Two-step import: preview (nothing saved) and confirm (one transaction), with checks and warnings.
- Raw workbook kept in the database.
- Admin pages: funds list and import, fund detail with its months.
- Fix BUG-067 (missing analytics tables) in the same migration chain so that it is not created by accident.

Slice 2 — card in the chat:

- A deterministic V2 capability `fund_portfolio`, with its own matching rules and its own executor.
- The typed card: header, summary, asset mix, changes, holdings, months on file. The card can be shared as an image.
- Switching months inside the card, free of charge.
- Text answer for Telegram and for missing data.
- Switch `FundPortfolioAnswers:Enabled`, off by default.

## Out Of Scope

- Slice 3: follow-up questions over the same portfolio (deterministic follow-ups, data pack for free questions, industry mix). It needs its own plan and Gate B.
- Income sheets (they are stored with the raw file, not read), NAV, returns, fees.
- Cross-fund views, alerts, starter card on the chat home (→ `specs/backlog.md`).
- Changes to the asynchronous upload path of 101, to scheduled discovery, or to the 105 analytics.

## Functional Requirements

### Slice 1 — import

1. **Accepted file.** The file is an `.xlsx` of at most 10 MB, within the existing zip/row/column limits. Macros (`.xlsm`, a VBA project), embedded objects and ActiveX controls are rejected. External links to other workbooks are ignored: the cached cell values are read and the preview shows an info note; formulas are not recalculated. *Changed by BUG-096: see `changes/external-links/user-story.md`.*
2. **Cover.** The parser reads the fund's full name and the period end from the cover («برای دوره منتهی به 30 آبان 1405»), falling back to the sheet title rows («برای ماه منتهی به 1405/08/30»). It stores the Jalali text and the Gregorian date. When the cover and the sheets disagree, the parser raises an issue.
3. **Equity sheet.**
   - The parser finds the header row by «نام شرکت» together with «تعداد». It finds the beginning and ending blocks by the two dates on the period row, and the purchase and sale blocks by «خرید طی دوره» and «فروش طی دوره».
   - Each column is matched by its header text inside its block, not by a fixed address.
   - Sale quantities are stored as positive numbers, whatever sign the file uses.
   - The «جمع» row is stored as the section total, not as a holding.
   - *Changed by BUG-099: the sheet's section comes from its numbered title («1-1- سرمایه گذاری در سهام …»), «پورتفوی» and «طی دوره» are accepted, «-» cells are zero, and a missing equity sheet only warns when fund-unit or fixed-income sheets were read; see `changes/codal-workbook-variants/user-story.md`.*
4. **Instrument kind.** An equity-sheet row whose name starts with «اختیار خرید» or «اختیار فروش» is an option. A name starting with «ح.» or containing «حق تقدم» is a right. Other rows are shares. Rows of «واحدهای صندوق» are fund units, rows of «اوراق» are fixed-income securities, and rows of «سپرده» are bank deposits.
5. **Total assets.** The value is taken from the constant denominator of the weight formulas when every weight formula has the same one. Otherwise it is computed as Σ ending value ÷ Σ weight of the equity rows. The method used is stored with the value.
6. **Excel errors.** `#REF!`, `#N/A`, `#NAME?`, `#DIV/0!` and `#VALUE!` never become zero; the cell is stored as missing and an issue is raised.
7. **Checks on preview.**
   - Every row: beginning + purchased − sold = ending.
   - Each section's «جمع» row equals the sum of its rows.
   - The weights plus the deposit weights do not exceed 100%.
   - When the fund already has the previous month, that month's ending quantity equals this report's beginning quantity, for each symbol.
   
   Each failed check becomes an issue with the row and address. Only a failed equity header or an unreadable period blocks the confirm.
8. **Warnings.** A purchase with quantity > 0 and cost 0 is flagged «افزایش سرمایه» (OQ-310). An option row inside the equity sheet is flagged as such.
9. **Fund matching.** The preview proposes the fund whose official name or alias equals the normalized cover name. If none matches, the admin picks a trading symbol (fund instruments, ISIN `IRT…`) and the fund is created on confirm.
10. **Security matching.** For each row, matching tries the saved mapping first (normalized name: Arabic ي/ك → Persian, ZWNJ and extra spaces removed, «.» spacing unified). It then tries an exact normalized match on company and instrument names in the catalogs. Rows that are still unresolved are listed in the preview, and the admin may pick a symbol for each. Mappings chosen at confirm are saved for all later imports. *Changed by BUG-092 (`changes/security-name-matching/user-story.md`) and then by BUG-095: see `changes/unresolved-names/user-story.md` for the matching steps now in force (symbol in parentheses, saved mapping by the name without parentheses, company share rows without an ISIN, «نماد بورسی ندارد»). Change `changes/unresolved-backfill/user-story.md` (2026-12-05) adds name cleanup, fund units, bonds and rights rules, and a backfill of stored lines.*
11. **Linked names.** The admin may link a line to another symbol as «همان نماد» (for example a partly paid line to its main symbol, OQ-310). The link is a saved mapping like any other.
12. **Confirm.** The fund, report, lines, deposits, allocation, issues, mappings and raw file are saved in one transaction.
    - The same file again (same SHA-256) is answered «قبلاً ثبت شده» and nothing changes.
    - A different file for a fund and month already on file needs the admin's explicit «جایگزینی». The old report becomes `Superseded`, keeps its rows and file, and the new one gets the next revision.
13. **Preview lifetime.** A preview lives 30 minutes. Expired previews and their unconfirmed files are deleted the next time any preview is created. This keeps storage bounded.
14. **Admin lists.**
    - The funds list shows each fund's symbol, name, months on file, last month and the number of unresolved lines in its active reports.
    - The fund page lists every report with its month, revision, status, imported by, imported at, line count, issue count and unresolved count. On this page the admin can edit the fund's symbol, official name and aliases.
15. **Audit.** Each confirm writes who, when, file name, SHA-256, fund, month, revision and counts to the existing status history of the report.

### Slice 2 — card

16. **Matching.** A V2 message matches the fund capability when it:
    - contains «صندوق» followed by a fund alias, or
    - contains «پرتفوی», «پورتفوی», «پرتفو», «سبد» or «دارایی‌های» followed by a fund alias, or
    - is only a fund alias (after removing «؟» and the request words of `PersianRequestWords`), when that fund has an active report.
    
    Option wording («اهرم مؤثر», «اهرم ساده», «اختیار», «کال», «پوت», a contract symbol) never matches. «قیمت X» stays with the symbol snapshot (OQ-306).
17. **Month.**
    - A month named in the message («آبان», «مهر ۱۴۰۵») selects that month.
    - Without a month, the latest active report is used.
    - A named month with no report on file is answered with one sentence that lists the months on file.
18. **Card payload.** The payload is computed on read from stored rows and contains:
    - fund symbol and full name;
    - period end (Jalali and Gregorian) and import time;
    - months on file;
    - total assets;
    - weight of equity, options, fund units, fixed income, deposits and other (100 − the rest);
    - number of holdings at month end;
    - top-ten weight;
    - the month's purchases and sales, with bonus shares left out of purchases;
    - counts and lists of new entries, full exits, increases and decreases;
    - all month-end holdings with weight, value, share count and change in share count;
    - unresolved lines, shown by their report name;
    - the result of the previous-month check.
19. **Changes.** Changes are classified by the domain rule:
    - `NewEntry`: beginning 0, ending > 0;
    - `FullExit`: beginning > 0, ending 0;
    - `Increase` / `Decrease` / `Unchanged`: compare ending with beginning;
    - `BonusShares`: purchases with zero cost, not counted as a purchase.
    
    The card lists new entries by weight, full exits by sale amount, and the five largest purchases and sales by amount.
20. **Free month switch.** Tapping a month chip loads that month through an authenticated endpoint. The answer is not charged again (OQ-307).
21. **Text.** One short Persian text answer goes with the card and is also the Telegram reply: fund, month, total assets, top three holdings, counts of entries and exits.
22. **No data.**
    - A fund with no report: «برای صندوق X هنوز گزارش پرتفوی ثبت نشده است».
    - Switch off: the availability reason `fund_portfolio_unavailable`.
    
    Neither is charged.
23. **Billing.** A card with rows costs one credit in every usage-based mode (OQ-307).
24. **Conversation state.** The answer records the fund id and month as the active entity of the conversation; slice 3 uses it.

## Data / Schema

`FinancialProviderDbContext`. Two migrations: first `FixFundPortfolioAnalyticsTables` (BUG-067, the two tables already in the model), then `AddFundPortfolioAnswers`:

| Table | Change |
|---|---|
| `InvestmentFunds` | add `TradingInstrumentId uuid null`, `OfficialName varchar(512) null`, `AliasesJson varchar(4000) not null default '[]'`; filtered unique index on `FundSymbol` where not null |
| `FundPortfolioReports` | add `TotalAssetsAmount numeric null`, `TotalAssetsSource varchar(32) null` (`FormulaDenominator` / `ValueOverWeight`), `IsActive boolean not null default true`, `ImportedByActorId varchar(256) null`; filtered unique index (`FundId`, `PeriodEndDate`) where `IsActive` |
| `FundPortfolioWorkbookFiles` (new) | `FileSha256 varchar(64)` PK, `Content bytea`, `SizeBytes bigint`, `ContentType varchar(256)`, `OriginalFileName varchar(512)`, `CreatedAtUtc` |
| `FundPortfolioImportPreviews` (new) | `Id uuid` PK, `FileSha256` (→ files), `ActorId varchar(256)`, `ParserProfileVersion`, `CreatedAtUtc`, `ExpiresAtUtc`, `Status` (`Open`, `Confirmed`, `Expired`); index `ExpiresAtUtc` |
| `FundEquitySecurityType` enum | append `Option`, `FixedIncomeSecurity` (stored as int; existing values unchanged) |
| `FundPortfolioMappingReviewType` enum | reuse `UnresolvedSecurity` for name → symbol mappings in `FundPortfolioGovernedMappings` (`RawValue` = normalized name, `ResolutionJson` = `{ tradingInstrumentId, symbol }`); no schema change |

The holding lines live in the existing `FundEquityPositionSnapshots` (beginning and ending rows), `FundEquityPeriodActivities` (purchases, sales, classification) and `FundEquitySectionTotals`. Fund units and fixed-income rows use the same tables with their `SecurityType`. Deposits use `FundBankDepositPositions`, and section weights use `FundAssetAllocationSnapshots`. `RawStorageKey` of a report is `db:<sha256>`.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `api/v1/admin/fund-portfolio-imports/preview` | multipart `file` | preview: id, expiry, cover, proposed fund, sections, checks, warnings, unresolved lines, existing report for the month | DataAdmin; rate-limited; ≤ 10 MB; saves nothing but the file and the preview row |
| POST | `api/v1/admin/fund-portfolio-imports/{previewId}/confirm` | `{ fundId? , newFund?{tradingInstrumentId, officialName, aliases[]}, mappings[]{rawName, tradingInstrumentId}, replaceExisting }` | report id, revision, counts, outcome (`Imported`, `AlreadyImported`, `Replaced`) | DataAdmin; one transaction; 409 when the month exists and `replaceExisting` is false |
| GET | `api/v1/admin/funds` | — | funds list | DataAdmin |
| GET | `api/v1/admin/funds/{fundId}` | — | fund identity + reports | DataAdmin |
| PUT | `api/v1/admin/funds/{fundId}` | symbol instrument, official name, aliases | fund identity | DataAdmin; alias unique across funds |
| DELETE | `api/v1/admin/funds/{fundId}/reports/{reportId}` | — | 204; 404 when the fund has no such report | DataAdmin; added by change `changes/delete-report` |
| GET | `api/v1/admin/fund-portfolio-instruments?query=&kind=fund\|security&limit=` | — | instruments (id, symbol, name, ISIN) | DataAdmin; picker; at most 20 |
| GET | `api/v1/funds/{fundId}/portfolio?periodEnd=` | — | card payload | signed-in users; free month switch; 404 when no report |

## AI Query Path

The capability is `fund_portfolio`, on the V2 path only. Its route is `fund_portfolio` and its data source is `fund_monthly_portfolio_reports`.

The matcher runs in `ConversationTaskStateContracts` before the symbol snapshot and after the option rules. Fund aliases come from a cached catalog of funds that have an active report.

The executor reads stored rows only. It never calls an LLM or a provider. Outcomes:

- `Success` with the card;
- `NoData` (no report, or the month is not on file) with a typed reason;
- `Unavailable` (switch off).

## UI

Persian, RTL, phone first. The mockup was reviewed at Gate A: https://claude.ai/artifact/Y7cXAzyvnE6oGo8P6RF9Nm

**Admin**

- `/admin/fund-portfolio` lists the funds and holds the import panel. It has three steps: «انتخاب فایل», «پیش‌نمایش و بررسی», «ثبت گزارش».
- The preview has three parts:
  - checks marked ok / warning / info;
  - the unresolved-name table with a symbol picker;
  - the «ثبت گزارش» and «انصراف» buttons, with a confirm-replace step when the month exists.
- `/admin/fund-portfolio/$fundId` shows the fund's identity and its months.
- The old `/admin/data-management/fund-reports` page shows a link to the new page.
- Both pages use `DataManagementGuard`.

**Chat card** (`FundPortfolioCard`), sections in this order:

1. Header with month chips.
2. Summary tiles.
3. Asset-mix bar with a legend in text.
4. Changes: four counters that act as filters (ورود / خروج / افزایش / کاهش), then the new entries, the full exits, and the largest purchases and sales. *Redesigned by `changes/changes-board`: entries and exits board, purchases and sales on one scale, details on click.*
5. Top ten holdings, with «نمایش همهٔ N نماد» to show the rest.
6. Footer with the source line and image share.

The card follows a few rules:

- **Layout:** no sideways scroll at 360 px; rows use the change-168 layout.
- **Values:** amounts in «میلیارد تومان» with Persian digits (OQ-309).
- **Changes:** a change in share count is shown with its sign and in colour, plus a word for screen readers.
- **Unresolved lines:** shown with the report name and the «نام گزارش» tag.
- **Wording:** «گزارش ماهانهٔ صندوق، منتهی به …؛ وضعیت لحظه‌ای نیست». No advice wording.

## Non-Functional Requirements

- **Authorization.** Admin endpoints use the DataAdmin policy and the existing admin rate limit. The card endpoint requires a signed-in user.
- **Bounded work.**
  - Preview parsing reads at most 2,000 rows per sheet and 60 sheets, and must finish within 5 s on the sample.
  - The card query reads one report and its previous report (≤ a few hundred rows) and must answer within 300 ms on a warm database.
  - The fund alias catalog is cached for 5 minutes and is refreshed on confirm.
- **Idempotency.**
  - A preview is keyed by file hash and actor.
  - A confirm on an already confirmed preview returns the same result.
  - Confirm runs in one database transaction, and a unique-index conflict is answered 409, not 500.
- **Logging.** Import logs carry the correlation id, fund id, month, revision, counts and duration. File contents and names of private persons are not logged.
- **Data handling.** Raw files and previews are visible to DataAdmin only. The card shows disclosed facts only.

## Acceptance Criteria

Slice 1:

- [x] AC-01: Previewing the Ahrom workbook shows:
  - fund «صندوق سرمایه گذاری اهرمی کاریزما», period 1405/08/30;
  - 112 equity rows, of which 104 are held at month end, 1 option row, 9 deposit rows and 1 fixed-income row;
  - total assets 480,985,188,738,522 rial from the formula denominator.
- [x] AC-02: The same preview classifies 6 new entries, 8 full exits, 41 increases, 47 decreases and 10 unchanged. All 112 rows reconcile, and «صنعتی مینو» is flagged as bonus shares.
- [x] AC-03: No cell with an Excel error is stored as zero (unit test with a crafted workbook).
- [x] AC-04: Confirming stores one active report with its lines, deposits, allocation and raw file. Re-sending the same file answers «قبلاً ثبت شده» and leaves the database unchanged.
- [x] AC-05: A changed file for the same fund and month is refused without «جایگزینی». With it, the report gets revision 2 and the old one becomes `Superseded` with its rows kept.
- [x] AC-06: A symbol chosen for an unresolved name at confirm is used automatically in the next preview of any fund.
- [x] AC-07: Importing a following month whose beginning quantities differ from the stored previous month raises one issue per differing symbol. When they agree, no issue is raised.
- [~] AC-08: The admin pages work at 360 px and on desktop.
  - The import is completed with keyboard only.
  - Unauthorized users get 403 from every admin endpoint. (403/401 tests green; keyboard and 360 px are checked by the owner at Checkpoint A.)
- [x] AC-09: The parser is verified on one more fund's workbook supplied by the owner (OQ-311). Any template difference is fixed or recorded. (Atlas, Aban 1405: Persian digits, a two-row header, positive sale quantities and commodity certificates in the equity sheet are handled and tested.)

Slice 2:

- [x] AC-10: «پرتفوی اهرم», «صندوق اهرم» and «اهرم» (when the fund has a report) return the card for Aban 1405. «اهرم مؤثر ضمخا9021», «قیمت اهرم» and «اهرم ساده کال فولاد» do not.
- [x] AC-11: The card shows the AC-01/AC-02 figures, with amounts in میلیارد تومان: total assets ۴۸٬۰۹۹, purchases ۴٬۶۴۱ (bonus shares excluded), sales ۴٬۲۸۲, top-ten weight ۴۴٫۷٪.
- [x] AC-12: A named month that is not on file answers with the months on file. A fund with no report answers with one sentence. Neither is charged.
- [x] AC-13: A card with rows charges one credit. Switching months inside the card charges nothing.
- [~] AC-14: The card has no sideways scroll at 360 px, in light and dark, and can be shared as an image. (360 px and picture tests green; device check by the owner.)
- [x] AC-15: With `FundPortfolioAnswers:Enabled=false`, no message matches. The card is not offered, and existing answers (option, snapshot, gauge) are unchanged (routing regression tests green).
- [~] AC-16: The Telegram reply for the same question is the text answer. (Uses the default text path; check by the owner.)

## Deviations

Recorded at implementation (2026-12-02); none changes what the owner sees.

- **Mapping type.** Name → symbol mappings use a new `FundPortfolioMappingReviewType.SecurityNameMapping` value instead of reusing `UnresolvedSecurity`, so they do not mix with the review queue of the v1 path. A link of a «۵۰٪ تادیه» line to its main name (OQ-310) is stored the same way.
- **Commodity certificates.** Certificates listed in the equity sheet (Atlas) get `FundEquitySecurityType.CommodityCertificate`, which already existed, and count as «سایر» in the asset mix, not as shares.
- **Filtered unique indexes.** The unique indexes on `FundSymbol` and on (`FundId`, `PeriodEndDate`) where `IsActive` also filter on `ProviderName = 'MonthlyDisclosure'`, so rows of the v1 upload path cannot collide with them.
- **Allocation and section totals.** `FundAssetAllocationSnapshots` and `FundEquitySectionTotals` are not written. The card computes the asset mix from the stored lines, and a section total that differs from the sum of its rows is stored as a `SECTION_TOTAL_MISMATCH` issue on the report.
- **Cell reader.** The extracted reader of task 3.1 is `XlsxWorkbookPackage`.
- **Card endpoint.** The month switch is `GET api/ai/v1/funds/{fundId}/portfolio?periodEnd=` under the AI facade policy (signed-in users), next to the chat API. It answers 503 while `FundPortfolioAnswers:Enabled` is false and 404 with `fund_not_found`, `no_report` or `month_not_on_file`.
- **Telegram.** `TelegramAssistantResponseRenderer.cs` is unchanged: Telegram sends the composed text answer by its default path.

## Assumptions

Each assumption is the agent's proposal, still open in `specs/open-questions.md`. Gate B accepts them unless the owner says otherwise.

- OQ-305: specs 100–111 stay as they are; this story names what it supersedes (the manual upload of 101/111, the read side of 105/108/109) in `specs/README.md`.
- OQ-306: the matching rules of requirement 16.
- OQ-307: one credit per card with rows; month switch free.
- OQ-308: every signed-in user, no plan restriction.
- OQ-309: amounts in «میلیارد تومان».
- OQ-310: zero-cost purchases are bonus shares; partly paid lines can be linked by the admin.
- OQ-311: the Ahrom workbook is committed as a test fixture; the owner supplies a second fund's workbook for AC-09.
- OQ-312: raw files are kept in the database.
- The monthly disclosure template is the one in the sample; a different template fails visibly in the preview.
