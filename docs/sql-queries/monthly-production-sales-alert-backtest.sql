-- Monthly production/sales alert — historical backtest (read-only, PostgreSQL).
--
-- Purpose: before fixing alert thresholds, count how many alerts the proposed rules would have
-- produced on the stored history. Target: "severe" fires on roughly 10% of reports.
--
-- It only reads MonthlyReports / MonthlyReportLineItems. It creates session-local TEMP tables
-- (dropped when the session ends), so run it on the primary, not on a read-only replica.
--
-- Rule set v2. The first version (fixed +/-30% and +/-50% against the 12-month average) fired a
-- "severe" alert on about half of all reports: nominal sales run 45-65% above their own 12-month
-- average in most months, and Farvardin runs about 25% below it. v2 therefore:
--   * measures sales amount relative to the market median of the same month,
--   * asks for the previous month to confirm the direction,
--   * uses ratios, so a rise to 2x and a fall to 1/2 are treated as equally large.
--
-- Levels map to the two subscription modes of the design proposal (specs/175-...):
--   level 2 = sent in both modes ("big jumps and drops": «جهش‌ها و افت‌های بزرگ»)
--   level 1 = sent only in the wider mode ("all important changes": «همه‌ی تغییرات مهم»)
-- Signals (edit the numbers in bt_params):
--   company_amount   company sales amount vs its 12-month average, relative to the market median
--   production_qty   per major product: vs 12-month average, confirmed by last year and last month
--                    (level 2 only from qty_severe_x)
--   sales_qty        per major product: same rule as production_qty, level 1 only
--   new_product      product absent in the previous 12 months, by its share of this month's sales
--
-- Definitions:
--   * Only accepted single-month ProductSales reports (OutputType = 0) of NoavaranCurrentApi.
--   * Month index = year*12 + month of PeriodEnd. Every Jalali month ends in a different
--     Gregorian month (19th-22nd), so this is a gap-safe month number.
--   * Non-product lines are left out of every figure, including the company total: lines of the
--     «درآمد ارائه خدمات» category (this is where «سود سرمایه گذاریها» sits), «برگشت از فروش»,
--     investment profit, and other-income lines. Toll manufacturing («کارمزدی») and export lines
--     stay, because they are real production and sales. «سود سوزآور» (caustic soda) is a product.
--   * Product key = normalised title + normalised unit (the same fallback the application uses;
--     provider product codes are empty in this data). A renamed product therefore looks "new";
--     possible_rename marks new products where a same-unit product vanished in the same month.
--   * A month a product is missing from counts as zero in its 12-month average.
--   * Major product = at least major_share of the company's sales amount over the previous 12 months.
--   * A report is evaluated only when the company has at least min_hist earlier months in the window.
--   * Market median of a month is used only when at least min_market reports exist for it;
--     otherwise the previous month's median is used (a live detector has the same problem for the
--     first reports of each month).

DROP TABLE IF EXISTS bt_params, bt_item, bt_co, bt_market, bt_signal;

CREATE TEMP TABLE bt_params AS
SELECT 1.5::numeric  AS notable_x,     -- ratio to the 12-month average: >= x or <= 1/x
       2.0::numeric  AS severe_x,      -- company sales amount: level 2 from this ratio
       3.0::numeric  AS qty_severe_x,  -- production quantity: level 2 from this ratio
       1.3::numeric  AS yoy_x,         -- quantity only: same month last year must agree by this ratio
       1.2::numeric  AS mom_x,         -- previous month must agree by this ratio
       0.10::numeric AS major_share,
       0.02::numeric AS new_notable,   -- new product's share of this month's sales amount
       0.10::numeric AS new_severe,
       6             AS min_hist,
       30            AS min_market;

-- One row per company / month / product.
CREATE TEMP TABLE bt_item AS
WITH rep AS (
    SELECT DISTINCT ON (r."ExternalCompanyId", m.m)
           r."Id", r."ExternalCompanyId" AS company, m.m, r."PeriodEnd" AS period_end
    FROM "MonthlyReports" r
    CROSS JOIN LATERAL (
        SELECT (extract(year FROM r."PeriodEnd") * 12 + extract(month FROM r."PeriodEnd"))::int AS m) m
    WHERE r."ProviderName" = 'NoavaranCurrentApi'
      AND r."ReportType" = 'ProductSales'
      AND r."OutputType" = 0
      AND r."IsAccepted"
    ORDER BY r."ExternalCompanyId", m.m, r."LastSynchronizedAt" DESC
), norm AS (
    SELECT rep.company, rep.m, rep.period_end, li."Title" AS title,
           btrim(regexp_replace(regexp_replace(
               translate(li."Title", 'يىك' || chr(8204), 'ییک '), '[[:punct:]]', '', 'g'), '\s+', ' ', 'g')) AS title_key,
           replace(replace(btrim(regexp_replace(regexp_replace(
               translate(li."Unit", 'يىك' || chr(8204), 'ییک '), '[[:punct:]]', '', 'g'), '\s+', ' ', 'g')),
               'کیلوگرم', 'کیلو'), 'کیلو گرم', 'کیلو') AS unit_key,
           li."ProductionQuantity", li."SalesQuantity", li."SalesAmount"
    FROM rep
    JOIN "MonthlyReportLineItems" li ON li."MonthlyReportId" = rep."Id"
    WHERE li."Unit" IS NOT NULL
      AND (li."SalesQuantity" > 0 OR li."ProductionQuantity" > 0)
      AND translate(li."Title", 'يىك' || chr(8204), 'ییک ')
          !~ '(ارا[ئی]ه\s+خدمات|برگشت\s+از\s+فروش\s*$|^\s*سود\s+سرمایه|در[آا]مد\s+حاصل\s+از|سایر\s+در[آا]مد)'
)
SELECT company, m, period_end, title_key, unit_key,
       min(title)                             AS title,
       coalesce(sum("ProductionQuantity"), 0) AS prod_qty,
       coalesce(sum("SalesQuantity"), 0)      AS sales_qty,
       coalesce(sum("SalesAmount"), 0)        AS amount
FROM norm
GROUP BY company, m, period_end, title_key, unit_key;

CREATE INDEX ON bt_item (company, m, unit_key);

-- One row per company / month, with the history window figures.
CREATE TEMP TABLE bt_co AS
SELECT c.*,
       count(*)    OVER w12   AS n_hist,       -- earlier months available in the 12-month window
       sum(amount) OVER w12   AS amount_12,
       sum(amount) OVER wprev AS amount_prev   -- previous month; NULL when it is missing
FROM (SELECT company, m, period_end, sum(amount) AS amount
      FROM bt_item GROUP BY company, m, period_end) c
WINDOW w12   AS (PARTITION BY company ORDER BY m RANGE BETWEEN 12 PRECEDING AND 1 PRECEDING),
       wprev AS (PARTITION BY company ORDER BY m RANGE BETWEEN 1 PRECEDING AND 1 PRECEDING);

CREATE INDEX ON bt_co (company, m);

-- Market median of (sales amount / own 12-month average) per month, with the fallback above.
CREATE TEMP TABLE bt_market AS
WITH raw AS (
    SELECT c.m, count(*) AS reports,
           percentile_cont(0.5) WITHIN GROUP (ORDER BY c.amount / NULLIF(c.amount_12 / c.n_hist, 0)) AS median_x
    FROM bt_co c CROSS JOIN bt_params s
    WHERE c.n_hist >= s.min_hist
    GROUP BY c.m
)
SELECT r.m, r.reports,
       CASE WHEN r.reports >= s.min_market THEN r.median_x
            ELSE coalesce((SELECT p.median_x FROM raw p
                           WHERE p.m < r.m AND p.reports >= s.min_market
                           ORDER BY p.m DESC LIMIT 1), 1) END::numeric AS median_x
FROM raw r CROSS JOIN bt_params s;

-- change_pct: change against the 12-month average (company_amount: after removing the market
-- median; new_product: the product's share of this month's sales amount).
CREATE TEMP TABLE bt_signal AS
WITH p AS (
    SELECT i.*,
           count(*)         OVER w12   AS seen_12,
           sum(i.amount)    OVER w12   AS amount_12,
           sum(i.prod_qty)  OVER w12   AS prod_12,
           sum(i.sales_qty) OVER w12   AS sales_12,
           sum(i.prod_qty)  OVER wprev AS prod_prev,
           sum(i.sales_qty) OVER wprev AS sales_prev,
           sum(i.prod_qty)  OVER wyoy  AS prod_yoy,
           sum(i.sales_qty) OVER wyoy  AS sales_yoy
    FROM bt_item i
    WINDOW w12   AS (PARTITION BY company, title_key, unit_key ORDER BY m RANGE BETWEEN 12 PRECEDING AND 1 PRECEDING),
           wprev AS (PARTITION BY company, title_key, unit_key ORDER BY m RANGE BETWEEN 1 PRECEDING AND 1 PRECEDING),
           wyoy  AS (PARTITION BY company, title_key, unit_key ORDER BY m RANGE BETWEEN 12 PRECEDING AND 12 PRECEDING)
), e AS (
    -- *_x: ratio to the 12-month average; *_mom / *_yoy: ratio to last month / same month last year.
    SELECT p.company, p.m, p.period_end, p.title, p.title_key, p.unit_key, p.seen_12,
           coalesce(p.amount_12, 0) / NULLIF(c.amount_12, 0)                AS share_12,
           p.amount / NULLIF(c.amount, 0)                                   AS share_now,
           p.prod_qty  / NULLIF(p.prod_12  / c.n_hist, 0)                   AS prod_x,
           p.prod_qty  / NULLIF(p.prod_prev, 0)                             AS prod_mom,
           p.prod_qty  / NULLIF(p.prod_yoy, 0)                              AS prod_yoy,
           p.sales_qty / NULLIF(p.sales_12 / c.n_hist, 0)                   AS sales_x,
           p.sales_qty / NULLIF(p.sales_prev, 0)                            AS sales_mom,
           p.sales_qty / NULLIF(p.sales_yoy, 0)                             AS sales_yoy
    FROM p
    JOIN bt_co c ON c.company = p.company AND c.m = p.m
    CROSS JOIN bt_params s
    WHERE c.n_hist >= s.min_hist
), co AS (
    SELECT c.company, c.m, c.period_end,
           c.amount / NULLIF(c.amount_12 / c.n_hist, 0) / k.median_x AS amount_x,
           c.amount / NULLIF(c.amount_prev, 0)                       AS amount_mom
    FROM bt_co c
    JOIN bt_market k ON k.m = c.m
    CROSS JOIN bt_params s
    WHERE c.n_hist >= s.min_hist
)
SELECT co.company, co.m, co.period_end, 'company_amount' AS signal, NULL::text AS product,
       CASE WHEN co.amount_x >= s.severe_x OR co.amount_x <= 1 / s.severe_x THEN 2 ELSE 1 END AS level,
       round((co.amount_x - 1) * 100, 1) AS change_pct,
       round((co.amount_mom - 1) * 100, 1) AS mom_pct,
       NULL::numeric AS yoy_pct, FALSE AS possible_rename
FROM co CROSS JOIN bt_params s
WHERE (co.amount_x >= s.notable_x AND co.amount_mom >= s.mom_x)
   OR (co.amount_x <= 1 / s.notable_x AND co.amount_mom <= 1 / s.mom_x)

UNION ALL
SELECT e.company, e.m, e.period_end, 'production_qty', e.title,
       CASE WHEN e.prod_x >= s.qty_severe_x OR e.prod_x <= 1 / s.qty_severe_x THEN 2 ELSE 1 END,
       round((e.prod_x - 1) * 100, 1), round((e.prod_mom - 1) * 100, 1), round((e.prod_yoy - 1) * 100, 1), FALSE
FROM e CROSS JOIN bt_params s
WHERE e.share_12 >= s.major_share
  AND ((e.prod_x >= s.notable_x AND e.prod_mom >= s.mom_x AND e.prod_yoy >= s.yoy_x)
    OR (e.prod_x <= 1 / s.notable_x AND e.prod_mom <= 1 / s.mom_x AND e.prod_yoy <= 1 / s.yoy_x))

UNION ALL
SELECT e.company, e.m, e.period_end, 'sales_qty', e.title,
       1,   -- sales quantity never reaches level 2: it belongs to the "all important changes" mode only
       round((e.sales_x - 1) * 100, 1), round((e.sales_mom - 1) * 100, 1), round((e.sales_yoy - 1) * 100, 1), FALSE
FROM e CROSS JOIN bt_params s
WHERE e.share_12 >= s.major_share
  AND ((e.sales_x >= s.notable_x AND e.sales_mom >= s.mom_x AND e.sales_yoy >= s.yoy_x)
    OR (e.sales_x <= 1 / s.notable_x AND e.sales_mom <= 1 / s.mom_x AND e.sales_yoy <= 1 / s.yoy_x))

UNION ALL
SELECT e.company, e.m, e.period_end, 'new_product', e.title,
       CASE WHEN e.share_now >= s.new_severe THEN 2 ELSE 1 END,
       round(e.share_now * 100, 1), NULL, NULL,
       EXISTS (SELECT 1 FROM bt_item o
               WHERE o.company = e.company AND o.m = e.m - 1 AND o.unit_key = e.unit_key
                 AND NOT EXISTS (SELECT 1 FROM bt_item n
                                 WHERE n.company = o.company AND n.m = e.m
                                   AND n.title_key = o.title_key AND n.unit_key = o.unit_key))
FROM e CROSS JOIN bt_params s
WHERE e.seen_12 = 0 AND e.share_now >= s.new_notable;

-- Result 1 — how often each signal fires, as a share of evaluated reports.
WITH evaluated AS (
    SELECT count(*)::numeric AS n FROM bt_co c CROSS JOIN bt_params s WHERE c.n_hist >= s.min_hist
)
SELECT g.signal,
       CASE g.level WHEN 2 THEN 'big' ELSE 'important' END                 AS level,
       count(*)                                                             AS signals,
       count(DISTINCT (g.company, g.m))                                     AS reports,
       round(count(DISTINCT (g.company, g.m)) * 100 / max(ev.n), 1)         AS pct_of_reports,
       count(*) FILTER (WHERE g.change_pct > 0 AND g.signal <> 'new_product') AS rises,
       count(*) FILTER (WHERE g.change_pct < 0)                             AS falls,
       count(*) FILTER (WHERE g.possible_rename)                            AS possible_renames
FROM bt_signal g CROSS JOIN evaluated ev
GROUP BY g.signal, g.level
ORDER BY g.signal, g.level;

-- Result 2 — per month: how many reports would have sent one alert message.
SELECT c.period_end_month,
       round((k.median_x - 1) * 100, 1)                                AS market_median_pct,
       count(*)                                                        AS evaluated_reports,
       count(*) FILTER (WHERE a.max_level >= 1)                        AS reports_with_alert,
       round(count(*) FILTER (WHERE a.max_level >= 1) * 100.0 / count(*), 1) AS pct_alert,
       count(*) FILTER (WHERE a.max_level = 2)                         AS reports_big,
       round(count(*) FILTER (WHERE a.max_level = 2) * 100.0 / count(*), 1)  AS pct_big,
       round(avg(a.signals) FILTER (WHERE a.max_level >= 1), 1)        AS avg_signals_per_alert
FROM (SELECT c.company, c.m, to_char(c.period_end, 'YYYY-MM') AS period_end_month
      FROM bt_co c CROSS JOIN bt_params s
      WHERE c.n_hist >= s.min_hist) c
JOIN bt_market k ON k.m = c.m
LEFT JOIN (SELECT company, m, max(level) AS max_level, count(*) AS signals
           FROM bt_signal GROUP BY company, m) a
       ON a.company = c.company AND a.m = c.m
GROUP BY c.period_end_month, k.median_x
ORDER BY c.period_end_month;

-- Result 3 — eyeball check for one company (change the id).
SELECT period_end, signal, CASE level WHEN 2 THEN 'big' ELSE 'important' END AS level,
       product, change_pct, mom_pct, yoy_pct, possible_rename
FROM bt_signal
WHERE company = '4'
ORDER BY period_end DESC, signal, product;
