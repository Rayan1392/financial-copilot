using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.Application.Authentication.TelegramMiniApp;
using FinancialCopilot.Infrastructure.Authentication;
using FinancialCopilot.Infrastructure.Authentication.TelegramMiniApp;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests.TelegramMiniApp;

/// <summary>Feature 202: Bale Mini App initData (HMAC with the bot token), options and the no-admin rule.</summary>
public sealed class BaleMiniApp202Tests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 7, 0, 0, TimeSpan.Zero);

    private static BaleInitDataValidator Validator(Action<BaleMiniAppOptions>? configure = null)
    {
        var options = new BaleMiniAppOptions { Enabled = true, BotToken = BaleInitDataTestSigner.BotToken };
        configure?.Invoke(options);
        return new BaleInitDataValidator(Options.Create(options), new FixedTime(Now));
    }

    [Fact]
    public void Valid_init_data_returns_the_signed_user_and_start_parameter()
    {
        var result = Validator().Validate(BaleInitDataTestSigner.Build(Now.AddMinutes(-5), 515151, "chat"));

        Assert.True(result.IsValid);
        Assert.Equal(515151, result.User!.TelegramUserId);
        Assert.Equal("sapio_bale", result.User.Username);
        Assert.Equal("chat", result.StartParameter);
    }

    [Fact]
    public void A_changed_or_added_field_after_signing_is_refused()
    {
        var changed = BaleInitDataTestSigner.Build(Now, tamperAfterSigning: fields => fields["user"] = "{\"id\":1}");
        var added = BaleInitDataTestSigner.Build(Now, tamperAfterSigning: fields => fields["start_param"] = "admin");

        Assert.Equal(TelegramInitDataFailure.BadSignature, Validator().Validate(changed).Failure);
        Assert.Equal(TelegramInitDataFailure.BadSignature, Validator().Validate(added).Failure);
    }

    [Fact]
    public void Data_signed_with_another_bot_token_is_refused()
    {
        var initData = BaleInitDataTestSigner.Build(Now, botToken: "999:another-bot-token");

        Assert.Equal(TelegramInitDataFailure.BadSignature, Validator().Validate(initData).Failure);
    }

    [Fact]
    public void Old_and_future_auth_dates_are_refused()
    {
        Assert.Equal(TelegramInitDataFailure.Expired, Validator().Validate(BaleInitDataTestSigner.Build(Now.AddMinutes(-61))).Failure);
        Assert.Equal(TelegramInitDataFailure.FromTheFuture, Validator().Validate(BaleInitDataTestSigner.Build(Now.AddMinutes(5))).Failure);
        Assert.True(Validator().Validate(BaleInitDataTestSigner.Build(Now.AddSeconds(60))).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("auth_date=1")]
    [InlineData("auth_date=1&hash=zz")]
    [InlineData("auth_date=1&auth_date=2&hash=00")]
    public void Malformed_init_data_is_refused(string? initData) =>
        Assert.Equal(TelegramInitDataFailure.Malformed, Validator().Validate(initData).Failure);

    [Fact]
    public void Oversized_init_data_is_refused_before_any_hashing() =>
        Assert.Equal(TelegramInitDataFailure.Malformed, Validator().Validate(new string('a', 4097)).Failure);

    [Fact]
    public void Signed_data_without_a_user_is_refused()
    {
        var initData = BaleInitDataTestSigner.Build(Now, includeUser: false);

        Assert.Equal(TelegramInitDataFailure.MissingUser, Validator().Validate(initData).Failure);
    }

    [Fact]
    public void An_empty_token_never_accepts_data()
    {
        var validator = Validator(options => options.BotToken = string.Empty);

        Assert.Equal(TelegramInitDataFailure.BadSignature, validator.Validate(BaleInitDataTestSigner.Build(Now)).Failure);
    }

    [Fact]
    public void Options_need_the_bot_token_only_when_enabled()
    {
        Assert.True(new BaleMiniAppOptions().IsValid());
        Assert.False(new BaleMiniAppOptions { Enabled = true }.IsValid());
        Assert.False(new BaleMiniAppOptions { Enabled = true, BotToken = "no-colon" }.IsValid());
        Assert.False(new BaleMiniAppOptions { Enabled = true, BotToken = "1:x", MaxInitDataAgeMinutes = 0 }.IsValid());
        Assert.True(new BaleMiniAppOptions { Enabled = true, BotToken = "1:x" }.IsValid());
    }

    [Fact]
    public void A_bale_mini_app_session_carries_only_the_user_role()
    {
        string[] assigned = ["User", "SuperAdmin", "DataAdmin"];

        Assert.Equal(["User"], OwnedIdentityService.SessionRoles(assigned, OwnedIdentityService.BaleMiniAppAuthenticationMethod));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

/// <summary>Builds Bale-style initData, signed independently of the production validator (docs.bale.ai/miniapp).</summary>
internal static class BaleInitDataTestSigner
{
    public const string BotToken = "1234567:bale-test-token";

    public static string Build(
        DateTimeOffset authDate,
        long userId = 4242,
        string? startParameter = null,
        Action<SortedDictionary<string, string>>? tamperAfterSigning = null,
        string botToken = BotToken,
        bool includeUser = true)
    {
        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["auth_date"] = authDate.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            ["query_id"] = "AAbale",
        };
        if (includeUser)
        {
            fields["user"] = $"{{\"id\":{userId},\"first_name\":\"کامران\",\"username\":\"sapio_bale\"}}";
        }
        if (startParameter is not null)
        {
            fields["start_param"] = startParameter;
        }

        var dataCheckString = string.Join('\n', fields.Select(field => $"{field.Key}={field.Value}"));
        using var secretHmac = new HMACSHA256(Encoding.UTF8.GetBytes("WebAppData"));
        var secret = secretHmac.ComputeHash(Encoding.UTF8.GetBytes(botToken));
        using var hmac = new HMACSHA256(secret);
        fields["hash"] = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(dataCheckString))).ToLowerInvariant();

        tamperAfterSigning?.Invoke(fields);
        return string.Join('&', fields.Select(field => $"{Uri.EscapeDataString(field.Key)}={Uri.EscapeDataString(field.Value)}"));
    }
}
