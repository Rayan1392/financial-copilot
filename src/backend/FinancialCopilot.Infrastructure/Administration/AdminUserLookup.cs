using FinancialCopilot.Application.Administration;
using FinancialCopilot.Domain.Identity.TahlilApp;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using FinancialCopilot.Infrastructure.Authentication.Profile;
using FinancialCopilot.Infrastructure.Authentication.TahlilApp;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Administration;

/// <summary>
/// The admin user filter (id, mobile, email or name) and the user cards shown next to logged rows. Shared by the
/// Feature 164 conversation logs and the Feature 194 help-assistant review so both match users the same way.
/// </summary>
public sealed class AdminUserLookup(
    AuthDbContext auth,
    TahlilAppProfileProtector profileProtector,
    IDataProtectionProvider dataProtection,
    ILogger<AdminUserLookup> logger)
{
    private const int MaximumMobileCandidates = 2_000;

    /// <summary>
    /// Null when there is no user filter; otherwise the matching actor ids (possibly empty). An id is used as given, so
    /// it also finds actors without a user account; the list's tenant condition keeps it inside the tenant.
    /// </summary>
    public async Task<Guid[]?> ResolveAsync(Guid tenantId, string? search, CancellationToken cancellationToken)
    {
        if (search is null) return null;
        var term = search.Trim();
        var tenantUsers = auth.UserTenants.AsNoTracking()
            .Where(membership => membership.TenantId == tenantId)
            .Select(membership => membership.UserId);

        if (Guid.TryParse(term, out var actorId))
            return [actorId];

        Guid[] matches;
        if (IranianMobile.TryCreate(term, out var mobile) && mobile is not null)
        {
            // Mobiles are stored encrypted. Narrow by the stored last four digits, then compare the decrypted numbers.
            var last4 = mobile.Last4;
            var candidates = await auth.UserProfiles.AsNoTracking()
                .Where(profile => tenantUsers.Contains(profile.UserId) &&
                                  (profile.MobileLast4 == last4 || profile.ContactMobileLast4 == last4))
                .Select(profile => new { profile.UserId, profile.MobileEncrypted, profile.ContactMobileEncrypted })
                .Take(MaximumMobileCandidates + 1)
                .ToArrayAsync(cancellationToken);
            if (candidates.Length > MaximumMobileCandidates)
                logger.LogWarning("Admin user search by mobile narrowed to more than {Limit} candidates; extra candidates ignored.",
                    MaximumMobileCandidates);

            var contactProtector = ContactMobileProtection.CreateProtector(dataProtection);
            matches = candidates.Take(MaximumMobileCandidates)
                .Where(candidate =>
                    SameMobile(mobile, candidate.MobileEncrypted is null
                        ? null
                        : profileProtector.TryUnprotect(TahlilAppProfileProtector.MobilePurpose, candidate.MobileEncrypted)) ||
                    SameMobile(mobile, candidate.ContactMobileEncrypted is null
                        ? null
                        : TryUnprotect(contactProtector, candidate.ContactMobileEncrypted)))
                .Select(candidate => candidate.UserId)
                .Distinct()
                .ToArray();
        }
        else
        {
            var upper = term.ToUpperInvariant();
            matches = await (from user in auth.Users.AsNoTracking()
                             join profileRow in auth.UserProfiles.AsNoTracking() on user.Id equals profileRow.UserId into profileRows
                             from profile in profileRows.DefaultIfEmpty()
                             where tenantUsers.Contains(user.Id) &&
                                   ((user.NormalizedEmail != null && user.NormalizedEmail.Contains(upper)) ||
                                    (profile != null && (
                                        (profile.DisplayName != null && profile.DisplayName.ToUpper().Contains(upper)) ||
                                        (profile.FirstName != null && profile.FirstName.ToUpper().Contains(upper)) ||
                                        (profile.LastName != null && profile.LastName.ToUpper().Contains(upper)) ||
                                        (profile.LocalFirstName != null && profile.LocalFirstName.ToUpper().Contains(upper)) ||
                                        (profile.LocalLastName != null && profile.LocalLastName.ToUpper().Contains(upper)))))
                             select user.Id)
                .Distinct()
                .Take(AdminConversationLogQueryRules.MaximumMatchedUsers + 1)
                .ToArrayAsync(cancellationToken);
        }

        if (matches.Length > AdminConversationLogQueryRules.MaximumMatchedUsers)
            throw new AdminConversationLogUserSearchTooBroadException();
        return matches;
    }

    public async Task<Dictionary<Guid, AdminConversationLogUser>> LoadAsync(
        Guid tenantId,
        IEnumerable<Guid> userIds,
        CancellationToken cancellationToken)
    {
        var ids = userIds.Distinct().ToArray();
        if (ids.Length == 0) return [];
        var rows = await (from membership in auth.UserTenants.AsNoTracking()
                          join user in auth.Users.AsNoTracking() on membership.UserId equals user.Id
                          join profileRow in auth.UserProfiles.AsNoTracking() on user.Id equals profileRow.UserId into profileRows
                          from profile in profileRows.DefaultIfEmpty()
                          where membership.TenantId == tenantId && ids.Contains(user.Id)
                          select new
                          {
                              user.Id,
                              user.Email,
                              DisplayName = profile == null ? null : profile.DisplayName,
                              FirstName = profile == null ? null : profile.LocalFirstName ?? profile.FirstName,
                              LastName = profile == null ? null : profile.LocalLastName ?? profile.LastName,
                              MobileLast4 = profile == null ? null : profile.ContactMobileLast4 ?? profile.MobileLast4
                          })
            .ToArrayAsync(cancellationToken);
        return rows.ToDictionary(
            row => row.Id,
            row => new AdminConversationLogUser(
                row.Id,
                EfCoreAdminUserQueries.ResolveDisplayName(row.DisplayName, row.FirstName, row.LastName),
                row.Email,
                string.IsNullOrEmpty(row.MobileLast4) ? null : "•••" + row.MobileLast4,
                AdminConversationLogActorKind.User));
    }

    private static bool SameMobile(IranianMobile searched, string? stored) =>
        IranianMobile.TryCreate(stored, out var candidate) && candidate is not null &&
        string.Equals(candidate.Value, searched.Value, StringComparison.Ordinal);

    private static string? TryUnprotect(IDataProtector protector, string ciphertext)
    {
        try { return protector.Unprotect(ciphertext); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }

}
