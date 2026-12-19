# Feature 215 C3 — offline analyst holdout

This executable calls the production Domain engine directly. It scores the complete history of confirmed objects in each window, including subsequent breaks, before UI ranking, filtering and layer selection. Never use a screenshot of the currently visible layers as a proxy for this target. It makes no network calls or database changes.

## Before running

1. A reviewer selects previously unseen instruments, excluding all calibration instruments. Use 20 rising, 20 falling and 20 range windows at minimum. Add further windows if needed for 30 positives and 10 negative windows per family. A negative window has zero labels for that family. Use the same frozen daily adjusted close inputs as F199. Preserve session order, instrument joins, halt and defect flags. Use one window per instrument and cutoff. No future bar is part of an input.
2. Without seeing engine predictions, the analyst records all confirmed objects, price evidence at the first and last touch dates and the earliest defensible confirmation date. Use the exchange session dates in ISO format. Specify resistance at origin, not after a role change. For channels use the side of the defining trend line. If the same channel has two independent confirmations, document the distinction before freeze. Include ATR warmup before the first label. Enter an explicit empty labels array for negatives.
3. Freeze the UTF-8 JSON, reviewer identity, version of the adjustment pipeline and calibration list. Record its SHA-256 outside the evaluation process before looking at predictions. The scorer checks that supplied digest, not analyst independence. A new review is required if labels or calibration change. Never tune against the held-out results.

## Input format

See [selftest.py](selftest.py) for a runnable, deliberately ineligible synthetic example.

- Root: `engine` (currently `c3-daily-1`), `analyst` (reviewer ID), `calibration` (Int64 instrument IDs), `windows` (array).
- Window: `insCode` (Int64 JSON integer, preserve digits), `revision` (source version), `regime` (rising, falling or range), `bars`, `labels`.
- Bar: `date`, adjusted `open`, `high`, `low`, `close`, `facts`, `defects`. Use the Domain flag names, including None when applicable. Only OHLC and flags are needed by this engine.
- Label: `kind` (Zone, Line or Channel), `resistance` (boolean), `start`, `end`, `confirmed`, `bottomStart`, `topStart`, `bottomEnd`, `topEnd`. For a zone enter its center twice at each endpoint. For a line enter its price twice. For a channel enter both prices.

## Run from the repository root

```powershell
dotnet build tests/ChartStructureValidation -c Release
python tests/ChartStructureValidation/selftest.py
dotnet tests/ChartStructureValidation/bin/Release/net10.0/ChartStructureValidation.dll $frozenFile $registeredSha256 > score.json
```

Check exit status and the report. An incomplete set cannot pass. An invalid input fails without a score. Maximum-cardinality bipartite matching applies per window, family and defining side with overlapping spans. Compare both endpoints within half of that session's Wilder ATR(14). Each extra prediction counts as an FP even if it matches an already assigned label. Misses count as FN. A compatible prediction preceding all compatible labels, a shape preceding a touch confirmation or an event at or before shape confirmation is flagged early. Inspect the examples alongside the independent prefix tests.

Required per family: precision >= 0.80, recall >= 0.70, minimum sample counts and zero premature confirmations overall. Owner review remains separate. Never publish raw inputs or user identifiers.

## C4.1 offline evaluation

Run `python divergence_score.py windows.json` on a frozen holdout. Supply a JSON array, one complete reviewed window per instrument/timeframe. Each row has instrument, timeframe, reviewed (true), scan (the frozen C4.1 response) and labels (independent confirmed events containing indicator, kind, first.date and second.date). Freeze labels before revealing predictions. Only include assessable events with three subsequent closed bars. Match exact anchors. Record excluded instruments and unavailable detectors separately. The five-bar raw close return starts at confirmation and excludes censored observations. It is not precision. Wilson intervals are descriptive because events may be correlated. Keep private datasets outside Git.

## C4.2 double patterns

Run `python pattern_score.py windows.json` offline. Supply an array with one record per instrument/timeframe containing instrument, timeframe, reviewed=true, enabled (Top and/or Bottom), scan (frozen pattern API result) and labels (independently reviewed confirmed cases with kind and first, neck, second and breakout date objects). Freeze the same algorithm revision and holdout before matching. Score exact dates, including historically confirmed terminal cases. Exclude provisional events. Report the five-bar raw close change separately from geometry and record censored cases. Keep private datasets outside Git.
