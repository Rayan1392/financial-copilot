using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Authentication.Persistence;

public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options)
    : IdentityDbContext<
        FinancialCopilotUser,
        FinancialCopilotRole,
        Guid,
        IdentityUserClaim<Guid>,
        IdentityUserRole<Guid>,
        IdentityUserLogin<Guid>,
        IdentityRoleClaim<Guid>,
        IdentityUserToken<Guid>>(options)
{
    public DbSet<PermissionRow> Permissions => Set<PermissionRow>();
    public DbSet<RolePermissionRow> RolePermissions => Set<RolePermissionRow>();
    public DbSet<TenantRow> Tenants => Set<TenantRow>();
    public DbSet<UserTenantRow> UserTenants => Set<UserTenantRow>();
    public DbSet<UserOperationalMetadataRow> UserOperationalMetadata => Set<UserOperationalMetadataRow>();
    public DbSet<RefreshTokenRow> RefreshTokens => Set<RefreshTokenRow>();
    public DbSet<AuthEmailActionTokenRow> AuthEmailActionTokens => Set<AuthEmailActionTokenRow>();
    public DbSet<AuthMobileOtpRow> AuthMobileOtps => Set<AuthMobileOtpRow>();
    public DbSet<SecurityAdminAuditRow> SecurityAdminAudits => Set<SecurityAdminAuditRow>();
    public DbSet<TelegramAccountLinkRow> TelegramAccountLinks => Set<TelegramAccountLinkRow>();
    public DbSet<TelegramLinkTokenRow> TelegramLinkTokens => Set<TelegramLinkTokenRow>();
    public DbSet<TelegramLinkAuditRow> TelegramLinkAudits => Set<TelegramLinkAuditRow>();
    public DbSet<TelegramChannelMembershipVerificationRow> TelegramChannelMembershipVerifications => Set<TelegramChannelMembershipVerificationRow>();
    public DbSet<TelegramMembershipRevalidationRow> TelegramMembershipRevalidations => Set<TelegramMembershipRevalidationRow>();
    public DbSet<TelegramConversationBindingRow> TelegramConversationBindings => Set<TelegramConversationBindingRow>();
    public DbSet<TelegramProcessedUpdateRow> TelegramProcessedUpdates => Set<TelegramProcessedUpdateRow>();
    public DbSet<TahlilAppExternalIdentityRow> TahlilAppExternalIdentities => Set<TahlilAppExternalIdentityRow>();
    public DbSet<TahlilAppLaunchAttemptRow> TahlilAppLaunchAttempts => Set<TahlilAppLaunchAttemptRow>();
    public DbSet<UserProfileRow> UserProfiles => Set<UserProfileRow>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        InAppMessageMapping.Configure(builder);

        builder.Entity<FinancialCopilotUser>().ToTable("auth_users");
        builder.Entity<FinancialCopilotUser>().HasIndex(user => new { user.IsEnabled, user.LockoutEnd, user.Id });
        builder.Entity<FinancialCopilotRole>().ToTable("auth_roles");
        builder.Entity<FinancialCopilotRole>().Property(role => role.IsEnabled).HasDefaultValue(true);
        builder.Entity<IdentityUserRole<Guid>>().ToTable("auth_user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("auth_user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("auth_user_logins");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("auth_role_claims");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("auth_user_tokens");

        builder.Entity<PermissionRow>(entity =>
        {
            entity.ToTable("auth_permissions");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.Code).IsUnique();
            entity.Property(row => row.Code).HasMaxLength(160).IsRequired();
        });
        builder.Entity<RolePermissionRow>(entity =>
        {
            entity.ToTable("auth_role_permissions");
            entity.HasKey(row => new { row.RoleId, row.PermissionId });
            entity.HasOne<FinancialCopilotRole>().WithMany().HasForeignKey(row => row.RoleId);
            entity.HasOne<PermissionRow>().WithMany().HasForeignKey(row => row.PermissionId);
        });
        builder.Entity<TenantRow>(entity =>
        {
            entity.ToTable("auth_tenants");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Name).HasMaxLength(160).IsRequired();
        });
        builder.Entity<UserTenantRow>(entity =>
        {
            entity.ToTable("auth_user_tenants");
            entity.HasKey(row => new { row.UserId, row.TenantId });
            entity.HasIndex(row => new { row.TenantId, row.UserId });
            entity.HasOne<FinancialCopilotUser>().WithMany().HasForeignKey(row => row.UserId);
            entity.HasOne<TenantRow>().WithMany().HasForeignKey(row => row.TenantId);
        });
        builder.Entity<UserOperationalMetadataRow>(entity =>
        {
            entity.ToTable("auth_user_operational_metadata", table =>
                table.HasCheckConstraint(
                    "CK_auth_user_operational_metadata_acquisition_source_code",
                    "\"AcquisitionSourceCode\" IN ('native', 'tahlilapp', 'unknown')"));
            entity.HasKey(row => row.UserId);
            entity.HasIndex(row => new { row.RegisteredAtUtc, row.UserId }).IsDescending(true, false);
            entity.HasIndex(row => new { row.AcquisitionSourceCode, row.RegisteredAtUtc, row.UserId }).IsDescending(false, true, false);
            entity.HasIndex(row => new { row.LastSuccessfulLoginAtUtc, row.UserId });
            entity.Property(row => row.AcquisitionSourceCode).HasMaxLength(32).IsRequired();
            entity.Property(row => row.LastLoginProviderCode).HasMaxLength(32);
            entity.Property(row => row.ConcurrencyVersion).IsConcurrencyToken();
            entity.HasOne<FinancialCopilotUser>().WithOne().HasForeignKey<UserOperationalMetadataRow>(row => row.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<RefreshTokenRow>(entity =>
        {
            entity.ToTable("auth_refresh_tokens");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.TokenHash).IsUnique();
            entity.HasIndex(row => new { row.UserId, row.ExpiresAt });
            entity.HasIndex(row => row.NativeFamilyId).HasFilter("\"NativeFamilyId\" IS NOT NULL");
            entity.Property(row => row.TokenHash).HasMaxLength(64).IsRequired();
            entity.Property(row => row.NativeSecurityStamp).HasMaxLength(256);
            entity.Property(row => row.RevocationReason).HasMaxLength(250);
            entity.Property(row => row.AuthenticationMethod).HasMaxLength(32);
            entity.HasOne<FinancialCopilotUser>().WithMany().HasForeignKey(row => row.UserId);
        });
        builder.Entity<AuthEmailActionTokenRow>(entity =>
        {
            entity.ToTable("auth_email_action_tokens");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.TokenHash).IsUnique();
            entity.HasIndex(row => new { row.EmailKeyHash, row.Purpose, row.CreatedAtUtc });
            entity.HasIndex(row => new { row.UserId, row.Purpose, row.CreatedAtUtc });
            entity.Property(row => row.Purpose).HasMaxLength(32).IsRequired();
            entity.Property(row => row.TokenHash).HasMaxLength(64).IsRequired();
            entity.Property(row => row.EmailKeyHash).HasMaxLength(64).IsRequired();
            entity.Property(row => row.PendingEmail).HasMaxLength(320);
            entity.HasOne<FinancialCopilotUser>().WithMany().HasForeignKey(row => row.UserId);
        });
        builder.Entity<AuthMobileOtpRow>(entity =>
        {
            entity.ToTable("auth_mobile_otps");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.CodeHash);
            entity.HasIndex(row => new { row.UserId, row.CreatedAtUtc });
            entity.HasIndex(row => new { row.UserId, row.MobileHash, row.CreatedAtUtc });
            entity.Property(row => row.MobileHash).HasMaxLength(64).IsRequired();
            entity.Property(row => row.MobileEncrypted).HasMaxLength(2000).IsRequired();
            entity.Property(row => row.CodeHash).HasMaxLength(64).IsRequired();
            entity.HasOne<FinancialCopilotUser>().WithMany().HasForeignKey(row => row.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<SecurityAdminAuditRow>(entity =>
        {
            entity.ToTable("auth_security_admin_audits");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => new { row.TenantId, row.OccurredAt });
            entity.Property(row => row.ActorType).HasMaxLength(32).IsRequired();
            entity.Property(row => row.PermissionCode).HasMaxLength(160).IsRequired();
            entity.Property(row => row.ActionCode).HasMaxLength(160).IsRequired();
            entity.Property(row => row.TargetType).HasMaxLength(80).IsRequired();
            entity.Property(row => row.TargetId).HasMaxLength(160).IsRequired();
            entity.Property(row => row.Reason).HasMaxLength(500);
            entity.Property(row => row.CorrelationId).HasMaxLength(160).IsRequired();
            entity.Property(row => row.Before).HasMaxLength(2000);
            entity.Property(row => row.After).HasMaxLength(2000);
            entity.Property(row => row.IdempotencyKey).HasMaxLength(160);
        });
        builder.Entity<TelegramAccountLinkRow>(entity =>
        {
            entity.ToTable("auth_telegram_account_links");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => new { row.TenantId, row.ActorId, row.RevokedAtUtc });
            entity.HasIndex(row => new { row.ActorId, row.TenantId, row.Platform })
                .IsUnique()
                .HasFilter("\"RevokedAtUtc\" IS NULL");
            entity.HasIndex(row => new { row.Platform, row.TelegramUserId })
                .IsUnique()
                .HasFilter("\"RevokedAtUtc\" IS NULL");
            entity.Property(row => row.Platform).HasMaxLength(16).IsRequired();
            entity.Property(row => row.Username).HasMaxLength(64);
            entity.Property(row => row.Version).IsRowVersion();
            entity.HasOne<FinancialCopilotUser>().WithMany().HasForeignKey(row => row.ActorId);
            entity.HasOne<TenantRow>().WithMany().HasForeignKey(row => row.TenantId);
        });
        builder.Entity<TelegramLinkTokenRow>(entity =>
        {
            entity.ToTable("auth_telegram_link_tokens");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.TokenHash).IsUnique();
            entity.HasIndex(row => new { row.ActorId, row.Status, row.ExpiresAtUtc });
            entity.HasIndex(row => new { row.Platform, row.TelegramUserId, row.Status, row.ExpiresAtUtc });
            entity.HasIndex(row => new { row.Platform, row.TelegramUpdateId }).IsUnique().HasFilter("\"TelegramUpdateId\" IS NOT NULL");
            entity.Property(row => row.Platform).HasMaxLength(16).IsRequired();
            entity.Property(row => row.TokenHash).HasMaxLength(64).IsRequired();
            entity.Property(row => row.Purpose).HasMaxLength(32).IsRequired();
            entity.Property(row => row.Status).HasMaxLength(32).IsRequired();
            entity.Property(row => row.Username).HasMaxLength(64);
            entity.Property(row => row.CorrelationId).HasMaxLength(160).IsRequired();
            entity.Property(row => row.Version).IsRowVersion();
            entity.HasOne<FinancialCopilotUser>().WithMany().HasForeignKey(row => row.ActorId);
            entity.HasOne<TenantRow>().WithMany().HasForeignKey(row => row.TenantId);
        });
        builder.Entity<TelegramLinkAuditRow>(entity =>
        {
            entity.ToTable("auth_telegram_link_audits");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => new { row.TenantId, row.OccurredAtUtc });
            entity.HasIndex(row => new { row.ActorId, row.OccurredAtUtc });
            entity.Property(row => row.Platform).HasMaxLength(16).IsRequired();
            entity.Property(row => row.Action).HasMaxLength(64).IsRequired();
            entity.Property(row => row.CorrelationId).HasMaxLength(160).IsRequired();
            entity.Property(row => row.Reason).HasMaxLength(250);
        });
        builder.Entity<TelegramChannelMembershipVerificationRow>(entity =>
        {
            entity.ToTable("auth_telegram_channel_membership_verifications");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => new { row.ActorId, row.TenantId, row.Platform, row.ChannelId, row.IsLatest })
                .IsUnique()
                .HasFilter("\"IsLatest\" = TRUE");
            entity.HasIndex(row => new { row.ExpiresAtUtc, row.Status });
            entity.HasIndex(row => new { row.Platform, row.TelegramUserId, row.ChannelId, row.VerifiedAtUtc });
            entity.Property(row => row.Platform).HasMaxLength(16).IsRequired();
            entity.Property(row => row.ChannelId).HasMaxLength(160).IsRequired();
            entity.Property(row => row.Status).HasMaxLength(64).IsRequired();
            entity.Property(row => row.FailureCategory).HasMaxLength(64).IsRequired();
            entity.Property(row => row.CorrelationId).HasMaxLength(160).IsRequired();
            entity.HasOne<FinancialCopilotUser>().WithMany().HasForeignKey(row => row.ActorId);
            entity.HasOne<TenantRow>().WithMany().HasForeignKey(row => row.TenantId);
        });
        builder.Entity<TelegramMembershipRevalidationRow>(entity =>
        {
            entity.ToTable("auth_telegram_membership_revalidations");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => new { row.ActorId, row.TenantId, row.Platform, row.ChannelId }).IsUnique();
            entity.Property(row => row.Platform).HasMaxLength(16).IsRequired();
            entity.HasIndex(row => new { row.NextDueAtUtc, row.DeadLetteredAtUtc, row.LeaseExpiresAtUtc });
            entity.Property(row => row.ChannelId).HasMaxLength(160).IsRequired();
            entity.Property(row => row.LeaseOwner).HasMaxLength(160);
            entity.Property(row => row.LastFailureCategory).HasMaxLength(64);
            entity.Property(row => row.LastError).HasMaxLength(500);
            entity.Property(row => row.CorrelationId).HasMaxLength(160).IsRequired();
            entity.HasOne<FinancialCopilotUser>().WithMany().HasForeignKey(row => row.ActorId);
            entity.HasOne<TenantRow>().WithMany().HasForeignKey(row => row.TenantId);
        });
        builder.Entity<TelegramConversationBindingRow>(entity =>
        {
            entity.ToTable("auth_telegram_conversation_bindings");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Platform).HasMaxLength(16).IsRequired();
            entity.HasIndex(row => new { row.ActorId, row.TenantId, row.Platform, row.TelegramChatId, row.MessageThreadKey, row.RevokedAtUtc });
            entity.HasIndex(row => new { row.ActorId, row.TenantId, row.Platform, row.TelegramChatId, row.MessageThreadKey })
                .IsUnique()
                .HasFilter("\"RevokedAtUtc\" IS NULL");
            entity.Property(row => row.CorrelationId).HasMaxLength(160).IsRequired();
            entity.HasOne<FinancialCopilotUser>().WithMany().HasForeignKey(row => row.ActorId);
            entity.HasOne<TenantRow>().WithMany().HasForeignKey(row => row.TenantId);
        });
        builder.Entity<TelegramProcessedUpdateRow>(entity =>
        {
            entity.ToTable("auth_telegram_processed_updates");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.IdempotencyKey).IsUnique();
            entity.HasIndex(row => row.ExpiresAtUtc);
            entity.HasIndex(row => new { row.ActorId, row.TenantId, row.Platform, row.TelegramChatId, row.ProcessedAtUtc });
            entity.Property(row => row.Platform).HasMaxLength(16).IsRequired();
            entity.Property(row => row.IdempotencyKey).HasMaxLength(200).IsRequired();
            entity.Property(row => row.CallbackQueryId).HasMaxLength(160);
            entity.Property(row => row.Status).HasMaxLength(64).IsRequired();
            entity.Property(row => row.ResponseJson).HasColumnType("jsonb").IsRequired();
            entity.Property(row => row.CorrelationId).HasMaxLength(160).IsRequired();
            entity.HasOne<FinancialCopilotUser>().WithMany().HasForeignKey(row => row.ActorId);
            entity.HasOne<TenantRow>().WithMany().HasForeignKey(row => row.TenantId);
        });
        builder.Entity<TahlilAppExternalIdentityRow>(entity =>
        {
            entity.ToTable("auth_external_identities");
            entity.HasKey(row => row.Id);
            // Stable cross-system key (Design §10). Email, phone and national id are never keys.
            entity.HasIndex(row => new { row.Provider, row.ExternalUserId }).IsUnique();
            entity.HasIndex(row => new { row.Provider, row.LocalUserId }).IsUnique();
            entity.HasIndex(row => new { row.TenantId, row.Provider, row.LocalUserId, row.Status });
            entity.HasIndex(row => new { row.TenantId, row.Provider, row.ExternalUserId });
            // Worker scan: due paid identities (Design §11 trigger 3).
            entity.HasIndex(row => row.NextEntitlementSyncDueAtUtc);
            entity.Property(row => row.Provider).HasMaxLength(32).IsRequired();
            entity.Property(row => row.ExternalUserId).HasMaxLength(128).IsRequired();
            entity.Property(row => row.Status).HasMaxLength(32).IsRequired();
            entity.Property(row => row.LastSyncedPlanCode).HasMaxLength(32);
            entity.Property(row => row.LeaseOwner).HasMaxLength(128);
            entity.Property(row => row.LastSyncFailureCategory).HasMaxLength(64);
            entity.Property(row => row.SyncAttemptCount).HasDefaultValue(0).IsRequired();
            entity.HasOne<FinancialCopilotUser>().WithMany().HasForeignKey(row => row.LocalUserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<TenantRow>().WithMany().HasForeignKey(row => row.TenantId);
        });
        builder.Entity<TahlilAppLaunchAttemptRow>(entity =>
        {
            entity.ToTable("auth_tahlilapp_launch_attempts");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.CodeHash).IsUnique();
            entity.HasIndex(row => row.CreatedAtUtc);
            entity.Property(row => row.CodeHash).HasMaxLength(64).IsRequired();
            entity.Property(row => row.CorrelationId).HasMaxLength(160).IsRequired();
            entity.Property(row => row.Outcome).HasMaxLength(32).IsRequired();
        });
        builder.Entity<UserProfileRow>(entity =>
        {
            entity.ToTable("auth_user_profiles");
            entity.HasKey(row => row.UserId);
            entity.Property(row => row.FirstName).HasMaxLength(100);
            entity.Property(row => row.LastName).HasMaxLength(100);
            entity.Property(row => row.DisplayName).HasMaxLength(100);
            entity.Property(row => row.NationalIdLast4).HasMaxLength(4);
            entity.Property(row => row.MobileLast4).HasMaxLength(4);
            entity.Property(row => row.LocalFirstName).HasMaxLength(100);
            entity.Property(row => row.LocalLastName).HasMaxLength(100);
            entity.Property(row => row.ContactMobileEncrypted).HasMaxLength(2000);
            entity.Property(row => row.ContactMobileHash).HasMaxLength(64);
            entity.Property(row => row.ContactMobileLast4).HasMaxLength(4);
            entity.Property(row => row.AvatarContentType).HasMaxLength(64);
            entity.HasIndex(row => row.ContactMobileHash).IsUnique().HasFilter("\"ContactMobileHash\" IS NOT NULL");
            entity.HasOne<FinancialCopilotUser>().WithOne().HasForeignKey<UserProfileRow>(row => row.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
