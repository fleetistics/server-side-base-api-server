using System.Security.Cryptography;
using System.Text;
using api_server.Mfa;
using db_model.Mfa;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>The secrets and decisions of the MFA flow (spec 4.1, 4.3, 4.4): code generation, hashes, client secret, limits. Pure, no database.</summary>
public sealed class MfaPureTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
    private static readonly byte[] Key = MfaCrypto.DeriveKey("a-signing-key-for-the-tests-0123456789", null);
    private static readonly MfaOptions Options = new();

    private static MfaChallenge Challenge(Action<MfaChallenge>? change = null)
    {
        var challenge = new MfaChallenge
        {
            ChallengeIdHash = new byte[32],
            CodeHash = new byte[32],
            UserId = 1,
            KindId = MfaChallengeKind.Login,
            MethodId = MfaMethodType.Email,
            CreationDate = Now.AddMinutes(-1),
            LastSentDate = Now.AddMinutes(-1),
            ExpirationDate = Now.AddMinutes(9),
        };
        change?.Invoke(challenge);
        return challenge;
    }

    // ---- code ----------------------------------------------------------------------------

    [Fact]
    public void Codes_have_the_length_and_only_digits()
    {
        foreach (var length in new[] { 4, 6, 10 })
        {
            for (var i = 0; i < 200; i++)
            {
                var code = MfaCrypto.GenerateCode(length);
                code.Length.ShouldBe(length);
                code.All(char.IsAsciiDigit).ShouldBeTrue();
            }
        }
    }

    [Fact]
    public void Codes_keep_leading_zeros_and_use_every_digit()
    {
        // 3000 six-digit codes: the chance that none starts with 0 is 0.9^3000, i.e. never.
        var codes = Enumerable.Range(0, 3000).Select(_ => MfaCrypto.GenerateCode(6)).ToList();
        codes.ShouldContain(c => c[0] == '0');
        codes.SelectMany(c => c).Distinct().Count().ShouldBe(10);
    }

    [Theory]
    [InlineData("123456", 6, true)]
    [InlineData("012345", 6, true)]
    [InlineData("12345", 6, false)]
    [InlineData("1234567", 6, false)]
    [InlineData("12345a", 6, false)]
    [InlineData("１２３４５６", 6, false)] // fullwidth digits are not ASCII digits
    [InlineData(" 12345", 6, false)]
    [InlineData("", 6, false)]
    [InlineData(null, 6, false)]
    public void Code_format_is_exactly_the_digits(string? code, int length, bool expected) =>
        MfaCrypto.IsValidCodeFormat(code, length).ShouldBe(expected);

    // ---- code hash -----------------------------------------------------------------------

    [Fact]
    public void The_right_code_verifies_and_a_wrong_one_does_not()
    {
        var (_, challengeHash) = MfaCrypto.NewChallengeId();
        var stored = MfaCrypto.ComputeCodeHash(Key, challengeHash, "123456");

        stored.Length.ShouldBe(32);
        MfaCrypto.VerifyCode(Key, challengeHash, stored, "123456", 6).ShouldBeTrue();
        MfaCrypto.VerifyCode(Key, challengeHash, stored, "123457", 6).ShouldBeFalse();
        MfaCrypto.VerifyCode(Key, challengeHash, stored, "12345", 6).ShouldBeFalse();
        MfaCrypto.VerifyCode(Key, challengeHash, stored, null, 6).ShouldBeFalse();
        MfaCrypto.VerifyCode(Key, challengeHash, stored, "", 6).ShouldBeFalse();
    }

    [Fact]
    public void A_leading_zero_matters()
    {
        var (_, challengeHash) = MfaCrypto.NewChallengeId();
        var stored = MfaCrypto.ComputeCodeHash(Key, challengeHash, "012345");

        MfaCrypto.VerifyCode(Key, challengeHash, stored, "012345", 6).ShouldBeTrue();
        MfaCrypto.VerifyCode(Key, challengeHash, stored, "123450", 6).ShouldBeFalse();
    }

    [Fact]
    public void A_code_hash_is_bound_to_its_challenge_and_its_key()
    {
        var (_, challengeA) = MfaCrypto.NewChallengeId();
        var (_, challengeB) = MfaCrypto.NewChallengeId();
        var otherKey = MfaCrypto.DeriveKey("another-signing-key-for-the-tests-9876543210", null);

        var stored = MfaCrypto.ComputeCodeHash(Key, challengeA, "123456");

        // The same code on another challenge, or under another key, gives another hash: a row's hash cannot be moved.
        stored.ShouldNotBe(MfaCrypto.ComputeCodeHash(Key, challengeB, "123456"));
        stored.ShouldNotBe(MfaCrypto.ComputeCodeHash(otherKey, challengeA, "123456"));
        MfaCrypto.VerifyCode(Key, challengeB, stored, "123456", 6).ShouldBeFalse();
        MfaCrypto.VerifyCode(otherKey, challengeA, stored, "123456", 6).ShouldBeFalse();
    }

    // ---- key -----------------------------------------------------------------------------

    [Fact]
    public void The_key_is_derived_from_the_signing_key_and_is_not_the_signing_key()
    {
        var derived = MfaCrypto.DeriveKey("a-signing-key-for-the-tests-0123456789", null);

        derived.Length.ShouldBe(32);
        derived.ShouldBe(MfaCrypto.DeriveKey("a-signing-key-for-the-tests-0123456789", ""));
        derived.ShouldNotBe(Encoding.UTF8.GetBytes("a-signing-key-for-the-tests-0123456789"));
        derived.ShouldNotBe(MfaCrypto.DeriveKey("a-signing-key-for-the-tests-012345678X", null));
    }

    [Fact]
    public void A_configured_secret_wins_over_the_signing_key()
    {
        var key = MfaCrypto.DeriveKey("a-signing-key-for-the-tests-0123456789", "a-separate-mfa-secret");

        key.ShouldBe(Encoding.UTF8.GetBytes("a-separate-mfa-secret"));
        MfaCrypto.DeriveKey(null, "a-separate-mfa-secret").ShouldBe(key);
    }

    [Fact]
    public void Without_any_secret_there_is_no_key()
    {
        Should.Throw<InvalidOperationException>(() => MfaCrypto.DeriveKey(null, null));
        Should.Throw<InvalidOperationException>(() => MfaCrypto.DeriveKey("", ""));
    }

    // ---- challenge id and device token ---------------------------------------------------

    [Fact]
    public void A_challenge_id_hashes_back_to_what_is_stored()
    {
        var (id, hash) = MfaCrypto.NewChallengeId();

        id.Length.ShouldBe(MfaCrypto.Base64Length);
        hash.Length.ShouldBe(32);
        MfaCrypto.HashChallengeId(id).ShouldBe(hash);
        MfaCrypto.NewChallengeId().Id.ShouldNotBe(id);
    }

    [Fact]
    public void A_device_token_hashes_back_to_what_is_stored()
    {
        var (token, hash) = MfaCrypto.NewDeviceToken();

        token.Length.ShouldBe(MfaCrypto.Base64Length);
        MfaCrypto.HashDeviceToken(token).ShouldBe(hash);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")] // 44 characters
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]   // 42 characters
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA+")]  // '+' is base64, not base64url
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]  // padding
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAé")]  // not ASCII
    public void A_malformed_id_or_token_is_not_valid_and_never_throws(string? text)
    {
        MfaCrypto.HashChallengeId(text).ShouldBeNull();
        MfaCrypto.HashDeviceToken(text).ShouldBeNull();
        MfaCrypto.ParsePkceChallenge(text).ShouldBeNull();
    }

    // ---- client secret (PKCE style) ------------------------------------------------------

    // RFC 7636 appendix B: the verifier and the S256 challenge made from it.
    private const string RfcVerifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string RfcChallenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    [Fact]
    public void The_challenge_is_the_base64url_of_the_sha256_of_the_secret()
    {
        var stored = MfaCrypto.ParsePkceChallenge(RfcChallenge);

        stored.ShouldNotBeNull();
        stored.Length.ShouldBe(32);
        stored.ShouldBe(SHA256.HashData(Encoding.ASCII.GetBytes(RfcVerifier)));
        MfaCrypto.PkceMatches(stored, RfcVerifier).ShouldBeTrue();
    }

    [Fact]
    public void A_wrong_or_malformed_secret_does_not_match()
    {
        var stored = MfaCrypto.ParsePkceChallenge(RfcChallenge)!;

        MfaCrypto.PkceMatches(stored, "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXl").ShouldBeFalse(); // one character off
        MfaCrypto.PkceMatches(stored, RfcVerifier[..42]).ShouldBeFalse();
        MfaCrypto.PkceMatches(stored, RfcVerifier + "A").ShouldBeFalse();
        MfaCrypto.PkceMatches(stored, RfcChallenge).ShouldBeFalse(); // the challenge is not the secret
        MfaCrypto.PkceMatches(stored, "").ShouldBeFalse();
        MfaCrypto.PkceMatches(stored, null).ShouldBeFalse();
        MfaCrypto.PkceMatches(stored, RfcVerifier[..42] + "é").ShouldBeFalse();
    }

    // ---- masked email --------------------------------------------------------------------

    [Theory]
    [InlineData("kav@fleetistics.com", "k***@fleetistics.com")]
    [InlineData("k@fleetistics.com", "*@fleetistics.com")]
    [InlineData("ab@x.io", "a***@x.io")]
    [InlineData("first.last+tag@sub.example.org", "f***@sub.example.org")]
    public void An_email_is_masked_to_its_first_letter_and_its_domain(string email, string expected) =>
        MfaCrypto.MaskEmail(email).ShouldBe(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no-at-sign")]
    [InlineData("@fleetistics.com")]
    [InlineData("kav@")]
    public void No_usable_address_gives_no_mask(string? email) => MfaCrypto.MaskEmail(email).ShouldBeNull();

    // ---- challenge state -----------------------------------------------------------------

    [Fact]
    public void A_fresh_challenge_is_open() =>
        MfaRules.Evaluate(Challenge(), Now, Options).ShouldBe(MfaChallengeState.Open);

    [Fact]
    public void A_challenge_expires_exactly_at_its_expiration_date()
    {
        var challenge = Challenge();

        MfaRules.Evaluate(challenge, challenge.ExpirationDate.AddTicks(-1), Options).ShouldBe(MfaChallengeState.Open);
        MfaRules.Evaluate(challenge, challenge.ExpirationDate, Options).ShouldBe(MfaChallengeState.Expired);
        MfaRules.Evaluate(challenge, challenge.ExpirationDate.AddHours(1), Options).ShouldBe(MfaChallengeState.Expired);
    }

    [Fact]
    public void The_attempt_limit_is_reached_at_MaxAttempts_not_after()
    {
        // MaxAttempts is 5: attempts 1..5 are allowed (the count before the attempt is 0..4); with 5 already counted the challenge is spent.
        MfaRules.Evaluate(Challenge(c => c.Attempts = 4), Now, Options).ShouldBe(MfaChallengeState.Open);
        MfaRules.Evaluate(Challenge(c => c.Attempts = 5), Now, Options).ShouldBe(MfaChallengeState.OutOfAttempts);
        MfaRules.Evaluate(Challenge(c => c.Attempts = 9), Now, Options).ShouldBe(MfaChallengeState.OutOfAttempts);
    }

    [Fact]
    public void A_final_state_wins_over_expiry_and_attempts()
    {
        var spent = (Action<MfaChallenge>)(c => { c.Attempts = 5; c.ExpirationDate = Now.AddMinutes(-1); });

        MfaRules.Evaluate(Challenge(c => { spent(c); c.ConsumedDate = Now.AddMinutes(-2); }), Now, Options).ShouldBe(MfaChallengeState.Consumed);
        MfaRules.Evaluate(Challenge(c => { spent(c); c.InvalidatedDate = Now.AddMinutes(-2); }), Now, Options).ShouldBe(MfaChallengeState.Invalidated);
        MfaRules.Evaluate(Challenge(c => { c.ConsumedDate = Now; c.InvalidatedDate = Now; }), Now, Options).ShouldBe(MfaChallengeState.Consumed);
        MfaRules.Evaluate(Challenge(spent), Now, Options).ShouldBe(MfaChallengeState.Expired);
    }

    [Fact]
    public void The_attempt_limit_follows_the_options()
    {
        var strict = new MfaOptions { MaxAttempts = 2 };

        MfaRules.Evaluate(Challenge(c => c.Attempts = 1), Now, strict).ShouldBe(MfaChallengeState.Open);
        MfaRules.Evaluate(Challenge(c => c.Attempts = 2), Now, strict).ShouldBe(MfaChallengeState.OutOfAttempts);
    }

    // ---- resend wait and remaining time --------------------------------------------------

    [Fact]
    public void The_resend_wait_counts_down_from_the_last_send_and_rounds_up()
    {
        var challenge = Challenge(c => c.LastSentDate = Now);

        MfaRules.ResendAvailableInSeconds(challenge, Now, Options).ShouldBe(60);
        MfaRules.ResendAvailableInSeconds(challenge, Now.AddSeconds(30), Options).ShouldBe(30);
        MfaRules.ResendAvailableInSeconds(challenge, Now.AddSeconds(59.5), Options).ShouldBe(1);
        MfaRules.ResendAvailableInSeconds(challenge, Now.AddSeconds(60), Options).ShouldBe(0);
        MfaRules.ResendAvailableInSeconds(challenge, Now.AddMinutes(5), Options).ShouldBe(0);
    }

    [Fact]
    public void The_remaining_lifetime_rounds_up_and_stops_at_zero()
    {
        var challenge = Challenge(c => c.ExpirationDate = Now.AddMinutes(10));

        MfaRules.ExpiresInSeconds(challenge, Now).ShouldBe(600);
        MfaRules.ExpiresInSeconds(challenge, Now.AddSeconds(599.2)).ShouldBe(1);
        MfaRules.ExpiresInSeconds(challenge, Now.AddMinutes(10)).ShouldBe(0);
        MfaRules.ExpiresInSeconds(challenge, Now.AddMinutes(11)).ShouldBe(0);
    }

    // ---- rolling-window limits -----------------------------------------------------------

    [Fact]
    public void Under_the_limit_nothing_is_refused()
    {
        var events = Enumerable.Range(1, 9).Select(i => Now.AddMinutes(-i));

        MfaRules.RetryAfter(events, Now, MfaOptions.HourWindow, 10).ShouldBeNull();
        MfaRules.RetryAfter([], Now, MfaOptions.HourWindow, 10).ShouldBeNull();
    }

    [Fact]
    public void At_the_limit_the_wait_ends_when_the_oldest_event_leaves_the_window()
    {
        // Ten failures, the oldest 50 minutes ago: the count drops to nine in ten minutes.
        var events = Enumerable.Range(0, 10).Select(i => Now.AddMinutes(-50 + i * 5));

        MfaRules.RetryAfter(events, Now, MfaOptions.HourWindow, 10).ShouldBe(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void Over_the_limit_the_wait_is_for_the_event_that_brings_the_count_below_it()
    {
        // Twelve failures, 5, 10, ... 60 minutes ago (the 60 is exactly on the edge and not counted: eleven are in the window).
        // The count must fall from eleven to nine, so the two oldest in the window must leave; the second oldest is 50 minutes old.
        var events = Enumerable.Range(1, 12).Select(i => Now.AddMinutes(-i * 5));

        MfaRules.RetryAfter(events, Now, MfaOptions.HourWindow, 10).ShouldBe(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void Events_outside_the_window_are_not_counted_and_the_order_does_not_matter()
    {
        var events = new[] { Now.AddHours(-2), Now.AddMinutes(-1), Now.AddMinutes(-90), Now.AddMinutes(-30), Now.AddMinutes(-61) };

        MfaRules.RetryAfter(events, Now, MfaOptions.HourWindow, 3).ShouldBeNull();      // only two inside the hour
        MfaRules.RetryAfter(events, Now, MfaOptions.HourWindow, 2).ShouldBe(TimeSpan.FromMinutes(30)); // the 30-minutes-old one leaves in 30
        MfaRules.RetryAfter(events.Reverse(), Now, MfaOptions.HourWindow, 2).ShouldBe(TimeSpan.FromMinutes(30));
    }

    [Fact]
    public void The_daily_window_is_twenty_four_hours()
    {
        var events = Enumerable.Range(0, 30).Select(i => Now.AddHours(-23).AddMinutes(i));

        MfaRules.RetryAfter(events, Now, MfaOptions.DayWindow, 30).ShouldBe(TimeSpan.FromHours(1));
    }

    // ---- options -------------------------------------------------------------------------

    [Fact]
    public void The_defaults_are_the_ones_of_the_spec()
    {
        var options = new MfaOptions();

        options.Enabled.ShouldBeTrue();
        options.CodeLengthDigits.ShouldBe(6);
        options.CodeLifetime.ShouldBe(TimeSpan.FromMinutes(10));
        options.MaxAttemptsPerChallenge.ShouldBe(5);
        options.ResendCooldown.ShouldBe(TimeSpan.FromSeconds(60));
        options.SendsPerHourLimit.ShouldBe(5);
        options.FailuresPerHourLimit.ShouldBe(10);
        options.FailuresPerDayLimit.ShouldBe(30);
        options.TrustedDeviceLifetime.ShouldBe(TimeSpan.FromDays(30));
        options.EventRetention.ShouldBe(TimeSpan.FromDays(90));
    }

    [Fact]
    public void A_bad_setting_never_turns_a_limit_off()
    {
        var options = new MfaOptions
        {
            CodeLength = 0, CodeLifetimeMinutes = 0, MaxAttempts = 0, MaxSendsPerHour = -1,
            MaxFailuresPerHour = 0, MaxFailuresPerDay = 0, TrustedDeviceLifetimeDays = 0, EventRetentionDays = -5,
        };

        options.CodeLengthDigits.ShouldBe(4);
        options.CodeLifetime.ShouldBeGreaterThan(TimeSpan.Zero);
        options.MaxAttemptsPerChallenge.ShouldBe(1);
        options.SendsPerHourLimit.ShouldBe(1);
        options.FailuresPerHourLimit.ShouldBe(1);
        options.FailuresPerDayLimit.ShouldBe(1);
        options.TrustedDeviceLifetime.ShouldBeGreaterThan(TimeSpan.Zero);
        options.EventRetention.ShouldBeGreaterThan(TimeSpan.Zero);
        new MfaOptions { CodeLength = 99 }.CodeLengthDigits.ShouldBe(10);
    }
}
