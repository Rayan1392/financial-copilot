# BUG-120 — Monthly activity report wording answers with the monthly sales chart

## Feature Folder   `113-monthly-sales-trend-chart-export-and-query-aliases/changes/monthly-performance-report-alias`
## Layers / Area    backend · AI
## Priority         P1
## Complexity       S
## Depends On       None
## References       `design-proposal.md` (this folder), `specs/144-quarterly-financial-reports-table`, `specs/077-ai-monthly-production-sales-trend-query/changes/use-understood-company-on-trend-route`

## Story
As a chat user, when I ask «گزارش عملکرد ماهانه فباهنر» I get the monthly sales chart of فباهنر, not
"symbol «ماهانهفباهنر» not found".

## Scope
Recognition only: the four wordings «گزارش عملکرد ماهانه», «گزارش فعالیت ماهانه», «عملکرد ماهانه», «فعالیت ماهانه»
go to the existing `monthly_activity_trend` answer; the quarterly table does not take a monthly question; report words
are never company mentions.

## Out of scope
Bare «گزارش ماهانه X» (also used for fund portfolios); a new "latest monthly report" answer.

## Acceptance criteria
1. The four wordings with فباهنر: top capability `monthly_activity_trend`, only company mention «فباهنر», not the
   quarterly table, trend route symbol «فباهنر».
2. «گزارش عملکرد فباهنر», «گزارش عملکرد فصلی فباهنر», «گزارش عملکرد فصلی و ماهانه فباهنر» stay the quarterly table
   with company mention «فباهنر».
3. The Feature 161 routing baseline (request objects) is unchanged.

## Assumptions
No listed symbol is spelled «عملکرد» or «فعالیت».
