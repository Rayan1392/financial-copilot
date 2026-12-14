#!/usr/bin/env python3
"""Feature 199 C3: summarise the admin coverage report (GET technical-data/coverage?includeInstruments=true).

Usage: python3 -I coverage-summary.py coverage.json > summary.md

Reads only the JSON file. Prints, per universe class, the numbers the phase-1 scope checkpoint (OQ-493) needs:
history depth, daily/weekly gauge rule (each vote group >= 80% of its votes), which votes are missing most often,
data defects, and the market calendar's long closures.
"""
import json
import statistics
import sys
from collections import Counter, defaultdict

CLASS_FA = {
    "Share": "سهام",
    "EquityFund": "صندوق سهامی و اهرمی",
    "CommodityFund": "صندوق طلا و کالایی",
    "UnclassifiedFund": "صندوق بدون دسته",
    "Index": "شاخص",
    "Excluded": "خارج از دامنه",
}


def pct(part, whole):
    return f"{100 * part / whole:.0f}%" if whole else "—"


def main(path):
    with open(path, encoding="utf-8") as handle:
        report = json.load(handle)

    instruments = report.get("instruments") or []
    groups = report.get("groups") or []
    out = []
    out.append(f"# Coverage summary ({report.get('generatedAt', '?')})\n")
    out.append(f"Instruments built: {report.get('instrumentsBuilt')}; votes: {report.get('votes')}\n")

    # Per class from groups (counts) and instruments (eligible-only rates).
    by_class = defaultdict(lambda: Counter())
    for group in groups:
        c = by_class[group.get("universeClass", "?")]
        for key in ("instruments", "active", "eligible", "atLeast1Year", "atLeast2Years", "atLeast4Years",
                    "atLeast5Years", "dailyAllVotes", "dailyGaugeRuleMet", "weeklyAllVotes", "weeklyGaugeRuleMet"):
            c[key] += group.get(key, 0)

    out.append("\n## Per class (all built instruments of the class)\n")
    out.append("| Class | Instruments | Eligible | ≥1y | ≥2y | ≥4y | ≥5y | Daily all 26 | Daily gauge rule | Weekly all | Weekly gauge rule |")
    out.append("|---|---|---|---|---|---|---|---|---|---|---|")
    for cls, c in sorted(by_class.items(), key=lambda item: -item[1]["instruments"]):
        n = c["instruments"]
        out.append(
            f"| {CLASS_FA.get(cls, cls)} | {n} | {c['eligible']} | {pct(c['atLeast1Year'], n)} | {pct(c['atLeast2Years'], n)} | "
            f"{pct(c['atLeast4Years'], n)} | {pct(c['atLeast5Years'], n)} | {pct(c['dailyAllVotes'], n)} | "
            f"{pct(c['dailyGaugeRuleMet'], n)} | {pct(c['weeklyAllVotes'], n)} | {pct(c['weeklyGaugeRuleMet'], n)} |")

    eligible = [item for item in instruments if item.get("eligible")]
    if eligible:
        out.append("\n## Eligible instruments only\n")
        out.append("| Class | Eligible | Median years | Daily gauge rule | Weekly gauge rule | Median daily votes | Median weekly votes |")
        out.append("|---|---|---|---|---|---|---|")
        per = defaultdict(list)
        for item in eligible:
            per[item.get("universeClass", "?")].append(item)
        for cls, items in sorted(per.items(), key=lambda kv: -len(kv[1])):
            n = len(items)
            out.append(
                f"| {CLASS_FA.get(cls, cls)} | {n} | {statistics.median(i.get('years', 0) for i in items):.1f} | "
                f"{pct(sum(i.get('dailyGaugeRuleMet', False) for i in items), n)} | "
                f"{pct(sum(i.get('weeklyGaugeRuleMet', False) for i in items), n)} | "
                f"{statistics.median(i.get('dailyVotes', 0) for i in items):.0f} | "
                f"{statistics.median(i.get('weeklyVotes', 0) for i in items):.0f} |")

        out.append("\n## Votes missing most often (eligible instruments)\n")
        out.append("| Vote | Missing daily | Missing weekly |")
        out.append("|---|---|---|")
        daily = Counter(v for i in eligible for v in i.get("dailyMissingVotes") or [])
        weekly = Counter(v for i in eligible for v in i.get("weeklyMissingVotes") or [])
        for vote in sorted(set(daily) | set(weekly), key=lambda v: -(weekly[v] + daily[v])):
            out.append(f"| {vote} | {pct(daily[vote], len(eligible))} | {pct(weekly[vote], len(eligible))} |")

        out.append("\n## Eligible instruments without the daily gauge rule (first 40)\n")
        short = sorted((i for i in eligible if not i.get("dailyGaugeRuleMet")), key=lambda i: i.get("bars", 0))
        for item in short[:40]:
            out.append(f"- {item.get('symbol')} ({CLASS_FA.get(item.get('universeClass'), '?')}): {item.get('bars')} bars, "
                       f"missing {', '.join(item.get('dailyMissingVotes') or [])}")

    out.append("\n## Data defects and facts (% of bars, per raw group with ≥ 20 instruments)\n")
    for group in groups:
        if group.get("instruments", 0) < 20:
            continue
        defects = ", ".join(f"{k} {v}%" for k, v in (group.get("defectPercent") or {}).items() if v)
        facts = ", ".join(f"{k} {v}%" for k, v in (group.get("factPercent") or {}).items() if v)
        out.append(f"- {CLASS_FA.get(group.get('universeClass'), '?')} {group.get('marketCode')}/{group.get('isinPrefix')}: "
                   f"OHLC {group.get('ohlcCompletePercent')}%; defects: {defects or '—'}; facts: {facts or '—'}")

    calendar = report.get("calendar") or {}
    out.append("\n## Market calendar\n")
    out.append(f"{calendar.get('firstDay')} .. {calendar.get('lastDay')}: {calendar.get('tradingDays')} trading days, "
               f"{calendar.get('holidays')} holidays, {calendar.get('missingWeekdays', '?')} weekdays without a row.")
    for closure in calendar.get("longClosures") or []:
        out.append(f"- closed {closure['from']} .. {closure['to']} ({closure['weekdays']} weekdays)")
    if "longClosures" not in calendar:
        out.append("- (long closures need the API after PR with C3 calendar check)")

    out.append(f"\nAdjustment events: {report.get('adjustmentEvents')}; InsCode links: {report.get('insCodeLinks')}")
    print("\n".join(out))


if __name__ == "__main__":
    main(sys.argv[1])
