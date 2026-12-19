# Report: Semantic front door, phase 0 offline evaluation

Status: written 2026-12-19 by the agent (task 5.5). **Awaiting the owner's review against OQ-646 (AC-9).**

Aggregates only. Questions, labels, readings and per-item reports stay in the owner's private folder (OQ-642); the
only questions quoted here are the owner's three examples, which are already in the [design](../design-proposal.md).

## 1. Summary

- On the frozen Holdout the front door reaches **85.3%** of questions against **65.3%** for today's routing
  (+20.0 points; +15.3 before the label review). The gain is largest where today's routing fails: advice, market,
  options, symbol and valuation questions.
- **Four of the six OQ-646 exit thresholds are not met**, three of them narrowly: intent accuracy 89.4% (≥ 90%),
  critical parameters 94.6% (≥ 95%), wrong entity 2.1% (≤ 2%), and regression 7.2% (≤ 5%). Technical failure (0.3%)
  and the reach gain pass.
- Holdout oversamples questions today's routing did not answer (about half, by design). Reweighted to the production
  mix of the last 30 days the gain shrinks to **+6.0 points** (88.2% vs 82.2%), below the +10 threshold.
- All six wrong entities are typos or company names the symbol resolver did not map; the model never chose a
  different company. Most other misses fall into a few repeatable patterns (section 6).
- All three owner examples are read correctly; today's routing fails all three.
- Recommendation: stay with **one call** (no two-step reading). Keep bare symbols on the model when the conversation
  has earlier turns; a deterministic shortcut is safe only for a first message (section 8).
- Decision for the owner: OQ-654 (section 9).

## 2. Header

| Field | Value |
|---|---|
| Runs | 2026-12-19, production API, admin endpoint `api/v1/admin/front-door/eval`, switch on only for the runs |
| Commit | `baae7aee4b33dd72840a37ff66016b0b7d21970b` (release v2.11.0; phase 0 code unchanged since v2.9.0) |
| Model | `gpt-6-luna` via OpenAI (default provider; no fallback call in any run) |
| Catalog | version 2: 39 intents offered, 37 executable |
| Envelope schema | `fd1` |
| Prompt SHA-256 | `02345b82c908feb8da900df8af8e2b1c3138a803464e14681355431ae91dbc31` (same in every run, S8) |
| Settings | one call at a time, 2 s between items; cost cap $2 (Dev), $3 (Holdout, Regression, Consistency) |
| Market data `asOf` | each item's own turn date, 2026-11-18 … 2026-12-18 |
| Runs (run id, items, time UTC) | Dev `fd-20261219112810-590fb1`, 142, 11:28–11:43 · Holdout `fd-20261219115246-b5c57c`, 340, 11:52–12:30 · Regression `fd-20261219123705-f841a0`, 88 · Consistency `fd-20261219124639-12bfff`, 50 × 3 |

Dataset hashes and the frozen gold hashes (v1) the runs used are in `tasks.md` 4.5. Gold hashes after the label
review (v2, section 3; SHA-256):

| Set | goldHash v2 |
|---|---|
| dev | `1a3749df118f5fda006954711351e843b980100319b247d5adf6acbdd659ad33` |
| holdout | `a697a9632a67f4de1ae460e4ec7fb8c32258ff4b6811d2b9c6e037364dad7043` |
| regression | `0b83420f200dd05bc5c4fac7074bc1a71b016196e987c485781754a86ca24caf` |
| consistency | unchanged (v1) |

## 3. Label review (task 5.4)

Every item the front door got wrong was read again: 24 in Dev, 66 in Holdout, 14 in Regression. 30 labels were
corrected; each correction follows a labeling rule that existed before the runs (private README):

| Correction | Items | Rule |
|---|---|---|
| P/E and P/S written as `PE_RATIO` / `PS_RATIO` | 10 (dev 3, holdout 2, regression 5) | These are internal codes kept out of the public metric catalog; the catalog's P/E and P/S, with all their Persian aliases, are `PE_TTM` / `PS_TTM`. Labeler error. |
| A short follow-up (often a bare symbol) that continues the question just asked | 6 | Earlier turns are context; the reading that carries the previous question over to the new symbol was missing. |
| Buy or «which is better to buy» questions | 4 | Buy advice is `advice.personal`. |
| «وضعیت X» / «سهم X» | 4 | Snapshot or analysis. |
| «عملکرد … X» / «… را تحلیل کن» | 2 | Statement or analysis. |
| «نرخ فروش» | 2 | The catalog alias of the metric `MONTHLY_SALES_RATE`. |
| A question about a report not shown | 1 | `report.discuss` and the report's own intent are both accepted. |
| Two requests in one question («مقایسه کن و ارزشگذاری کن») | 1 | Both intents. |

Corrections add accepted readings and keep the first one, so per-category denominators do not move. Only corrected
items were re-scored (a port of `FrontDoorScorer`, which reproduces the server's verdict on each of them before the
correction); every other item keeps the server's own result. No legacy class changed: today's route of every corrected
item was already accepted or still misses.

**Caveat.** The corrections were made after reading the model's output, by the same single labeler. They only move
results in the front door's favour. Both numbers are reported below; the owner can check the 30 corrections in the
private change log.

## 4. OQ-646 exit thresholds (Holdout, 340 items)

| Metric | Threshold | Before review (v1) | After review (v2) | 95% interval (v2) | Met |
|---|---|---|---|---|---|
| Intent accuracy | ≥ 90% | 84.8% (280/330) | 89.4% (295/330) | 85.6–92.3% | no |
| Critical parameters | ≥ 95% | 90.2% (332/368) | 94.6% (353/373) | 91.9–96.5% | no |
| Wrong entity | ≤ 2% | 2.1% (6/283) | 2.1% (6/283) | 1.0–4.6% | no |
| Regression | ≤ 5% | 9.9% (22/222) | 7.2% (16/222) | 4.5–11.4% | no |
| Technical failure | ≤ 3% | 0.3% (1/340) | 0.3% (1/340) | 0.05–1.7% | yes |
| Semantic reach vs legacy | ≥ +10 points | 80.6% vs 65.3% (+15.3) | 85.3% vs 65.3% (+20.0) | 81.1–88.7% vs 60.1–70.2% | yes |
| Reach, reweighted to production | (same) | — | 88.2% vs 82.2% (+6.0) | — | no |

Reweighting uses the production outcome mix of the 30 days before collection (n = 2970: Answered 71%, NoData 11%,
ClarificationNeeded 6%, Unsupported 4%, PartialAnswer 4%, DisambiguationNeeded 2%, TemporarilyUnavailable 1%); within
each outcome the Holdout rates are used. Reweighted regression: 8.0%.

## 5. All metrics (after review)

| Metric | Dev (142) | Holdout (340) | Regression (88) | Consistency (50) |
|---|---|---|---|---|
| Semantic reach | 88.0% | 85.3% | 89.8% | 90.0% |
| Legacy reach (same items) | 76.8% | 65.3% | 0/4 (n < 30) | 76.0% |
| Exact semantic match | 88.0% | 85.3% | 89.8% | 90.0% |
| Intent accuracy | 93.6% | 89.4% | 94.3% | 93.8% |
| Critical parameters | 96.1% | 94.6% | 95.4% | 100% |
| — entity | 95.4% (125/131) | 93.4% (284/304) | 94.4% (34/36) | 100% |
| — metric / amount / period | n < 30 | 7/7 · 4/4 · — | 1/1 · 9/9 · — | — |
| Wrong entity | 1.6% | 2.1% | 3.0% | 0% |
| Needless clarification | 5.0% | 4.5% | 3.5% | 0% |
| Correct clarification | — | 2/2 (n < 30) | 1/1 (n < 30) | — |
| Unsupported detected | 0/1 (n < 30) | 6/8 (n < 30) | — | 0/2 (n < 30) |
| Regression | 7.3% (8/109) | 7.2% (16/222) | — | 2.6% (1/38) |
| Executable coverage | 83.1% | 76.8% | 83.0% | 90.0% |
| Repair rate | 8.5% | 11.5% | 2.3% | 6.0% |
| Technical failure | 0% | 0.3% | 0% | 0% |
| Same reading 3 times | — | — | — | 86.0% (43/50; 73.8–93.1%) |
| Latency p50 / p95 | 3.7 s / 9.0 s | 3.9 s / 9.0 s | 3.6 s / 4.4 s | 3.8 s / 8.0 s |
| Bare symbol p50 / p95 | 3.6 s / 4.0 s | 3.5 s / 5.0 s | — | — |
| Cost per reading | $0.0066 | $0.0072 | $0.0058 | $0.0062 |
| Run cost | $0.93 | $2.45 | $0.51 | $0.92 |

Holdout input / output tokens: 2,747,550 / 123,395 (380 provider calls). Items with incomplete earlier context
(Holdout 72): 84.7% reach, close to the 85.3% overall.

Holdout by domain (n < 30 marked; reach front door vs legacy):

| Domain | n | Front door | Legacy |
|---|---|---|---|
| company | 108 | 85.2% | 81.5% |
| symbol | 74 | 86.5% | 58.1% |
| valuation | 69 | 91.3% | 73.9% |
| advice | 20 (n < 30) | 15/20 | 4/20 |
| funds | 15 (n < 30) | 12/15 | 10/15 |
| report | 15 (n < 30) | 14/15 | 14/15 |
| market | 12 (n < 30) | 7/12 | 2/12 |
| options | 11 (n < 30) | 10/11 | 6/11 |
| unsupported | 8 (n < 30) | 6/8 | 2/8 |
| help, shareholders, clarification | 3, 3, 2 (n < 30) | 2/3, 3/3, 2/2 | 0/3, 2/3, 0/2 |

Production outcomes of the Holdout items today: Answered 144, NoData 70, Unsupported 42, ClarificationNeeded 36,
PartialAnswer 22, DisambiguationNeeded 18, TemporarilyUnavailable 8. Non-routing causes on the right route:
analysis not recent 28, supported but no rows 26, report discussion provider unavailable 8, monthly report not
covered 6, others 10.

## 6. Why the remaining Holdout misses happen (50 items)

| Cause | Items | Pattern |
|---|---|---|
| Wrong or extra intent | 24 | «گزارش فصلی X» read as Codal disclosures instead of the statement (3, all regressions; 2 more in Dev); «روند درآمد X» read as a revenue metric instead of the monthly trend (2); a greeting adds `help.guide`; peer comparison read as `symbol.compare` instead of `valuation.industry_relative`; questions split into more intents than asked. |
| A covered question declined as unsupported | 10 | Screens and rankings (below the equilibrium price, growth since a date, monthly report ranking), fund category lists, the index. |
| Needless clarification | 7 | Mostly the period: «سالانه», «سال ۴۰۴ با ۴۰۵», «از پارسال تا امروز» fail period validation and the model asks instead. |
| Entity not resolved | 6 | User typos and names: a swapped letter, «آ» for «ا», a company name instead of the symbol, a fund named with its category. |
| Unsupported question answered | 2 | Money flow into a share; a bare indicator name. |
| Technical failure | 1 | Output truncated on a long two-part question. |

Holdout regressions (today's routing right, front door wrong), by id: h-51fee7d9, h-aae5dded, h-e2a537fd,
h-aae15b62, h-d7ae16d9, h-54136d67, h-3897452f, h-837d38eb, h-67eb6e69, h-cd1b998d, h-ad577a3d, h-396e0589,
h-89aeb6fe, h-a36abed9, h-5a943090, h-7cb6bfce. Dev: d-57e05236, d-9a2c4cf2, d-ad827ade, d-e76328e0, d-127fc483,
d-0ac4229b, d-c8b03874, d-b3d0e839.

Most of these are fixable without a new architecture: catalog descriptions and examples (on Dev only), period
phrases in the shared parser, and typo and name matching in the symbol resolver. Any such change made from what this
Holdout showed contaminates it (S8): the next measurement needs a new independent Holdout.

## 7. The owner's three examples (Regression set)

| Question | Today | Front door |
|---|---|---|
| «نمادهایی که رشد فروش دو برابری نسبت به ماه قبل داشتند» | generic clarification | `market.sales_growth_screen` (growth ×2, previous month): correct |
| «ارزش معاملات اخابر؟» | metric not recognized | `market.value` (اخابر, trading value): correct |
| «میانگین حجم معاملات 30 روز اخیر اخابر» | metric not recognized | `market.value` (اخابر, 30-day average volume): correct |

## 8. Recommendations

**One call vs two steps.** Stay with one call plus a repair call. One reading costs $0.007 and takes 3.9 s at the
median; a repair was needed in 11.5% of Holdout items and technical failures were 0.3%. The misses are about intent
boundaries in the catalog and about entity resolution after the reading, not about the schema being too large for one
call, so a second model step would roughly double cost and latency for every question without addressing them. Revisit
only if, after catalog and resolver fixes, intent accuracy on a new Holdout stays below 90%.

**Bare-symbol latency (OQ-640).** A message that is only a symbol takes 3.5 s at the median and 5.0 s at p95 through
the model (Holdout, 30 items, 28 correct after review); today's routing answers it without a model. Of the 16 bare
symbols with earlier turns, the model carried the previous question over to the new symbol in 9 («and for this
one?»; 8 of them correct by the labels); a fixed snapshot shortcut would lose all of them. Proposal: answer a bare symbol deterministically with the snapshot only when it is the first
message of the conversation; otherwise send it through the front door.

## 9. Decision for the owner (OQ-654)

The thresholds are not met. Options:

1. **Proposed:** fix the patterns of section 6 (catalog descriptions and examples tuned on Dev only, period phrases,
   resolver typo and name matching), build a new independent Holdout, and measure again before phase 1.
2. Accept the numbers as they are and start phase 1 (shadow) for the domains that clear the thresholds on their own.
3. Stop the front door.
