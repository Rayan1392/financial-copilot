"""Evaluate complete, independently annotated C4.2 windows, separate from C4.1."""
import json
import sys
from collections import defaultdict
from statistics import mean
from divergence_score import interval


def score(windows):
    groups = defaultdict(lambda: [0, 0, 0, [], [], 0])
    seen = set()
    for window in windows:
        tf, symbol = window["timeframe"], window["instrument"]
        if window.get("reviewed") is not True or (tf, symbol) in seen:
            raise ValueError("Require one independent review per timeframe and instrument")
        seen.add((tf, symbol))
        data = window["scan"]["data"]
        dates, close = data["dates"], data["close"]
        if dates != sorted(set(dates)) or dates[-1] != data["asOf"] or len(close) != len(dates):
            raise ValueError("Inconsistent scan")
        enabled = set(window["enabled"])
        if not enabled or not enabled <= {"Top", "Bottom"}:
            raise ValueError("Invalid families")
        for family in enabled:
            groups[tf, family][5] += 1

        def key(e):
            points = [dates.index(e[p]["date"]) for p in ("first", "neck", "second", "breakout")]
            if e["kind"] not in enabled or points != sorted(set(points)):
                raise ValueError("Invalid anchors")
            return (e["kind"], *points)

        labels = {key(e) for e in window["labels"]}
        if len(labels) != len(window["labels"]):
            raise ValueError("Duplicate label")
        found = set()
        for event in data["events"]:
            if event["breakout"] is None:
                continue
            k = key(event)
            i = k[-1]
            if k in found or dates.index(event["available"]) > i:
                raise ValueError("Duplicate or premature confirmation")
            found.add(k)
            g = groups[tf, k[0]]
            g[0 if k in labels else 1] += 1
            g[3].append(i-k[-2])
            if i+5 < len(close) and close[i] > 0:
                g[4].append(close[i+5]/close[i]-1)
        for k in labels-found:
            groups[tf, k[0]][2] += 1
    if not groups:
        raise ValueError("No reviewed windows")
    return {"/".join(k): dict(tp=t, fp=f, missed=m, windows=n,
            precision=t/(t+f) if t+f else None, wilson95=interval(t,t+f),
            meanLag=mean(lag) if lag else None, returnCount=len(r),
            meanRawReturn5=mean(r) if r else None)
            for k,(t,f,m,lag,r,n) in sorted(groups.items())}


if __name__ == "__main__":
    with open(sys.argv[1], encoding="utf-8-sig") as file:
        print(json.dumps(score(json.load(file)), indent=2, allow_nan=False))
