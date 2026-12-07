# Verification: Protective Put Hedge Optimizer (Feature 188, slice 2)

Status: correctness verified; S1 closes when the representative run on the production snapshot is recorded (owner's
decision 2026-12-07: keep the custom solver and measure on real data).

Machine: cloud container, Intel Xeon @ 2.10 GHz, 4 logical CPUs, Ubuntu 24.04.5, .NET 10.0.15, Release build.
Branch `claude/option-hedge-optimizer-179661816217661`; numbers below from commit `dadf7dd` (2026-12-07).

## Correctness suites

| Suite | What | Result |
|---|---|---|
| `OptionHedge188GoldenTests` (T1) | Goldens G1–G11 to the rial against `tests/fixtures/option-hedge/golden-search.py` | 14 tests green |
| `OptionHedge188PropertyTests` (T2, T3) | Properties 1–12 of B.11, 2,000 seeded cases each (seed printed on failure); ties and closing rules (AC-G1), arithmetic and overflow (AC-G2), gap validity against exhaustive search (AC-G3), fake-clock guard over preprocessing and bounds (AC-G4) | 17 tests green |
| `FinancialCopilot.SolverOracleTests` (T4, property 13) | CP-SAT (Google.OrTools 9.15.6755, one worker, fixed seed) on 150 generated chains up to 60 puts × 5 levels, mixed sizes: every `Optimal` equals the CP-SAT optimum, every `WithinGap` interval contains it | green (5 min 41 s) |
| `StrategyPosition188Tests` + 171 suite (T6) | Strategy engine; Feature 171 and 168 suites unchanged | green |
| `OptionHedge188WorstCaseGuardTests` (T5 CI guard) | Worst case on the production budget and the real clock stops within the guard (+150 ms CI tolerance), honest statuses, allocations independent of the holding | 2 tests green |
| `OptionHedge188UseCaseAndChatTests` | Use case, input reading (B.1, OQ-403/405), follow-ups, executor, billing, text, gate | 63 tests green |
| `OptionHedge188ArchitectureTests` (T7) | Hedging and `StrategyPosition` sources free of Application/Infrastructure/OR-Tools/I-O/clock reads; OR-Tools only in the oracle project | 4 tests green |
| `OptionHedge188E2ETests` (T8) | POST hedge-plan (200, 400 field codes without echo, 404, POST only), log test, chat with credit and replay, free question, switch on/off, availability | 16 tests green |
| Frontend (T9) | `option-hedge-card.test.tsx`, options-guide tests; lint/prettier/types clean for the changed files; `npm run build` green | 52 targeted tests green; full Vitest: 3 failures outside this change (terminology check in `profile-editor.tsx`, two report-table tests) |

The T8 log test found a real leak: MVC's trace log printed the action arguments, including the hedge body (shares,
entry price, budget, loss limit). The HTTP request records and the application query records now redact themselves in
`ToString`.

## Performance changes made during verification

- Reduced values and their order by multiplier are cached per item list and shared by every solve of a request
  (pure memoization; the frontier's bisections walk the same multiplier grid): about 1.7× faster on the synthetic
  profiles.
- Once the guard fires or the request's nodes are spent, remaining frontier samples are counted as not determined
  without building a problem. Before this, the worst case stopped at about 345 ms instead of 250 ms.
- Child multiplier steps: 0, 1, 2 and 4 were measured; 4 (current) is fastest overall.

## Benchmarks (T5)

`dotnet run -c Release --project tests/FinancialCopilot.Benchmarks -- p95 [snapshot.json] [runs]` (30 runs per case
after a warm-up; production budget: 200,000 request nodes, 20,000 per problem, 250 ms guard). BenchmarkDotNet:
run without `p95`.

### Representative — synthetic stand-in (production snapshot pending)

One contract size; holdings 20, 200 and 2,000 contracts (0.1×, 1×, 10× a median put OI of 200). Results counted over
P1, zero loss, budget, loss limit and frontier samples.

| Chain (expiries × puts × levels) | Holding | p50 ms | p95 ms | Guard fired | Optimal / within gap / undetermined |
|---|---|---|---|---|---|
| 2×6×2 | 20 / 200 / 2,000 | 15 / 25 / 79 | 104 / 26 / 97 | 0 | all optimal |
| 3×10×3 | 20 / 200 | 44 / 79 | 46 / 84 | 0 | all optimal |
| 3×10×3 | 2,000 | 250 | 250 | 30/30 | 51 / 3 / 243 |
| 4×15×5 | 20 / 200 / 2,000 | 250 | 250 | 30/30 | 65/0/326, 38/1/369, 8/4/390 |
| 5×20×5 | 20 | 206 | 250 | 3/30 | all optimal |
| 5×20×5 | 200 / 2,000 | 250 | 250 | 30/30 | 136/1/375, 12/3/492 |

All requests: p50 250 ms, p95 251 ms. P1 (maximum protection) is `Optimal` in every case; what the guard cuts is the
Sampled Pareto Frontier of the later expiries (the open expiry is sampled first, B.4.5).

### Worst case (B.11)

8 expiries × 60 puts × 5 levels, mixed sizes, near-equal net floors, budget and loss limit given: p50 251 ms, p95
251 ms, max 251 ms; guard fired every run; 2 optimal / 14 within gap / 632 undetermined samples; 24 zero-loss results
`Infeasible`, each proven by P1's upper bound. Allocations do not grow with the holding (CI test).

### Custom solver against CP-SAT per frontier solve (one expiry, P2 at every 1% sample)

| Chain | Custom B&B | CP-SAT (1 worker) |
|---|---|---|
| 15 puts × 5 levels, one size | 88 ms | 432 ms |
| 20 puts × 5 levels, one size | 121 ms | 357 ms |
| 15 puts × 5 levels, mixed sizes | 2,352 ms | 526 ms |

No mismatch between the two optima in these runs.

## Solver decision gate (OQ-412)

- **S1 (not decided):** on the synthetic stand-in the p95 is within 300 ms because the guard stops every request at
  250 ms, but "every result Optimal" fails for chains from about 3×10×3 with large holdings and for 4×15×5 and larger.
  The synthetic books (every put with 2–5 filled ask levels) are likely deeper than real put books.
- **S2:** a full switch to CP-SAT would be 3–5× slower on one-size chains; it is faster only on mixed sizes.
- **Decision (Kamran, 2026-12-07, decision card «فعلی + داده واقعی»):** production keeps the custom solver; the
  owner runs the read-only export on production and the representative numbers are recorded here. A hybrid with CP-SAT
  for mixed-size chains or a longer guard was not chosen. Until then, guard-cut frontier samples are shown as not
  determined, as B.4.6 requires.

## Representative run on the production snapshot (2026-12-07)

Snapshot exported by the owner with `export-snapshot.sql` on 2026-12-07: 32 underlyings, up to 9 expiries (median 3),
up to 21 puts per expiry (median 12); only 269 of 1,101 puts had an ask (0.66 ask levels per put on average); contract
sizes 1,000, 1,254 and 1,675, never mixed within one expiry. 96 requests (holdings 0.1×, 1× and 10× each underlying's
median put OI), 30 runs each, same machine.

- p50 2 ms, p95 250 ms, max 251 ms over all requests.
- 81 of 96 requests finish with every result `Optimal` (or a valid gap) and no undetermined sample.
- 15 requests (شستا, اهرم, وبملت, فزر, فملی at 1× and 10×, خساپا at 1×) hit the 250 ms guard on every run; up to 267
  frontier samples stay undetermined. Maximum protection (P1) is `Optimal` in every request.
- Cause: P2 (minimum cost for a target) on deep, one-size books of many near-equal puts. On the first شستا expiry
  (53 items) the custom solver needs 60 million nodes and 138 s for the 98 samples without a guard.
- CP-SAT (one worker, fixed seed) proves every sample `Optimal` on the same expiries: 200–640 ms for all P2 samples of
  one expiry (about 2–7 ms per solve), e.g. شستا 321 ms, وبملت 241–288 ms, اهرم 641 ms, فزر 415 ms.

**S1 result:** the custom solver fails S1 on real data ("every result Optimal" fails for 15 of 96 requests).
CP-SAT solves them all, but a whole request (P2 and P3 for every sample of every expiry) would take about 1–2 s
(estimate from the P2 timings), above the 300 ms target. The next step is the owner's choice (decision card of
2026-12-07).

## Separate CP-SAT solver service (owner's choice 2026-12-07)

**Decisions (Kamran, 2026-12-07):** decision card «CP-SAT با سقف ۲ ثانیه», then, because OR-Tools ships glibc-only
native code and the API image is Alpine, decision card «سرویس جدای حلکننده»: CP-SAT runs in a separate Ubuntu
service next to the API; the API calls it with a timeout and falls back to the in-process custom solver. Design:
`docs/option-hedge-optimizer.md` (Solver).

### Correctness

- `tests/FinancialCopilot.SolverOracleTests` links the unit-test goldens G1–G11 and the property tests and runs them
  against the service's hybrid with CP-SAT forced on every problem (150 random cases per property instead of 2,000):
  39 of 39 green, including exact tie choices (`ForcedCpSat_ReturnsTheCustomSolversTieWinner`: whenever the custom
  solver finishes, CP-SAT returns the same counts), the wire round trip, refusal of a plan for other items or beyond
  the holding, and the HTTP endpoint (200, 400 on bad bodies).
- `Property4_UndeterminedWhenP1StoppedBelowTheTarget` is custom-specific (it needs a solver that stops at one node); for
  the hybrid it checks that P1 is proven and a target above it is proven infeasible.
- Unit tests (110 OptionHedge/StrategyPosition, including the API adapter's fallback on 503/500/400, timeout, corrupt
  or mismatched answers, the circuit, and no inputs in the URL or logs) and architecture tests (56) green.

### Representative run through the service's solver (same snapshot, same machine: 4 vCPU, Ubuntu 24.04, .NET 10.0.15)

`dotnet run -c Release --project tests/FinancialCopilot.Benchmarks -- p95-service snapshot.json 5` (hybrid, 5,000
custom nodes per problem before CP-SAT, CP-SAT one worker, 300 ms per solve, 2,000 ms per request; the HTTP hop and
JSON mapping, about 1–3 ms, are not included):

- p50 2 ms, p95 1,548 ms, max 2,002 ms over all 96 requests.
- 93 of 96 requests finish every result `Optimal` with no undetermined sample (in-process custom solver: 81 of 96).
  The slowest finishing ones: وبملت 1.2–1.8 s, شستا 0.6–2.0 s, فملی 1.1–1.2 s, فزر 0.1× 0.8–0.9 s.
- 3 requests hit the 2 s guard: اهرم 0.1× (151 undetermined frontier samples), اهرم 1× (44) and فزر 1× (36, 4 of 5
  runs). Maximum protection, zero loss, budget and loss-limit results stay `Optimal` there.
- Without the exact tie rounds the same requests take about a third of the time (فزر 1× 0.6 s, وبملت 1× 0.7 s), but
  اهرم still needs more than 2 s (0.1× needs more than 5 s even with ties). Raising the cap to 3 s leaves اهرم with
  103 and 23 undetermined samples.

**S1 with the service:** p95 1.5 s within the owner's 2 s cap; "every result Optimal" holds for 93 of 96 requests.
The remaining three are shown honestly as not determined (B.4.6). **Decision (Kamran, 2026-12-07, decision card «همین را نگه دار»):** keep the 2 s cap and the exact B.4.7 tie rounds; S1 is closed with these numbers.

## Representative snapshot

`tests/FinancialCopilot.Benchmarks/Hedging/export-snapshot.sql` is a read-only query over `OptionContracts`,
`OptionOrderBookLevels`, `TradingInstruments` and `LatestMarketQuotes` (market data only, no user data) that prints
the snapshot JSON the `p95` mode reads. Run it on production with a read-only role, for example
`psql "$READ_ONLY_URL" -At -f export-snapshot.sql > snapshot.json`, then
`dotnet run -c Release --project tests/FinancialCopilot.Benchmarks -- p95 snapshot.json`.
