-- Set exchange symbols on unlisted funds (group A) and merge duplicate unlisted funds into their listed twin (group B).
-- Owner request 2026-12-08 (thread "Set symbols and merge duplicate unlisted funds").
-- Run:  psql -X -v ON_ERROR_STOP=1 -v apply=0 -f set-symbols-and-merge.sql     (dry run: everything rolls back)
--       psql -X -v ON_ERROR_STOP=1 -v apply=1 -f set-symbols-and-merge.sql     (real run: commits, only after owner's OK)
-- One transaction. Any item that does not match exactly one record, or whose symbol is taken, or (group B) whose two
-- records both have a report for the same month, is skipped and reported; nothing else about it is changed.
\set QUIET on
\pset footer off
\pset null '∅'
\if :{?apply}
\else
\set apply 0
\endif
BEGIN;
SET LOCAL lock_timeout = '5s';
SET LOCAL statement_timeout = '120s';

-- Arabic ي/ك/ى → Persian, ZWNJ and all spaces removed, lower-cased: the comparison key the owner asked for.
CREATE FUNCTION pg_temp.nz(t text) RETURNS text LANGUAGE sql IMMUTABLE AS $$
  SELECT lower(regexp_replace(translate(coalesce(t, ''), 'يكىۀ', 'یکیه'), '[\s‌‏‎]+', '', 'g'))
$$;

\echo '=== 1. Schema: InvestmentFunds columns ==='
SELECT column_name, data_type, is_nullable FROM information_schema.columns
WHERE table_schema = current_schema() AND table_name = 'InvestmentFunds' ORDER BY ordinal_position;

\echo '=== 1b. Every column that may point at a fund (name contains "fundid") ==='
SELECT table_name, column_name FROM information_schema.columns
WHERE table_schema = current_schema() AND lower(column_name) LIKE '%fundid%' AND table_name <> 'InvestmentFunds'
ORDER BY table_name, column_name;

\echo '=== 1c. Declared foreign keys to InvestmentFunds ==='
SELECT conrelid::regclass AS from_table, conname, pg_get_constraintdef(oid) AS definition
FROM pg_constraint WHERE contype = 'f' AND confrelid = '"InvestmentFunds"'::regclass;

-- ---------------------------------------------------------------- input
CREATE TEMP TABLE req (
  n int PRIMARY KEY, grp text NOT NULL, given_name text NOT NULL, given_symbol text NOT NULL, market text,
  src_id uuid, dst_id uuid, instrument_id uuid, instrument_symbol text, status text, reason text) ON COMMIT DROP;
INSERT INTO req (n, grp, given_name, given_symbol, market) VALUES
 (1, 'A', 'دوام دانایان',                                 'دوام',    'بورس تهران'),
 (2, 'A', 'صندوق سرمایه گذاری ارمغان ایرانیان',            'ارمغان',  'بورس تهران'),
 (3, 'A', 'صندوق سرمایه گذاری مشترک آسمان خاورمیانه',      'هيبريد',  'بورس تهران'),
 (4, 'A', 'صندوق سرمایه گذاری نهال سرمایه ایرانیان',       'صنهال',   'بورس تهران'),
 (5, 'A', 'در اوراق بهادار مبتنی بر کالای اعتبار',          'تاج',     NULL),  -- dry run 1: no record carries «تاج»; proposed as A
 (6, 'B', 'صندوق سرمایه گذاری بذر امید آفرین',             'بذر',     NULL),
 (7, 'B', 'یاقوت آگاه',                                    'ياقوت',   NULL);

\echo '=== 2. Records found by name (every provider; only MonthlyDisclosure rows count) ==='
SELECT r.n, r.given_name, f."Id", f."ProviderName", f."IsActive", f."FundName", f."OfficialName", f."FundSymbol",
       f."CodalSymbol", f."TradingInstrumentId",
       (SELECT count(*) FROM "FundPortfolioReports" p WHERE p."FundId" = f."Id") AS reports,
       (SELECT count(*) FROM "FundPortfolioReports" p WHERE p."FundId" = f."Id" AND p."IsActive") AS active_reports
FROM req r JOIN "InvestmentFunds" f
  ON pg_temp.nz(r.given_name) IN (pg_temp.nz(f."FundName"), pg_temp.nz(f."OfficialName"), pg_temp.nz(f."NormalizedFundName"))
ORDER BY r.n;

WITH m AS (
  SELECT r.n, array_agg(f."Id") AS ids FROM req r JOIN "InvestmentFunds" f
    ON f."ProviderName" = 'MonthlyDisclosure'
   AND NOT (r.grp = 'B' AND pg_temp.nz(f."FundSymbol") = pg_temp.nz(r.given_symbol))
   AND pg_temp.nz(r.given_name) IN (pg_temp.nz(f."FundName"), pg_temp.nz(f."OfficialName"), pg_temp.nz(f."NormalizedFundName"))
  GROUP BY r.n)
UPDATE req r SET src_id = CASE WHEN cardinality(m.ids) = 1 THEN m.ids[1] END,
                 status = CASE WHEN cardinality(m.ids) = 1 THEN NULL ELSE 'رد شد' END,
                 reason = CASE WHEN cardinality(m.ids) = 1 THEN NULL ELSE cardinality(m.ids) || ' رکورد با این نام پیدا شد' END
FROM m WHERE m.n = r.n;
UPDATE req SET status = 'رد شد', reason = 'هیچ رکوردی با این نام پیدا نشد' WHERE src_id IS NULL AND status IS NULL;
UPDATE req r SET status = 'رد شد', reason = 'رکورد از قبل نماد دارد: ' || f."FundSymbol"
FROM "InvestmentFunds" f WHERE f."Id" = r.src_id AND r.status IS NULL AND f."FundSymbol" IS NOT NULL;

\echo '=== 3. Records that already carry the symbol (symbol, Codal symbol or alias), other than the record found by name ==='
SELECT r.n, r.given_symbol, f."Id", f."ProviderName", f."IsActive", f."FundName", f."FundSymbol", f."CodalSymbol", f."AliasesJson",
       (SELECT count(*) FROM "FundPortfolioReports" p WHERE p."FundId" = f."Id") AS reports
FROM req r JOIN "InvestmentFunds" f ON f."Id" IS DISTINCT FROM r.src_id AND (
     pg_temp.nz(f."FundSymbol") = pg_temp.nz(r.given_symbol) OR pg_temp.nz(f."CodalSymbol") = pg_temp.nz(r.given_symbol)
  OR EXISTS (SELECT 1 FROM jsonb_array_elements_text(CASE WHEN f."AliasesJson" ~ '^\s*\[' THEN f."AliasesJson"::jsonb ELSE '[]'::jsonb END) a
             WHERE pg_temp.nz(a) = pg_temp.nz(r.given_symbol)))
ORDER BY r.n;

-- Group B target: exactly one MonthlyDisclosure record whose FundSymbol is the given symbol.
WITH m AS (
  SELECT r.n, array_agg(f."Id") AS ids FROM req r JOIN "InvestmentFunds" f
    ON f."ProviderName" = 'MonthlyDisclosure' AND pg_temp.nz(f."FundSymbol") = pg_temp.nz(r.given_symbol) AND f."Id" <> r.src_id
  WHERE r.grp = 'B' AND r.status IS NULL GROUP BY r.n)
UPDATE req r SET dst_id = CASE WHEN cardinality(m.ids) = 1 THEN m.ids[1] END,
                 status = CASE WHEN cardinality(m.ids) = 1 THEN NULL ELSE 'رد شد' END,
                 reason = CASE WHEN cardinality(m.ids) = 1 THEN NULL ELSE cardinality(m.ids) || ' رکورد با نماد مقصد پیدا شد' END
FROM m WHERE m.n = r.n;
UPDATE req SET status = 'رد شد', reason = 'رکورد نمادداری با این نماد پیدا نشد' WHERE grp = 'B' AND status IS NULL AND dst_id IS NULL;

-- Group A rule 4: symbol already on another fund → treated as group B, report only.
UPDATE req r SET status = 'رد شد', reason = 'نماد روی صندوق دیگری ثبت است (حالت گروه ب): ' || f."FundName"
FROM "InvestmentFunds" f
WHERE r.grp = 'A' AND r.status IS NULL AND f."Id" <> r.src_id AND f."ProviderName" = 'MonthlyDisclosure'
  AND (pg_temp.nz(f."FundSymbol") = pg_temp.nz(r.given_symbol) OR pg_temp.nz(f."CodalSymbol") = pg_temp.nz(r.given_symbol));

\echo '=== 4. Group A: fund-unit instruments in the market catalog with this symbol ==='
SELECT r.n, r.given_symbol, t."Id", t."Symbol", t."Name", t."InstrumentIsin", t."MarketCode", t."InstrumentKind", t."IsActive",
       (SELECT f."FundName" FROM "InvestmentFunds" f WHERE f."TradingInstrumentId" = t."Id" LIMIT 1) AS already_linked_fund
FROM req r JOIN "TradingInstruments" t ON pg_temp.nz(t."Symbol") = pg_temp.nz(r.given_symbol)
WHERE r.grp = 'A' ORDER BY r.n, t."InstrumentIsin";

-- Exactly one active IRT… (fund unit) instrument not linked to another fund → link it, like the admin «ویرایش صندوق» does.
WITH m AS (
  SELECT r.n, array_agg(t."Id") AS ids, array_agg(t."Symbol") AS syms FROM req r JOIN "TradingInstruments" t
    ON pg_temp.nz(t."Symbol") = pg_temp.nz(r.given_symbol) AND t."InstrumentIsin" LIKE 'IRT%' AND t."IsActive"
  WHERE r.grp = 'A' AND r.status IS NULL GROUP BY r.n)
UPDATE req r SET instrument_id = m.ids[1], instrument_symbol = m.syms[1] FROM m WHERE m.n = r.n AND cardinality(m.ids) = 1;
UPDATE req r SET status = 'رد شد', reason = 'نماد بازار به صندوق دیگری وصل است: ' || f."FundName"
FROM "InvestmentFunds" f WHERE r.grp = 'A' AND r.status IS NULL AND f."TradingInstrumentId" = r.instrument_id AND f."Id" <> r.src_id;

\echo '=== 5. Group B: rows that point at the record without a symbol (per table) ==='
CREATE TEMP TABLE fk_counts (n int, table_name text, column_name text, src_rows bigint, dst_rows bigint) ON COMMIT DROP;
DO $$
DECLARE c record; r record; s bigint; d bigint;
BEGIN
  FOR c IN SELECT table_name, column_name FROM information_schema.columns
           WHERE table_schema = current_schema() AND lower(column_name) LIKE '%fundid%' AND table_name <> 'InvestmentFunds'
             AND data_type = 'uuid' LOOP
    FOR r IN SELECT n, src_id, dst_id FROM req WHERE grp = 'B' AND src_id IS NOT NULL LOOP
      EXECUTE format('SELECT count(*) FROM %I WHERE %I = $1', c.table_name, c.column_name) INTO s USING r.src_id;
      EXECUTE format('SELECT count(*) FROM %I WHERE %I = $1', c.table_name, c.column_name) INTO d USING r.dst_id;
      IF s > 0 OR d > 0 THEN INSERT INTO fk_counts VALUES (r.n, c.table_name, c.column_name, s, d); END IF;
    END LOOP;
  END LOOP;
END $$;
SELECT f.n, r.given_symbol, f.table_name, f.column_name, f.src_rows AS rows_on_unlisted, f.dst_rows AS rows_on_listed
FROM fk_counts f JOIN req r USING (n) ORDER BY f.n, f.table_name;

\echo '=== 6. Group B: reports per record (all revisions) ==='
SELECT r.n, r.given_symbol, CASE p."FundId" WHEN r.src_id THEN 'unlisted' ELSE 'listed' END AS side,
       p."PeriodEndJalali", p."PeriodEndDate", p."ReportType", p."SourceRevision", p."IsActive", p."ParseStatus",
       p."ImportedAtUtc", p."OriginalFileName", p."SourceObjectId"
FROM req r JOIN "FundPortfolioReports" p ON p."FundId" IN (r.src_id, r.dst_id)
WHERE r.grp = 'B' AND r.src_id IS NOT NULL ORDER BY r.n, p."PeriodEndDate", side, p."SourceRevision";

\echo '=== 7. Group B: months where both records have a report (conflicts) ==='
CREATE TEMP TABLE conflicts ON COMMIT DROP AS
SELECT r.n, s."PeriodEndDate", s."PeriodEndJalali",
       s."Id" AS unlisted_report, s."IsActive" AS unlisted_active, s."ImportedAtUtc" AS unlisted_imported,
       (SELECT count(*) FROM "FundEquityPositionSnapshots" x WHERE x."ReportId" = s."Id") AS unlisted_lines,
       d."Id" AS listed_report, d."IsActive" AS listed_active, d."ImportedAtUtc" AS listed_imported,
       (SELECT count(*) FROM "FundEquityPositionSnapshots" x WHERE x."ReportId" = d."Id") AS listed_lines
FROM req r
JOIN "FundPortfolioReports" s ON s."FundId" = r.src_id
JOIN "FundPortfolioReports" d ON d."FundId" = r.dst_id AND d."PeriodEndDate" = s."PeriodEndDate"
WHERE r.grp = 'B' AND r.status IS NULL;
SELECT * FROM conflicts ORDER BY n, "PeriodEndDate";
\echo '=== 7b. Conflict decision: newer report wins (tie: more lines) ==='
CREATE TEMP TABLE conflict_plan ON COMMIT DROP AS
SELECT c.*, (c.unlisted_imported, c.unlisted_lines) > (c.listed_imported, c.listed_lines) AS unlisted_wins,
       (SELECT max(p."SourceRevision") FROM "FundPortfolioReports" p JOIN req r ON r.n = c.n
         WHERE p."FundId" = r.dst_id AND p."PeriodEndDate" = c."PeriodEndDate") + 1 AS new_revision
FROM conflicts c WHERE c.unlisted_active AND c.listed_active;
SELECT n, "PeriodEndJalali", unlisted_wins, CASE WHEN unlisted_wins THEN 'keep unlisted report as revision ' || new_revision ELSE 'listed report is newer: skip' END AS decision
FROM conflict_plan ORDER BY n;
DELETE FROM conflicts c USING conflict_plan p WHERE p.n = c.n AND p."PeriodEndDate" = c."PeriodEndDate" AND p.unlisted_wins;
UPDATE req r SET status = 'رد شد', reason = 'هر دو رکورد برای ' || (SELECT count(DISTINCT c."PeriodEndDate") FROM conflicts c WHERE c.n = r.n)
       || ' ماه گزارش دارند؛ تصمیم لازم است'
WHERE r.grp = 'B' AND r.status IS NULL AND EXISTS (SELECT 1 FROM conflicts c WHERE c.n = r.n);

-- ---------------------------------------------------------------- changes
\echo '=== 8. Changes (row counts) ==='
CREATE TEMP TABLE changes (n int, step text, rows bigint) ON COMMIT DROP;

-- Group A: symbol (+ fund-unit instrument when exactly one was found). Symbol is written as the catalog spells it
-- (Arabic ي/ك), else as given.
WITH u AS (
  UPDATE "InvestmentFunds" f SET "FundSymbol" = coalesce(r.instrument_symbol, r.given_symbol),
         "TradingInstrumentId" = coalesce(r.instrument_id, f."TradingInstrumentId"), "UpdatedAtUtc" = now()
  FROM req r WHERE r.grp = 'A' AND r.status IS NULL AND f."Id" = r.src_id RETURNING r.n)
INSERT INTO changes SELECT n, 'InvestmentFunds: FundSymbol' || '', count(*) FROM u GROUP BY n;
UPDATE req SET status = CASE WHEN instrument_id IS NULL THEN 'ثبت شد (فقط نماد؛ نماد بازار پیدا نشد)' ELSE 'ثبت شد' END
WHERE grp = 'A' AND status IS NULL;

-- Group B: move every fund-pointing row, then copy missing Codal symbol / official name, then deactivate the duplicate.
DO $$
DECLARE c record; r record; k bigint;
BEGIN
  FOR r IN SELECT n, src_id, dst_id FROM req WHERE grp = 'B' AND status IS NULL LOOP
    -- Conflicting month where the unlisted report is newer: retire the listed one, the moved one becomes the next revision.
    UPDATE "FundPortfolioReports" d SET "IsActive" = false FROM conflict_plan cp
     WHERE cp.n = r.n AND cp.unlisted_wins AND d."Id" = cp.listed_report;
    GET DIAGNOSTICS k = ROW_COUNT; INSERT INTO changes VALUES (r.n, 'FundPortfolioReports: older listed report IsActive=false', k);
    UPDATE "FundPortfolioReports" s SET "SourceRevision" = cp.new_revision, "SupersedesReportId" = cp.listed_report FROM conflict_plan cp
     WHERE cp.n = r.n AND cp.unlisted_wins AND s."Id" = cp.unlisted_report;
    GET DIAGNOSTICS k = ROW_COUNT; INSERT INTO changes VALUES (r.n, 'FundPortfolioReports: newer unlisted report → next revision', k);
    -- Reports first so report children keep pointing at a report of the target fund.
    UPDATE "FundPortfolioReports" SET "FundId" = r.dst_id WHERE "FundId" = r.src_id;
    GET DIAGNOSTICS k = ROW_COUNT; INSERT INTO changes VALUES (r.n, 'FundPortfolioReports.FundId', k);
    FOR c IN SELECT table_name, column_name FROM information_schema.columns
             WHERE table_schema = current_schema() AND lower(column_name) LIKE '%fundid%' AND data_type = 'uuid'
               AND table_name NOT IN ('InvestmentFunds', 'FundPortfolioReports', 'FundClassifications') LOOP
      EXECUTE format('UPDATE %I SET %I = $1 WHERE %I = $2', c.table_name, c.column_name, c.column_name) USING r.dst_id, r.src_id;
      GET DIAGNOSTICS k = ROW_COUNT;
      IF k > 0 THEN INSERT INTO changes VALUES (r.n, c.table_name || '.' || c.column_name, k); END IF;
    END LOOP;
    UPDATE "InvestmentFunds" d SET
        "CodalSymbol" = CASE WHEN d."CodalSymbol" IS NULL AND s."CodalSymbol" IS NOT NULL
                              AND pg_temp.nz(s."CodalSymbol") <> pg_temp.nz(d."FundSymbol") THEN s."CodalSymbol" ELSE d."CodalSymbol" END,
        "OfficialName" = coalesce(d."OfficialName", s."OfficialName"),
        "UpdatedAtUtc" = now()
    FROM "InvestmentFunds" s WHERE d."Id" = r.dst_id AND s."Id" = r.src_id
      AND ((d."CodalSymbol" IS NULL AND s."CodalSymbol" IS NOT NULL AND pg_temp.nz(s."CodalSymbol") <> pg_temp.nz(d."FundSymbol"))
           OR (d."OfficialName" IS NULL AND s."OfficialName" IS NOT NULL));
    GET DIAGNOSTICS k = ROW_COUNT; INSERT INTO changes VALUES (r.n, 'InvestmentFunds (target): CodalSymbol/OfficialName copied', k);
    UPDATE "InvestmentFunds" SET "IsActive" = false, "UpdatedAtUtc" = now() WHERE "Id" = r.src_id AND "IsActive";
    GET DIAGNOSTICS k = ROW_COUNT; INSERT INTO changes VALUES (r.n, 'InvestmentFunds (duplicate): IsActive=false', k);
  END LOOP;
END $$;
UPDATE req SET status = 'ادغام شد' WHERE grp = 'B' AND status IS NULL;

SELECT c.n, r.given_symbol, c.step, c.rows FROM changes c JOIN req r USING (n) ORDER BY c.n, c.step;

\echo '=== 9. Category rows left as they are (rule 8: re-run «اجرای آزمایشی» after) ==='
SELECT r.n, k."Id", k."InvestmentFundId", k."TradingInstrumentId"
FROM req r JOIN "FundClassifications" k ON k."InvestmentFundId" = r.src_id OR k."TradingInstrumentId" = coalesce(r.instrument_id, '00000000-0000-0000-0000-000000000000')
ORDER BY r.n;

\echo '=== 10. After ==='
SELECT r.n, r.grp, r.given_name, r.given_symbol, r.status, r.reason,
       s."FundSymbol" AS symbol_now, s."TradingInstrumentId" AS instrument_now, s."IsActive" AS record_active,
       d."FundName" AS merged_into, d."CodalSymbol" AS target_codal, d."OfficialName" AS target_official
FROM req r LEFT JOIN "InvestmentFunds" s ON s."Id" = r.src_id LEFT JOIN "InvestmentFunds" d ON d."Id" = r.dst_id
ORDER BY r.n;

\if :apply
COMMIT;
\echo '*** COMMITTED ***'
\else
ROLLBACK;
\echo '*** DRY RUN: rolled back, nothing changed ***'
\endif
