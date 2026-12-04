# Design proposal: keep the Codal fetch running on bad responses (BUG-104)

Status: Gate A: Approved by Kamran on 2026-12-04 (decision card «تأیید طرح و برنامه», design and plan together)

## Feature Folder   `179-fund-portfolio-answers/changes/codal-fetch-resilience`
## Layers / Area    backend|frontend · FinancialData
## Priority         P1
## Complexity       M
## Depends On       179 `changes/codal-fetch`, `changes/codal-fetch-schedule` (released in v1.53.0)
## References       `specs/179-fund-portfolio-answers/changes/codal-fetch/design-proposal.md`, `docs/fund-portfolio-source-policy.md`, `src/backend/FinancialCopilot.Application/FinancialData/FundPortfolio/CodalFetch/`, `src/backend/FinancialCopilot.Infrastructure/Financial/FundPortfolio/Codal/`

## The defect (reported by the owner 2026-12-04, v1.53.x)

A run of «دریافت از کدال» stopped after 33 letters with 0 files:
«پاسخ کدال شکل مورد انتظار را نداشت؛ اجرا متوقف شد. (attachments page without the attachment list)».

`CodalFetchRunner.ExecuteAsync` catches every `UnexpectedResponse` and `Unavailable` around the whole run, so one bad page of
one letter ends the run. Nothing records which fund, month or letter failed; the stop message has only the parser text.

## Root cause (checked 2026-12-04 from the owner's computer, a normal browser)

- The same attachments page (`Reports/Attachment.aspx?LetterSerial=…`, «رویین», 1405/07) answered **HTTP 200** with a
  «تأیید کاربر» (user verification) page instead of the attachments list, and a few seconds later answered normally with
  the list (3 workbooks). At the same time `search.codal.ir/api/search/v1/companies` answered **HTTP 429** with
  «The custom error module does not recognize this error.».
- So Codal throttles bursts: the search API with a 429 (already handled as `Blocked`), the attachments page with a 200
  verification page. Our client paces 1 request per second; letter 33 was about the 70th request of the run.
- The parser saw a 200 without `dgAttachmentList` and called it an unexpected shape. It is not a layout change: the
  verified layout (`dgAttachmentList`, `Images/xls.gif`, `DownloadFile.aspx?id=`) is unchanged on the pages checked.
- We do not solve or bypass the verification page. We slow down and wait.

## Proposed correction (no change to the approved design of `codal-fetch`; one new run status)

1. **Recognize the verification page.** `CodalAttachmentPageParser` (and the download, which can get the same page instead
   of a workbook) reports a new failure `CodalSourceFailure.Throttled` when the 200 page is the «تأیید کاربر» page (title
   or form without the list). The client then waits a cool-down (`ThrottleCooldownSeconds`, default 60, jittered) and
   tries the same request again, at most `MaxThrottleRetries` times (default 2). If it is still throttled, the failure
   becomes `Blocked`, which stops the run as today (continuing would only deepen the block). Everything done so far is kept;
   the next run (the daily schedule, or the button) continues from there, because settled files are skipped.
2. **Slower default pace.** `DelayBetweenRequestsMilliseconds` 1000 → 2000 (config, validated as today). A run of the
   observed size (~70 requests) takes about 2½ minutes, inside the 10-minute budget.
3. **One bad item never ends the run.** In `CodalFetchRunner`:
   - a symbol whose letter search fails (`UnexpectedResponse`, `Unavailable`) → a result row `LettersUnavailable` for that
     Codal symbol, the run goes on with the next symbol;
   - a letter whose attachments page fails → a row `AttachmentsUnavailable` with the fund, month, letter link and reason;
   - a workbook whose download fails (`Unavailable`, `UnexpectedResponse`, `InvalidFile`) → the existing `DownloadFailed`
     row (today only `InvalidFile` is caught).
   These rows are **not settled**: the next run tries them again automatically; files already stored stay skipped
   (idempotency unchanged). No re-fetch button is needed.
   - `Blocked` (403, 429, «IsAttacker», verification page after the cool-downs) still stops the run.
   - **Breaker:** 3 source failures in a row (no success between them) stop the run as «کدال پاسخ درستی نمی‌دهد»: Codal
     is probably down, and going on would only send more requests.
4. **Partial success.** A run that reaches the end with at least one failed row ends with the new status `PartialSuccess`
   («تمام شد با خطا») and the message «N مورد دریافت نشد؛ اجرای بعدی دوباره امتحان می‌کند.». `Succeeded` and `Failed`
   keep their meaning.
5. **Log.** Every failed row is also logged as a structured warning: run id, Codal symbol, fund symbol, month, TracingNo,
   attachment id, failure kind and reason (no page bodies, no secrets).
6. **Admin table.** The existing results table on `/admin/fund-portfolio` shows the new rows with their labels
   («فهرست اطلاعیه‌ها دریافت نشد», «فهرست پیوست‌ها دریافت نشد», «خطای دریافت فایل») in red, the fund, the month, the
   reason and the link to the letter; the status line shows «تمام شد با خطا». No layout change (the parallel
   «funds table» change edits a different table).

### Persistence

No migration. The new values fit the existing string columns (`Status` max 16: `PartialSuccess` is 14;
`Outcome` max 32). A letter-level row has an empty `AttachmentId`; a symbol-level row has `TracingNo = 0` and an empty
month. Neither is ever settled, so the settled-key index is unaffected.

## Alternatives considered

- **Keep going after the verification page** (skip the letter and continue): rejected; every following request would get
  the same page, the run would record dozens of false failures and the block might grow.
- **Solve or bypass the verification** (browser automation, cookies): rejected; not ours to bypass, and against the
  source policy.
- **Only skip and log, without the cool-down**: simpler, but the observed failure would still stop or pollute every
  long run.

## Risks

- A verification page with a different title would be read as an unexpected shape: then one letter is recorded as failed
  and the run goes on (the safe side); the breaker stops it after 3 in a row.
- Longer runs (pace 2 s, cool-downs up to 2 minutes): the time budget (10 min) still bounds a run; the next run continues.

## Plan (for Gate B)

1. Application: `CodalSourceFailure.Throttled`; `CodalFetchRunStatus.PartialSuccess`; outcomes `LettersUnavailable`,
   `AttachmentsUnavailable`; `CodalFetchRunner` per-symbol / per-letter / per-download handling, consecutive-failure
   breaker, `PartialSuccess` at the end, `ILogger` warnings per failed row.
2. Infrastructure: verification-page detection in `CodalAttachmentPageParser` and in `DownloadAsync`; cool-down and
   bounded retry in `CodalFundDisclosureClient`; options `ThrottleCooldownSeconds`, `MaxThrottleRetries` (validated);
   default pace 2000 ms in options, `appsettings.json` (API, Worker).
3. Frontend: labels/tones for the new outcomes and status in `codal-fetch-panel.tsx` and the client types; «—» for an
   empty month.
4. Tests (fakes only, no request to codal.ir): parser recognizes the verification page; client cools down and retries,
   then `Blocked`; runner skips a failed symbol / letter / download and continues, ends `PartialSuccess`, a second run
   retries only the failed ones, breaker stops after 3 in a row, `Blocked` still stops. Vitest for the new labels.
5. Docs: `specs/bugs.md` BUG-104, `CHANGELOG.md` `[Unreleased]` (Persian note), `docs/fund-portfolio-source-policy.md`
   (throttling behaviour), `tasks.md` in this folder.
6. Verify: `dotnet build -c Release`, unit tests (`Codal*`, `Fund*`), architecture tests, admin Vitest. PR to `develop`.

## Acceptance criteria

- AC-01: A run where one letter's attachments page is malformed records that letter (fund, month, letter link, reason)
  as «فهرست پیوست‌ها دریافت نشد», continues with the next letters and ends «تمام شد با خطا».
- AC-02: The same for a failed letter search of one symbol and for a failed download.
- AC-03: The next run retries exactly the failed items; stored files are not stored again.
- AC-04: A verification page is waited out (cool-down, bounded retries); if it persists, the run stops as blocked, keeps
  its rows and names the letter it stopped on.
- AC-05: 3 failures in a row stop the run with a clear message.
- AC-06: (owner, production) the next full run completes or ends «تمام شد با خطا» with the failed rows listed.
