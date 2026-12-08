#!/usr/bin/env python3
"""Feature 196 task 4.1: offline golden corpus of option questions (no model call is ever made with it).

Columns: id, section, active_capability, question, in_domain, complex, primary, money, shares, months, known.
money: role=rial pairs separated by ';' (role unknown/unresolved values are listed as role=unresolved).
known: 'fallback_miss' marks rows the fixed-rule fallback is not expected to read fully (counted, not asserted).
Run: python3 generate_corpus.py > option-intent-corpus.tsv
"""
import itertools

rows = []
def add(section, q, in_domain, complex_, primary="-", money="-", shares="-", months="-", active="-", known="-"):
    rows.append((section, active, q, "1" if in_domain else "0", complex_, primary, money, shares, months, known))

SYMS = ["اهرم", "وبملت", "فملی", "خساپا", "شستا", "اخابر", "خودرو"]

# A. owner's samples (2026-12-08)
add("owner", "با سرمایه یک میلیارد تومان، برای خرید اختیار معامله در سهم اهرم با سررسید برج ۹، کدام قرارداد رو پیشنهاد میدی؟", 1, "1", "contract_selection", "total_capital=10000000000", months="9")
add("owner", "اختیارهای خرید اهرم را نشان بده.", 1, "0", "chain_view")
add("owner", "با یک میلیارد تومان کدام اختیار اهرم برای سررسید آذر مناسب است؟", 1, "1", "contract_selection", "unresolved=10000000000", months="9")
add("owner", "اگر اهرم تا سررسید ۱۵ درصد رشد کند کدام اختیار بیشترین بازده را دارد؟", 1, "1", "contract_selection", known="fallback_miss")
add("owner", "کدام اختیار خودرو نسبت به ارزش تئوریک ارزان‌تر است؟", 1, "1", "contract_selection", known="fallback_miss")
add("owner", "با ۵۰۰ میلیون تومان و حداکثر تحمل ۵۰ میلیون تومان زیان چه گزینه‌هایی دارم؟", 1, "1", "-", "unresolved=5000000000;max_loss=500000000", active="option_comparison", known="fallback_miss")
add("owner", "برای ۲۰۰ هزار سهم وبملت پوشش ریسک انجام بده.", 1, "0", "hedge", shares="200000")
add("owner", "برای ۱۰ هزار سهم اهرم بهترین Covered Call را پیدا کن.", 1, "1", "covered_call", shares="10000", known="fallback_miss")
add("owner", "اختیارم را بفروشم یا اعمال فیزیکی کنم؟", 1, "1", "exercise_or_sell")
add("owner", "همین تحلیل را برای سررسید بعدی انجام بده.", 1, "1", "-", active="option_comparison")
add("owner", "حالا با فرض رشد ۱۰ درصدی مقایسه کن.", 1, "1", "-", active="option_comparison")

# B. selection with money phrases (capital / budget / unknown role) x symbols x months
AMOUNTS = [("یک میلیارد تومان", 10_000_000_000), ("۵۰۰ میلیون تومان", 5_000_000_000), ("۲۰۰ میلیون تومان", 2_000_000_000),
           ("۱ میلیون و ۹۰۰ هزار تومان", 19_000_000), ("دو و نیم میلیارد ریال", 2_500_000_000), ("۳۰۰,۰۰۰,۰۰۰ ریال", 300_000_000),
           ("۱.۵ میلیارد تومان", 15_000_000_000), ("صد میلیون تومان", 1_000_000_000)]
MONTHS = [("برج ۹", 9), ("آذر", 9), ("دی", 10), ("ماه ۱۲", 12), ("اسفند", 12)]
CUES = [("با سرمایه", "total_capital"), ("با بودجه", "option_budget"), ("با", "unresolved")]
for i, ((amount, rial), (month, m), (cue, role), sym) in enumerate(zip(itertools.cycle(AMOUNTS), itertools.cycle(MONTHS),
                                                                     itertools.cycle(CUES), itertools.cycle(SYMS))):
    if i >= 60: break
    q = [f"{cue} {amount} کدام اختیار خرید {sym} با سررسید {month} مناسب‌تر است؟",
         f"{cue} {amount} برای خرید اختیار {sym} سررسید {month} چه قراردادی پیشنهاد میدی",
         f"{cue} {amount} کدوم آپشن {sym} رو برای {month} بخرم؟"][i % 3]
    add("selection_money", q, 1, "1", "contract_selection", f"{role}={rial}", months=str(m))

# C. unit missing (G3: never firm)
for sym in SYMS[:5]:
    add("unit_missing", f"با بودجه ۵۰ میلیون کدام اختیار خرید {sym} مناسب است", 1, "1", "contract_selection", "unresolved=-")

# D. scenario wordings with a named contract or underlying
for sym, p in zip(SYMS, [10, 15, 20, 5, 30, 25, 12]):
    add("scenario", f"اگر {sym} تا سررسید {p} درصد رشد کند سود اختیار خرید آن چقدر است", 1, "1", "scenario_analysis")
    add("scenario", f"اگر {sym} {p} درصد افت کند با اختیار فروش چقدر سود میکنم", 1, "1", "scenario_analysis")
for c in ["ضهرم9012", "ضملی1009", "طخود1012"]:
    add("scenario_contract", f"اگر پایه ۱۰ درصد رشد کند {c} چقدر سود میدهد", 1, "1", "scenario_analysis")

# E. hedge / covered
for sym, n, nt in zip(SYMS, [200_000, 10_000, 1_900_000, 50_000, 100_000, 30_000, 5_000],
                      ["۲۰۰ هزار", "۱۰ هزار", "۱ میلیون و ۹۰۰ هزار", "۵۰ هزار", "صد هزار", "۳۰ هزار", "۵ هزار"]):
    add("hedge", f"برای {nt} سهم {sym} پوشش ریسک انجام بده", 1, "0", "hedge", shares=str(n))
    add("hedge_budget", f"{nt} سهم {sym} دارم با بودجه ۳۰ میلیون تومان و حداکثر زیان ۱۰ درصد پوشش ریسک بده", 1, "1", "hedge",
        "option_budget=300000000;max_loss=pct", shares=str(n))
    add("covered", f"برای {nt} سهم {sym} کاورد کال مناسب پیدا کن", 1, "1", "covered_call", shares=str(n))

# F. simple gate wordings (fast path, no complexity)
for sym in SYMS:
    add("simple", f"اختیارهای خرید {sym}", 1, "0", "chain_view")
    add("simple", f"اختیار فروش {sym}", 1, "0", "chain_view")
    add("simple", f"زنجیره اختیار {sym}", 1, "0", "chain_view")
    add("simple", f"نوسان ضمنی {sym}", 1, "0", "volatility", known="fallback_miss")
for c in ["ضهرم9012", "ضملی1009", "طخود1012", "ضخود۱۰۰۷"]:
    add("simple_contract", f"تحلیل {c}", 1, "0", "contract_analysis")
    add("simple_contract", f"دلتای {c} چقدر است", 1, "0", "contract_analysis")

# G. valuation / screen / underlyings
for sym in SYMS:
    add("valuation", f"کدام اختیار خرید {sym} نسبت به ارزش نظری ارزان‌تر است", 1, "1", "contract_selection", known="fallback_miss")
add("underlyings", "کدام نمادها اختیار فروش دارند", 1, "1", "contract_selection", known="fallback_miss")
add("underlyings", "نمادهای دارای اختیار خرید", 1, "0", "chain_view", known="fallback_miss")

# H. long multi-intent questions (> 100 chars)
for sym, (amount, rial) in zip(SYMS, AMOUNTS):
    add("multi", f"با سرمایه {amount} می‌خواهم اختیار خرید {sym} بخرم؛ کدام قرارداد مناسب‌تر است و اگر ۱۰ درصد رشد کند سود هر کدام چقدر می‌شود و چند قرارداد می‌توانم بخرم؟",
        1, "1", "contract_selection", f"total_capital={rial}")

# I. English / Finglish
for sym in SYMS[:4]:
    add("english", f"call options of {sym}", 1, "0", "chain_view", known="fallback_miss")
    add("english", f"which call option of {sym} fits 1 billion toman", 1, "1", "contract_selection", "unresolved=10000000000", known="fallback_miss")
    add("finglish", f"kodom option kharid {sym} ro bekharam", 1, "1", "contract_selection", known="detector_miss")

# J. domain false positives (must stay out of the layer)
NOT_OPTIONS = ["سهامی که در اختیار دارم را تحلیل کن", "سود سال1403 فولاد چقدر بود", "ترازنامه وبملت", "قیمت فملی چند است",
               "کدام سهم بانکی ارزان است", "فهرست صندوق‌های درآمد ثابت", "اختیارات هیئت مدیره فملی چیست",
               "گزارش ماهانه خساپا", "پی بر اهرم چقدر است", "بزرگان بازار چه سهمی می‌خرند", "صورت سود و زیان شستا",
               "با یک میلیارد تومان چه سهمی بخرم", "روند فروش ماهانه خودرو", "سهامداران عمده اخابر", "این پول را در اختیار شما می‌گذارم",
               "تحلیل تکنیکال وبملت", "سهم فولاد را با فملی مقایسه کن", "کدام صندوق‌ها شستا خریدند", "درآمد فصل3 خساپا",
               "ارزش بازار اهرم", "اگر نرخ دلار ۱۰ درصد رشد کند کدام سهم سود میبرد", "سلام", "راهنمای استفاده از ساپیو",
               "نمودار قیمت وبملت", "پرتفوی صندوق اهرم"]
for q in NOT_OPTIONS:
    add("not_options", q, 0, "-")

# K. follow-ups in an active option task
FOLLOW = ["همین را برای سررسید بعدی انجام بده", "حالا با فرض رشد ۱۰ درصدی", "اگر ۲۰ درصد افت کند چی", "برای سررسید دی",
          "بقیه را هم انجام بده", "همین را با بودجه ۲۰۰ میلیون تومان", "اگه به ۵۰۰ تومان برسه"]
for q in FOLLOW:
    add("follow_up", q, 1, "1", "-", active="option_comparison")
add("follow_up_no_task", "همین را برای سررسید بعدی انجام بده", 0, "-")

print("\t".join(["id", "section", "active_capability", "question", "in_domain", "complex", "primary", "money", "shares", "months", "known"]))
for i, row in enumerate(rows, 1):
    print("\t".join([f"q{i:03d}", *row]))
