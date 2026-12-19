# F215 C4.7 — Rising and falling wedges

Gates A and B explicitly approved by Kamran on 2026-12-19. Base develop 7cd52a9b1739a92a58d65c7cb34f8ea1d64654f9.
References [F215](../design-proposal.md), [triangles](../phase-c4-3-triangles/design-proposal.md), [flags](../phase-c4-4-flags/design-proposal.md).

## Approved design

Explicit Persian wedge scan on desktop and mobile. Shape describes the slope of both lines. Record actual breakout direction independently, including breaks with the slope. Default to active confirmed breaks, with forming, near-break and historical filters. Show dates, contact count, contraction, both bounds and theoretical intersection in trading intervals. On focus draw the two guides, contacts, first knowable date, trigger levels and subsequent evidence. Never assign a calendar date to a future intersection. Preserve manual drawings, indicators and viewport on exit.

Use confirmed C3 swings on closed adjusted daily, weekly and Shamsi monthly groups with Close or Last. Reject gaps, halt crossings, invalid adjustments and missing selected prices. Proposed thresholds require validation.

- At least five alternating contacts, two per side, spanning 10–120 trading intervals. Fit through first and last contacts on each side. Check intermediate contacts and prior close containment within half the contemporaneous ATR(14). Freeze anchors at final confirmation. No backdated signals.
- Each line must move more than half the availability ATR over the span. For a rising wedge, lower slope > upper slope > 0. For a falling wedge, upper slope < lower slope < 0. Require positive levels and width, at least 25% contraction by the final contact and intersection after availability. Exclude flat sides, triangles, parallel flags and spreading channels. Rank by most contacts, least normalized error then earliest origin. Preserve stable anchor identities across replay.
- Freeze margin at half the availability ATR. From availability onward require a completed close strictly outside an edge by more than the margin. A wick or equality cannot confirm. Expire unbroken setups at the intersection or 60 subsequent intervals, whichever comes first. Interrupt on unusable data.
- Freeze the broken edge at confirmation. Project one initial width in actual breakout direction, omitting nonpositive targets. Compare volume with 20 preceding bars, showing unknown for incomplete volume. A later touch within the frozen margin closing on the breakout side is a retest. Check subsequent closes for re-entry beyond the margin, then target, then expiry at 20 intervals. Keep terminal history.

Reuse chart and structure audiences and the shared daily C3/C4 credit cap per user and instrument. Disclose successful empty scan cost. No debit for unavailable, insufficient or stale input, filtering or focus. Independent default-off TECHNICAL_CHART_RISING_WEDGE_ENABLED and TECHNICAL_CHART_FALLING_WEDGE_ENABLED. No migration, orders, alerts, scanner, chat or live bars.

## Approved implementation sequence

1. Record acceptance criteria and baseline. Isolate geometry shared with TriangleEngine without changing triangle classifications. Implement wedge fits, frozen evidence and lifecycle.
2. Add gated status and scan endpoints, revision checks, shared billing and Compose switches.
3. Add typed calls, Persian filters, native chart overlay and mobile details with stale-response guards.
4. Verify mirrored shapes in both breakout directions, exact thresholds, early crossings, replay, competing patterns, access and PostgreSQL billing concurrency. Run builds and regressions, then desktop, phone and authenticated mini app checks.
5. Update Persian release notes and report gaps. Require independent analyst-labelled precision, recall and lag per shape, separate event study and owner review before activation.
