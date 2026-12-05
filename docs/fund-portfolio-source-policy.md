# Fund portfolio source policy

Fund portfolio acquisition is provider-neutral. A source adapter must provide stable object
identifiers, bounded discovery, and a controlled download reference before it can be enabled.

No Codal URL, vendor endpoint, SEO page, or scraping behavior may be implemented from assumption.
An adapter requires verified source details, credentials/configuration policy, and sanitized fixtures.
Until then, manual upload and an explicitly configured local/object-storage prefix are the only
supported acquisition paths; scheduled discovery must remain unavailable when no verified adapter
is configured.

## Codal adapter (change 179 «codal-fetch», 2026-12-04)

The Codal endpoints were verified on 2026-12-04 and are recorded in
`specs/179-fund-portfolio-answers/changes/codal-fetch/design-proposal.md`: the JSON letter search
(`search.codal.ir/api/search/v2/q`), the attachments page (`www.codal.ir/Reports/Attachment.aspx`) and the download
(`www.codal.ir/Reports/DownloadFile.aspx`). They need no credentials. The adapter is `CodalFundDisclosureClient`
(configuration section `CodalFundPortfolio`, off by default). It feeds the Feature 179 monthly import (preview, then
confirm for an explicit fund), not the older scheduled-discovery source registry. Its runs are manual («دریافت از کدال»);
a schedule is a separate change.

### Automatic daily run (change «codal-fetch-schedule», 2026-12-04)

With `CodalFundPortfolio:Schedule:Enabled` (and `CodalFundPortfolio:Enabled`) the worker queues one run a day for all funds
and the last month, on Jalali days 5 to 25 from 10:00 Tehran (configurable). Settled attachments are skipped, so a daily
run costs one search per Codal symbol plus downloads of new letters only. See
`specs/179-fund-portfolio-answers/changes/codal-fetch-schedule/`.

### Throttling and per-item failures (BUG-104, change «codal-fetch-resilience», 2026-12-04)

Codal throttles bursts: the search API answers HTTP 429, and the attachments page (and possibly the download) answers
HTTP 200 with a «تأیید کاربر» (user verification) page instead of the content. The adapter recognizes that page by its
title (`CodalVerificationPage`), never solves or bypasses it, cools down (`ThrottleCooldownSeconds`, default 60, doubling,
jittered) and asks again at most `MaxThrottleRetries` times (default 2); then it is a block and the run stops. The default
pace is one request per 2 s (`DelayBetweenRequestsMilliseconds`).

Any other failure of one symbol's search, one letter's attachments page or one download is recorded as an unsettled result
row (`LettersUnavailable`, `AttachmentsUnavailable`, `DownloadFailed`) with the fund, month, letter link and reason, is
logged as a structured warning, and the run goes on; it ends `PartialSuccess` («تمام شد با خطا») and the next run retries
those rows. Three source failures in a row stop the run. See `specs/179-fund-portfolio-answers/changes/codal-fetch-resilience/`.

### Codal's portfolio list and the request budget (change «codal-fetch-skip-stored», 2026-12-04)

A run over all funds no longer searches one Codal symbol after another. It pages Codal's own list of fund portfolio
letters (`search.codal.ir/api/search/v2/q?…&LetterType=8&PageNumber=N`, the JSON behind `ReportList.aspx?LetterType=8`;
verified 2026-12-04: only «صورت وضعیت پورتفوی» letters of every fund, 20 a page, newest first). Before any request for a
letter, `CodalLetterSkipPolicy` decides from the list row alone: a letter whose fund(s) already have an active report for
the title's period end is not opened (`AlreadyStored`); a correction is read once (a settled row of that letter per fund
ends it); everything else is opened, downloaded and imported. A fund Codal names but Sapio does not have is registered
from Codal (owner's decision 2026-12-04, reversing the earlier «do not register automatically»): linked to the catalog's
fund unit when exactly one has that symbol, otherwise without a market instrument; a sub-fund keeps the umbrella's Codal
symbol. Each run saves a stop point (newest publish time handled, or the oldest failed letter) and the next run stops
paging there when the stop point covers its window, so a daily run reads only the new list pages. A one-fund run keeps the
per-symbol search with the same skip rule. Bounds: `MaxListPages` (default 500) plus the existing pace, cool-down,
breaker, file cap and time budget. See `specs/179-fund-portfolio-answers/changes/codal-fetch-skip-stored/`.

## Funds with no exchange symbol (change 179 «unlisted-funds», 2026-12-05)

An issue/redeem fund (no exchange symbol, e.g. «مشترک پیشرو مفید») is stored with `FundSymbol = NULL` and
`TradingInstrumentId = NULL`; its Codal symbol, when known, is in `CodalSymbol` (the filtered unique index
`UX_InvestmentFunds_FundSymbol` ignores null symbols, so any number of such funds coexist).

- Manual upload: «صندوق جدید…» → «این صندوق نماد بورسی ندارد» (name, optional Codal symbol, other names). The confirm
  refuses (`409 FUND_EXISTS` with `existingFundId`) when a registered fund already carries the new fund's name, Codal
  symbol or an alias (compared after `FundSecurityName.Normalize`, without spaces). Rules: `UnlistedFundRules`.
- Codal fetch: a fund with no single free catalog fund unit is registered the same way (`CodalSymbol` = the letter's Codal
  symbol; a sub-fund's own symbol from the attachment description is kept as an alias). Before creating one, an existing
  fund is looked up by symbol, alias, Codal symbol and report name, so the manual and Codal paths reach one record.
- Preview auto-detect also matches an unlisted fund's Codal symbol; chat names an unlisted fund by its name, Codal symbol,
  official name and aliases (listed funds keep their names unchanged).
- Funds registered by older Codal runs with the Codal symbol in `FundSymbol` are moved by the admin's
  «صندوق‌های بدون نماد معاملاتی» dry run / apply (`POST /api/v1/admin/fund-portfolio-imports/unlisted-fund-cleanup`).
  Production on 2026-12-05 had none (147 funds, all with a symbol and an instrument).

See `specs/179-fund-portfolio-answers/changes/unlisted-funds/`.
