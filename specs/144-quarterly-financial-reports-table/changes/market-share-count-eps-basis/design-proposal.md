# Design Proposal: market share count as the comparable EPS basis

Status: Gate A: Approved by Kamran on 2026-12-01

Change of Feature 144. Layers: backend (application, infrastructure, API/worker composition) | frontend | ops.
Area: FinancialData. No database migration.

## 1. Problem

The quarterly report recalculates EPS of every column on one share basis: item 153 («تعداد سهام شرکت - به هزار سهم») of the
newest selected quarter. After a capital increase, the newest income statement can still carry the old share count, so EPS of all
quarters is overstated until a newer statement arrives. A newest statement without a usable item 153 leaves every EPS cell empty.

Current behavior (`QuarterlyFinancialReportsNormalizer`, covered by
`Normalize_UsesLatestSelectedQuarterShareBasisForEveryQuarterAndComparableEps`):

- Money rows, net profit included, are differences of cumulative reports. They are **not** adjusted for capital.
- EPS = standalone net profit (million IRR) × 1000 ÷ shared basis (thousand shares).
- Row 153 shows the shared basis in every column.

## 2. Decisions already taken by the owner (OQ-284, 2026-12-01)

1. The TSETMC share count replaces the statement basis only when it is **larger**. A smaller value is treated as TSETMC lagging.
2. The new basis applies to **all** quarters of the table, never to the newest column alone.
3. A request for a past period (`EndingPeriod` set) keeps the statement basis.
4. When the newest report has no usable item 153, the TSETMC share count is used.

## 3. Rule

Inputs: `statement` = verified item 153 of the newest selected report (thousand shares); `market` =
`floor(TradingInstruments.TotalShares / 1000)` (thousand shares).

| Condition | Basis |
|---|---|
| Switch off, `EndingPeriod` set, market value unavailable, or `market` < 1 | statement (today's behavior) |
| The newest selected period has no report at all | unavailable (today's behavior) |
| `statement` missing, unverified or not positive | market |
| `market` > `statement` | market |
| otherwise | statement |

Only the share basis changes. Profit rows, margins, the EPS numerator and its validations stay as today. A failed numerator
validation still leaves that EPS cell empty.

### Units and the nominal value

- `TotalShares / 1000` is a unit conversion (shares → thousand shares). It does **not** depend on the nominal value.
- Registered capital (million IRR) = `TotalShares × nominal value (IRR) / 1,000,000`. The nominal value is read from
  configuration (1000 IRR). It is used only to state the capital in the note below the table.
- With a nominal value of 1000 both numbers are equal. They stay separate in code so a configuration change cannot alter EPS.

## 4. Design

### Application (policy)

- New port `IIssuedShareCountReader`: given the resolved company id, returns `IssuedShareCount(TotalShares, ObservedAt)` or null.
- `MarketShareBasisConfiguration(Enabled, ShareNominalValueRials)`.
- `QuarterlyFinancialReportsQueryUseCase` reads the count only when the switch is on and `EndingPeriod` is null, and passes it to
  `QuarterlyFinancialReportsNormalizer`. The rule of section 3 lives in the normalizer, beside today's basis rule.
- `QuarterlyComparableEvidence` gains the market share count, its observation time and the capital. When the market basis is used,
  `Method`, `ShareBasisType`, `Reconciliation` and the cell's normalization policy say so; the statement values stay in the raw fields.
- `QuarterlyFinancialReportTableResult` gains one optional Persian note, written by the backend and used by every channel, for example:
  «مبنای EPS: ۶۰٬۰۰۰٬۰۰۰ هزار سهم بر اساس تعداد سهام بازار (TSETMC)، معادل سرمایهٔ ۶۰٬۰۰۰٬۰۰۰ میلیون ریال با ارزش اسمی
  ۱٬۰۰۰ ریال. گزارش آخر: ۴۷٬۶۱۶٬۳۴۳ هزار سهم.» No note when the statement basis is used.

### Infrastructure (adapter)

- EF reader over the existing tables. It takes `Companies.InstrumentCode` and `SymbolIsin` of the resolved company and selects the
  `TradingInstruments` row with that instrument code (and that ISIN when both are present). This excludes rights («حق تقدم»)
  instruments, which have their own codes. No match, no value, or matching rows that disagree → null.
- Bounded wait (2 s). A timeout or read error logs a warning and keeps the statement basis; the report never fails because of this read.
- One information log line when the market basis is applied: symbol, statement value, market value, observation time.

### Presentation

- Text answer (`RenderQuarterly`): show the note; the per-quarter «مبنای EPS مقایسه‌ای» lines must name TSETMC instead of
  attributing the share count to the reference report.
- Web and mobile table: add the note to `provenanceNotes` for the general and the banking template.

### Configuration and release

- `QuarterlyFinancialReports:MarketShareBasis:Enabled` (default `false`).
- `QuarterlyFinancialReports:ShareNominalValueRials` (default `1000`; start-up fails when not positive).
- Set in API and Worker `appsettings.json`, in the `application-environment` block of `docker-compose.yml`, and in `.env.example`
  (production images have no `appsettings.json`).
- Rollback: turn the switch off. Nothing is written to the database.

### Amendment (OQ-285, approved by Kamran on 2026-12-01 with Gate B)

The share basis note is not part of the collapsed `provenanceNotes` list. It is an always visible line under the web and mobile
table, and it is drawn on the shared table picture. This replaces the «Web and mobile table» bullet above.

## 5. Effects

Every reader of the shared quarterly use case changes together: the chat table (web, mobile, shared picture, Telegram text), the
symbol snapshot (EPS and its year-over-year change), and the company data given to AI analysis. The snapshot shows no note in this
change.

## 6. Out of scope

- CyclicalWaves chat mode: it shows the provider's own EPS and is not adjusted.
- Adjusting money rows, weighted-average shares, a new capital row in the table, capital history.
- P/E, market capitalization (OQ-100), other reports.
- Detecting an approved but unregistered capital increase from Codal announcements.

## 7. Alternatives

| Alternative | Why not |
|---|---|
| Overwrite item 153 of the stored statement | Destroys source data and its provenance; historical answers would change. |
| Adjust only in the renderer or frontend | Snapshot and AI analysis would show a different EPS from the table. |
| Read `ZTitad` of the web service | Not stored today (log comparison only, Feature 177). |
| Take any difference | Rejected by the owner (decision 1). |

## 8. Dependencies

- **Feature 177 slice 1** provides `TradingInstruments.TotalShares`. It is not committed or released yet, and
  `TsetmcMarketWatch:TotalSharesEnabled` is off. This change needs it committed before implementation, and its switch on and
  AC-10 (stored count equals the source page) confirmed before this change's switch is turned on. AC-09 (price comparison) is not needed.

## 9. Risks and assumptions

- **Open (OQ-283):** when TSETMC changes the share count during a capital increase is not known. If it changes only after
  registration, this change covers "registered but the statement is old", not "approved but not registered".
- A wrong instrument match would distort EPS strongly. Mitigation: code and ISIN match, the visible note, the log line.
- No upper limit on `market / statement` is proposed: a revaluation capital increase can multiply the share count many times.
- A capital **decrease** is not reflected until a newer statement arrives (accepted with decision 1).
- `TotalSharesObservedAt` is the time the present value was first seen, not the last read, so age cannot be judged from it. A stale
  value can only be applied if it is larger than the statement's.
- The same question can give a different EPS after the share count changes; the note shows which basis was used.
- Assumption: the nominal value of every company in this report is 1000 IRR (owner's statement); it is used only in the note.
- Not yet verified: how many report companies have a matching instrument with a share count. Check with a read-only query in production.

## 10. Verification

- Unit: each row of the section 3 table; all columns share the basis; profit rows unchanged; EPS example (net profit 4,736,365
  million IRR: 99 on basis 47,616,343, 79 on basis 60,000,000); switch off keeps today's output; note and capital text.
- Reader: main instrument chosen, rights instrument ignored, no match and disagreeing rows give null, failure keeps the statement basis.
- Frontend: note shown for general and banking tables.
- Existing 144 tests stay green with no change of expectation; architecture tests.
- Owner, production: three companies, among them one with a recent capital increase.
- At implementation, update the «Registered capital» entry of `docs/domain-glossary.md`.
