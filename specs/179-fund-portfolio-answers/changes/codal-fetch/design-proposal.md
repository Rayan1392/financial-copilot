# Design Proposal: Fetch Fund Portfolio Reports from Codal (server side)

Status: Gate A: Approved by Kamran on 2026-12-04 (decision card «تأیید طرح و برنامه», with the recommended answers 1a, 2a, 3a)

## Feature Folder

`179-fund-portfolio-answers/changes/codal-fetch` (stage 2). Stage 3 (monthly schedule) is a later change: `179-fund-portfolio-answers/changes/codal-fetch-schedule`.

## Layers / Area

Layers: backend · database · frontend · ops
Area: FinancialData · Administration

## Depends On

`179-fund-portfolio-answers/changes/fund-selection-by-symbol` (BUG-100, PR #8). The fetch imports each file for an explicit fund, using the same import path.

## Goal

An admin presses «دریافت از کدال» on `/admin/fund-portfolio`. The server finds the funds' monthly «صورت وضعیت پورتفوی» letters on Codal, downloads the workbooks, works out which fund each file belongs to, imports them through the existing preview → confirm pipeline, and shows a results table. Running the fetch again does not import anything twice.

## Discovery: verified source details (2026-12-04)

These were checked against the live Codal endpoints from the owner's computer. The production server (`vm29159-43614`) gets JSON from `search.codal.ir` (`IsAttacker:false`). Claude's cloud container cannot reach codal.ir. This section is the "verified source details" that `docs/fund-portfolio-source-policy.md` requires before an adapter can be enabled.

| Step | Endpoint | Verified behaviour |
|---|---|---|
| Company list | `GET https://search.codal.ir/api/search/v1/companies` | 5,454 rows `{sy, n, i, t, st, IG, RT}`. Funds have `IG=46`, `RT=1000002`. `sy` is the **Codal symbol**, which is not always the brand name: «بخشی صنایع سورنا» → `رویین`, «کهکشان فیروزه» → `آتش`, «بخشی بازده صنایع» → `بازبیمه`. |
| Letter search | `GET https://search.codal.ir/api/search/v2/q?Symbol=<sy>&LetterType=-1&PageNumber=<n>` with `Accept: application/json` | JSON `{Total, Page (=page count), Letters[], IsAttacker}`. A letter has `Symbol, CompanyName, Title, LetterCode, TracingNo, PublishDateTime (Jalali, Persian digits), Url, AttachmentUrl, ExcelUrl, HasAttachment`. **Portfolio letters have an empty `LetterCode`**, so they are recognised by the title «صورت وضعیت پورتفوی صندوق سرمایه گذاری دوره ۱ ماهه منتهی به YYYY/MM/DD» (with «(اصلاحیه)» on corrections). The `Search=` text parameter is ignored. Without `Accept: application/json` the answer is XML. |
| Attachments | `GET https://www.codal.ir/Reports/Attachment.aspx?LetterSerial=<serial>` (HTML) | Table `#dgAttachmentList`. Each row has `onclick="window.open('DownloadFile.aspx?id=<id>')"`, an icon (`xls.gif`) and a description. |
| Download | `GET https://www.codal.ir/Reports/DownloadFile.aspx?id=<id>` | `200`, `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`, a `PK` zip. The اهرم آبان 1405 file is byte-identical in size (160,151) to the fixture `ahrom-1405-08.xlsx` the reader already parses. |

**Multi-attachment letters (the fund-family case):** an umbrella («بخشی») fund publishes **one letter under one Codal symbol, with one workbook per sub-fund**. The sub-fund symbol is only in the attachment description:

- `رویین` (بخشی صنایع سورنا), آبان 1405: three files: «… - نماد سورنافود», «… - نماد امگا», «… - نماد رويين».
- `آتش` (کهکشان فیروزه): «…(آتش)», «…(نقرابي)».
- `بازبیمه` (بخشی بازده صنایع): «… (طعام)», «… (بازبيمه)».
- `داریوش` and `ویستا`: one file each.

All the sub-funds' workbooks carry the same fund name, which is why they collided before BUG-100.

## Proposed design

### Domain and application (Clean Architecture, DDD)

- **Port** `ICodalFundDisclosureSource` (Application) with three methods: `FindPortfolioLettersAsync(codalSymbol, fromPeriodEnd, ct)`, `GetAttachmentsAsync(letter, ct)` and `DownloadAsync(attachment, ct)`. It returns local types (`CodalPortfolioLetter`, `CodalAttachment`). Codal DTOs, the HTML parsing and the URLs stay in Infrastructure (anticorruption layer).
- **Fund detection** is pure domain code (`CodalAttachmentFundResolver`), which is easy to unit-test. For each attachment, in this order:
  1. the symbol in the description («نماد X», or «(X)» at the end), normalised with `FundSecurityName.Normalize`. That handles Arabic ي/ك, ZWNJ and digits. It is then matched against the Sapio funds' `Symbol` and aliases;
  2. otherwise, when the letter has **exactly one** attachment, the letter's own Codal symbol;
  3. otherwise the attachment is **not imported** and is shown as «صندوق تشخیص داده نشد». It is never guessed from the report name.
- **Which funds:** the funds already registered in Sapio (`InvestmentFunds`, with symbol). For each one we need its Codal symbol. Default: the fund's own symbol. When they differ (for example the sub-funds سورنافود/امگا live under `رویین`), the admin sets a «نماد کدال» per fund on the fund page. This is a new nullable column `CodalSymbol`. Letters are fetched once per distinct Codal symbol, and the attachments are routed to funds by step 1.
- **Use case** `FetchFundPortfoliosFromCodalUseCase` (Application service, orchestration only): for each Codal symbol it lists letters from the last *N* months. For each new attachment it downloads the file, runs the existing `PreviewFundPortfolioImportUseCase`, then the existing confirm with the explicit `FundId`. That reuses all reader checks, mappings, previous-month comparison and caches.
- **Idempotency** works at three levels:
  1. a new table `FundPortfolioCodalAttachments` (TracingNo + attachment id, unique) records every attachment seen with its outcome, so a re-run skips handled attachments;
  2. the file SHA-256 that already exists (`AlreadyImported`) protects against the same file under a new id;
  3. a month the fund already has is **skipped**, unless the letter is an «اصلاحیه» that is newer than the stored report, in which case it **replaces** (new revision; the old one is superseded, not deleted).
- **Run record:** `FundPortfolioCodalFetchRuns` (who, when, scope, counts, status, lease) and per-attachment rows. The admin table reads these, so the result survives a page reload, and stage 3 reuses them.

### Reliability (Release It!)

- A typed `HttpClient` with a 20 s per-request timeout and a 10 min overall run budget. Retries: 2 with jittered backoff, only for 5xx/timeouts, never for 4xx. A circuit breaker opens after 5 consecutive failures, and the run then stops with a visible reason.
- Pacing: 1 request/second toward Codal (the bot shield is real: `IsAttacker` exists). Files are limited to 10 MB, the same as upload. The run handles one Codal symbol at a time, with a bounded total (max 300 attachments per run).
- Responses are validated: JSON shape, `IsAttacker == true` stops the run, the download must be `PK` + xlsx content type, and the title must parse to a Jalali month end.
- Only one run at a time (DB lease, like Feature 181). The button is disabled while a run is active.
- Switch `CodalFundPortfolio:Enabled` (default off), base URLs in config, and structured logs and metrics per run.

### Admin UI (`/admin/fund-portfolio`)

- The «دریافت از کدال» button opens a small form: months back (default 1, max 12) and «همهٔ صندوق‌ها» or one fund. The run starts in the background, and the page polls its status every 3 s.
- Results table, one row per attachment: صندوق · نماد کدال · ماه · شرح پیوست · نتیجه (ثبت شد / جایگزین شد / تکراری / ماه موجود / صندوق تشخیص داده نشد / خطای فایل / ثبت نشد: …) · نام‌های بی‌نماد · links to the Codal letter and to the fund page.
- «نماد کدال» field on the fund detail page.

### Tests

- Unit tests for the resolver (descriptions above, Arabic letters, one vs several attachments), the title parser (normal and «اصلاحیه»), idempotency (second run imports nothing), skip vs replace, and the stop on `IsAttacker` and on the breaker.
- Infrastructure tests with recorded, sanitised fixtures of the four Codal responses (JSON search, attachment HTML with 1 and 3 rows, xlsx download). No live calls in CI.
- Vitest for the button, the polling and the table.

## Open questions for the owner

1. **Unregistered sub-funds:** a letter has a workbook for a fund that is not in Sapio yet (for example «امگا»). (a) Skip and list it as «صندوق ثبت نشده» (recommended: registering a fund stays a deliberate admin act); or (b) register it automatically from the symbol in the catalog.
2. **Unresolved security names:** a fetched file has names without a symbol. (a) Import anyway, and the names appear for mapping later on the existing review page (recommended: same as a manual import without choices); or (b) leave the file as a pending preview for the admin.
3. **Default range:** (a) last month only, with up to 12 months back on request (recommended); or (b) always backfill 12 months on the first run.
4. **Anything from the lost original prompt** that this misses (for example, Telegram notifications after a fetch)?

## Out of scope

- Stage 3 (monthly schedule): a separate proposal after this ships. It reuses the run record and lease.
- Funds not registered in Sapio, unless the answer to question 1 is (b).
- Non-portfolio fund letters (NAV, assemblies).

## Risks

- Codal can change the HTML of the attachments page. Then the parser fails visibly («خطای ساختار کدال»), and the import path is unaffected.
- Codal may rate-limit or flag the server as an attacker. Pacing, the breaker and the stop are designed for that; if it happens, the manual upload still works.
