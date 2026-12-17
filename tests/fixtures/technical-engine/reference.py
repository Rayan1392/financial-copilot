#!/usr/bin/env python3
"""Feature 199 phase 1 A7: independent reference for the technical engine (golden values).

Written separately from the C# engine, in plain loops, from the TradingView/Pine definitions. It generates a
deterministic synthetic daily series (random walk with flat days, gaps and limit days), computes every rating vote
value and signal and the engine indicators at a set of bars, and writes golden.json. The C# test
(TechnicalEngine199GoldenTests) recomputes the same bars and compares (1e-6 relative). Real-symbol fixtures and the
owner's TradingView screenshots are added on top of this (A7, later).

Usage: python3 -I reference.py > golden.json
"""
import json
import math
import random

N = 420
random.seed(199)


def series():
    dates, o, h, l, c, v = [], [], [], [], [], []
    price = 5000.0
    day = 0
    import datetime
    start = datetime.date(2025, 1, 4)
    d = start
    while len(c) < N:
        if d.weekday() in (3, 4):  # Thursday, Friday
            d += datetime.timedelta(days=1)
            continue
        drift = random.gauss(0.0004, 0.022)
        if len(c) % 37 == 5:
            drift = 0.03  # limit-up style day
        if len(c) % 53 == 7:
            drift = 0.0  # flat day
        prev = price
        price = max(100.0, round(prev * (1 + drift)))
        op = round(prev * (1 + random.gauss(0, 0.006)))
        hi = max(op, price) * (1 + abs(random.gauss(0, 0.008)))
        lo = min(op, price) * (1 - abs(random.gauss(0, 0.008)))
        vol = 0 if len(c) % 61 == 11 else int(abs(random.gauss(2_000_000, 700_000)))
        dates.append(d.isoformat())
        o.append(float(op)); h.append(round(hi, 2)); l.append(round(lo, 2)); c.append(float(price)); v.append(float(vol))
        d += datetime.timedelta(days=1)
        day += 1
    return dates, o, h, l, c, v


def sma(x, n):
    out = [None] * len(x)
    for i in range(n - 1, len(x)):
        w = x[i - n + 1:i + 1]
        if None not in w:
            out[i] = sum(w) / n
    return out


def smooth(x, n, alpha):
    out = [None] * len(x)
    prev = None
    seed = []
    for i, val in enumerate(x):
        if val is None:
            prev, seed = None, []
            continue
        if prev is not None:
            prev = alpha * val + (1 - alpha) * prev
            out[i] = prev
            continue
        seed.append(val)
        if len(seed) == n:
            prev = sum(seed) / n
            out[i] = prev
    return out


def ema(x, n):
    return smooth(x, n, 2 / (n + 1))


def rma(x, n):
    return smooth(x, n, 1 / n)


def wma(x, n):
    out = [None] * len(x)
    norm = n * (n + 1) / 2
    for i in range(n - 1, len(x)):
        w = x[i - n + 1:i + 1]
        if None not in w:
            out[i] = sum(w[k] * (k + 1) for k in range(n)) / norm
    return out


def comb(a, b, f):
    return [None if p is None or q is None else f(p, q) for p, q in zip(a, b)]


def hma(x, n):
    return wma(comb(wma(x, n // 2), wma(x, n), lambda p, q: 2 * p - q), int(math.floor(math.sqrt(n))))


def highest(x, n):
    return [None if i < n - 1 or None in x[i - n + 1:i + 1] else max(x[i - n + 1:i + 1]) for i in range(len(x))]


def lowest(x, n):
    return [None if i < n - 1 or None in x[i - n + 1:i + 1] else min(x[i - n + 1:i + 1]) for i in range(len(x))]


def rsi(x, n):
    ch = [None] + [None if x[i] is None or x[i - 1] is None else x[i] - x[i - 1] for i in range(1, len(x))]
    up = rma([None if d is None else max(d, 0) for d in ch], n)
    dn = rma([None if d is None else max(-d, 0) for d in ch], n)
    return comb(up, dn, lambda u, d: 100 if d == 0 else (0 if u == 0 else 100 - 100 / (1 + u / d)))


def stoch(src, hi, lo, n):
    hh, ll = highest(hi, n), lowest(lo, n)
    return [None if s is None or a is None or b is None or a == b else 100 * (s - b) / (a - b) for s, a, b in zip(src, hh, ll)]


def compute(dates, o, h, l, c, v):
    n = len(c)
    res = {}
    for k in (10, 20, 30, 50, 100, 200):
        res[f"SMA{k}"] = sma(c, k)
        res[f"EMA{k}"] = ema(c, k)
    res["Hull9"] = hma(c, 9)
    res["VWMA20"] = comb(sma([a * b for a, b in zip(c, v)], 20), sma(v, 20), lambda p, q: None if q == 0 else p / q)
    don = lambda k: comb(highest(h, k), lowest(l, k), lambda p, q: (p + q) / 2)
    res["_conv"], res["_base"], res["_spanB"] = don(9), don(26), don(52)
    res["RSI14"] = rsi(c, 14)
    k = sma(stoch(c, h, l, 14), 3)
    res["Stochastic14-3-3"], res["_stochD"] = k, sma(k, 3)
    tp = [(a + b + d) / 3 for a, b, d in zip(h, l, c)]
    m = sma(tp, 20)
    cci = [None] * n
    for i in range(19, n):
        dev = sum(abs(tp[j] - m[i]) for j in range(i - 19, i + 1)) / 20
        if dev != 0:
            cci[i] = (tp[i] - m[i]) / (0.015 * dev)
    res["CCI20"] = cci
    pdm, mdm, tr = [None] * n, [None] * n, [None] * n
    for i in range(1, n):
        up, dn = h[i] - h[i - 1], l[i - 1] - l[i]
        pdm[i] = up if up > dn and up > 0 else 0
        mdm[i] = dn if dn > up and dn > 0 else 0
        tr[i] = max(h[i] - l[i], abs(h[i] - c[i - 1]), abs(l[i] - c[i - 1]))
    atr = rma(tr, 14)
    plus = comb(rma(pdm, 14), atr, lambda a, b: 0 if b == 0 else 100 * a / b)
    minus = comb(rma(mdm, 14), atr, lambda a, b: 0 if b == 0 else 100 * a / b)
    dx = comb(plus, minus, lambda p, q: 0 if p + q == 0 else abs(p - q) / (p + q))
    res["ADX14"] = [None if x is None else 100 * x for x in rma(dx, 14)]
    res["_plus"], res["_minus"] = plus, minus
    hl2 = [(a + b) / 2 for a, b in zip(h, l)]
    res["AwesomeOscillator"] = comb(sma(hl2, 5), sma(hl2, 34), lambda a, b: a - b)
    res["Momentum10"] = [None if i < 10 else c[i] - c[i - 10] for i in range(n)]
    macd = comb(ema(c, 12), ema(c, 26), lambda a, b: a - b)
    res["MACD12-26-9"], res["_macdSignal"] = macd, ema(macd, 9)
    r = rsi(c, 14)
    sk = sma(stoch(r, r, r, 14), 3)
    res["StochRSI3-3-14-14"], res["_stochRsiD"] = sk, sma(sk, 3)
    hh, ll = highest(h, 14), lowest(l, 14)
    res["WilliamsR14"] = [None if a is None or a == b else -100 * (a - x) / (a - b) for a, b, x in zip(hh, ll, c)]
    e13 = ema(c, 13)
    res["_bull"] = comb(h, e13, lambda a, b: a - b)
    res["_bear"] = comb(l, e13, lambda a, b: a - b)
    res["_trend"] = comb(c, sma(c, 50), lambda a, b: (a > b) - (a < b))
    bp, rg = [None] * n, [None] * n
    for i in range(1, n):
        lo_, hi_ = min(l[i], c[i - 1]), max(h[i], c[i - 1])
        bp[i], rg[i] = c[i] - lo_, hi_ - lo_
    def avg(k):
        return comb([None if x is None else x * k for x in sma(bp, k)], [None if x is None else x * k for x in sma(rg, k)], lambda a, b: 0 if b == 0 else a / b)
    a7, a14, a28 = avg(7), avg(14), avg(28)
    res["UltimateOscillator7-14-28"] = [None if None in (x, y, z) else 100 * (4 * x + 2 * y + z) / 7 for x, y, z in zip(a7, a14, a28)]
    # engine indicators
    tr0 = [h[0] - l[0]] + tr[1:]
    res["ATR14"] = rma(tr0, 14)
    pos, neg = [None] * n, [None] * n
    for i in range(1, n):
        t, tp0 = (h[i] + l[i] + c[i]) / 3, (h[i - 1] + l[i - 1] + c[i - 1]) / 3
        pos[i] = t * v[i] if t > tp0 else 0
        neg[i] = t * v[i] if t < tp0 else 0
    res["MFI14"] = comb(sma(pos, 14), sma(neg, 14), lambda a, b: 100 if b == 0 else (0 if a == 0 else 100 - 100 / (1 + a / b)))
    obv = [0.0] * n
    for i in range(1, n):
        obv[i] = obv[i - 1] + ((c[i] > c[i - 1]) - (c[i] < c[i - 1])) * v[i]
    res["OBV"] = obv
    mid = sma(c, 20)
    sd = [None] * n
    for i in range(19, n):
        sd[i] = math.sqrt(sum((c[j] - mid[i]) ** 2 for j in range(i - 19, i + 1)) / 20)
    res["BB20Middle"], res["_sd"] = mid, sd
    res["Supertrend10-3"] = supertrend(h, l, c, tr0, 10, 3.0)
    return res


def supertrend(h, l, c, tr0, period, factor):
    """Pine ta.supertrend: the line only (lower band in an uptrend, upper band in a downtrend)."""
    atr = rma(tr0, period)
    out = [None] * len(c)
    prev_upper = prev_lower = prev_line = None
    for i in range(len(c)):
        if atr[i] is None:
            continue
        mid = (h[i] + l[i]) / 2
        upper, lower = mid + factor * atr[i], mid - factor * atr[i]
        pc = c[i - 1] if i > 0 else c[i]
        if prev_lower is not None and not (lower > prev_lower or pc < prev_lower):
            lower = prev_lower
        if prev_upper is not None and not (upper < prev_upper or pc > prev_upper):
            upper = prev_upper
        if prev_line is None:
            down = True
        elif prev_line == prev_upper:
            down = not c[i] > upper
        else:
            down = c[i] < lower
        out[i] = upper if down else lower
        prev_upper, prev_lower, prev_line = upper, lower, out[i]
    return out


def vote(name, res, c, i):
    def s(x):
        return (x > 0) - (x < 0)
    val = res.get(name)
    if name.startswith(("SMA", "EMA")) or name in ("Hull9", "VWMA20"):
        return None if val[i] is None else s(c[i] - val[i])
    if name == "Ichimoku9-26-52":
        cv, bs, sb = res["_conv"][i], res["_base"][i], res["_spanB"][i]
        if sb is None:
            return None
        sa = (cv + bs) / 2
        if sa > sb and bs > sa and cv > bs and c[i] > cv:
            return 1
        if sa < sb and bs < sa and cv < bs and c[i] < cv:
            return -1
        return 0
    if name in ("RSI14", "CCI20", "WilliamsR14"):
        now, before = val[i], val[i - 1]
        if now is None or before is None:
            return None
        lo, hi = {"RSI14": (30, 70), "CCI20": (-100, 100), "WilliamsR14": (-80, -20)}[name]
        return 1 if now < lo and now > before else (-1 if now > hi and now < before else 0)
    if name == "Stochastic14-3-3" or name == "StochRSI3-3-14-14":
        k, d = val[i], res["_stochD" if name.startswith("Stochastic") else "_stochRsiD"][i]
        tr = res["_trend"][i] if name.startswith("StochRSI") else None
        if k is None or d is None or (name.startswith("StochRSI") and tr is None):
            return None
        up = tr is None or tr < 0
        dn = tr is None or tr > 0
        return 1 if up and k < 20 and d < 20 and k > d else (-1 if dn and k > 80 and d > 80 and k < d else 0)
    if name == "ADX14":
        a, b = val[i], val[i - 1]
        if a is None or b is None:
            return None
        p, m = res["_plus"][i], res["_minus"][i]
        return 1 if p > m and a > 20 and a > b else (-1 if p < m and a > 20 and a < b else 0)
    if name == "AwesomeOscillator":
        if i < 2 or val[i - 2] is None:
            return None
        a, b, e = val[i], val[i - 1], val[i - 2]
        if (a > 0 and b < 0) or (a > 0 and b > 0 and a > b and e > b):
            return 1
        if (a < 0 and b > 0) or (a < 0 and b < 0 and a < b and e < b):
            return -1
        return 0
    if name == "Momentum10":
        if val[i] is None or val[i - 1] is None:
            return None
        return s(val[i] - val[i - 1])
    if name == "MACD12-26-9":
        sg = res["_macdSignal"][i]
        return None if sg is None else s(val[i] - sg)
    if name == "BullBearPower13":
        tr, bear, bull = res["_trend"][i], res["_bear"], res["_bull"]
        if tr is None or bear[i - 1] is None:
            return None
        if tr > 0 and bear[i] < 0 and bear[i] > bear[i - 1]:
            return 1
        if tr < 0 and bull[i] > 0 and bull[i] < bull[i - 1]:
            return -1
        return 0
    if name == "UltimateOscillator7-14-28":
        return None if val[i] is None else (1 if val[i] > 70 else (-1 if val[i] < 30 else 0))
    raise ValueError(name)


VOTES = [f"SMA{k}" for k in (10, 20, 30, 50, 100, 200)] + [f"EMA{k}" for k in (10, 20, 30, 50, 100, 200)] + [
    "Hull9", "VWMA20", "Ichimoku9-26-52", "RSI14", "Stochastic14-3-3", "CCI20", "ADX14", "AwesomeOscillator",
    "Momentum10", "MACD12-26-9", "StochRSI3-3-14-14", "WilliamsR14", "BullBearPower13", "UltimateOscillator7-14-28"]


def main():
    dates, o, h, l, c, v = series()
    res = compute(dates, o, h, l, c, v)
    bars = [10, 30, 60, 120, 199, 200, 250, 300, 350, 399, 410, 419]
    checks = []
    for i in bars:
        entry = {"index": i, "votes": {}, "values": {}}
        for name in VOTES:
            entry["votes"][name] = vote(name, res, c, i)
            key = "_base" if name == "Ichimoku9-26-52" else name
            if name == "BullBearPower13":
                entry["values"][name] = None if res["_bull"][i] is None else res["_bull"][i] + res["_bear"][i]
            else:
                entry["values"][name] = res[key][i]
        for name in ("ATR14", "MFI14", "OBV", "BB20Middle"):
            entry["values"][name] = res[name][i]
        mid, sd = res["BB20Middle"][i], res["_sd"][i]
        entry["values"]["BB20Upper"] = None if mid is None else mid + 2 * sd
        # Feature 215 chart lines (the browser port compares these too; the C# engine checks Supertrend).
        entry["values"]["BB20Lower"] = None if mid is None else mid - 2 * sd
        entry["values"]["Supertrend10-3"] = res["Supertrend10-3"][i]
        for key, name in (("_conv", "IchimokuConversion9"), ("_spanB", "IchimokuSpanB52"), ("_macdSignal", "MACDSignal9"),
                          ("_stochD", "StochasticD3"), ("_stochRsiD", "StochRSID3"), ("_plus", "PlusDI14"), ("_minus", "MinusDI14")):
            entry["values"][name] = res[key][i]
        checks.append(entry)
    print(json.dumps({"dates": dates, "open": o, "high": h, "low": l, "close": c, "volume": v, "checks": checks}, ensure_ascii=False))


if __name__ == "__main__":
    main()
