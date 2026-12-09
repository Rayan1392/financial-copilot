# BUG-142 tasks

Status: Approved — Gate B, owner card «تأیید طرح و برنامه» 2026-12-09 21:08Z

- [ ] 1. `IOptionMarketSnapshotReader.ListUnderlyingNamesAsync` (both names; EF override) and `IntentTurnContext.KnownSubjects`;
  the gate loads the names only for turns the options detector takes (or a handover).
- [ ] 2. Fallback underlying: listed word anywhere (AC-3).
- [ ] 3. Fallback money «دارم/سرمایه» → total_capital (AC-5); fallback move «فکر می‌کنم … رشد کند» (AC-6).
- [ ] 4. Selection without a symbol: the plan runs the selection step with an empty subject (missing underlying), the gate
  routes it, the executor asks for the symbol free; the bare symbol reply completes the kept selection (AC-4).
- [ ] 5. Timeout 8000 ms (code, appsettings.json, docs) (AC-7).
- [ ] 6. Tests: gate tests with the exact prod text (model + timeout), no-symbol + reply, corpus rows; extractor tests.
- [ ] 7. bugs.md BUG-142, open-questions OQ-466/467, run unit suites; PR → develop.
