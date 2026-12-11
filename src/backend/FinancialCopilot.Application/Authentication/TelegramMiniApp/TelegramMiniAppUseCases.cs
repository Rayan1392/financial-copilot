using FinancialCopilot.Application.Authentication.TahlilApp;

namespace FinancialCopilot.Application.Authentication.TelegramMiniApp;

public enum TelegramMiniAppSignInOutcome
{
    Succeeded,
    Disabled,
    Invalid,
    NotLinked,
    AccountDisabled
}

public sealed record TelegramMiniAppSignInRequest(string? InitData, string? PresentedRefreshToken, string CorrelationId);

public sealed record TelegramMiniAppSignInResult(
    TelegramMiniAppSignInOutcome Outcome,
    AuthenticatedSessionTokens? Session = null,
    TelegramInitDataFailure? Failure = null,
    string? StartParameter = null);

/// <summary>
/// Feature 200 FR-1: signs a Telegram Mini App user in when their Telegram account is already linked to a Sapio account.
/// A Telegram user without a link never gets a new account (registration stays with TahlilApp).
/// </summary>
public sealed class TelegramMiniAppSignInUseCase(
    ITelegramInitDataValidator validator,
    ITelegramIdentityLinkReader links,
    ITelegramMiniAppSessionIssuer sessions,
    TelegramMiniAppPolicy policy)
{
    public async Task<TelegramMiniAppSignInResult> ExecuteAsync(
        TelegramMiniAppSignInRequest request,
        CancellationToken cancellationToken)
    {
        if (!policy.Enabled)
        {
            return new TelegramMiniAppSignInResult(TelegramMiniAppSignInOutcome.Disabled);
        }

        var validation = validator.Validate(request.InitData);
        if (!validation.IsValid)
        {
            return new TelegramMiniAppSignInResult(TelegramMiniAppSignInOutcome.Invalid, Failure: validation.Failure);
        }

        var actor = await links.ResolveActorAsync(validation.User!.TelegramUserId, cancellationToken);
        if (actor is null)
        {
            return new TelegramMiniAppSignInResult(TelegramMiniAppSignInOutcome.NotLinked);
        }

        var session = await sessions.IssueAsync(
            actor.UserId ?? actor.ActorId,
            actor.TenantId,
            request.PresentedRefreshToken,
            cancellationToken);
        return session is null
            ? new TelegramMiniAppSignInResult(TelegramMiniAppSignInOutcome.AccountDisabled)
            : new TelegramMiniAppSignInResult(
                TelegramMiniAppSignInOutcome.Succeeded,
                session,
                StartParameter: validation.StartParameter);
    }
}

public enum TelegramMiniAppLinkOutcome
{
    Linked,
    AlreadyLinked,
    Conflict,
    Disabled,
    Invalid
}

public sealed record TelegramMiniAppLinkResult(
    TelegramMiniAppLinkOutcome Outcome,
    TelegramLinkView? Link = null,
    bool? AllowsWriteToPrivateMessages = null);

/// <summary>
/// Feature 200 FR-5: links the Telegram user who opened the Mini App to the signed-in account, with the same conflict
/// rules as the bot flow. The signed initData proves the Telegram identity, so no bot deep link is needed.
/// </summary>
public sealed class TelegramMiniAppLinkUseCase(
    ITelegramInitDataValidator validator,
    ITelegramMiniAppLinker linker,
    TelegramMiniAppPolicy policy)
{
    public async Task<TelegramMiniAppLinkResult> ExecuteAsync(
        CurrentActor actor,
        string? initData,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (!policy.Enabled)
        {
            return new TelegramMiniAppLinkResult(TelegramMiniAppLinkOutcome.Disabled);
        }

        var validation = validator.Validate(initData);
        if (!validation.IsValid)
        {
            return new TelegramMiniAppLinkResult(TelegramMiniAppLinkOutcome.Invalid);
        }

        var user = validation.User!;
        // A Mini App opened from the bot belongs to the user's private chat with the bot, whose chat id is the user id.
        var result = await linker.LinkFromMiniAppAsync(
            actor,
            new TelegramIdentity(user.TelegramUserId, user.TelegramUserId, user.Username),
            correlationId,
            cancellationToken);
        var outcome = result.Outcome switch
        {
            TelegramLinkOutcome.Linked => TelegramMiniAppLinkOutcome.Linked,
            TelegramLinkOutcome.AlreadyLinked => TelegramMiniAppLinkOutcome.AlreadyLinked,
            TelegramLinkOutcome.Conflict => TelegramMiniAppLinkOutcome.Conflict,
            _ => TelegramMiniAppLinkOutcome.Invalid
        };
        return new TelegramMiniAppLinkResult(outcome, result.Link, user.AllowsWriteToPrivateMessages);
    }
}
