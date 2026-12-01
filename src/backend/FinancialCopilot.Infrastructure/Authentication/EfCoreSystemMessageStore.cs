using FinancialCopilot.Application.InAppMessages;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinancialCopilot.Infrastructure.Authentication;

/// <summary>
/// Feature 175, slice 2: writes an alert or a free notice into the user's inbox as a message from Sapio itself.
/// One conversation per tenant, recipient and thread key, created on first use, replies off, never shown to
/// staff. Reuses the message idempotency index of <see cref="EfCoreInAppMessageStore"/> with a fixed system
/// author id.
/// </summary>
internal sealed class EfCoreSystemMessageStore(AuthDbContext auth, TimeProvider clock) : ISystemMessagePublisher
{
    /// <summary>Not a real user id; only ever used as <see cref="InAppMessageRow.AuthorUserId"/> here.</summary>
    public static readonly Guid SystemAuthorId = Guid.Parse("00000000-0000-4000-8000-000000000175");

    private DbSet<InAppConversationRow> Conversations => auth.Set<InAppConversationRow>();
    private DbSet<InAppMessageRow> Messages => auth.Set<InAppMessageRow>();

    public async Task<SystemMessageResult> PublishAsync(SystemThreadMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Body.Length > InAppMessageUseCases.BodyLimit)
        {
            return SystemMessageResult.TooLong;
        }

        if (await FindReplayAsync(message.TenantId, message.IdempotencyKey, cancellationToken) is not null)
        {
            return SystemMessageResult.Written;
        }

        if (!await IsEligibleRecipientAsync(message.TenantId, message.RecipientUserId, cancellationToken))
        {
            return SystemMessageResult.RecipientIneligible;
        }

        var conversationId = await FindThreadAsync(message.TenantId, message.RecipientUserId, message.ThreadKey, cancellationToken);
        if (conversationId is null)
        {
            if (await TryCreateThreadAsync(message, cancellationToken))
            {
                return SystemMessageResult.Written;
            }

            // Another pass created the thread first (unique-violation path below detaches and falls through).
            conversationId = await FindThreadAsync(message.TenantId, message.RecipientUserId, message.ThreadKey, cancellationToken)
                ?? throw new InvalidOperationException("The system thread disappeared after its creation was refused.");
        }

        return await AppendAsync(conversationId.Value, message, cancellationToken);
    }

    private async Task<bool> TryCreateThreadAsync(SystemThreadMessage message, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var conversation = new InAppConversationRow
        {
            Id = Guid.NewGuid(),
            TenantId = message.TenantId,
            RecipientUserId = message.RecipientUserId,
            Subject = message.Subject,
            RepliesEnabled = false,
            SystemThreadKey = message.ThreadKey,
            Revision = 1,
            LatestActivityUtc = now,
            PendingSinceUtc = null
        };
        var row = SystemMessage(conversation.Id, message.TenantId, message.Body, message.IdempotencyKey, 1, now);
        conversation.Messages.Add(row);
        Conversations.Add(conversation);
        try
        {
            await auth.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            auth.ChangeTracker.Clear();
            return false;
        }
    }

    private async Task<SystemMessageResult> AppendAsync(
        Guid conversationId, SystemThreadMessage message, CancellationToken cancellationToken)
    {
        await using var transaction = await auth.Database.BeginTransactionAsync(cancellationToken);
        var revision = (await Conversations.FromSqlInterpolated(
                $"""SELECT * FROM auth_in_app_conversations WHERE "Id" = {conversationId} FOR UPDATE""")
            .AsNoTracking().Select(row => row.Revision).SingleOrDefaultAsync(cancellationToken));
        if (revision == 0)
        {
            // The thread was removed by retention between the lookup and the lock.
            await transaction.RollbackAsync(cancellationToken);
            return SystemMessageResult.RecipientIneligible;
        }

        var existing = await FindReplayAsync(message.TenantId, message.IdempotencyKey, cancellationToken);
        if (existing is not null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return SystemMessageResult.Written;
        }

        var now = clock.GetUtcNow();
        var next = checked(revision + 1);
        Messages.Add(SystemMessage(conversationId, message.TenantId, message.Body, message.IdempotencyKey, next, now));
        try
        {
            await Conversations.Where(row => row.Id == conversationId)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(row => row.Revision, next)
                    .SetProperty(row => row.LatestActivityUtc, now), cancellationToken);
            await auth.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return SystemMessageResult.Written;
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            auth.ChangeTracker.Clear();
            return SystemMessageResult.Written;
        }
    }

    private Task<Guid?> FindThreadAsync(Guid tenantId, Guid recipientUserId, string threadKey, CancellationToken cancellationToken) =>
        Conversations.AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.RecipientUserId == recipientUserId && row.SystemThreadKey == threadKey)
            .Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(cancellationToken);

    private Task<InAppMessageRow?> FindReplayAsync(Guid tenantId, Guid idempotencyKey, CancellationToken cancellationToken) =>
        Messages.AsNoTracking().SingleOrDefaultAsync(
            row => row.TenantId == tenantId && row.AuthorUserId == SystemAuthorId && row.IdempotencyKey == idempotencyKey,
            cancellationToken);

    private async Task<bool> IsEligibleRecipientAsync(Guid tenantId, Guid recipientUserId, CancellationToken cancellationToken)
    {
        var user = await (
            from membership in auth.UserTenants
            join candidate in auth.Users.AsNoTracking() on membership.UserId equals candidate.Id
            where membership.TenantId == tenantId && candidate.Id == recipientUserId
            select candidate).SingleOrDefaultAsync(cancellationToken);
        return user is not null && user.IsEnabled && !(user.LockoutEnd > clock.GetUtcNow());
    }

    private static InAppMessageRow SystemMessage(
        Guid conversationId, Guid tenantId, string body, Guid key, long sequence, DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(), ConversationId = conversationId, TenantId = tenantId, AuthorUserId = SystemAuthorId,
            IdempotencyKey = key, Sequence = sequence, FromStaff = true, Body = body, SentAtUtc = now
        };

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
