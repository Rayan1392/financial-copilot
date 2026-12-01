-- Read only. Rows of the monthly production and sales reports that look wrong in the production and sales quantity chart
-- (077 change production-sales-quantity-chart, BUG-077). Every row is a candidate for review, not a proven error.
--   1-unit-label : the line has another unit in most months, and its rate is the usual rate (the label is wrong)
--   2-scale      : the rate is at most 1/20 of the line's usual rate in the same unit, or the quantity is a large outlier
--   3-unit-change: the unit changed and the quantity changed with it (no error; the chart leaves these rows out)
--   4-service    : «درآمد ارائه خدمات» line without production that a product line cannot explain
with src as (
  select c."TseSymbol" sym, r."ExternalCompanyId" cid, r."PeriodStart" ps, r."Id" report_id, l."Id" line_id, l."Title" title, l."Unit" unit,
    coalesce(l."ProductionQuantity",0) p, coalesce(l."SalesQuantity",0) s, coalesce(l."SalesAmount",0) a,
    btrim(regexp_replace(translate(l."Title", 'يىئكآأإ‌', 'یییکااا '), '\s+', ' ', 'g')) t,
    regexp_replace(lower(translate(l."Unit", 'يىك‌‏‎', 'ییک')), '\s+', '', 'g') k0
  from "MonthlyReports" r
  join "MonthlyReportLineItems" l on l."MonthlyReportId" = r."Id"
  join "Companies" c on c."ExternalCompanyId" = r."ExternalCompanyId" and c."ProviderName" = r."ProviderName"
  where r."ProviderName" = 'NoavaranCurrentApi' and r."IsAccepted" and r."ReportType" = 'ProductSales'
    and (r."OutputType" = 0 or r."OutputType" is null) and r."PeriodStart" >= '2025-03-21' and btrim(coalesce(l."Unit", '')) <> ''
), x as (
  select src.*, case when k0 in ('کیلو','kg') then 'کیلوگرم' else k0 end k,
    case when s <> 0 and a <> 0 then abs(a / s) end rate, t like '%ارایه خدمات%' service
  from src where p <> 0 or s <> 0
), unit_rank as (
  select cid, k, row_number() over (partition by cid order by sum(abs(a)) desc, count(distinct ps) desc) n
  from x where k !~ '(ریال|تومان|دلار|یورو)' and k ~ '[[:alpha:]]' and k not in ('سایر','null') group by cid, k having bool_or(p <> 0)
), cu as (select cid, k from unit_rank where n = 1),
tot as (select x.cid, x.ps, sum(p) tp, sum(s) ts from x join cu on cu.cid = x.cid and cu.k = x.k group by 1, 2),
med as (select cid, percentile_cont(0.5) within group (order by tp) filter (where tp > 0) mp,
               percentile_cont(0.5) within group (order by ts) filter (where ts > 0) ms from tot group by 1),
line as (select cid, t, k, count(*) n, count(rate) nr, percentile_cont(0.5) within group (order by rate) mr,
                percentile_cont(0.5) within group (order by p) filter (where p > 0) lp, sum(abs(p)) sp, sum(abs(s)) ss from x group by 1, 2, 3),
usual as (select distinct on (cid, t) cid, t, k, n, mr from line order by cid, t, n desc, k),
product as (select cid, t, k, sum(abs(p)) sp from x where not service group by 1, 2, 3),
flagged as (
  select x.*, cu.k chart_unit, u.k usual_unit, l.mr same_unit_rate, u.mr usual_rate,
    case
      when x.k = cu.k and l.nr >= 4 and x.rate <= l.mr / 20 and abs(x.s) >= 0.2 * med.ms then '2-scale'
      when x.k = cu.k and l.n >= 4 and x.p >= 50 * l.lp and x.p >= 0.5 * med.mp then '2-scale'
      when x.k = cu.k and x.s >= 50 * med.ms and x.s >= 20 * greatest(x.p, 1) and not x.service then '2-scale'
      when x.k <> u.k and l.n < u.n and cu.k in (x.k, u.k) and (l.mr is null or u.mr is null or l.mr / u.mr between 0.35 and 2.9) then '1-unit-label'
      when x.k <> u.k and l.n < u.n and cu.k in (x.k, u.k) then '3-unit-change'
      when x.k = cu.k and x.service and l.sp = 0 and abs(x.s) > 0
           and coalesce(pr.sp, 0) < l.ss then '4-service'
    end kind
  from x join cu on cu.cid = x.cid join med on med.cid = x.cid
  join line l on l.cid = x.cid and l.t = x.t and l.k = x.k
  join usual u on u.cid = x.cid and u.t = x.t
  left join product pr on pr.cid = x.cid and pr.k = x.k and pr.t = btrim(regexp_replace(x.t, 'درامد ارایه خدمات$', ''))
)
select kind, sym as symbol,
  -- Shamsi month of a month start; correct for the period starts of 1404 and 1405.
  (extract(year from ps)::int - case when to_char(ps, 'MMDD') >= '0320' then 621 else 622 end) || '/' ||
  lpad(((extract(month from ps)::int + 9) % 12 + 1)::text, 2, '0') as shamsi_month,
  title, unit, chart_unit, usual_unit, p as production, s as sales, a as amount_million_rial, round(rate::numeric, 4) as rate,
  round((case when k = usual_unit then same_unit_rate else usual_rate end)::numeric, 4) as usual_rate, report_id, line_id
from flagged where kind is not null
order by kind, symbol, shamsi_month, title;
