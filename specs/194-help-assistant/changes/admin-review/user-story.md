# User Story: Admin review page for help-assistant questions

## Feature Folder

`194-help-assistant/changes/admin-review`

## Layers / Area

Layers: backend | database | frontend
Area: Administration | AI

## Priority

P2

## Complexity

M

## Depends On

194-help-assistant

## References

- `specs/194-help-assistant/changes/admin-review/design-proposal.md` (approved at Gate A 2026-12-08)
- `specs/194-help-assistant/user-story.md` (FR-10 interaction log, D9 90-day retention)
- Data model: `ConversationDbContext.HelpAssistantInteractions` (`HelpAssistantInteractionRow`,
  `src/backend/FinancialCopilot.Infrastructure/Conversations/Persistence/HelpAssistantInteractionPersistence.cs`)
- Pattern to follow: Feature 164 admin conversation logs (`AdminAiConversationLogsController`,
  `src/frontend/src/components/admin/ai-conversation-logs-panel.tsx`, `ai-conversation-log-drawer.tsx`)
- Mockups: `/mnt/project-files/help-chatbot/admin-review/tab-*.png`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio admin,
I want one compact page that shows what people ask the help assistant, how it answered, what they disliked and what the
guides are missing,
so that I can fix the guides and spot provider problems without reading SQL.

## Business Context

The help assistant (v1.84.0) stores every exchange for 90 days, but nobody can read them except through SQL. The owner wants a
user-friendly admin page with good filters, split into tabs instead of one long page of stacked sections.

## Scope

- Admin sidebar item «دستیار راهنما» (group «کاربران و پشتیبانی») opening a section with four tabs; the tab is kept in the
  URL (`/admin?section=help-assistant&tab=…`).
- Tab «نمای کلی»: range chips, KPI cards, daily stacked chart by result, results table, most-cited pages, models.
- Tab «پرسش‌ها»: filters, quick chips with counts, paged table, side drawer with the full exchange.
- Tab «کمبودهای راهنما»: «در راهنما نبود» and 👎 questions grouped by normalized text.
- Tab «وضعیت و تنظیمات»: read-only config, today's usage, breaker state.
- Store `UserId`, `PagePaths`, `Attempts` and `FailureReason` on new rows.

## Out Of Scope

- Marking a gap as fixed, editing settings from the page, Excel export, cost in Toman, Telegram (→ `specs/backlog.md`).
- Back-filling the new columns on rows written before the migration (they show «—»).

## Functional Requirements

1. **Columns.** New rows store `UserId` (the asking user), `PagePaths` (pages the answer linked to, `|`-joined, ≤ 500 chars),
   `Attempts` (model calls made for this exchange, including region-403 retries and fallback; 0 when no call was made) and
   `FailureReason` (the sanitized reason already logged, e.g. `http_403:unsupported_country_region_territory`, ≤ 100 chars).
   `UserKeyHash` stays for feedback ownership.
2. **List.** `GET …/interactions` returns newest-first pages (20/50/100) filtered by Tehran-day range (UTC bounds from the
   client, max 90 days), text (question or answer, case-insensitive, ≤ 200 chars), result (`answered`, `not_in_guide`,
   `ask_main_chat`, `off_topic`, `limit`, `failure`), feedback (`up`, `down`, `none`), channel (`web`, `mobile`), user
   (phone/email/name/id, same matching and "too broad" rule as Feature 164), `slow` (latency > 10 s). Each item: id, time,
   user (id, display name, phone/email when known), question (≤ 200 chars preview), result, feedback, channel, latency.
   The response also carries counts for the quick chips over the same range and other filters.
3. **Result mapping (one owner).** `answered` = outcome answered + disposition Answered; `not_in_guide` = disposition
   NotInGuide; `ask_main_chat` = AskMainChat; `off_topic` = OffTopic; `limit` = daily/global limit; `failure` = breaker open,
   timeout, model failed, invalid output. The mapping lives in one Application class used by list, summary and gaps.
4. **Detail.** `GET …/interactions/{id}`: full question and answer, cited pages with their Persian labels from the corpus,
   result, raw outcome, failure reason, feedback, provider, model, fallback, attempts, tokens (input, cached, output),
   latency, history count, corpus hash, user, and the same user's other questions in the last 7 days (max 10).
5. **Summary.** `GET …/summary`: totals (questions, distinct users, answered share, 👍 share of rated rows and counts,
   median and p95 latency of rows with a model call, input/cached/output tokens), previous-period question count for the
   trend, daily series by result (Tehran days), result counts, top 10 cited pages, counts by provider+model, fallback count,
   rows with Attempts > 1.
6. **Gaps.** `GET …/gaps`: rows with result `not_in_guide` or feedback 👎, grouped by normalized question (trim, collapse
   spaces, Arabic ي/ك → Persian, remove ZWNJ and trailing «؟?!.»), top 100 by count: sample question, count, distinct users,
   reason (not in guide / 👎 / both), last time, one sample id (opens the drawer). Tab badge = groups seen in the last 7 days.
7. **Status.** The existing provider endpoint stays; a new `GET …/status` (same permission as the page) adds today's
   global usage against the limit, users who reached their daily limit today, and breaker state, plus the provider
   fields, limits, retention, corpus hash and size.
8. **UI.** Light admin look, RTL, Persian digits; filters in one row that wraps; the drawer is a side sheet on desktop and a
   bottom sheet on phone; tables become card lists below `md`; tabs scroll sideways on phone. Empty, loading and error states
   on every tab. The drawer links to the customer view (existing admin customer dialog) when the row has a user.

## Data / Schema

`ConversationDbContext`, table `HelpAssistantInteractions`: add `UserId uuid NULL`, `PagePaths varchar(500) NULL`,
`Attempts int NOT NULL DEFAULT 0`, `FailureReason varchar(100) NULL`; index `(UserId, CreatedAt)`. One migration
`AddHelpAssistantInteractionReviewColumns`. Existing index `CreatedAt` serves range queries.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `api/v1/admin/help-assistant/interactions` | filters, page, pageSize | page + chip counts | AdminUsersRead |
| GET | `api/v1/admin/help-assistant/interactions/{id}` | — | detail | AdminUsersRead, 404 if missing |
| GET | `api/v1/admin/help-assistant/summary` | fromUtc, toUtc | summary | AdminUsersRead |
| GET | `api/v1/admin/help-assistant/gaps` | fromUtc, toUtc | groups | AdminUsersRead |
| GET | `api/v1/admin/help-assistant/status` | — | status | AdminUsersRead |

## UI

`src/frontend/src/components/admin/help-assistant/` (page, four tab components, drawer, labels), wired into `AdminPage`
navigation. Labels as in the mockups.

## Non-Functional Requirements

- Read-only, AdminUsersRead, authenticated-actor rate limit, tenant scope like Feature 164 (rows have no tenant: the user
  join applies the actor's tenant when a user filter is given; the page is for platform admins).
- Range ≤ 90 days enforced server-side (400 otherwise); page size ≤ 100; gaps grouped in SQL over ≤ 90 days, top 100.
- Percentiles computed in PostgreSQL (`percentile_cont`); no full-table load into memory.
- No new outbound calls.

## Acceptance Criteria

- [ ] AC-1 A new exchange stores UserId, PagePaths, Attempts (2 after one region-403 retry) and FailureReason on failure.
- [ ] AC-2 List filters (range, text, result, feedback, channel, user, slow) each narrow the result; chip counts match.
- [ ] AC-3 Range > 90 days or page size > 100 → 400; non-admin → 403.
- [ ] AC-4 Detail shows full texts, cited page labels, attempts, tokens and the user's other questions.
- [ ] AC-5 Summary numbers match a hand-built fixture (totals, shares, p50/p95, daily series in Tehran days).
- [ ] AC-6 Gaps group «چطور اشتراکم رو منتقل کنم؟» and «چطور اشتراکم رو منتقل کنم» together.
- [ ] AC-7 Sections are tabs, tab kept in URL; no stacked long page.
- [ ] AC-8 Screenshots of the four tabs (desktop) and the questions tab + drawer on a 390 px phone in the PR.
- [ ] AC-9 Old rows (no new columns) render with «—» and never break a tab.

## Assumptions

- Admins of the platform tenant see all rows (help rows carry no tenant).
- Tokens only; Toman cost is backlog.
