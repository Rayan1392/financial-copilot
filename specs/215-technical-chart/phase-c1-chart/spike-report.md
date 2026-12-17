# Phase C1 task 1 — chart library spike (2026-12-17)

Same screen built twice on 2,367 real daily bars of فولاد (raw basis, 1395 → 1405/09/25, from the Sapio MCP), six panes (price with MA 20/50/200 + Bollinger, volume, RSI, MACD, two more oscillators). Pages: `/mnt/project-files/technical-chart/spike/` (artifact "Sapio chart library spike"). Measured with Playwright, Pixel 7 emulation, touch events, CPU throttled 4× (mid-range phone); three runs each.

| | KLineChart 10.1.1 | Lightweight Charts 5.4.0 |
|---|---|---|
| Size (minified UMD, gzip -9) | 61 KB | 63 KB |
| Data → first paint, 2,367 bars, 6 panes | 242–351 ms | 444–570 ms (includes our JS indicator math) |
| Touch pan / pinch zoom | works; page does not scroll (`scrollY` 0) | works; page does not scroll |
| Tap-to-draw trend line on touch | built in (`segment`), two taps, handles to move points, editable afterwards | had to write a primitive; two taps draw it, but no handles, select, move or delete (all ours to build) |
| Channel / Fibonacci / ray / horizontal | built in | ours to build |
| Sapio zone (custom overlay) | `registerOverlay` with `createPointFigures`, ~10 lines | series primitive, ~10 lines |
| Indicator panes | built in (not used in production: our TS port draws the values) | `addPane` + series per pane |
| Attribution | Apache NOTICE only | TradingView logo shown on the chart (required attribution) |
| Persian digits / Shamsi labels | `setFormatter` | `localization` + `tickMarkFormatter` |

Weak points of KLineChart seen: default indicator tooltips and axis precision are Latin/4 decimals (replaced by our own indicators and formatter); the first part of a touch drag pans a little less than the finger (tune or accept); six panes are cramped on a phone (C1 caps the phone at five).

Not covered by the spike: real Telegram and Bale WebViews on a phone (needs the route deployed behind the switch; checked at launch as AC-4). The Mini App bridge already disables vertical swipes.

**Result: KLineChart 10 is kept (OQ-607).** It is faster here and saves building touch drawing tools for C2.
