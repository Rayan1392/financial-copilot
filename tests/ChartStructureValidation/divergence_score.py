"""Score frozen, independently labelled C4.1 scans. No network or DB access."""
import json
import sys
from collections import defaultdict
from statistics import mean


def interval(hit, n):
    if not n:
        return None
    p, z = hit / n, 1.96
    center = p + z*z/(2*n)
    spread = z * ((p*(1-p)+z*z/(4*n))/n)**0.5
    return [(center + sign*spread)/(1+z*z/n) for sign in (-1, 1)]


def score(windows):
    if not windows:
        raise ValueError("No reviewed windows")
    seen = set()
    groups = defaultdict(lambda: [0, 0, 0, [], [], 0])
    for w in windows:
        symbol, tf = w["instrument"], w["timeframe"]
        if (symbol, tf) in seen or w.get("reviewed") is not True:
            raise ValueError("Require one independently reviewed window per symbol/timeframe")
        seen.add((symbol, tf))
        scan = w["scan"]
        data = scan["data"]
        dates = data["dates"]
        if dates != sorted(set(dates)) or len(dates) != len(scan["close"]) or dates[-1] != data["asOf"]:
            raise ValueError("Invalid timeline")
        def key(e):
            if e["indicator"] not in data["available"] or e["kind"] not in ("RD+","RD-","HD+","HD-"):
                raise ValueError("Unknown class or unavailable indicator")
            a, b = dates.index(e["first"]["date"]), dates.index(e["second"]["date"])
            if a >= b:
                raise ValueError("Invalid anchor order")
            return e["indicator"], e["kind"], a, b
        expected = {key(e) for e in w["labels"]}
        if len(expected) != len(w["labels"]):
            raise ValueError("Duplicate label")
        for detector in data["available"]:
            for kind in ("RD+","RD-","HD+","HD-"):
                groups[tf,detector,kind][5] += 1
        found = set()
        for e in data["events"]:
            if e["status"] == "Forming":
                continue
            k = key(e)
            i = dates.index(e["confirmed"])
            if i-k[3] != 3 or k in found:
                raise ValueError("Unexpected confirmation lag or duplicate")
            found.add(k)
            g = groups[tf,k[0],k[1]]
            g[0 if k in expected else 1] += 1
            g[3].append(i-k[3])
            if i+5 < len(dates) and scan["close"][i] > 0:
                g[4].append(scan["close"][i+5]/scan["close"][i]-1)
        for k in expected-found:
            groups[tf,k[0],k[1]][2] += 1
    return {"/".join(k): dict(tp=t, fp=f, missed=m, windows=n,
            precision=t/(t+f) if t+f else None, wilson95=interval(t,t+f),
            meanLag=mean(lag) if lag else None, returnCount=len(r),
            meanRawReturn5=mean(r) if r else None)
            for k,(t,f,m,lag,r,n) in sorted(groups.items())}


if __name__ == "__main__":
    with open(sys.argv[1], encoding="utf-8-sig") as file:
        print(json.dumps(score(json.load(file)), indent=2, allow_nan=False))
