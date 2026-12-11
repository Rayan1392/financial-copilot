using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.Authentication.TahlilApp;
using FinancialCopilot.Application.Authentication.TelegramMiniApp;
using FinancialCopilot.Infrastructure.Authentication;
using FinancialCopilot.Infrastructure.Authentication.TelegramMiniApp;
using FinancialCopilot.Application.AI.ProductGuide;
using FinancialCopilot.Application.Telegram;
using Microsoft.Extensions.Options;
using Org.BouncyCastle.Crypto.Parameters;

namespace FinancialCopilot.UnitTests.TelegramMiniApp;

/// <summary>Feature 200: Telegram Mini App initData validation, role rule and use cases.</summary>
public sealed class TelegramMiniApp200Tests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 20, 0, 0, TimeSpan.Zero);

    private static TelegramInitDataValidator Validator(Action<TelegramMiniAppOptions>? configure = null)
    {
        var options = new TelegramMiniAppOptions
        {
            Enabled = true,
            BotId = TelegramInitDataTestSigner.BotId,
            PublicKeyHex = TelegramInitDataTestSigner.PublicKeyHex
        };
        configure?.Invoke(options);
        return new TelegramInitDataValidator(Options.Create(options), new FixedTime(Now));
    }

    [Fact]
    public void Valid_init_data_returns_the_signed_user_and_start_parameter()
    {
        var result = Validator().Validate(TelegramInitDataTestSigner.Build(Now.AddMinutes(-5), 777, "chat"));

        Assert.True(result.IsValid);
        Assert.Equal(777, result.User!.TelegramUserId);
        Assert.Equal("sapio_user", result.User.Username);
        Assert.True(result.User.AllowsWriteToPrivateMessages);
        Assert.Equal("chat", result.StartParameter);
    }

    [Fact]
    public void A_changed_field_after_signing_is_refused()
    {
        var initData = TelegramInitDataTestSigner.Build(
            Now.AddMinutes(-1),
            tamperAfterSigning: fields => fields["user"] = "{\"id\":1,\"first_name\":\"x\"}");

        Assert.Equal(TelegramInitDataFailure.BadSignature, Validator().Validate(initData).Failure);
    }

    [Fact]
    public void An_added_field_after_signing_is_refused()
    {
        var initData = TelegramInitDataTestSigner.Build(
            Now.AddMinutes(-1),
            tamperAfterSigning: fields => fields["start_param"] = "admin");

        Assert.Equal(TelegramInitDataFailure.BadSignature, Validator().Validate(initData).Failure);
    }

    [Fact]
    public void Another_bot_or_key_is_refused()
    {
        var otherBot = TelegramInitDataTestSigner.Build(Now.AddMinutes(-1), botId: 1234);
        var otherKey = TelegramInitDataTestSigner.Build(
            Now.AddMinutes(-1),
            key: new Ed25519PrivateKeyParameters(Enumerable.Repeat((byte)9, 32).ToArray()));

        Assert.Equal(TelegramInitDataFailure.BadSignature, Validator().Validate(otherBot).Failure);
        Assert.Equal(TelegramInitDataFailure.BadSignature, Validator().Validate(otherKey).Failure);
    }

    [Fact]
    public void Old_or_future_auth_date_is_refused()
    {
        Assert.Equal(
            TelegramInitDataFailure.Expired,
            Validator().Validate(TelegramInitDataTestSigner.Build(Now.AddMinutes(-61))).Failure);
        Assert.True(Validator().Validate(TelegramInitDataTestSigner.Build(Now.AddMinutes(-59))).IsValid);
        Assert.Equal(
            TelegramInitDataFailure.FromTheFuture,
            Validator().Validate(TelegramInitDataTestSigner.Build(Now.AddMinutes(5))).Failure);
        Assert.Equal(
            TelegramInitDataFailure.Expired,
            Validator(options => options.MaxInitDataAgeMinutes = 10).Validate(TelegramInitDataTestSigner.Build(Now.AddMinutes(-11))).Failure);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-query")]
    [InlineData("auth_date=1&auth_date=2&signature=abc")]
    [InlineData("auth_date=1765483200&hash=abc")]
    [InlineData("auth_date=1765483200&signature=***")]
    public void Malformed_input_is_refused(string? initData) =>
        Assert.Equal(TelegramInitDataFailure.Malformed, Validator().Validate(initData).Failure);

    [Fact]
    public void Oversized_input_is_refused_before_parsing() =>
        Assert.Equal(
            TelegramInitDataFailure.Malformed,
            Validator().Validate(new string('a', TelegramInitDataValidator.MaximumInitDataLength + 1)).Failure);

    [Fact]
    public void Duplicate_signed_keys_are_refused()
    {
        var initData = TelegramInitDataTestSigner.Build(Now.AddMinutes(-1));
        Assert.Equal(TelegramInitDataFailure.Malformed, Validator().Validate(initData + "&chat_type=group").Failure);
    }

    [Fact]
    public void Options_are_checked_only_when_enabled()
    {
        Assert.True(new TelegramMiniAppOptions().IsValid());
        Assert.False(new TelegramMiniAppOptions { Enabled = true }.IsValid());
        Assert.True(new TelegramMiniAppOptions { Enabled = true, BotId = 1 }.IsValid());
        Assert.False(new TelegramMiniAppOptions { Enabled = true, BotId = 1, PublicKeyHex = "xyz" }.IsValid());
    }

    [Fact]
    public void Telegram_sessions_never_carry_admin_roles()
    {
        string[] assigned = ["User", "SuperAdmin", "DataAdmin"];

        Assert.Equal(["User"], OwnedIdentityService.SessionRoles(assigned, OwnedIdentityService.TelegramMiniAppAuthenticationMethod));
        Assert.Equal(assigned, OwnedIdentityService.SessionRoles(assigned, OwnedIdentityService.PasswordAuthenticationMethod));
        Assert.Equal(assigned, OwnedIdentityService.SessionRoles(assigned, OwnedIdentityService.TahlilAppAuthenticationMethod));
    }

    [Fact]
    public async Task Sign_in_issues_a_session_only_for_a_linked_telegram_user()
    {
        var userId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var links = new FakeLinks { [4242] = new CurrentActor(ActorType.User, userId, tenantId, AuthenticationMode.WebAppUser, UserId: userId) };
        var sessions = new FakeSessions();
        var useCase = new TelegramMiniAppSignInUseCase(Validator(), links, sessions, new TelegramMiniAppPolicy(true));

        var linked = await useCase.ExecuteAsync(new(TelegramInitDataTestSigner.Build(Now, 4242, "chat"), null, "c1"), CancellationToken.None);
        var unlinked = await useCase.ExecuteAsync(new(TelegramInitDataTestSigner.Build(Now, 5555), null, "c2"), CancellationToken.None);
        var invalid = await useCase.ExecuteAsync(new("auth_date=1", null, "c3"), CancellationToken.None);

        Assert.Equal(TelegramMiniAppSignInOutcome.Succeeded, linked.Outcome);
        Assert.Equal(userId, linked.Session!.UserId);
        Assert.Equal("chat", linked.StartParameter);
        Assert.Equal([(userId, tenantId)], sessions.Issued);
        Assert.Equal(TelegramMiniAppSignInOutcome.NotLinked, unlinked.Outcome);
        Assert.Null(unlinked.Session);
        Assert.Equal(TelegramMiniAppSignInOutcome.Invalid, invalid.Outcome);
    }

    [Fact]
    public async Task Sign_in_reports_a_disabled_account_and_a_disabled_switch()
    {
        var userId = Guid.NewGuid();
        var links = new FakeLinks { [4242] = new CurrentActor(ActorType.User, userId, Guid.NewGuid(), AuthenticationMode.WebAppUser, UserId: userId) };
        var initData = TelegramInitDataTestSigner.Build(Now, 4242);

        var disabledAccount = await new TelegramMiniAppSignInUseCase(Validator(), links, new FakeSessions { Disabled = true }, new TelegramMiniAppPolicy(true))
            .ExecuteAsync(new(initData, null, "c"), CancellationToken.None);
        var switchedOff = await new TelegramMiniAppSignInUseCase(Validator(), links, new FakeSessions(), new TelegramMiniAppPolicy(false))
            .ExecuteAsync(new(initData, null, "c"), CancellationToken.None);

        Assert.Equal(TelegramMiniAppSignInOutcome.AccountDisabled, disabledAccount.Outcome);
        Assert.Equal(TelegramMiniAppSignInOutcome.Disabled, switchedOff.Outcome);
    }

    [Fact]
    public async Task Link_uses_the_signed_telegram_identity_with_chat_id_equal_to_user_id()
    {
        var linker = new FakeLinker();
        var actor = new CurrentActor(ActorType.User, Guid.NewGuid(), Guid.NewGuid(), AuthenticationMode.WebAppUser);
        var useCase = new TelegramMiniAppLinkUseCase(Validator(), linker, new TelegramMiniAppPolicy(true));

        var result = await useCase.ExecuteAsync(actor, TelegramInitDataTestSigner.Build(Now, 9001), "c", CancellationToken.None);
        var invalid = await useCase.ExecuteAsync(actor, "x=1", "c", CancellationToken.None);

        Assert.Equal(TelegramMiniAppLinkOutcome.Linked, result.Outcome);
        Assert.True(result.AllowsWriteToPrivateMessages);
        Assert.Equal(new TelegramIdentity(9001, 9001, "sapio_user"), linker.Identity);
        Assert.Equal(TelegramMiniAppLinkOutcome.Invalid, invalid.Outcome);
    }

    [Fact]
    public void Guide_lists_the_mini_app_section_only_while_the_switch_is_on()
    {
        var catalog = AskableQuestionCatalog183Tests.CatalogWithEverythingOn();
        var off = new ProductGuideDocument(catalog).Read();
        var on = new ProductGuideDocument(catalog, telegramMiniApp: new TelegramMiniAppPolicy(true)).Read();

        Assert.DoesNotContain(off.Sections, section => section.Id == "telegram-mini-app");
        var section = Assert.Single(on.Sections, section => section.Id == "telegram-mini-app");
        Assert.All(section.Places, place => Assert.True(ProductGuideRoutes.IsKnown(place.Path)));
        Assert.Contains(section.Steps, step => step.Contains("تحلیل‌اپ بخرید", StringComparison.Ordinal));
    }

    [Fact]
    public void Bot_start_text_names_the_mini_app_only_while_the_switch_is_on()
    {
        var catalog = AskableQuestionCatalog183Tests.CatalogWithEverythingOn().Read();

        Assert.DoesNotContain(TelegramAskableQuestionMessages.MiniAppLine, TelegramAskableQuestionMessages.Catalog(catalog, linked: true).Text);
        Assert.Contains(TelegramAskableQuestionMessages.MiniAppLine, TelegramAskableQuestionMessages.Catalog(catalog, linked: false, miniAppEnabled: true).Text);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeLinks : Dictionary<long, CurrentActor>, ITelegramIdentityLinkReader
    {
        public Task<TelegramLinkView?> GetCurrentAsync(CurrentActor actor, CancellationToken cancellationToken) =>
            Task.FromResult<TelegramLinkView?>(null);

        public Task<CurrentActor?> ResolveActorAsync(long telegramUserId, CancellationToken cancellationToken) =>
            Task.FromResult(TryGetValue(telegramUserId, out var actor) ? actor : null);
    }

    private sealed class FakeSessions : ITelegramMiniAppSessionIssuer
    {
        public bool Disabled { get; init; }
        public List<(Guid UserId, Guid TenantId)> Issued { get; } = [];

        public Task<AuthenticatedSessionTokens?> IssueAsync(Guid userId, Guid tenantId, string? presentedRefreshToken, CancellationToken cancellationToken)
        {
            if (Disabled) return Task.FromResult<AuthenticatedSessionTokens?>(null);
            Issued.Add((userId, tenantId));
            return Task.FromResult<AuthenticatedSessionTokens?>(new AuthenticatedSessionTokens(
                "access", Now.AddMinutes(15), "refresh", Now.AddDays(30), userId, tenantId, null, ["User"], []));
        }
    }

    private sealed class FakeLinker : ITelegramMiniAppLinker
    {
        public TelegramIdentity? Identity { get; private set; }

        public Task<TelegramLinkResult> LinkFromMiniAppAsync(CurrentActor actor, TelegramIdentity telegramIdentity, string correlationId, CancellationToken cancellationToken)
        {
            Identity = telegramIdentity;
            return Task.FromResult(new TelegramLinkResult(
                TelegramLinkOutcome.Linked,
                new TelegramLinkView(telegramIdentity.TelegramUserId, telegramIdentity.TelegramChatId, telegramIdentity.Username, Now, Now)));
        }
    }
}
