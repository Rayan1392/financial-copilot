using System.Globalization;
using System.Runtime.CompilerServices;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Domain.Identity.TahlilApp;
using FinancialCopilot.Infrastructure.Billing.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Administration;

/// <summary>Remaining credit per plan and per user for the admin «آمار کاربران» credit tab.</summary>
public sealed partial class EfCoreAdminUserQueries
{
    private const string CreditUsersCursorKind = "credit-users";
    private const string CreditReportStatementTimeout = "30s";
    private const string UnlimitedQuotaMode = "Unlimited";

    private static readonly string LowUpperBoundSql =
        AdminCreditReportRules.LowUpperBound.ToString(CultureInfo.InvariantCulture);
    private static readonly string MediumUpperBoundSql =
        AdminCreditReportRules.MediumUpperBound.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The one rule for an account's remaining credit, shared by the user directory, the customer view's numbers and
    /// the credit report: wallet balance + approved credit line − reserved − expired-but-unheld credit (subscription
    /// periods and top-ups whose expiry passed, less their holds, as
    /// <see cref="SubscriptionCreditLifecycleService.GetExpiredUnheldCreditsAsync"/>). Plan and top-up credit are what is
    /// left in active, unexpired sources. Placeholders: <c>{0}</c> tenant id, <c>{1}</c> as-of instant.
    /// </summary>
    private static readonly string AccountCreditsSql = $$"""
        SELECT credit_account."Id" AS "CustomerAccountId",
               (wallet."CustomerAccountId" IS NOT NULL) AS "HasWallet",
               COALESCE(wallet."Balance", 0) + COALESCE(credit_account."CreditLineApprovedLimit", 0)
                 - COALESCE(wallet."ReservedAmount", 0) - COALESCE(expired_period.amount, 0)
                 - COALESCE(expired_topup.amount, 0) AS "RemainingCredits",
               COALESCE(wallet."ReservedAmount", 0) AS "ReservedCredits",
               credit_account."CreditLineApprovedLimit" AS "ApprovedCreditLine",
               COALESCE(active_period.credits, 0) AS "PlanCredits",
               COALESCE(active_topup.credits, 0) AS "TopUpCredits",
               active_period.next_expiry AS "NextPlanExpiryUtc",
               LEAST(active_period.next_expiry, active_topup.next_expiry) AS "NextExpiryUtc",
               COALESCE(active_period.expiring, 0) + COALESCE(active_topup.expiring, 0) AS "ExpiringWithin7Days"
        FROM billing_customer_accounts AS credit_account
        LEFT JOIN billing_wallet_projections AS wallet ON wallet."CustomerAccountId" = credit_account."Id"
        LEFT JOIN LATERAL (
            SELECT sum(GREATEST(0, p."RemainingCredits" - COALESCE((
                       SELECT sum(h."CreditsHeld") FROM billing_usage_credit_holds AS h
                       WHERE h."SubscriptionCreditPeriodId" = p."Id"), 0))) AS amount
            FROM billing_subscription_credit_periods AS p
            WHERE p."CustomerAccountId" = credit_account."Id"
              AND p."Status" = '{{SubscriptionCreditLifecycleService.ActiveStatus}}' AND p."ExpiresAtUtc" <= {1}
        ) AS expired_period ON TRUE
        LEFT JOIN LATERAL (
            SELECT sum(GREATEST(0, t."RemainingCredits" - COALESCE((
                       SELECT sum(h."CreditsHeld") FROM billing_topup_usage_credit_holds AS h
                       WHERE h."TopUpCreditSourceId" = t."Id"), 0))) AS amount
            FROM billing_topup_credit_sources AS t
            WHERE t."CustomerAccountId" = credit_account."Id"
              AND t."Status" = '{{SubscriptionCreditLifecycleService.ActiveStatus}}' AND t."ExpiresAtUtc" <= {1}
        ) AS expired_topup ON TRUE
        LEFT JOIN LATERAL (
            SELECT sum(p."RemainingCredits") AS credits, min(p."ExpiresAtUtc") AS next_expiry,
                   sum(CASE WHEN p."ExpiresAtUtc" <= {1} + interval '{{AdminCreditReportRules.ExpiringWindowDays}} days'
                            THEN p."RemainingCredits" ELSE 0 END) AS expiring
            FROM billing_subscription_credit_periods AS p
            WHERE p."CustomerAccountId" = credit_account."Id"
              AND p."Status" = '{{SubscriptionCreditLifecycleService.ActiveStatus}}' AND p."ExpiresAtUtc" > {1}
              AND p."RemainingCredits" > 0
        ) AS active_period ON TRUE
        LEFT JOIN LATERAL (
            SELECT sum(t."RemainingCredits") AS credits, min(t."ExpiresAtUtc") AS next_expiry,
                   sum(CASE WHEN t."ExpiresAtUtc" <= {1} + interval '{{AdminCreditReportRules.ExpiringWindowDays}} days'
                            THEN t."RemainingCredits" ELSE 0 END) AS expiring
            FROM billing_topup_credit_sources AS t
            WHERE t."CustomerAccountId" = credit_account."Id"
              AND t."Status" = '{{SubscriptionCreditLifecycleService.ActiveStatus}}' AND t."ExpiresAtUtc" > {1}
              AND t."RemainingCredits" > 0
        ) AS active_topup ON TRUE
        WHERE credit_account."TenantId" = {0}
        """;

    /// <summary>
    /// One row per tenant member: the account the analytics cube reports the user under (highest plan, TahlilApp on a
    /// tie, see <see cref="AdminUserAnalytics.ResolvePlanWithSource"/>), its remaining credit and the login facts.
    /// Placeholders: <c>{0}</c> tenant id, <c>{1}</c> as-of instant.
    /// </summary>
    private const string LastQuestionSql = """
        SELECT c."ActorId" AS "UserId", max(m."CreatedAt") AS "LastQuestionAtUtc"
        FROM "Conversations" AS c
        INNER JOIN "Messages" AS m ON m."ConversationId" = c."Id"
        WHERE c."TenantId" = {0} AND m."Role" = 'User' AND m."CreatedAt" <= {1}
        GROUP BY c."ActorId"
        """;

    private const string NoLastQuestionSql =
        """SELECT NULL::uuid AS "UserId", NULL::timestamp with time zone AS "LastQuestionAtUtc" WHERE FALSE""";

    private static string CreditReportRowsSql(bool includeLastQuestion) => $$"""
        WITH plan_rows AS ({{EffectivePlanSql}}),
        chosen_plan AS (
            SELECT DISTINCT ON (pr."UserId") pr."UserId", pr."CustomerAccountId", pr."PlanCode", pr."Source", pr."EffectiveFromUtc"
            FROM plan_rows AS pr
            ORDER BY pr."UserId",
                     CASE WHEN pr."PlanCode" IS NULL THEN 6 WHEN pr."PlanCode" = 'Max' THEN 0 WHEN pr."PlanCode" = 'Pro' THEN 1
                          WHEN pr."PlanCode" = 'Plus' THEN 2 WHEN pr."PlanCode" = 'Free' THEN 4 ELSE 3 END,
                     pr."PlanCode", (pr."Source" = '{{AdminPlanSources.TahlilApp}}') DESC, pr."CustomerAccountId"
        ),
        account_credits AS ({{AccountCreditsSql}}),
        last_question AS (
            {{(includeLastQuestion ? LastQuestionSql : NoLastQuestionSql)}}
        ),
        report AS (
            SELECT member."UserId" AS "UserId",
                   chosen."CustomerAccountId" AS "CustomerAccountId",
                   u."Email" AS "Email",
                   u."NormalizedEmail" AS "NormalizedEmail",
                   profile."DisplayName" AS "DisplayName",
                   profile."FirstName" AS "FirstName",
                   profile."LastName" AS "LastName",
                   u."IsEnabled" AS "IsEnabled",
                   u."LockoutEnd" AS "LockoutEnd",
                   COALESCE(chosen."PlanCode", '{{AdminUserAnalytics.NoPlan}}') AS "PlanCode",
                   chosen."Source" AS "PlanSource",
                   COALESCE(plan."QuotaMode" = '{{UnlimitedQuotaMode}}', FALSE) AS "IsUnlimited",
                   COALESCE(credits."HasWallet", FALSE) AS "HasWallet",
                   COALESCE(credits."RemainingCredits", 0) AS "RemainingCredits",
                   COALESCE(credits."PlanCredits", 0) AS "PlanCredits",
                   COALESCE(credits."TopUpCredits", 0) AS "TopUpCredits",
                   credits."NextExpiryUtc" AS "NextExpiryUtc",
                   COALESCE(credits."ExpiringWithin7Days", 0) AS "ExpiringWithin7Days",
                   metadata."LastSuccessfulLoginAtUtc" AS "LastSuccessfulLoginAtUtc",
                   metadata."LastLoginProviderCode" AS "LastLoginProviderCode",
                   last_question."LastQuestionAtUtc" AS "LastQuestionAtUtc",
                   chosen."EffectiveFromUtc" AS "PlanEffectiveFromUtc",
                   identity."LastEntitlementSyncAtUtc" AS "LastExternalSyncAtUtc",
                   CASE WHEN COALESCE(plan."QuotaMode" = '{{UnlimitedQuotaMode}}', FALSE) THEN '{{AdminCreditReportRules.BucketUnlimited}}'
                        WHEN COALESCE(credits."RemainingCredits", 0) <= 0 THEN '{{AdminCreditReportRules.BucketZero}}'
                        WHEN credits."RemainingCredits" <= {{LowUpperBoundSql}} THEN '{{AdminCreditReportRules.BucketLow}}'
                        WHEN credits."RemainingCredits" <= {{MediumUpperBoundSql}} THEN '{{AdminCreditReportRules.BucketMedium}}'
                        ELSE '{{AdminCreditReportRules.BucketHigh}}' END AS "CreditBucket",
                   CASE WHEN metadata."LastSuccessfulLoginAtUtc" IS NULL THEN '{{AdminUserAnalytics.NeverLoggedIn}}'
                        WHEN {1} - metadata."LastSuccessfulLoginAtUtc" <= interval '7 days' THEN '{{AdminUserAnalytics.ActiveLast7Days}}'
                        WHEN {1} - metadata."LastSuccessfulLoginAtUtc" <= interval '30 days' THEN '{{AdminUserAnalytics.ActiveLast30Days}}'
                        WHEN {1} - metadata."LastSuccessfulLoginAtUtc" <= interval '90 days' THEN '{{AdminUserAnalytics.ActiveLast90Days}}'
                        ELSE '{{AdminUserAnalytics.Dormant}}' END AS "LastLoginBucket"
            FROM auth_user_tenants AS member
            INNER JOIN auth_users AS u ON u."Id" = member."UserId"
            LEFT JOIN auth_user_profiles AS profile ON profile."UserId" = u."Id"
            LEFT JOIN auth_user_operational_metadata AS metadata ON metadata."UserId" = u."Id"
            LEFT JOIN chosen_plan AS chosen ON chosen."UserId" = member."UserId"
            LEFT JOIN account_credits AS credits ON credits."CustomerAccountId" = chosen."CustomerAccountId"
            LEFT JOIN billing_subscription_plans AS plan ON plan."Code" = chosen."PlanCode"
            LEFT JOIN auth_external_identities AS identity
                ON chosen."Source" = '{{AdminPlanSources.TahlilApp}}' AND identity."LocalUserId" = member."UserId"
               AND identity."Provider" = '{{ExternalUserId.Provider}}'
            LEFT JOIN last_question ON last_question."UserId" = member."UserId"
            WHERE member."TenantId" = {0}
        )
        """;

    public async Task<AdminCreditReport> GetCreditReportAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var asOfUtc = timeProvider.GetUtcNow().ToUniversalTime();
        var sql = FormattableStringFactory.Create(CreditReportRowsSql(includeLastQuestion: false) + """
            SELECT r."PlanCode", r."PlanSource", r."IsUnlimited", r."RemainingCredits", r."ExpiringWithin7Days",
                   r."LastSuccessfulLoginAtUtc"
            FROM report AS r
            """, tenantId, asOfUtc);

        var (rows, plans) = await WithCreditReportTimeoutAsync(async () => (
            await billing.Database.SqlQuery<CreditFactSqlRow>(sql).ToArrayAsync(cancellationToken),
            await billing.SubscriptionPlans.AsNoTracking()
                .Select(plan => new { plan.Code, plan.Name, plan.QuotaMode })
                .ToArrayAsync(cancellationToken)), cancellationToken);

        var facts = rows.Select(row => new AdminCreditFact(
            row.PlanCode, row.PlanSource, row.IsUnlimited, row.RemainingCredits, row.ExpiringWithin7Days,
            row.LastSuccessfulLoginAtUtc));
        return AdminCreditReportRules.Build(
            facts,
            plans.ToDictionary(plan => plan.Code, plan => plan.Name, StringComparer.Ordinal),
            plans.Where(plan => plan.QuotaMode == UnlimitedQuotaMode).Select(plan => plan.Code).ToArray(),
            asOfUtc);
    }

    public async Task<AdminCreditUsersPage> GetCreditUsersAsync(
        Guid tenantId,
        AdminCreditUsersQuery query,
        CancellationToken cancellationToken)
    {
        ValidatePageSize(query.PageSize);
        var filters = NormalizeCreditFilters(query);
        var filterHash = HashFilters(filters);
        var cursor = ReadCursor(query.Cursor, CreditUsersCursorKind, tenantId, Guid.Empty, query.PageSize, filters.Sort, filterHash);
        var asOfUtc = cursor?.AsOfUtc ?? timeProvider.GetUtcNow().ToUniversalTime();

        var rows = await QueryCreditUsersAsync(
            tenantId, asOfUtc, filters, cursor?.SortKey, cursor?.LastItemId, query.PageSize + 1, cancellationToken);
        var hasMore = rows.Length > query.PageSize;
        var pageRows = rows.Take(query.PageSize).ToArray();

        string? nextCursor = null;
        if (hasMore)
        {
            var last = pageRows[^1];
            nextCursor = WriteCursor(new CursorPayload(
                1, CreditUsersCursorKind, tenantId, Guid.Empty, query.PageSize, filters.Sort, filterHash,
                asOfUtc, null, last.UserId, null, null, SortKey: last.SortKey));
        }

        return new AdminCreditUsersPage(
            pageRows.Select(row => MapCreditUser(row, asOfUtc)).ToArray(),
            nextCursor,
            hasMore,
            rows.Length == 0 ? 0 : (int)rows[0].TotalMatches,
            asOfUtc);
    }

    public async Task<AdminCreditUsersExport> ExportCreditUsersAsync(
        Guid tenantId,
        AdminCreditUsersQuery query,
        int maximumRows,
        CancellationToken cancellationToken)
    {
        if (maximumRows < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumRows));
        }

        var filters = NormalizeCreditFilters(query);
        var asOfUtc = timeProvider.GetUtcNow().ToUniversalTime();
        var rows = await QueryCreditUsersAsync(tenantId, asOfUtc, filters, null, null, maximumRows, cancellationToken);
        var total = rows.Length == 0 ? 0 : (int)rows[0].TotalMatches;
        return new AdminCreditUsersExport(
            rows.Select(row => MapCreditUser(row, asOfUtc)).ToArray(),
            total,
            total > rows.Length,
            asOfUtc);
    }

    private async Task<CreditUserSqlRow[]> QueryCreditUsersAsync(
        Guid tenantId,
        DateTimeOffset asOfUtc,
        CreditUserFilters filters,
        double? cursorSortKey,
        Guid? cursorUserId,
        int limit,
        CancellationToken cancellationToken)
    {
        var descending = filters.Sort.EndsWith("-desc", StringComparison.Ordinal);
        var sortKey = filters.Sort switch
        {
            AdminCreditReportRules.SortCreditAscending or AdminCreditReportRules.SortCreditDescending =>
                """CASE WHEN r."IsUnlimited" THEN 1e15 ELSE r."RemainingCredits"::double precision END""",
            AdminCreditReportRules.SortLastLoginAscending or AdminCreditReportRules.SortLastLoginDescending =>
                """COALESCE(extract(epoch FROM r."LastSuccessfulLoginAtUtc")::double precision, -1e15)""",
            AdminCreditReportRules.SortLastQuestionAscending or AdminCreditReportRules.SortLastQuestionDescending =>
                """COALESCE(extract(epoch FROM r."LastQuestionAtUtc")::double precision, -1e15)""",
            _ => """COALESCE(extract(epoch FROM r."PlanEffectiveFromUtc")::double precision, -1e15)"""
        };
        var direction = descending ? "DESC" : "ASC";
        var after = descending ? "<" : ">";
        var hasCursor = cursorSortKey is not null && cursorUserId is not null;
        var search = filters.Search ?? string.Empty;
        var searchPattern = "%" + search.ToUpperInvariant()
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal) + "%";

        // {0} tenant, {1} as-of, {2}/{3} plan, {4}/{5} source, {6}/{7} credit bucket, {8}/{9} last-login bucket,
        // {10} has search, {11} search pattern, {12} raw search, {13} has cursor, {14} cursor key, {15} cursor user,
        // {16} limit.
        var sql = FormattableStringFactory.Create(CreditReportRowsSql(includeLastQuestion: true) + $$"""
            , filtered AS (
                SELECT r.*, {{sortKey}} AS "SortKey", count(*) OVER () AS "TotalMatches"
                FROM report AS r
                WHERE (NOT {2} OR r."PlanCode" = {3})
                  AND (NOT {4} OR r."PlanSource" = {5})
                  AND (NOT {6} OR r."CreditBucket" = {7})
                  AND (NOT {8} OR r."LastLoginBucket" = {9})
                  AND (NOT {10}
                       OR r."NormalizedEmail" LIKE {11}
                       OR upper(COALESCE(r."DisplayName", '')) LIKE {11}
                       OR upper(COALESCE(r."FirstName", '') || ' ' || COALESCE(r."LastName", '')) LIKE {11}
                       OR upper(COALESCE(r."LastName", '') || ' ' || COALESCE(r."FirstName", '')) LIKE {11}
                       OR r."UserId"::text = lower({12}))
            )
            SELECT f."UserId", f."CustomerAccountId", f."Email", f."DisplayName", f."FirstName", f."LastName",
                   f."IsEnabled", f."LockoutEnd", f."PlanCode", f."PlanSource", f."IsUnlimited", f."HasWallet",
                   f."RemainingCredits", f."PlanCredits", f."TopUpCredits", f."NextExpiryUtc",
                   f."LastSuccessfulLoginAtUtc", f."LastLoginProviderCode", f."LastQuestionAtUtc",
                   f."PlanEffectiveFromUtc", f."LastExternalSyncAtUtc", f."SortKey", f."TotalMatches"
            FROM filtered AS f
            WHERE NOT {13} OR (f."SortKey", f."UserId") {{after}} ({14}, {15})
            ORDER BY f."SortKey" {{direction}}, f."UserId" {{direction}}
            LIMIT {16}
            """,
            tenantId, asOfUtc,
            filters.Plan is not null, filters.Plan ?? string.Empty,
            filters.Source is not null, filters.Source ?? string.Empty,
            filters.CreditBucket is not null, filters.CreditBucket ?? string.Empty,
            filters.LastLogin is not null, filters.LastLogin ?? string.Empty,
            search.Length > 0, searchPattern, search,
            hasCursor, cursorSortKey ?? 0d, cursorUserId ?? Guid.Empty,
            limit);

        return await WithCreditReportTimeoutAsync(
            () => billing.Database.SqlQuery<CreditUserSqlRow>(sql).ToArrayAsync(cancellationToken),
            cancellationToken);
    }

    private static AdminCreditUserItem MapCreditUser(CreditUserSqlRow row, DateTimeOffset asOfUtc) => new(
        row.UserId,
        row.CustomerAccountId,
        row.Email,
        ResolveDisplayName(row.DisplayName, row.FirstName, row.LastName),
        GetStatus(row.IsEnabled, row.LockoutEnd, asOfUtc),
        row.PlanCode,
        row.PlanSource,
        row.IsUnlimited,
        row.HasWallet,
        row.IsUnlimited || !row.HasWallet ? null : row.RemainingCredits,
        row.PlanCredits,
        row.TopUpCredits,
        row.NextExpiryUtc,
        row.LastSuccessfulLoginAtUtc,
        row.LastLoginProviderCode,
        row.LastQuestionAtUtc,
        row.PlanEffectiveFromUtc,
        row.LastExternalSyncAtUtc);

    private static CreditUserFilters NormalizeCreditFilters(AdminCreditUsersQuery query)
    {
        var sort = string.IsNullOrWhiteSpace(query.Sort) ? AdminCreditReportRules.SortCreditAscending : query.Sort.Trim();
        if (!AdminCreditReportRules.Sorts.Contains(sort))
        {
            throw Invalid("Sort must be one of: " + string.Join(", ", AdminCreditReportRules.Sorts) + ".");
        }

        var plan = Optional(query.Plan);
        if (plan is { Length: > 64 })
        {
            throw Invalid("Plan code is invalid.");
        }

        var source = Optional(query.Source)?.ToLowerInvariant();
        if (source is not null && source is not (AdminPlanSources.TahlilApp or AdminPlanSources.Manual))
        {
            throw Invalid("Source must be tahlilapp or manual.");
        }

        var bucket = Optional(query.CreditBucket)?.ToLowerInvariant();
        if (bucket is not null && !AdminCreditReportRules.Buckets.Contains(bucket))
        {
            throw Invalid("Credit bucket must be one of: " + string.Join(", ", AdminCreditReportRules.Buckets) + ".");
        }

        var lastLogin = Optional(query.LastLogin);
        if (lastLogin is not null && !AdminCreditReportRules.LastLoginBuckets.Contains(lastLogin))
        {
            throw Invalid("Last login must be one of: " + string.Join(", ", AdminCreditReportRules.LastLoginBuckets) + ".");
        }

        var search = Optional(query.Search);
        if (search is { Length: > 200 })
        {
            throw Invalid("Search must be 200 characters or fewer.");
        }

        return new CreditUserFilters(plan, source, bucket, lastLogin, search, sort);

        static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>Runs one report read in a transaction with a bounded PostgreSQL statement timeout.</summary>
    private async Task<T> WithCreditReportTimeoutAsync<T>(Func<Task<T>> query, CancellationToken cancellationToken)
    {
        if (!IsPostgres(billing))
        {
            return await query();
        }

        await using var transaction = await billing.Database.BeginTransactionAsync(cancellationToken);
        await billing.Database.ExecuteSqlRawAsync(
            $"SET LOCAL statement_timeout = '{CreditReportStatementTimeout}'", cancellationToken);
        var result = await query();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    /// <summary>Remaining credit of the given accounts by the shared rule (directory and customer view).</summary>
    private Task<Dictionary<Guid, AccountCreditSqlRow>> QueryAccountCreditsAsync(
        Guid tenantId, DateTimeOffset asOfUtc, Guid[] accountIds, CancellationToken cancellationToken) =>
        billing.Database.SqlQuery<AccountCreditSqlRow>(FormattableStringFactory.Create(
                $$"""SELECT credit.* FROM ({{AccountCreditsSql}}) AS credit WHERE credit."CustomerAccountId" = ANY({2})""",
                tenantId, asOfUtc, accountIds))
            .ToDictionaryAsync(row => row.CustomerAccountId, cancellationToken);

    private sealed record CreditUserFilters(
        string? Plan, string? Source, string? CreditBucket, string? LastLogin, string? Search, string Sort);

    private sealed class CreditFactSqlRow
    {
        public string PlanCode { get; set; } = string.Empty;
        public string? PlanSource { get; set; }
        public bool IsUnlimited { get; set; }
        public decimal RemainingCredits { get; set; }
        public decimal ExpiringWithin7Days { get; set; }
        public DateTimeOffset? LastSuccessfulLoginAtUtc { get; set; }
    }

    private sealed class CreditUserSqlRow
    {
        public Guid UserId { get; set; }
        public Guid? CustomerAccountId { get; set; }
        public string? Email { get; set; }
        public string? DisplayName { get; set; }
        public string? FirstName { get; set; }
        public string? LastName { get; set; }
        public bool IsEnabled { get; set; }
        public DateTimeOffset? LockoutEnd { get; set; }
        public string PlanCode { get; set; } = string.Empty;
        public string? PlanSource { get; set; }
        public bool IsUnlimited { get; set; }
        public bool HasWallet { get; set; }
        public decimal RemainingCredits { get; set; }
        public decimal PlanCredits { get; set; }
        public decimal TopUpCredits { get; set; }
        public DateTimeOffset? NextExpiryUtc { get; set; }
        public DateTimeOffset? LastSuccessfulLoginAtUtc { get; set; }
        public string? LastLoginProviderCode { get; set; }
        public DateTimeOffset? LastQuestionAtUtc { get; set; }
        public DateTimeOffset? PlanEffectiveFromUtc { get; set; }
        public DateTimeOffset? LastExternalSyncAtUtc { get; set; }
        public double SortKey { get; set; }
        public long TotalMatches { get; set; }
    }

    private sealed class AccountCreditSqlRow
    {
        public Guid CustomerAccountId { get; set; }
        public bool HasWallet { get; set; }
        public decimal RemainingCredits { get; set; }
        public decimal ReservedCredits { get; set; }
        public decimal? ApprovedCreditLine { get; set; }
        public decimal PlanCredits { get; set; }
        public decimal TopUpCredits { get; set; }
        public DateTimeOffset? NextPlanExpiryUtc { get; set; }
        public DateTimeOffset? NextExpiryUtc { get; set; }
        public decimal ExpiringWithin7Days { get; set; }
    }
}
