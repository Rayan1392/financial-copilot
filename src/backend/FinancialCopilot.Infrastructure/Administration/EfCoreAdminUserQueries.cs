using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Billing.Usage;
using FinancialCopilot.Domain.Identity.TahlilApp;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using FinancialCopilot.Infrastructure.Billing.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Administration;

/// <summary>Bounded, tenant-scoped read models for the additive Feature 146 admin surfaces.</summary>
public sealed partial class EfCoreAdminUserQueries : IAdminUserQueries
{
    private const int MaximumPageSize = 100;
    private const string DefaultSort = "registeredAtUtc-desc,userId-asc";
    private const string QuestionCountAscending = "questionCount-asc,userId-asc";
    private const string QuestionCountDescending = "questionCount-desc,userId-asc";
    private const string ActiveStatus = "Active";
    private readonly AuthDbContext auth;
    private readonly BillingDbContext billing;
    private readonly TimeProvider timeProvider;
    private readonly IDataProtector cursorProtector;
    private readonly ILogger<EfCoreAdminUserQueries> logger;

    public EfCoreAdminUserQueries(
        AuthDbContext auth,
        BillingDbContext billing,
        TimeProvider timeProvider,
        IDataProtectionProvider dataProtectionProvider,
        ILogger<EfCoreAdminUserQueries> logger)
    {
        this.auth = auth;
        this.billing = billing;
        this.timeProvider = timeProvider;
        this.cursorProtector = dataProtectionProvider.CreateProtector("Feature146.AdminUserQueries.Cursor.v1");
        this.logger = logger;
    }

    public async Task<AdminUserDirectoryPage> GetDirectoryAsync(
        Guid tenantId,
        AdminUserDirectoryQuery query,
        bool canReadSubscription,
        bool canReadCredits,
        bool canResolveBillingAccount,
        CancellationToken cancellationToken)
    {
        var filters = NormalizeAndValidate(query);
        var usage = NormalizeUsage(query, filters.Sort, canReadSubscription);
        var filterHash = usage is null ? HashFilters(filters) : HashFilters(new { filters, usage });
        var cursor = ReadCursor(query.Cursor, "directory", tenantId, Guid.Empty, filters.PageSize, filters.Sort, filterHash);
        var asOfUtc = cursor?.AsOfUtc ?? timeProvider.GetUtcNow().ToUniversalTime();
        var fromUtc = usage?.FromUtc ?? asOfUtc.AddDays(-30);
        var toUtc = usage?.ToUtc ?? DateTimeOffset.MaxValue;

        await using var transaction = IsPostgres(auth)
            ? await auth.Database.BeginTransactionAsync(cancellationToken)
            : null;
        if (transaction is not null)
        {
            await auth.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", cancellationToken);
        }

        var pageQuery = from membership in auth.UserTenants.AsNoTracking()
                        join user in auth.Users.AsNoTracking() on membership.UserId equals user.Id
                        join metadataRow in auth.UserOperationalMetadata.AsNoTracking() on user.Id equals metadataRow.UserId into metadataRows
                        from metadata in metadataRows.DefaultIfEmpty()
                        join profileRow in auth.UserProfiles.AsNoTracking() on user.Id equals profileRow.UserId into profileRows
                        from profile in profileRows.DefaultIfEmpty()
                        where membership.TenantId == tenantId
                        select new { User = user, Metadata = metadata, Profile = profile };

        if (filters.Status == "enabled")
        {
            pageQuery = pageQuery.Where(row => row.User.IsEnabled && (row.User.LockoutEnd == null || row.User.LockoutEnd <= asOfUtc));
        }
        else if (filters.Status == "disabled")
        {
            pageQuery = pageQuery.Where(row => !row.User.IsEnabled);
        }
        else if (filters.Status == "locked")
        {
            pageQuery = pageQuery.Where(row => row.User.IsEnabled && row.User.LockoutEnd > asOfUtc);
        }

        if (filters.AcquisitionSource is not null)
        {
            pageQuery = filters.AcquisitionSource == UserOperationalMetadataCodes.Unknown
                ? pageQuery.Where(row => row.Metadata == null || row.Metadata.AcquisitionSourceCode == UserOperationalMetadataCodes.Unknown)
                : pageQuery.Where(row => row.Metadata != null && row.Metadata.AcquisitionSourceCode == filters.AcquisitionSource);
        }

        if (filters.LinkedProvider is not null)
        {
            pageQuery = filters.LinkedProvider switch
            {
                "tahlilapp" => pageQuery.Where(row => auth.TahlilAppExternalIdentities.Any(link =>
                    link.TenantId == tenantId && link.LocalUserId == row.User.Id && link.Provider == ExternalUserId.Provider && link.Status != "Revoked")),
                "telegram" => pageQuery.Where(row => auth.TelegramAccountLinks.Any(link =>
                    link.TenantId == tenantId && link.ActorId == row.User.Id && link.RevokedAtUtc == null && link.Platform == "Telegram")),
                // Feature 202: Bale links share the table, told apart by Platform.
                "bale" => pageQuery.Where(row => auth.TelegramAccountLinks.Any(link =>
                    link.TenantId == tenantId && link.ActorId == row.User.Id && link.RevokedAtUtc == null && link.Platform == "Bale")),
                _ => pageQuery
            };
        }

        if (filters.Search is not null)
        {
            if (Guid.TryParse(filters.Search, out var userId))
            {
                pageQuery = pageQuery.Where(row => row.User.Id == userId);
            }
            else
            {
                var normalizedSearch = filters.Search.ToUpperInvariant();
                pageQuery = pageQuery.Where(row =>
                    (row.User.NormalizedEmail != null && row.User.NormalizedEmail.Contains(normalizedSearch)) ||
                    (row.Profile != null && (
                        (row.Profile.DisplayName != null && row.Profile.DisplayName.ToUpper().Contains(normalizedSearch)) ||
                        (row.Profile.FirstName != null && row.Profile.FirstName.ToUpper().Contains(normalizedSearch)) ||
                        (row.Profile.LastName != null && row.Profile.LastName.ToUpper().Contains(normalizedSearch)) ||
                        ((row.Profile.FirstName ?? "") + " " + (row.Profile.LastName ?? "")).ToUpper().Contains(normalizedSearch) ||
                        ((row.Profile.LastName ?? "") + " " + (row.Profile.FirstName ?? "")).ToUpper().Contains(normalizedSearch))));
            }
        }

        if (filters.ExternalUserId is not null)
        {
            pageQuery = pageQuery.Where(row => auth.TahlilAppExternalIdentities.Any(link =>
                link.TenantId == tenantId &&
                link.LocalUserId == row.User.Id &&
                link.Provider == ExternalUserId.Provider &&
                link.ExternalUserId.StartsWith(filters.ExternalUserId)));
        }

        if (filters.RegisteredFromUtc is { } registeredFrom)
        {
            pageQuery = pageQuery.Where(row => row.Metadata != null && row.Metadata.RegisteredAtUtc >= registeredFrom);
        }
        if (filters.RegisteredToUtc is { } registeredTo)
        {
            pageQuery = pageQuery.Where(row => row.Metadata != null && row.Metadata.RegisteredAtUtc <= registeredTo);
        }
        if (filters.LastLoginFromUtc is { } loginFrom)
        {
            pageQuery = pageQuery.Where(row => row.Metadata != null && row.Metadata.LastSuccessfulLoginAtUtc >= loginFrom);
        }
        if (filters.LastLoginToUtc is { } loginTo)
        {
            pageQuery = pageQuery.Where(row => row.Metadata != null && row.Metadata.LastSuccessfulLoginAtUtc <= loginTo);
        }

        if (cursor is not null && filters.Sort == DefaultSort)
        {
            if (cursor.RegisteredAtUtc is null)
            {
                pageQuery = pageQuery.Where(row => row.Metadata == null || row.Metadata.RegisteredAtUtc == null
                    ? row.User.Id.CompareTo(cursor.LastUserId) > 0
                    : false);
            }
            else
            {
                var lastRegisteredAtUtc = cursor.RegisteredAtUtc.Value;
                pageQuery = pageQuery.Where(row => row.Metadata == null || row.Metadata.RegisteredAtUtc == null ||
                    row.Metadata.RegisteredAtUtc < lastRegisteredAtUtc ||
                    (row.Metadata.RegisteredAtUtc == lastRegisteredAtUtc && row.User.Id.CompareTo(cursor.LastUserId) > 0));
            }
        }

        var directoryRows = pageQuery.Select(row => new
        {
            UserId = row.User.Id,
            row.User.Email,
            DisplayName = row.Profile == null ? null : row.Profile.DisplayName,
            FirstName = row.Profile == null ? null : row.Profile.FirstName,
            LastName = row.Profile == null ? null : row.Profile.LastName,
            row.User.IsEnabled,
            row.User.LockoutEnd,
            RegisteredAtUtc = row.Metadata == null ? null : row.Metadata.RegisteredAtUtc,
            AcquisitionSource = row.Metadata == null ? UserOperationalMetadataCodes.Unknown : row.Metadata.AcquisitionSourceCode,
            LastLoginAtUtc = row.Metadata == null ? null : row.Metadata.LastSuccessfulLoginAtUtc,
            LastLoginProvider = row.Metadata == null ? null : row.Metadata.LastLoginProviderCode
        });

        var orderedRows = directoryRows.OrderBy(row => row.RegisteredAtUtc == null)
            .ThenByDescending(row => row.RegisteredAtUtc).ThenBy(row => row.UserId);
        DirectoryRow[] rows;
        if (usage is null)
        {
            rows = await orderedRows.Take(filters.PageSize + 1).Select(row => new DirectoryRow(
                row.UserId, row.Email, row.DisplayName, row.FirstName, row.LastName, row.IsEnabled,
                row.LockoutEnd, row.RegisteredAtUtc, row.AcquisitionSource, row.LastLoginAtUtc,
                row.LastLoginProvider, null, null)).ToArrayAsync(cancellationToken);
        }
        else
        {
            var usageRows = QueryDirectoryUsage(tenantId, fromUtc, toUtc, asOfUtc, canReadSubscription);
            var matches = from row in directoryRows
                          join metrics in usageRows on row.UserId equals metrics.UserId
                          select new { Identity = row, Metrics = metrics };
            if (usage.Minimum is long minimum)
                matches = matches.Where(row => row.Metrics.QuestionCount >= minimum);
            if (usage.Maximum is long maximum)
                matches = matches.Where(row => row.Metrics.QuestionCount <= maximum);
            if (usage.PlanCode is string planCode)
                matches = matches.Where(row => row.Metrics.CurrentPlanCode == planCode);

            if (cursor?.QuestionCount is long previousCount && filters.Sort != DefaultSort)
            {
                var lastUserId = cursor.LastUserId;
                var ascending = filters.Sort == QuestionCountAscending;
                matches = matches.Where(row =>
                    (ascending ? row.Metrics.QuestionCount > previousCount : row.Metrics.QuestionCount < previousCount) ||
                    (row.Metrics.QuestionCount == previousCount && row.Identity.UserId.CompareTo(lastUserId) > 0));
            }

            var sorted = filters.Sort switch
            {
                QuestionCountAscending => matches.OrderBy(row => row.Metrics.QuestionCount).ThenBy(row => row.Identity.UserId),
                QuestionCountDescending => matches.OrderByDescending(row => row.Metrics.QuestionCount).ThenBy(row => row.Identity.UserId),
                _ => matches.OrderBy(row => row.Identity.RegisteredAtUtc == null)
                    .ThenByDescending(row => row.Identity.RegisteredAtUtc).ThenBy(row => row.Identity.UserId)
            };
            rows = await sorted.Take(filters.PageSize + 1).Select(row => new DirectoryRow(
                row.Identity.UserId, row.Identity.Email, row.Identity.DisplayName, row.Identity.FirstName,
                row.Identity.LastName, row.Identity.IsEnabled, row.Identity.LockoutEnd, row.Identity.RegisteredAtUtc,
                row.Identity.AcquisitionSource, row.Identity.LastLoginAtUtc, row.Identity.LastLoginProvider,
                row.Metrics.QuestionCount, row.Metrics.CurrentPlanCode)).ToArrayAsync(cancellationToken);
        }

        var hasMore = rows.Length > filters.PageSize;
        var pageRows = rows.Take(filters.PageSize).ToArray();
        var lastQuestions = usage is not null && pageRows.Length > 0
            ? await QueryLastRecordedQuestionsAsync(tenantId, asOfUtc, pageRows.Select(row => row.UserId).ToArray(), cancellationToken)
            : new Dictionary<Guid, DateTimeOffset?>();

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        var items = pageRows.Select(row => new AdminUserDirectoryItem(
            row.UserId,
            row.Email,
            ResolveDisplayName(row.DisplayName, row.FirstName, row.LastName),
            row.IsEnabled,
            IsLocked(row.LockoutEnd, asOfUtc),
            GetStatus(row.IsEnabled, row.LockoutEnd, asOfUtc),
            row.AcquisitionSourceCode,
            row.RegisteredAtUtc,
            row.LastSuccessfulLoginAtUtc,
            row.LastLoginProviderCode,
            Array.Empty<string>(),
            NotAuthorized<AdminUserSubscriptionSummary>(),
            NotAuthorized<AdminUserCreditSummary>(),
            RecordedUsage: row.QuestionCount is long count
                ? new AdminUserRecordedUsage(count, lastQuestions.GetValueOrDefault(row.UserId), row.CurrentPlanCode, null)
                : null)).ToArray();

        if (items.Length > 0)
        {
            await AddProviderCodesAsync(tenantId, items, cancellationToken);
        }

        if (canResolveBillingAccount)
        {
            await AddDirectoryBillingSummariesAsync(tenantId, asOfUtc, items, canReadSubscription, canReadCredits, cancellationToken);
        }
        if (usage is not null && canReadCredits)
        {
            await AddChargedCreditsAsync(tenantId, fromUtc, toUtc, asOfUtc, items, cancellationToken);
        }

        string? nextCursor = null;
        if (hasMore && pageRows.Length > 0)
        {
            var last = pageRows[^1];
            nextCursor = WriteCursor(new CursorPayload(
                1, "directory", tenantId, Guid.Empty, filters.PageSize, filters.Sort, filterHash,
                asOfUtc, last.RegisteredAtUtc, last.UserId, null, null, QuestionCount: last.QuestionCount));
        }

        return new AdminUserDirectoryPage(items, nextCursor, hasMore, asOfUtc);
    }

    private IQueryable<DirectoryUsageSqlRow> QueryDirectoryUsage(
        Guid tenantId, DateTimeOffset fromUtc, DateTimeOffset toUtc, DateTimeOffset asOfUtc, bool canReadSubscription)
    {
        // The plan comes from the one effective-plan rule shared with the analytics card and the plan user list.
        // {0} tenant, {1} as-of instant (used by the shared rule), {2} from, {3} to, {4} may read subscriptions.
        var sql = FormattableStringFactory.Create($$"""
            SELECT member."UserId",
                   COALESCE(usage."QuestionCount", 0::bigint) AS "QuestionCount",
                   effective_plan."PlanCode" AS "CurrentPlanCode"
            FROM auth_user_tenants AS member
            LEFT JOIN (
                SELECT c."ActorId", count(*) AS "QuestionCount"
                FROM "Messages" AS m
                INNER JOIN "Conversations" AS c ON m."ConversationId" = c."Id"
                WHERE c."TenantId" = {0}
                  AND m."Role" = 'User'
                  AND m."CreatedAt" >= {2} AND m."CreatedAt" < {3} AND m."CreatedAt" <= {1}
                GROUP BY c."ActorId"
            ) AS usage ON usage."ActorId" = member."UserId"
            LEFT JOIN ({{EffectivePlanSql}}) AS effective_plan
                ON {4} AND effective_plan."UserId" = member."UserId"
            WHERE member."TenantId" = {0}
            """, tenantId, asOfUtc, fromUtc, toUtc, canReadSubscription);
        return auth.Database.SqlQuery<DirectoryUsageSqlRow>(sql);
    }

    /// <summary>
    /// The one rule for an account's current plan (BUG-111), used by the user directory, the analytics card and the
    /// plan user list. A TahlilApp-managed account takes its plan from its active, unrevoked TahlilApp windows (Max
    /// first, then the latest expiry, then Pro over Plus, as <see cref="TahlilAppSubscriptionPolicy"/>), else Free.
    /// Any other account takes its stored plan inside its effective window: not yet effective is no plan, lapsed is
    /// Free. Placeholders: <c>{0}</c> tenant id, <c>{1}</c> as-of instant. Columns: CustomerAccountId, UserId,
    /// PlanCode, Source, EffectiveFromUtc, EffectiveToUtc.
    /// </summary>
    private const string EffectivePlanSql = $$"""
        SELECT plan_account."Id" AS "CustomerAccountId",
               plan_account."UserId" AS "UserId",
               CASE
                 WHEN plan_account."ExternalSubscriptionManaged" THEN COALESCE(external_window."PlanCode", 'Free')
                 WHEN plan_account."SubscriptionEffectiveFrom" > {1} THEN NULL
                 WHEN plan_account."SubscriptionEffectiveTo" <= {1}
                      AND plan_account."SubscriptionPlanCode" IS NOT NULL THEN 'Free'
                 ELSE plan_account."SubscriptionPlanCode"
               END AS "PlanCode",
               CASE WHEN plan_account."ExternalSubscriptionManaged" THEN '{{AdminPlanSources.TahlilApp}}' ELSE '{{AdminPlanSources.Manual}}' END AS "Source",
               CASE WHEN plan_account."ExternalSubscriptionManaged" THEN external_window."StartsAtUtc"
                    ELSE plan_account."SubscriptionEffectiveFrom" END AS "EffectiveFromUtc",
               CASE WHEN plan_account."ExternalSubscriptionManaged" THEN external_window."ExpiresAtUtc"
                    ELSE plan_account."SubscriptionEffectiveTo" END AS "EffectiveToUtc"
        FROM billing_customer_accounts AS plan_account
        LEFT JOIN LATERAL (
            SELECT s."PlanCode", s."StartsAtUtc", s."ExpiresAtUtc"
            FROM billing_external_plan_subscriptions AS s
            WHERE s."CustomerAccountId" = plan_account."Id"
              AND NOT s."IsRevoked" AND s."StartsAtUtc" < s."ExpiresAtUtc"
              AND s."StartsAtUtc" <= {1} AND s."ExpiresAtUtc" > {1}
            ORDER BY (s."PlanCode" = 'Max') DESC, s."ExpiresAtUtc" DESC,
                     CASE s."PlanCode" WHEN 'Pro' THEN 0 WHEN 'Plus' THEN 1 ELSE 2 END, s."IdentityKey"
            LIMIT 1
        ) AS external_window ON plan_account."ExternalSubscriptionManaged"
        WHERE plan_account."TenantId" = {0} AND plan_account."UserId" IS NOT NULL
        """;

    private Task<Dictionary<Guid, DateTimeOffset?>> QueryLastRecordedQuestionsAsync(
        Guid tenantId, DateTimeOffset asOfUtc, Guid[] userIds, CancellationToken cancellationToken) =>
        auth.Database.SqlQuery<LastRecordedQuestionSqlRow>($"""
            SELECT c."ActorId" AS "UserId", max(m."CreatedAt") AS "LastQuestionAtUtc"
            FROM "Conversations" AS c
            INNER JOIN "Messages" AS m ON m."ConversationId" = c."Id"
            WHERE c."TenantId" = {tenantId} AND c."ActorId" = ANY({userIds})
              AND m."Role" = 'User' AND m."CreatedAt" <= {asOfUtc}
            GROUP BY c."ActorId"
            """).ToDictionaryAsync(row => row.UserId, row => row.LastQuestionAtUtc, cancellationToken);

    private async Task AddChargedCreditsAsync(
        Guid tenantId, DateTimeOffset fromUtc, DateTimeOffset toUtc, DateTimeOffset asOfUtc,
        AdminUserDirectoryItem[] items, CancellationToken cancellationToken)
    {
        var accountIds = items.Where(item => item.CustomerAccountId.HasValue)
            .Select(item => item.CustomerAccountId!.Value).ToArray();
        if (accountIds.Length == 0)
            return;

        var charges = await billing.UsageLedgerEntries.AsNoTracking()
            .Where(row => row.TenantId == tenantId && accountIds.Contains(row.CustomerAccountId) &&
                          row.EntryType == nameof(UsageLedgerEntryType.Charge) &&
                          row.OccurredAt >= fromUtc && row.OccurredAt < toUtc && row.OccurredAt <= asOfUtc)
            .GroupBy(row => row.CustomerAccountId)
            .Select(group => new { Id = group.Key, Credits = group.Sum(row => row.CreditsCharged) })
            .ToDictionaryAsync(row => row.Id, row => row.Credits, cancellationToken);

        for (var i = 0; i < items.Length; i++)
        {
            var item = items[i];
            if (item.CustomerAccountId is Guid accountId && item.RecordedUsage is { } metrics)
                items[i] = item with { RecordedUsage = metrics with { CreditsChargedBeforeRefunds = charges.GetValueOrDefault(accountId) } };
        }
    }

    public async Task<AdminSubscriptionUsersPage> GetSubscriptionUsersAsync(
        Guid tenantId,
        string planCode,
        AdminSubscriptionUsersQuery query,
        CancellationToken cancellationToken)
    {
        ValidatePageSize(query.PageSize);
        var normalizedPlanCode = planCode.Trim();
        if (normalizedPlanCode.Length == 0 || normalizedPlanCode.Length > 64 ||
            !await billing.SubscriptionPlans.AsNoTracking().AnyAsync(
                plan => plan.Code == normalizedPlanCode,
                cancellationToken))
        {
            throw Invalid("Plan code is invalid or unavailable.");
        }

        const string sort = "effectiveFromUtc-desc,customerAccountId-asc";
        var filterHash = HashFilters(new { PlanCode = normalizedPlanCode });
        var cursor = ReadCursor(query.Cursor, "subscription-users", tenantId, Guid.Empty, query.PageSize, sort, filterHash);
        var asOfUtc = cursor?.AsOfUtc ?? timeProvider.GetUtcNow().ToUniversalTime();
        var hasCursor = cursor is not null;
        var cursorEffectiveFromUtc = cursor?.EffectiveFromUtc;
        var cursorHasEffectiveFrom = cursorEffectiveFromUtc is not null;
        var lastCustomerAccountId = cursor?.LastItemId ?? Guid.Empty;

        await using var transaction = IsPostgres(billing)
            ? await billing.Database.BeginTransactionAsync(cancellationToken)
            : null;
        if (transaction is not null)
        {
            await billing.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", cancellationToken);
        }

        // {0} tenant, {1} as-of instant (shared rule), {2} plan, {3} has cursor, {4} cursor has a date,
        // {5} cursor date, {6} last customer account id, {7} page size + 1.
        var sql = FormattableStringFactory.Create($$"""
            SELECT
                a."CustomerAccountId" AS "CustomerAccountId",
                u."Id" AS "UserId",
                u."Email" AS "Email",
                p."DisplayName" AS "DisplayName",
                p."FirstName" AS "FirstName",
                p."LastName" AS "LastName",
                u."IsEnabled" AS "IsEnabled",
                u."LockoutEnd" AS "LockoutEnd",
                a."PlanCode" AS "PlanCode",
                a."EffectiveFromUtc" AS "EffectiveFromUtc",
                a."EffectiveToUtc" AS "EffectiveToUtc",
                a."Source" AS "Source",
                identity."LastEntitlementSyncAtUtc" AS "LastExternalSyncAtUtc"
            FROM ({{EffectivePlanSql}}) AS a
            INNER JOIN auth_user_tenants AS membership
                ON membership."TenantId" = {0} AND membership."UserId" = a."UserId"
            INNER JOIN auth_users AS u ON u."Id" = a."UserId"
            LEFT JOIN auth_user_profiles AS p ON p."UserId" = u."Id"
            LEFT JOIN auth_external_identities AS identity
                ON a."Source" = '{{AdminPlanSources.TahlilApp}}' AND identity."LocalUserId" = a."UserId" AND identity."Provider" = '{{ExternalUserId.Provider}}'
            WHERE a."PlanCode" = {2}
                AND (
                    NOT {3}
                    OR (
                        NOT {4}
                        AND a."EffectiveFromUtc" IS NULL
                        AND a."CustomerAccountId" > {6}
                    )
                    OR (
                        {4}
                        AND (
                            a."EffectiveFromUtc" IS NULL
                            OR a."EffectiveFromUtc" < CAST({5} AS timestamp with time zone)
                            OR (a."EffectiveFromUtc" = CAST({5} AS timestamp with time zone) AND a."CustomerAccountId" > {6})
                        )
                    )
                )
            ORDER BY (a."EffectiveFromUtc" IS NULL), a."EffectiveFromUtc" DESC, a."CustomerAccountId" ASC
            LIMIT {7}
            """,
            tenantId, asOfUtc, normalizedPlanCode, hasCursor, cursorHasEffectiveFrom,
            cursorEffectiveFromUtc, lastCustomerAccountId, query.PageSize + 1);

        var rows = await billing.Database.SqlQuery<SubscriptionUserSqlRow>(sql).ToArrayAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        var hasMore = rows.Length > query.PageSize;
        var pageRows = rows.Take(query.PageSize).ToArray();
        var items = pageRows.Select(row => new AdminSubscriptionUserItem(
            row.UserId,
            row.CustomerAccountId,
            row.Email,
            ResolveDisplayName(row.DisplayName, row.FirstName, row.LastName),
            row.IsEnabled,
            IsLocked(row.LockoutEnd, asOfUtc),
            row.PlanCode,
            row.EffectiveFromUtc,
            row.EffectiveToUtc,
            row.Source,
            row.LastExternalSyncAtUtc)).ToArray();

        string? nextCursor = null;
        if (hasMore && pageRows.Length > 0)
        {
            var last = pageRows[^1];
            nextCursor = WriteCursor(new CursorPayload(
                1, "subscription-users", tenantId, Guid.Empty, query.PageSize, sort, filterHash,
                asOfUtc, null, last.CustomerAccountId, null, null, last.EffectiveFromUtc));
        }

        return new AdminSubscriptionUsersPage(items, nextCursor, hasMore, asOfUtc);
    }

    public async Task<AdminUserAnalyticsCube> GetAnalyticsAsync(
        Guid tenantId,
        bool canReadSubscription,
        CancellationToken cancellationToken)
    {
        var asOfUtc = timeProvider.GetUtcNow().ToUniversalTime();

        // Billing and auth are separate contexts, so each user's plan is joined in memory. Both
        // projections are a few narrow columns per tenant member and run under a statement timeout.
        var planByUser = new Dictionary<Guid, (string Plan, string? Source)>();
        IReadOnlyCollection<AdminUserAnalyticsPlan> planCatalog = [];
        if (canReadSubscription)
        {
            var activePlans = await WithStatementTimeoutAsync(billing, () => billing.Database
                .SqlQuery<EffectivePlanSqlRow>(FormattableStringFactory.Create(
                    $$"""SELECT effective_plan."UserId", effective_plan."PlanCode", effective_plan."Source" FROM ({{EffectivePlanSql}}) AS effective_plan WHERE effective_plan."PlanCode" IS NOT NULL""",
                    tenantId, asOfUtc))
                .ToArrayAsync(cancellationToken), cancellationToken);
            planByUser = activePlans
                .GroupBy(row => row.UserId)
                .ToDictionary(group => group.Key, group => AdminUserAnalytics.ResolvePlanWithSource(
                    group.Select(row => (row.PlanCode, row.Source))));
            planCatalog = await billing.SubscriptionPlans.AsNoTracking()
                .OrderBy(plan => plan.Code)
                .Select(plan => new AdminUserAnalyticsPlan(plan.Code, plan.Name))
                .ToArrayAsync(cancellationToken);
        }

        var members = await WithStatementTimeoutAsync(auth, () => (
                from membership in auth.UserTenants.AsNoTracking()
                join user in auth.Users.AsNoTracking() on membership.UserId equals user.Id
                join metadataRow in auth.UserOperationalMetadata.AsNoTracking() on user.Id equals metadataRow.UserId into metadataRows
                from metadata in metadataRows.DefaultIfEmpty()
                where membership.TenantId == tenantId
                select new
                {
                    user.Id,
                    user.IsEnabled,
                    user.LockoutEnd,
                    RegisteredAtUtc = metadata == null ? null : metadata.RegisteredAtUtc,
                    LastSuccessfulLoginAtUtc = metadata == null ? null : metadata.LastSuccessfulLoginAtUtc,
                    AcquisitionSourceCode = metadata == null
                        ? UserOperationalMetadataCodes.Unknown
                        : metadata.AcquisitionSourceCode
                })
            .ToArrayAsync(cancellationToken), cancellationToken);

        var facts = members.Select(member => new AdminUserAnalyticsFact(
            member.AcquisitionSourceCode,
            member.IsEnabled,
            member.LockoutEnd,
            member.RegisteredAtUtc,
            member.LastSuccessfulLoginAtUtc,
            planByUser.TryGetValue(member.Id, out var plan) ? plan.Plan : null,
            planByUser.TryGetValue(member.Id, out var source) ? source.Source : null));

        return AdminUserAnalytics.Build(facts, planCatalog, canReadSubscription, asOfUtc);
    }

    /// <summary>Runs one read under a 5s PostgreSQL statement timeout so an analytics scan cannot pin a connection.</summary>
    private static async Task<T> WithStatementTimeoutAsync<T>(
        DbContext context,
        Func<Task<T>> query,
        CancellationToken cancellationToken)
    {
        if (!IsPostgres(context))
        {
            return await query();
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await context.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", cancellationToken);
        var result = await query();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public async Task<AdminCustomer360View> GetCustomer360Async(
        Guid tenantId,
        Guid userId,
        AdminCustomer360Permissions permissions,
        CancellationToken cancellationToken)
    {
        var asOfUtc = timeProvider.GetUtcNow().ToUniversalTime();
        var identity = await (from membership in auth.UserTenants.AsNoTracking()
                              join user in auth.Users.AsNoTracking() on membership.UserId equals user.Id
                              join metadataRow in auth.UserOperationalMetadata.AsNoTracking() on user.Id equals metadataRow.UserId into metadataRows
                              from metadata in metadataRows.DefaultIfEmpty()
                              where membership.TenantId == tenantId && user.Id == userId
                              select new IdentityDetails(
                                  user.Id,
                                  user.IsEnabled,
                                  user.LockoutEnd,
                                  user.PasswordHash,
                                  user.EmailConfirmed,
                                  metadata == null ? UserOperationalMetadataCodes.Unknown : metadata.AcquisitionSourceCode,
                                  metadata == null ? null : metadata.RegisteredAtUtc,
                                  metadata == null ? null : metadata.LastSuccessfulLoginAtUtc,
                                  metadata == null ? null : metadata.LastLoginProviderCode))
            .SingleOrDefaultAsync(cancellationToken);

        if (identity is null)
        {
            throw MissingUser();
        }

        var tahlilLinks = await auth.TahlilAppExternalIdentities.AsNoTracking()
            .Where(link => link.TenantId == tenantId && link.LocalUserId == userId)
            .Select(link => new AdminProviderLinkView(
                "tahlilapp",
                link.Status,
                MaskExternalId(link.ExternalUserId),
                null,
                link.LinkedAtUtc,
                null,
                link.LastLaunchAtUtc,
                null))
            .ToArrayAsync(cancellationToken);
        var profileSyncedAtUtc = await auth.UserProfiles.AsNoTracking()
            .Where(profile => profile.UserId == userId)
            .Select(profile => (DateTimeOffset?)profile.ProfileSyncedAtUtc)
            .SingleOrDefaultAsync(cancellationToken);
        var telegramLinks = await auth.TelegramAccountLinks.AsNoTracking()
            .Where(link => link.TenantId == tenantId && link.ActorId == userId)
            .Select(link => new AdminProviderLinkView(
                link.Platform == "Bale" ? "bale" : "telegram",
                link.RevokedAtUtc == null ? "Active" : "Revoked",
                MaskExternalId(link.TelegramUserId.ToString()),
                link.Username,
                link.LinkedAtUtc,
                link.RevokedAtUtc,
                link.LastVerifiedAtUtc,
                null))
            .ToArrayAsync(cancellationToken);
        if (profileSyncedAtUtc is not null)
        {
            tahlilLinks = tahlilLinks.Select(link => link with { ProfileSyncedAtUtc = profileSyncedAtUtc }).ToArray();
        }

        var activeRefreshSessions = await auth.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId && token.TenantId == tenantId && token.RevokedAt == null && token.ExpiresAt > asOfUtc)
            .Select(token => token.Id)
            .Distinct()
            .CountAsync(cancellationToken);

        CustomerAccountRow? account = null;
        if (permissions.CanReadSubscription || permissions.CanReadCredits || permissions.CanReadPurchases || permissions.CanAdjustCredits)
        {
            try
            {
                account = await billing.CustomerAccounts.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.UserId == userId, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning("Customer 360 Billing account read failed. ExceptionType: {ExceptionType}", exception.GetType().Name);
                return BuildCustomer360Base(
                    identity, tenantId, asOfUtc, activeRefreshSessions, tahlilLinks.Concat(telegramLinks).ToArray(),
                    permissions.CanReadSubscription ? Unavailable<AdminCustomerSubscriptionView>("billing_read_failed") : NotAuthorized<AdminCustomerSubscriptionView>(),
                    permissions.CanReadCredits ? Unavailable<AdminCustomerCreditView>("billing_read_failed") : NotAuthorized<AdminCustomerCreditView>(),
                    permissions.CanReadPurchases ? Unavailable<AdminCustomerPurchaseSummary>("billing_read_failed") : NotAuthorized<AdminCustomerPurchaseSummary>());
            }
        }

        var subscription = permissions.CanReadSubscription
            ? await ReadSubscriptionSectionAsync(tenantId, account, asOfUtc, cancellationToken)
            : NotAuthorized<AdminCustomerSubscriptionView>();
        var credits = permissions.CanReadCredits
            ? await ReadCreditSectionAsync(account, asOfUtc, cancellationToken)
            : NotAuthorized<AdminCustomerCreditView>();
        var purchases = permissions.CanReadPurchases
            ? await ReadPurchaseSummaryAsync(tenantId, account, asOfUtc, cancellationToken)
            : NotAuthorized<AdminCustomerPurchaseSummary>();

        return BuildCustomer360Base(
            identity, tenantId, asOfUtc, activeRefreshSessions, tahlilLinks.Concat(telegramLinks).ToArray(),
            subscription, credits, purchases, permissions.CanAdjustCredits ? account?.Id : null);
    }

    public async Task<AdminCreditHistoryPage> GetCreditHistoryAsync(
        Guid tenantId,
        Guid userId,
        int pageSize,
        string? cursor,
        CancellationToken cancellationToken)
    {
        ValidatePageSize(pageSize);
        var account = await RequireTenantAccountAsync(tenantId, userId, cancellationToken);
        var filterHash = HashFilters(new { account.Id, tenantId, userId });
        var pageCursor = ReadCursor(cursor, "credits", tenantId, userId, pageSize, "occurredAtUtc-desc,id-desc,recordType-asc", filterHash);
        var asOfUtc = pageCursor?.AsOfUtc ?? timeProvider.GetUtcNow().ToUniversalTime();

        if (account.Id == Guid.Empty)
        {
            return new AdminCreditHistoryPage(Array.Empty<AdminCreditHistoryItem>(), null, false, asOfUtc);
        }

        var ledger = billing.UsageLedgerEntries.AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.CustomerAccountId == account.Id)
            .Select(row => new
            {
                row.Id,
                OccurredAtUtc = row.OccurredAt,
                RecordType = "usage_ledger",
                EntryType = (string?)row.EntryType,
                OperationCode = (string?)row.OperationCode,
                Credits = row.CreditsCharged,
                row.AllocationSource,
                ExpiresAtUtc = (DateTimeOffset?)null,
                row.RelatedEntryId,
                Status = row.CompletionStatus ?? "unknown",
                row.CustomerAccountId,
                RemainingCredits = (decimal?)null,
                GrantLedgerEntryId = (Guid?)null,
                row.AuditDescription
            });
        var periods = billing.SubscriptionCreditPeriods.AsNoTracking()
            .Where(row => row.CustomerAccountId == account.Id)
            .Select(row => new
            {
                row.Id,
                OccurredAtUtc = row.CreatedAtUtc,
                RecordType = "subscription_credit_period",
                EntryType = (string?)"credit_grant",
                OperationCode = (string?)"subscription_period",
                Credits = row.GrantedCredits,
                AllocationSource = (string?)"subscription",
                ExpiresAtUtc = (DateTimeOffset?)row.ExpiresAtUtc,
                RelatedEntryId = (Guid?)row.GrantLedgerEntryId,
                row.Status,
                row.CustomerAccountId,
                RemainingCredits = (decimal?)row.RemainingCredits,
                GrantLedgerEntryId = (Guid?)row.GrantLedgerEntryId,
                AuditDescription = (string?)null
            });
        var combined = ledger.Concat(periods);
        if (pageCursor is not null)
        {
            var lastOccurred = pageCursor.OccurredAtUtc!.Value;
            var lastId = pageCursor.LastItemId!.Value;
            var lastType = pageCursor.RecordType!;
            combined = combined.Where(row => row.OccurredAtUtc < lastOccurred ||
            (row.OccurredAtUtc == lastOccurred && (row.Id.CompareTo(lastId) < 0 ||
                    (row.Id == lastId && row.RecordType.CompareTo(lastType) > 0))));
        }

        var rows = await combined
            .OrderByDescending(row => row.OccurredAtUtc)
            .ThenByDescending(row => row.Id)
            .ThenBy(row => row.RecordType)
            .Take(pageSize + 1)
            .Select(row => new AdminCreditHistoryItem(
                row.Id,
                row.OccurredAtUtc,
                row.RecordType,
                row.EntryType,
                row.OperationCode,
                row.Credits,
                row.AllocationSource,
                row.ExpiresAtUtc,
                row.RelatedEntryId,
                row.Status,
                row.CustomerAccountId,
                row.RemainingCredits,
                row.GrantLedgerEntryId,
                row.AuditDescription))
            .ToArrayAsync(cancellationToken);
        return BuildCreditHistoryPage(rows, tenantId, userId, account.Id, pageSize, filterHash, asOfUtc);
    }

    public async Task<AdminPurchaseHistoryPage> GetPurchaseHistoryAsync(
        Guid tenantId,
        Guid userId,
        int pageSize,
        string? cursor,
        CancellationToken cancellationToken)
    {
        ValidatePageSize(pageSize);
        var account = await RequireTenantAccountAsync(tenantId, userId, cancellationToken);
        var filterHash = HashFilters(new { account.Id, tenantId, userId });
        var pageCursor = ReadCursor(cursor, "purchases", tenantId, userId, pageSize, "createdAtUtc-desc,id-desc", filterHash);
        var asOfUtc = pageCursor?.AsOfUtc ?? timeProvider.GetUtcNow().ToUniversalTime();
        if (account.Id == Guid.Empty)
        {
            return new AdminPurchaseHistoryPage(Array.Empty<AdminPurchaseHistoryItem>(), null, false, asOfUtc);
        }

        var query = billing.CheckoutIntents.AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.CustomerAccountId == account.Id);
        if (pageCursor is not null)
        {
            var lastCreatedAt = pageCursor.OccurredAtUtc!.Value;
            var lastId = pageCursor.LastItemId!.Value;
            query = query.Where(row => row.CreatedAtUtc < lastCreatedAt ||
                (row.CreatedAtUtc == lastCreatedAt && row.Id.CompareTo(lastId) < 0));
        }

        var pageRows = await query.OrderByDescending(row => row.CreatedAtUtc).ThenByDescending(row => row.Id)
            .Take(pageSize + 1)
            .ToArrayAsync(cancellationToken);
        var hasMore = pageRows.Length > pageSize;
        var checkoutRows = pageRows.Take(pageSize).ToArray();
        var transactionIds = checkoutRows.Where(row => row.FulfillmentFinancialTransactionId.HasValue)
            .Select(row => row.FulfillmentFinancialTransactionId!.Value)
            .Distinct()
            .ToArray();
        var transactions = transactionIds.Length == 0
            ? new Dictionary<Guid, FinancialTransactionRow>()
            : await billing.FinancialTransactions.AsNoTracking().Where(row => transactionIds.Contains(row.Id) && row.CustomerAccountId == account.Id)
                .ToDictionaryAsync(row => row.Id, cancellationToken);
        var items = checkoutRows.Select(row => MapPurchase(row, transactions.GetValueOrDefault(row.FulfillmentFinancialTransactionId ?? Guid.Empty))).ToArray();

        string? nextCursor = null;
        if (hasMore && checkoutRows.Length > 0)
        {
            var last = checkoutRows[^1];
            nextCursor = WriteCursor(new CursorPayload(
                1, "purchases", tenantId, userId, pageSize, "createdAtUtc-desc,id-desc", filterHash,
                asOfUtc, null, last.Id, last.CreatedAtUtc, null));
        }

        return new AdminPurchaseHistoryPage(items, nextCursor, hasMore, asOfUtc);
    }

    private async Task AddProviderCodesAsync(Guid tenantId, AdminUserDirectoryItem[] items, CancellationToken cancellationToken)
    {
        var userIds = items.Select(item => item.UserId).ToArray();
        var tahlil = await auth.TahlilAppExternalIdentities.AsNoTracking()
            .Where(link => link.TenantId == tenantId && userIds.Contains(link.LocalUserId) && link.Status != "Revoked")
            .Select(link => new { UserId = link.LocalUserId, Provider = "tahlilapp" })
            .ToArrayAsync(cancellationToken);
        var telegram = await auth.TelegramAccountLinks.AsNoTracking()
            .Where(link => link.TenantId == tenantId && userIds.Contains(link.ActorId) && link.RevokedAtUtc == null)
            .Select(link => new { UserId = link.ActorId, Provider = link.Platform == "Bale" ? "bale" : "telegram" })
            .ToArrayAsync(cancellationToken);
        var providerMap = tahlil.Concat(telegram).GroupBy(row => row.UserId)
            .ToDictionary(group => group.Key, group => (IReadOnlyCollection<string>)group.Select(row => row.Provider).Distinct().OrderBy(provider => provider).ToArray());
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = items[i] with { LinkedProviderCodes = providerMap.GetValueOrDefault(items[i].UserId, Array.Empty<string>()) };
        }
    }

    private async Task AddDirectoryBillingSummariesAsync(
        Guid tenantId,
        DateTimeOffset asOfUtc,
        AdminUserDirectoryItem[] items,
        bool canReadSubscription,
        bool canReadCredits,
        CancellationToken cancellationToken)
    {
        var userIds = items.Select(item => item.UserId).ToArray();
        Dictionary<Guid, CustomerAccountRow> accounts;
        try
        {
            accounts = await billing.CustomerAccounts.AsNoTracking()
                .Where(row => row.TenantId == tenantId && row.UserId.HasValue && userIds.Contains(row.UserId.Value))
                .ToDictionaryAsync(row => row.UserId!.Value, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Customer directory Billing account read failed. ExceptionType: {ExceptionType}", exception.GetType().Name);
            for (var i = 0; i < items.Length; i++)
            {
                items[i] = items[i] with
                {
                    Subscription = canReadSubscription
                        ? Unavailable<AdminUserSubscriptionSummary>("billing_read_failed")
                        : NotAuthorized<AdminUserSubscriptionSummary>(),
                    Credits = canReadCredits
                        ? Unavailable<AdminUserCreditSummary>("billing_read_failed")
                        : NotAuthorized<AdminUserCreditSummary>()
                };
            }
            return;
        }

        var accountIds = accounts.Values.Select(account => account.Id).ToArray();
        var effectiveExternalPlans = new Dictionary<Guid, TahlilAppSubscriptionDecision>();
        var capabilityMap = new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal);
        var subscriptionReadFailed = false;
        if (canReadSubscription)
        {
            try
            {
                var externalAccountIds = accounts.Values.Where(account => account.ExternalSubscriptionManaged)
                    .Select(account => account.Id).ToArray();
                var externalWindows = externalAccountIds.Length == 0
                    ? Array.Empty<ExternalPlanWindow>()
                    : await billing.ExternalPlanSubscriptions.AsNoTracking()
                    .Where(row => externalAccountIds.Contains(row.CustomerAccountId) && !row.IsRevoked &&
                                  row.StartsAtUtc <= asOfUtc && row.ExpiresAtUtc > asOfUtc)
                    .Select(row => new ExternalPlanWindow(row.CustomerAccountId, row.IdentityKey, row.PlanCode,
                        row.StartsAtUtc, row.ExpiresAtUtc))
                    .ToArrayAsync(cancellationToken);
                foreach (var group in externalWindows.GroupBy(row => row.CustomerAccountId))
                    effectiveExternalPlans[group.Key] = ResolveEffectivePlan(group, asOfUtc);

                var planCodes = accounts.Values.Select(account =>
                        account.ExternalSubscriptionManaged
                            ? effectiveExternalPlans.GetValueOrDefault(account.Id)?.PlanCode ?? "Free"
                            : account.SubscriptionPlanCode)
                    .Where(code => code is not null).Select(code => code!).Distinct().ToArray();
                var capabilities = planCodes.Length == 0
                    ? Array.Empty<PlanCapabilityRow>()
                    : await billing.PlanCapabilities.AsNoTracking().Where(row => planCodes.Contains(row.PlanCode) && row.IsEnabled)
                        .ToArrayAsync(cancellationToken);
                capabilityMap = capabilities.GroupBy(row => row.PlanCode)
                    .ToDictionary(group => group.Key, group => (IReadOnlyCollection<string>)group.Select(row => row.CapabilityCode).Distinct().OrderBy(code => code).ToArray(), StringComparer.Ordinal);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                subscriptionReadFailed = true;
                logger.LogWarning("Customer directory subscription summary read failed. ExceptionType: {ExceptionType}", exception.GetType().Name);
            }
        }

        var accountCredits = new Dictionary<Guid, AccountCreditSqlRow>();
        var creditReadFailed = false;
        if (canReadCredits && accountIds.Length > 0)
        {
            try
            {
                accountCredits = await QueryAccountCreditsAsync(tenantId, asOfUtc, accountIds, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                creditReadFailed = true;
                logger.LogWarning("Customer directory credit summary read failed. ExceptionType: {ExceptionType}", exception.GetType().Name);
            }
        }

        for (var i = 0; i < items.Length; i++)
        {
            accounts.TryGetValue(items[i].UserId, out var account);
            var subscription = !canReadSubscription
                ? NotAuthorized<AdminUserSubscriptionSummary>()
                : subscriptionReadFailed
                    ? Unavailable<AdminUserSubscriptionSummary>("billing_read_failed")
                : account is null
                    ? Unavailable<AdminUserSubscriptionSummary>("billing_account_unavailable")
                    : Available(BuildDirectorySubscriptionSummary(account, effectiveExternalPlans, capabilityMap, asOfUtc));

            AdminOptionalSection<AdminUserCreditSummary> credits;
            if (!canReadCredits)
            {
                credits = NotAuthorized<AdminUserCreditSummary>();
            }
            else if (creditReadFailed)
            {
                credits = Unavailable<AdminUserCreditSummary>("billing_read_failed");
            }
            else if (account is null || !accountCredits.TryGetValue(account.Id, out var credit) || !credit.HasWallet)
            {
                credits = Unavailable<AdminUserCreditSummary>("wallet_projection_unavailable");
            }
            else
            {
                credits = Available(new AdminUserCreditSummary(credit.RemainingCredits, credit.ReservedCredits, credit.ApprovedCreditLine,
                    credit.PlanCredits, credit.NextPlanExpiryUtc, "Billing wallet projection and subscription credit periods", asOfUtc));
            }

            items[i] = items[i] with { CustomerAccountId = account?.Id, Subscription = subscription, Credits = credits };
        }
    }

    private async Task<AdminOptionalSection<AdminCustomerSubscriptionView>> ReadSubscriptionSectionAsync(
        Guid tenantId,
        CustomerAccountRow? account,
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken)
    {
        if (account is null)
        {
            return Unavailable<AdminCustomerSubscriptionView>("billing_account_unavailable");
        }

        try
        {
            var effective = account.ExternalSubscriptionManaged
                ? ResolveEffectivePlan(await billing.ExternalPlanSubscriptions.AsNoTracking()
                    .Where(row => row.CustomerAccountId == account.Id && !row.IsRevoked &&
                                  row.StartsAtUtc <= asOfUtc && row.ExpiresAtUtc > asOfUtc)
                    .Select(row => new ExternalPlanWindow(row.CustomerAccountId, row.IdentityKey, row.PlanCode,
                        row.StartsAtUtc, row.ExpiresAtUtc))
                    .ToArrayAsync(cancellationToken), asOfUtc)
                : new TahlilAppSubscriptionDecision(
                    account.SubscriptionPlanCode ?? "Free", account.SubscriptionEffectiveTo,
                    "stored-subscription", account.SubscriptionEffectiveFrom);
            var effectivePlanCode = effective.PlanCode;
            var planDetails = effectivePlanCode is null
                ? Array.Empty<PlanCapabilityDetailRow>()
                : await (from planRow in billing.SubscriptionPlans.AsNoTracking()
                         where planRow.Code == effectivePlanCode
                         join capabilityRow in billing.PlanCapabilities.AsNoTracking().Where(row => row.IsEnabled)
                             on planRow.Code equals capabilityRow.PlanCode into planCapabilities
                         from capabilityRow in planCapabilities.DefaultIfEmpty()
                         orderby capabilityRow == null ? null : capabilityRow.CapabilityCode
                         select new PlanCapabilityDetailRow(
                             planRow.Name,
                             capabilityRow == null ? null : capabilityRow.CapabilityCode,
                             capabilityRow != null && capabilityRow.IsEnabled,
                             capabilityRow == null ? null : capabilityRow.Limit,
                             capabilityRow == null ? null : capabilityRow.PolicyVersion))
                    .ToArrayAsync(cancellationToken);
            var capabilities = planDetails.Where(row => row.CapabilityCode is not null)
                .Select(row => new AdminCustomerPlanCapabilityView(
                    row.CapabilityCode!, row.IsEnabled, row.Limit, row.PolicyVersion!))
                .ToArray();
            var external = await auth.TahlilAppExternalIdentities.AsNoTracking()
                .Where(link => link.TenantId == tenantId && link.LocalUserId == account.UserId && link.Provider == ExternalUserId.Provider)
                .Select(link => new { link.Status, link.LastEntitlementSyncAtUtc, link.NextEntitlementSyncDueAtUtc, link.LastSyncFailureCategory })
                .SingleOrDefaultAsync(cancellationToken);
            string? syncStatus = external is null
                ? null
                : external.LastSyncFailureCategory is not null ? "stale"
                : external.NextEntitlementSyncDueAtUtc > asOfUtc ? "current"
                : external.LastEntitlementSyncAtUtc is null ? "unknown"
                : "due";

            return Available(new AdminCustomerSubscriptionView(
                account.Id,
                account.AccountType,
                effectivePlanCode,
                planDetails.FirstOrDefault()?.PlanName,
                effective.EffectiveFrom,
                effective.EffectiveTo,
                account.SubscriptionRevision,
                account.ExternalSubscriptionManaged
                    ? effectivePlanCode is not null
                    : IsSubscriptionActive(account, asOfUtc),
                capabilities,
                syncStatus,
                external?.LastEntitlementSyncAtUtc,
                "Billing account and plan; TahlilApp sync state from Identity",
                asOfUtc,
                effectivePlanCode == "Max" ? "Unlimited" : "Finite"));
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Customer 360 subscription section read failed. ExceptionType: {ExceptionType}", exception.GetType().Name);
            return Unavailable<AdminCustomerSubscriptionView>("billing_read_failed");
        }
    }

    private async Task<AdminOptionalSection<AdminCustomerCreditView>> ReadCreditSectionAsync(
        CustomerAccountRow? account,
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken)
    {
        if (account is null)
        {
            return Unavailable<AdminCustomerCreditView>("billing_account_unavailable");
        }

        try
        {
            var wallet = await billing.WalletProjections.AsNoTracking()
                .SingleOrDefaultAsync(row => row.CustomerAccountId == account.Id, cancellationToken);
            if (wallet is null)
            {
                return Unavailable<AdminCustomerCreditView>("wallet_projection_unavailable");
            }

            var activePeriods = await billing.SubscriptionCreditPeriods.AsNoTracking()
                .Where(period => period.CustomerAccountId == account.Id && period.Status == SubscriptionCreditLifecycleService.ActiveStatus && period.ExpiresAtUtc > asOfUtc && period.RemainingCredits > 0)
                .OrderBy(period => period.ExpiresAtUtc)
                .ThenBy(period => period.Id)
                .Take(100)
                .Select(period => new AdminCreditPeriodView(
                    period.Id, period.PlanCode, period.GrantedCredits, period.RemainingCredits,
                    period.StartsAtUtc, period.ExpiresAtUtc, period.Status))
                .ToArrayAsync(cancellationToken);
            var topUps = await ReadTopUpsAsync(account.Id, asOfUtc, cancellationToken);
            var activeTopUps = topUps.Where(topUp => IsActiveTopUp(topUp)).ToArray();
            var expiredUnheld = await new SubscriptionCreditLifecycleService(billing)
                .GetExpiredUnheldCreditsAsync(account.Id, asOfUtc, cancellationToken);
            var available = wallet.Balance + (account.CreditLineApprovedLimit ?? 0m) - wallet.ReservedAmount - expiredUnheld;
            DateTimeOffset? nextExpiry = activePeriods.Select(period => (DateTimeOffset?)period.ExpiresAtUtc)
                .Concat(activeTopUps.Select(topUp => (DateTimeOffset?)topUp.ExpiresAtUtc))
                .Min();
            return Available(new AdminCustomerCreditView(
                available,
                wallet.ReservedAmount,
                account.CreditLineApprovedLimit,
                activePeriods.Sum(period => period.RemainingCredits),
                nextExpiry,
                activePeriods,
                "Billing wallet projection, subscription credit periods and purchased top-ups",
                asOfUtc,
                activeTopUps.Sum(topUp => topUp.RemainingCredits),
                topUps));
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Customer 360 credits section read failed. ExceptionType: {ExceptionType}", exception.GetType().Name);
            return Unavailable<AdminCustomerCreditView>("billing_read_failed");
        }
    }

    private const int MaxListedTopUps = 50;
    /// <summary>Listed status of an active top-up whose credits are all spent; the stored row stays Active.</summary>
    private const string UsedUpTopUpStatus = "UsedUp";

    private static bool IsActiveTopUp(AdminCustomerTopUpView topUp) =>
        topUp.Status == SubscriptionCreditLifecycleService.ActiveStatus && topUp.RemainingCredits > 0;

    private static string ListedTopUpStatus(string status, decimal remaining, DateTimeOffset expiresAtUtc, DateTimeOffset asOfUtc) =>
        status != SubscriptionCreditLifecycleService.ActiveStatus ? status
        : expiresAtUtc <= asOfUtc ? SubscriptionCreditLifecycleService.ExpiredStatus
        : remaining <= 0 ? UsedUpTopUpStatus
        : status;

    /// <summary>The account's purchased top-ups, newest first; a top-up past its expiry is listed as Expired and a spent one as UsedUp.</summary>
    private async Task<AdminCustomerTopUpView[]> ReadTopUpsAsync(
        Guid accountId,
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken)
    {
        var rows = await (
                from source in billing.TopUpCreditSources.AsNoTracking()
                where source.CustomerAccountId == accountId
                join purchase in billing.TahlilAppTopUpPurchases.AsNoTracking()
                    on source.PurchaseId equals purchase.Id into purchases
                from purchase in purchases.DefaultIfEmpty()
                orderby source.CreatedAtUtc descending, source.Id
                select new
                {
                    source.Id, source.GrantedCredits, source.RemainingCredits, source.CreatedAtUtc,
                    source.ExpiresAtUtc, source.Status, InvoiceId = purchase == null ? null : purchase.InvoiceId,
                })
            .Take(MaxListedTopUps)
            .ToArrayAsync(cancellationToken);
        return rows.Select(row => new AdminCustomerTopUpView(
                row.Id, row.GrantedCredits, row.RemainingCredits, row.CreatedAtUtc, row.ExpiresAtUtc,
                string.IsNullOrWhiteSpace(row.InvoiceId) ? null : row.InvoiceId,
                ListedTopUpStatus(row.Status, row.RemainingCredits, row.ExpiresAtUtc, asOfUtc)))
            .ToArray();
    }

    private async Task<AdminOptionalSection<AdminCustomerPurchaseSummary>> ReadPurchaseSummaryAsync(
        Guid tenantId,
        CustomerAccountRow? account,
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken)
    {
        if (account is null)
        {
            return Unavailable<AdminCustomerPurchaseSummary>("billing_account_unavailable");
        }

        try
        {
            var recentRows = await billing.CheckoutIntents.AsNoTracking()
                .Where(row => row.TenantId == tenantId && row.CustomerAccountId == account.Id)
                .OrderByDescending(row => row.CreatedAtUtc)
                .ThenByDescending(row => row.Id)
                .Take(5)
                .ToArrayAsync(cancellationToken);
            var transactionIds = recentRows.Where(row => row.FulfillmentFinancialTransactionId.HasValue)
                .Select(row => row.FulfillmentFinancialTransactionId!.Value).Distinct().ToArray();
            var transactions = transactionIds.Length == 0
                ? new Dictionary<Guid, FinancialTransactionRow>()
                : await billing.FinancialTransactions.AsNoTracking().Where(row => transactionIds.Contains(row.Id) && row.CustomerAccountId == account.Id)
                    .ToDictionaryAsync(row => row.Id, cancellationToken);
            var completedCount = await billing.CheckoutIntents.AsNoTracking()
                .Where(row => row.TenantId == tenantId && row.CustomerAccountId == account.Id &&
                    row.Status == "fulfilled" && row.FulfilledAtUtc != null && row.FulfillmentFinancialTransactionId != null &&
                    billing.FinancialTransactions.Any(transaction => transaction.Id == row.FulfillmentFinancialTransactionId && transaction.CustomerAccountId == account.Id))
                .CountAsync(cancellationToken);

            return Available(new AdminCustomerPurchaseSummary(
                completedCount,
                recentRows.Select(row => MapPurchase(row, transactions.GetValueOrDefault(row.FulfillmentFinancialTransactionId ?? Guid.Empty))).ToArray(),
                "unavailable",
                "Billing checkout intents and financial transactions; external entitlements are not local purchases",
                asOfUtc));
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Customer 360 purchases section read failed. ExceptionType: {ExceptionType}", exception.GetType().Name);
            return Unavailable<AdminCustomerPurchaseSummary>("billing_read_failed");
        }
    }

    private async Task<CustomerAccountRow> RequireTenantAccountAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
    {
        var isMember = await auth.UserTenants.AsNoTracking().AnyAsync(row => row.TenantId == tenantId && row.UserId == userId, cancellationToken);
        if (!isMember)
        {
            throw MissingUser();
        }

        return await billing.CustomerAccounts.AsNoTracking()
            .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.UserId == userId, cancellationToken)
            ?? new CustomerAccountRow { Id = Guid.Empty, TenantId = tenantId, UserId = userId };
    }

    private AdminCreditHistoryPage BuildCreditHistoryPage(
        AdminCreditHistoryItem[] rows,
        Guid tenantId,
        Guid userId,
        Guid accountId,
        int pageSize,
        string filterHash,
        DateTimeOffset asOfUtc)
    {
        var hasMore = rows.Length > pageSize;
        var items = rows.Take(pageSize).ToArray();
        string? nextCursor = null;
        if (hasMore && items.Length > 0)
        {
            var last = items[^1];
            nextCursor = WriteCursor(new CursorPayload(
                1, "credits", tenantId, userId, pageSize, "occurredAtUtc-desc,id-desc,recordType-asc", filterHash,
                asOfUtc, null, last.Id, last.OccurredAtUtc, last.RecordType));
        }

        return new AdminCreditHistoryPage(items, nextCursor, hasMore, asOfUtc);
    }

    private AdminCustomer360View BuildCustomer360Base(
        IdentityDetails identity,
        Guid tenantId,
        DateTimeOffset asOfUtc,
        int activeRefreshSessions,
        IReadOnlyCollection<AdminProviderLinkView> links,
        AdminOptionalSection<AdminCustomerSubscriptionView> subscription,
        AdminOptionalSection<AdminCustomerCreditView> credits,
        AdminOptionalSection<AdminCustomerPurchaseSummary> purchases,
        Guid? creditAdjustmentAccountId = null) =>
        new(
            identity.Id,
            tenantId,
            identity.IsEnabled,
            IsLocked(identity.LockoutEnd, asOfUtc),
            identity.AcquisitionSourceCode,
            identity.RegisteredAtUtc,
            identity.LastSuccessfulLoginAtUtc,
            identity.LastLoginProviderCode,
            !string.IsNullOrWhiteSpace(identity.PasswordHash),
            identity.EmailConfirmed,
            activeRefreshSessions,
            new[] { tenantId },
            links,
            subscription,
            credits,
            purchases,
            asOfUtc,
            creditAdjustmentAccountId);

    private string WriteCursor(CursorPayload payload) => cursorProtector.Protect(JsonSerializer.Serialize(payload));

    private CursorPayload? ReadCursor(
        string? raw,
        string kind,
        Guid tenantId,
        Guid userId,
        int pageSize,
        string sort,
        string filterHash)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            var payload = JsonSerializer.Deserialize<CursorPayload>(cursorProtector.Unprotect(raw));
            if (payload is null || payload.Version != 1 || payload.Kind != kind || payload.TenantId != tenantId ||
                payload.UserId != userId || payload.PageSize != pageSize || payload.Sort != sort || payload.FilterHash != filterHash)
            {
                throw Invalid("The continuation cursor does not match this tenant, sort, page size, or filter set.");
            }

            return payload;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            throw Invalid("The continuation cursor is invalid or has expired.");
        }
        catch (JsonException)
        {
            throw Invalid("The continuation cursor is invalid.");
        }
    }

    private static string HashFilters<T>(T filters) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(filters)));

    private static AdminPurchaseHistoryItem MapPurchase(BillingCheckoutIntentRow row, FinancialTransactionRow? transaction) => new(
        row.Id,
        row.CreatedAtUtc,
        row.ProductType,
        row.ProductCode,
        row.ProductDisplayName,
        row.Status,
        row.Amount,
        row.Currency,
        row.Channel,
        row.ProviderName,
        MaskPaymentReference(row.PaymentReference),
        row.ReceiptSubmittedAtUtc,
        row.ReviewedAtUtc,
        row.FulfilledAtUtc,
        transaction?.Id,
        transaction?.Type,
        transaction?.OccurredAt,
        null);

    private static DirectoryFilters NormalizeAndValidate(AdminUserDirectoryQuery query)
    {
        ValidatePageSize(query.PageSize);
        var status = (query.Status ?? "any").Trim().ToLowerInvariant();
        if (status is not ("any" or "enabled" or "disabled" or "locked"))
        {
            throw Invalid("Status must be any, enabled, disabled, or locked.");
        }

        var source = string.IsNullOrWhiteSpace(query.AcquisitionSource) ? null : query.AcquisitionSource.Trim().ToLowerInvariant();
        if (source is not null && source is not (UserOperationalMetadataCodes.Native or UserOperationalMetadataCodes.TahlilApp or UserOperationalMetadataCodes.Unknown))
        {
            throw Invalid("Acquisition source must be native, tahlilapp, or unknown.");
        }

        var linkedProvider = string.IsNullOrWhiteSpace(query.LinkedProvider) ? null : query.LinkedProvider.Trim().ToLowerInvariant();
        if (linkedProvider is not null && linkedProvider is not ("tahlilapp" or "telegram"))
        {
            throw Invalid("Linked provider must be tahlilapp or telegram.");
        }

        var externalProvider = string.IsNullOrWhiteSpace(query.ExternalProvider) ? null : query.ExternalProvider.Trim().ToLowerInvariant();
        var externalId = string.IsNullOrWhiteSpace(query.ExternalUserId) ? null : query.ExternalUserId.Trim();
        if ((externalProvider is null) != (externalId is null))
        {
            throw Invalid("External provider and external user ID must be supplied together.");
        }
        if (externalProvider is not null && externalProvider != "tahlilapp")
        {
            throw Invalid("External ID search is available only for the indexed tahlilapp provider namespace.");
        }

        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        if (query.RegisteredFromUtc > query.RegisteredToUtc || query.LastLoginFromUtc > query.LastLoginToUtc)
        {
            throw Invalid("Date range start must not be later than its end.");
        }
        var sort = string.IsNullOrWhiteSpace(query.Sort) ? DefaultSort : query.Sort.Trim();
        if (sort is not (DefaultSort or QuestionCountAscending or QuestionCountDescending))
        {
            throw Invalid("Sort must be by registration date or recorded question count.");
        }

        return new DirectoryFilters(
            query.PageSize,
            search,
            status,
            source,
            linkedProvider,
            externalId,
            NormalizeDate(query.RegisteredFromUtc),
            NormalizeDate(query.RegisteredToUtc),
            NormalizeDate(query.LastLoginFromUtc),
            NormalizeDate(query.LastLoginToUtc),
            sort);
    }

    private static DirectoryUsageFilters? NormalizeUsage(
        AdminUserDirectoryQuery query, string sort, bool canReadSubscription)
    {
        var plan = string.IsNullOrWhiteSpace(query.CurrentPlanCode) ? null : query.CurrentPlanCode.Trim();
        if (plan is not null && !canReadSubscription)
            throw new AdminManagementException("permission-denied", "Subscription read permission is required.", 403);
        if (plan is not (null or "Free" or "Plus" or "Pro" or "Max"))
            throw Invalid("Current plan must be Free, Plus, Pro, or Max.");
        if (query.MinQuestions < 0 || query.MaxQuestions < 0 || query.MinQuestions > query.MaxQuestions)
            throw Invalid("Question count bounds must be nonnegative and in order.");
        if (query.QuestionFromUtc.HasValue != query.QuestionToUtc.HasValue ||
            query.QuestionFromUtc >= query.QuestionToUtc)
            throw Invalid("Supply both question range dates with the start before the end.");

        return query.IncludeUsage || plan is not null || sort != DefaultSort ||
            query.QuestionFromUtc.HasValue || query.MinQuestions.HasValue || query.MaxQuestions.HasValue
            ? new DirectoryUsageFilters(NormalizeDate(query.QuestionFromUtc), NormalizeDate(query.QuestionToUtc),
                query.MinQuestions, query.MaxQuestions, plan)
            : null;
    }

    private static DateTimeOffset? NormalizeDate(DateTimeOffset? value) => value?.ToUniversalTime();

    private static void ValidatePageSize(int pageSize)
    {
        if (pageSize is < 1 or > MaximumPageSize)
        {
            throw Invalid("Page size must be between 1 and 100.");
        }
    }

    private static bool IsPostgres(DbContext context) =>
        string.Equals(context.Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal);

    private static bool IsLocked(DateTimeOffset? lockoutEnd, DateTimeOffset asOfUtc) => lockoutEnd > asOfUtc;

    private static bool IsSubscriptionActive(CustomerAccountRow account, DateTimeOffset asOfUtc) =>
        account.SubscriptionPlanCode is not null &&
        (account.SubscriptionEffectiveFrom is null || account.SubscriptionEffectiveFrom <= asOfUtc) &&
        (account.SubscriptionEffectiveTo is null || account.SubscriptionEffectiveTo > asOfUtc);

    private static AdminUserSubscriptionSummary BuildDirectorySubscriptionSummary(
        CustomerAccountRow account,
        IReadOnlyDictionary<Guid, TahlilAppSubscriptionDecision> effectiveExternalPlans,
        IReadOnlyDictionary<string, IReadOnlyCollection<string>> capabilityMap,
        DateTimeOffset asOfUtc)
    {
        var effective = account.ExternalSubscriptionManaged
            ? effectiveExternalPlans.GetValueOrDefault(account.Id) ??
              new TahlilAppSubscriptionDecision("Free", null, "no-active-paid-window")
            : new TahlilAppSubscriptionDecision(account.SubscriptionPlanCode ?? "Free",
                account.SubscriptionEffectiveTo, "stored-subscription", account.SubscriptionEffectiveFrom);
        return new AdminUserSubscriptionSummary(
            account.Id,
            account.AccountType,
            effective.PlanCode,
            effective.EffectiveFrom,
            effective.EffectiveTo,
            account.SubscriptionRevision,
            account.ExternalSubscriptionManaged || IsSubscriptionActive(account, asOfUtc),
            capabilityMap.TryGetValue(effective.PlanCode, out var values) ? values : Array.Empty<string>(),
            "Billing",
            asOfUtc,
            effective.PlanCode == "Max" ? "Unlimited" : "Finite");
    }

    private static TahlilAppSubscriptionDecision ResolveEffectivePlan(
        IEnumerable<ExternalPlanWindow> windows,
        DateTimeOffset asOfUtc) =>
        TahlilAppSubscriptionPolicy.ResolveActivePlanSet(
            windows.Select(row => new TahlilAppPlanSubscription(
                row.IdentityKey, row.PlanCode, row.StartsAtUtc, row.ExpiresAtUtc, row.IdentityKey)).ToArray(),
            asOfUtc);

    private static string GetStatus(bool isEnabled, DateTimeOffset? lockoutEnd, DateTimeOffset asOfUtc) =>
        AdminUserAnalytics.ResolveStatus(isEnabled, lockoutEnd, asOfUtc);

    /// <summary>The official TahlilApp name wins; older records fall back to first + last name.</summary>
    internal static string? ResolveDisplayName(string? displayName, string? firstName, string? lastName)
    {
        if (!string.IsNullOrWhiteSpace(displayName))
        {
            return displayName.Trim();
        }

        var parts = new[] { firstName?.Trim(), lastName?.Trim() }
            .Where(value => !string.IsNullOrWhiteSpace(value));
        var joined = string.Join(" ", parts);
        return joined.Length == 0 ? null : joined;
    }

    private static string MaskExternalId(string? externalId)
    {
        if (string.IsNullOrWhiteSpace(externalId)) return "***";
        var visibleSuffix = externalId.Length <= 4 ? externalId : externalId[^4..];
        return $"***{visibleSuffix}";
    }

    private static string MaskPaymentReference(string? paymentReference)
    {
        if (string.IsNullOrWhiteSpace(paymentReference)) return "***";
        return $"***{(paymentReference.Length <= 4 ? paymentReference : paymentReference[^4..])}";
    }

    private static AdminOptionalSection<T> Available<T>(T data) => new("available", data);
    private static AdminOptionalSection<T> NotAuthorized<T>() => new("not_authorized", default);
    private static AdminOptionalSection<T> Unavailable<T>(string reason) => new("unavailable", default, reason);
    private static AdminManagementException MissingUser() => new("resource-not-found", "User was not found.", 404);
    private static AdminManagementException Invalid(string message) => new("validation-failed", message, 400);

    private sealed record DirectoryRow(
        Guid UserId,
        string? Email,
        string? DisplayName,
        string? FirstName,
        string? LastName,
        bool IsEnabled,
        DateTimeOffset? LockoutEnd,
        DateTimeOffset? RegisteredAtUtc,
        string AcquisitionSourceCode,
        DateTimeOffset? LastSuccessfulLoginAtUtc,
        string? LastLoginProviderCode,
        long? QuestionCount,
        string? CurrentPlanCode);

    private sealed record DirectoryUsageFilters(
        DateTimeOffset? FromUtc, DateTimeOffset? ToUtc, long? Minimum, long? Maximum, string? PlanCode);

    private sealed class DirectoryUsageSqlRow
    {
        public Guid UserId { get; set; }
        public long QuestionCount { get; set; }
        public string? CurrentPlanCode { get; set; }
    }

    private sealed class LastRecordedQuestionSqlRow
    {
        public Guid UserId { get; set; }
        public DateTimeOffset? LastQuestionAtUtc { get; set; }
    }

    private sealed record IdentityDetails(
        Guid Id,
        bool IsEnabled,
        DateTimeOffset? LockoutEnd,
        string? PasswordHash,
        bool EmailConfirmed,
        string AcquisitionSourceCode,
        DateTimeOffset? RegisteredAtUtc,
        DateTimeOffset? LastSuccessfulLoginAtUtc,
        string? LastLoginProviderCode);

    private sealed record ExternalPlanWindow(
        Guid CustomerAccountId,
        string IdentityKey,
        string PlanCode,
        DateTimeOffset StartsAtUtc,
        DateTimeOffset ExpiresAtUtc);

    private sealed record PlanCapabilityDetailRow(
        string PlanName,
        string? CapabilityCode,
        bool IsEnabled,
        decimal? Limit,
        string? PolicyVersion);


    private sealed record DirectoryFilters(
        int PageSize,
        string? Search,
        string Status,
        string? AcquisitionSource,
        string? LinkedProvider,
        string? ExternalUserId,
        DateTimeOffset? RegisteredFromUtc,
        DateTimeOffset? RegisteredToUtc,
        DateTimeOffset? LastLoginFromUtc,
        DateTimeOffset? LastLoginToUtc,
        string Sort);

    private sealed record CursorPayload(
        int Version,
        string Kind,
        Guid TenantId,
        Guid UserId,
        int PageSize,
        string Sort,
        string FilterHash,
        DateTimeOffset AsOfUtc,
        DateTimeOffset? RegisteredAtUtc,
        Guid? LastItemId,
        DateTimeOffset? OccurredAtUtc,
        string? RecordType,
        DateTimeOffset? EffectiveFromUtc = null,
        long? QuestionCount = null,
        double? SortKey = null)
    {
        public Guid LastUserId => LastItemId ?? Guid.Empty;
    }

    private sealed class SubscriptionUserSqlRow
    {
        public Guid CustomerAccountId { get; set; }
        public Guid UserId { get; set; }
        public string? Email { get; set; }
        public string? DisplayName { get; set; }
        public string? FirstName { get; set; }
        public string? LastName { get; set; }
        public bool IsEnabled { get; set; }
        public DateTimeOffset? LockoutEnd { get; set; }
        public string PlanCode { get; set; } = string.Empty;
        public DateTimeOffset? EffectiveFromUtc { get; set; }
        public DateTimeOffset? EffectiveToUtc { get; set; }
        public string Source { get; set; } = string.Empty;
        public DateTimeOffset? LastExternalSyncAtUtc { get; set; }
    }

    private sealed class EffectivePlanSqlRow
    {
        public Guid UserId { get; set; }
        public string? PlanCode { get; set; }
        public string Source { get; set; } = string.Empty;
    }
}
