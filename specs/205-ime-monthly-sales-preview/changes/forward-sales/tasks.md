# Tasks: count سلف in the IME sales preview (BUG-168)

Status: Gate A approved 2026-12-17 04:50 UTC (OQ-604: every company); Gate B approved 2026-12-17 05:07 UTC (card «تأیید، شروع کن»)

## Tasks

- [x] T1 `ImeSalesPreviewQuery`: IME value of the estimate, calibration months and month comparisons = spot + export + forward; admin list ordered by that total.
- [x] T2 `ImeSalesPreviewCard` + text composer + web card: total «فروش در بورس کالا» with split «نقدی و نسیه · صادراتی · سلف»; drop «(در برآورد نیست)»; «no sales» only when all are 0; note that سلف counts in the month it is traded.
- [x] T3 FR-10 row under the monthly chart and MCP `get_ime_monthly_sales` use the same total (one owner of the rule).
- [x] T4 214 card KPI: «صادراتی X٪» and «سلف Y٪» as two labelled values (web, picture, Telegram text).
- [x] T5 Unit tests: forward-only company (فولاد-like) gets an estimate; mixed company; card text; 214 KPI. Vitest for both cards.
- [x] T6 docs/ime-physical-trades.md, bugs.md BUG-168 status, CHANGELOG Fixed line.

T3 note: the FR-10 row and MCP read the same card (`ImeSalesPreviewCard.SalesValue`); no change of their own.

No migration (the monthly aggregate already stores the forward group). No new switch.
