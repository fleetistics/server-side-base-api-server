using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using api_server.Auth;
using api_server.Mfa;
using db_model.Companies;
using db_model.Mfa;
using db_model.UserManagement;
using exs.modelCommons.UserManagement;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// Email MFA end to end (spec 4 and 8): the real host over PostgreSQL, with a fake code sender that keeps the codes. The seeded test user has
/// MFA switched on in the tests that need it; the others check that nothing changes for users without it.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MfaApiTests : IAsyncLifetime
{
    // A client secret is 32 random bytes in base64url (43 characters), like a challenge id.
    private const string Secret = "AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA";
    private const string OtherSecret = "ZWZnaGlqa2xtbm9wcXJzdHV2d3h5ent8fX5_gIGCg4Q";
    private const string GoodPassword = "Correct-horse-battery-9";
    private const string CookieVerify = "/api/auth_cookie/mfa/verify";
    private const string AppVerify = "/api/auth/mfa/verify";

    private readonly ApiFixture _fixture;

    public MfaApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // ---- helpers --------------------------------------------------------------------------------

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Pkce(string secret) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(secret)));

    private HttpClient NewClient(bool cookies = true) =>
        _fixture.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = cookies });

    private Task Flag(bool mfa = true, bool verified = true) => _fixture.QueryDbAsync(async db =>
    {
        await db.Set<User>().Where(u => u.Id == _fixture.TestUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IsMfaEnabled, mfa).SetProperty(u => u.IsEmailVerified, verified));
        return 0;
    });

    private static Task<HttpResponseMessage> PortalLogin(HttpClient client, string? secret = Secret, string password = ApiFixture.TestPassword, string userName = ApiFixture.TestUserName) =>
        client.PostAsJsonAsync("/api/auth_cookie/portal_login",
            new { UserName = userName, Password = password, PkceChallenge = secret is null ? null : Pkce(secret) });

    private static Task<HttpResponseMessage> AppLogin(HttpClient client, string? secret = Secret, string? deviceToken = null, string path = "/api/auth/app_login") =>
        client.PostAsJsonAsync(path,
            new { UserName = ApiFixture.TestUserName, Password = ApiFixture.TestPassword, PkceChallenge = secret is null ? null : Pkce(secret), TrustedDeviceToken = deviceToken });

    private static Task<HttpResponseMessage> Verify(HttpClient client, string challengeId, string code, string secret = Secret, bool remember = false, string path = CookieVerify) =>
        client.PostAsJsonAsync(path, new { ChallengeId = challengeId, Code = code, Secret = secret, RememberDevice = remember });

    private static Task<HttpResponseMessage> Resend(HttpClient client, string challengeId, string secret = Secret, string path = "/api/auth_cookie/mfa/resend") =>
        client.PostAsJsonAsync(path, new { ChallengeId = challengeId, Secret = secret });

    private static async Task<JsonElement> Json(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();

    private static JsonElement? Prop(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        foreach (var p in element.EnumerateObject())
        {
            if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return p.Value;
        }
        return null;
    }

    private static string? Str(JsonElement element, string name) => Prop(element, name)?.ToString();

    /// <summary>Status, reason code and sentence of an error: everything the caller can see apart from the trace id.</summary>
    private static async Task<(HttpStatusCode Status, string? Code, string? Detail)> Error(HttpResponseMessage response)
    {
        var body = await Json(response);
        return (response.StatusCode, Str(body, "code"), Str(body, "detail"));
    }

    private string LatestCode() => _fixture.MfaCodes.LatestFor(_fixture.TestUserId)!;

    private static string WrongCodeFor(string code) => code == "000000" ? "000001" : "000000";

    /// <summary>Logs in with the right password and returns the challenge id of the 202.</summary>
    private async Task<string> StartAsync(HttpClient client, string secret = Secret)
    {
        var response = await PortalLogin(client, secret);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        return Str(await Json(response), "ChallengeId")!;
    }

    private static IEnumerable<string> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];

    private static string? CookieValue(HttpResponseMessage response, string name) =>
        SetCookies(response).Where(c => c.StartsWith(name + "=")).Select(c => c[(name.Length + 1)..].Split(';')[0]).FirstOrDefault();

    private Task<int> CountAsync<T>() where T : class => _fixture.QueryDbAsync(db => db.Set<T>().CountAsync());

    private Task<int> SessionCountAsync(short status) => _fixture.QueryDbAsync(db => db.Set<UserSession>().CountAsync(s => s.StatusId == status));

    private Task<int> EventCountAsync(short type) => _fixture.QueryDbAsync(db => db.Set<MfaEvent>().CountAsync(e => e.TypeId == type));

    private Task<User> GetUserAsync(int id) => _fixture.QueryDbAsync(db => db.Set<User>().AsNoTracking().SingleAsync(u => u.Id == id));

    /// <summary>Runs a set-based update on a table, for moving dates around and the like.</summary>
    private Task Change<T>(Func<DbSet<T>, Task> change) where T : class => _fixture.QueryDbAsync(async db => { await change(db.Set<T>()); return 0; });

    private Task BackdateLastSent() =>
        Change<MfaChallenge>(set => set.ExecuteUpdateAsync(s => s.SetProperty(c => c.LastSentDate, DateTime.UtcNow.AddMinutes(-5))));

    private static HttpClient Bearer(HttpClient client, string accessToken)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    /// <summary>A client signed in as the seeded user, who must not have MFA on yet.</summary>
    private async Task<(HttpClient Client, string SessionId)> SignedInAsync()
    {
        var client = NewClient();
        var (token, sid) = await _fixture.LoginAsync(client);
        return (Bearer(client, token), sid);
    }

    /// <summary>Signs a user who has MFA on in, through the code, and returns a client with the bearer token.</summary>
    private async Task<HttpClient> SignInWithCodeAsync(string userName, string password, int userId)
    {
        var client = NewClient();
        var login = await PortalLogin(client, Secret, password, userName);
        login.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var verified = await Verify(client, Str(await Json(login), "ChallengeId")!, _fixture.MfaCodes.LatestFor(userId)!);
        verified.StatusCode.ShouldBe(HttpStatusCode.OK);
        return Bearer(client, Str(await Json(verified), "AccessToken")!);
    }

    private Task<int> AddUserAsync(string userName, string email, string password) =>
        _fixture.QueryDbAsync(async db =>
        {
            var user = new User
            {
                CompanyId = CompanyConsts.PublicCompanyId, UserName = userName, DisplayName = userName, FirstName = userName,
                Password = new PasswordHasher().Hash(password), Email = email, StatusId = UserStatus.Active,
            };
            db.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });

    // ---- login: who is asked -------------------------------------------------------------------

    [Fact]
    public async Task Flagged_user_gets_202_with_the_challenge_and_no_cookie_or_token()
    {
        await Flag();

        var response = await PortalLogin(NewClient());

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        SetCookies(response).ShouldBeEmpty();
        var body = await Json(response);
        Str(body, "MfaRequired").ShouldBe("True");
        Str(body, "Method").ShouldBe("email");
        Str(body, "ChallengeId")!.Length.ShouldBe(43);
        Str(body, "MaskedEmail").ShouldEndWith("@example.test");
        Str(body, "MaskedEmail").ShouldNotContain("test.user");
        int.Parse(Str(body, "ExpiresInSeconds")!).ShouldBeInRange(1, 600);
        Prop(body, "AccessToken").ShouldBeNull();
        LatestCode().ShouldMatch("^[0-9]{6}$");
        (await SessionCountAsync(UserSessionStatus.Active)).ShouldBe(0);
    }

    [Fact]
    public async Task User_without_the_flag_logs_in_as_before_even_with_a_PkceChallenge()
    {
        var plain = await PortalLogin(NewClient(), secret: null);
        plain.StatusCode.ShouldBe(HttpStatusCode.OK);
        SetCookies(plain).ShouldNotBeEmpty();

        (await PortalLogin(NewClient())).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await CountAsync<MfaChallenge>()).ShouldBe(0);
    }

    [Fact]
    public async Task Flag_is_ignored_while_Mfa_Enabled_is_off()
    {
        await Flag();
        await using var factory = _fixture.WithWebHostBuilder(b => b.UseSetting("Mfa:Enabled", "false"));

        (await PortalLogin(factory.CreateClient(), secret: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Flagged_user_with_no_usable_PkceChallenge_gets_400_and_no_challenge()
    {
        await Flag();

        var missing = await PortalLogin(NewClient(), secret: null);
        (await Error(missing)).Code.ShouldBe("mfa_pkce_required");
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var malformed = await NewClient().PostAsJsonAsync("/api/auth_cookie/portal_login",
            new { UserName = ApiFixture.TestUserName, Password = ApiFixture.TestPassword, PkceChallenge = "not-a-challenge" });
        malformed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CountAsync<MfaChallenge>()).ShouldBe(0);
        _fixture.MfaCodes.CodesFor(_fixture.TestUserId).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_wrong_password_is_401_before_anything_about_MFA_shows()
    {
        await Flag();

        var response = await PortalLogin(NewClient(), secret: null, password: "wrong-password");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CountAsync<MfaChallenge>()).ShouldBe(0);
    }

    [Fact]
    public async Task app_auto_login_follows_the_same_rule()
    {
        await Flag();

        var response = await AppLogin(NewClient(cookies: false), path: "/api/auth/app_auto_login");

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await SessionCountAsync(UserSessionStatus.Active)).ShouldBe(0);
    }

    // ---- verify --------------------------------------------------------------------------------

    [Fact]
    public async Task Right_code_gives_a_session_and_cannot_be_used_twice()
    {
        await Flag();
        var client = NewClient();
        var id = await StartAsync(client);
        var code = LatestCode();

        var first = await Verify(client, id, code);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        SetCookies(first).ShouldNotBeEmpty();
        var body = await Json(first);
        Str(body, "AccessToken").ShouldNotBeNullOrWhiteSpace();
        Str(Prop(body, "UserSessionInfo")!.Value, "UserId").ShouldBe(_fixture.TestUserId.ToString());
        (await SessionCountAsync(UserSessionStatus.Active)).ShouldBe(1);

        var second = await Verify(client, id, code);
        second.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SessionCountAsync(UserSessionStatus.Active)).ShouldBe(1);
    }

    [Fact]
    public async Task Wrong_secret_wrong_challenge_and_wrong_code_are_the_same_401()
    {
        await Flag();
        var client = NewClient();
        var id = await StartAsync(client);
        var code = LatestCode();

        var wrongSecret = await Error(await Verify(client, id, code, secret: OtherSecret));
        var wrongChallenge = await Error(await Verify(client, Base64Url(RandomNumberGenerator.GetBytes(32)), code));
        var wrongCode = await Error(await Verify(client, id, WrongCodeFor(code)));

        wrongSecret.Status.ShouldBe(HttpStatusCode.Unauthorized);
        wrongSecret.Code.ShouldBe("mfa_invalid");
        wrongChallenge.ShouldBe(wrongSecret);
        wrongCode.ShouldBe(wrongSecret);
        (await SessionCountAsync(UserSessionStatus.Active)).ShouldBe(0);
    }

    [Fact]
    public async Task After_the_fifth_wrong_code_even_the_right_one_fails()
    {
        await Flag();
        var client = NewClient();
        var id = await StartAsync(client);
        var code = LatestCode();

        for (var i = 0; i < 5; i++)
        {
            (await Verify(client, id, WrongCodeFor(code))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }
        (await Verify(client, id, code)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        (await SessionCountAsync(UserSessionStatus.Active)).ShouldBe(0);
        var challenge = await _fixture.QueryDbAsync(db => db.Set<MfaChallenge>().AsNoTracking().SingleAsync());
        challenge.InvalidatedDate.ShouldNotBeNull();
        (await EventCountAsync(MfaEventType.Locked)).ShouldBe(1);
    }

    [Fact]
    public async Task An_expired_challenge_fails()
    {
        await Flag();
        var client = NewClient();
        var id = await StartAsync(client);
        var code = LatestCode();
        await Change<MfaChallenge>(set => set.ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpirationDate, DateTime.UtcNow.AddMinutes(-1))));

        (await Verify(client, id, code)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_newer_login_replaces_the_earlier_challenge()
    {
        await Flag();
        var client = NewClient();
        var first = await StartAsync(client);
        var firstCode = LatestCode();
        var second = await StartAsync(client);
        var secondCode = LatestCode();

        (await Verify(client, first, firstCode)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Verify(client, second, secondCode)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_user_who_is_no_longer_active_cannot_finish_the_login()
    {
        await Flag();
        var client = NewClient();
        var id = await StartAsync(client);
        var code = LatestCode();
        await Change<User>(set => set.Where(u => u.Id == _fixture.TestUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.StatusId, UserStatus.Suspended)));

        (await Verify(client, id, code)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SessionCountAsync(UserSessionStatus.Active)).ShouldBe(0);
    }

    [Fact]
    public async Task Parallel_verifies_with_the_right_code_let_exactly_one_in()
    {
        await Flag();
        var client = NewClient();
        var id = await StartAsync(client);
        var code = LatestCode();

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Verify(client, id, code)));

        results.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        results.Count(r => r.StatusCode == HttpStatusCode.Unauthorized).ShouldBe(3);
        (await SessionCountAsync(UserSessionStatus.Active)).ShouldBe(1);
    }

    [Fact]
    public async Task Too_many_wrong_codes_in_total_answer_429_with_RetryAfterSeconds()
    {
        await Flag();
        var client = NewClient();
        for (var challenge = 0; challenge < 2; challenge++)
        {
            var id = await StartAsync(client);
            var code = LatestCode();
            for (var i = 0; i < 5; i++)
            {
                (await Verify(client, id, WrongCodeFor(code))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            }
        }
        var last = await StartAsync(client);

        var limited = await Verify(client, last, LatestCode());

        limited.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        var body = await Json(limited);
        Str(body, "code").ShouldBe("mfa_too_many_attempts");
        int.Parse(Str(body, "RetryAfterSeconds")!).ShouldBeGreaterThan(0);
    }

    // ---- resend --------------------------------------------------------------------------------

    [Fact]
    public async Task Resend_inside_the_cooldown_is_429_and_afterwards_the_new_code_replaces_the_old()
    {
        await Flag();
        var client = NewClient();
        var id = await StartAsync(client);
        var oldCode = LatestCode();

        var tooSoon = await Resend(client, id);
        tooSoon.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        var body = await Json(tooSoon);
        Str(body, "code").ShouldBe("mfa_resend_cooldown");
        int.Parse(Str(body, "ResendAvailableInSeconds")!).ShouldBeGreaterThan(0);
        _fixture.MfaCodes.CodesFor(_fixture.TestUserId).Count.ShouldBe(1);

        await BackdateLastSent();
        var resent = await Resend(client, id);
        resent.StatusCode.ShouldBe(HttpStatusCode.OK);
        int.Parse(Str(await Json(resent), "ExpiresInSeconds")!).ShouldBeGreaterThan(0);
        var newCode = LatestCode();
        newCode.ShouldNotBe(oldCode);

        (await Verify(client, id, oldCode)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Verify(client, id, newCode)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Resend_does_not_give_the_challenge_its_attempts_back()
    {
        await Flag();
        var client = NewClient();
        var id = await StartAsync(client);
        for (var i = 0; i < 3; i++)
        {
            await Verify(client, id, WrongCodeFor(LatestCode()));
        }
        await BackdateLastSent();
        (await Resend(client, id)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await _fixture.QueryDbAsync(db => db.Set<MfaChallenge>().AsNoTracking().SingleAsync())).Attempts.ShouldBe((short)3);
    }

    [Fact]
    public async Task Resend_with_a_wrong_secret_or_challenge_is_the_uniform_401()
    {
        await Flag();
        var client = NewClient();
        var id = await StartAsync(client);

        (await Error(await Resend(client, id, OtherSecret))).Code.ShouldBe("mfa_invalid");
        (await Error(await Resend(client, "A".PadRight(43, 'A')))).Code.ShouldBe("mfa_invalid");
        // The wrong secret was a failed attempt like a wrong code.
        (await EventCountAsync(MfaEventType.CodeFailed)).ShouldBe(1);
    }

    [Fact]
    public async Task The_hourly_send_limit_is_429_and_leaves_the_open_challenge_usable()
    {
        await Flag();
        var client = NewClient();
        var id = "";
        for (var i = 0; i < 5; i++)
        {
            id = await StartAsync(client);
        }
        var code = LatestCode();

        var limited = await PortalLogin(client);

        limited.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        var body = await Json(limited);
        Str(body, "code").ShouldBe("mfa_send_limited");
        int.Parse(Str(body, "RetryAfterSeconds")!).ShouldBeGreaterThan(0);
        _fixture.MfaCodes.CodesFor(_fixture.TestUserId).Count.ShouldBe(5);
        (await Verify(client, id, code)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---- sending fails -------------------------------------------------------------------------

    [Fact]
    public async Task When_the_email_cannot_be_queued_login_is_503_and_no_challenge_is_left()
    {
        await Flag();
        _fixture.MfaCodes.Result = MfaSendResult.Unavailable;

        var response = await PortalLogin(NewClient());

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await Error(response)).Code.ShouldBe("mfa_send_failed");
        (await CountAsync<MfaChallenge>()).ShouldBe(0);
        (await EventCountAsync(MfaEventType.SendFailed)).ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_resend_leaves_the_old_code_working()
    {
        await Flag();
        var client = NewClient();
        var id = await StartAsync(client);
        var code = LatestCode();
        await BackdateLastSent();
        _fixture.MfaCodes.Result = MfaSendResult.Unavailable;

        (await Resend(client, id)).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);

        _fixture.MfaCodes.Result = MfaSendResult.Queued;
        (await Verify(client, id, code)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---- trusted devices -----------------------------------------------------------------------

    private static HttpRequestMessage PortalLoginWithCookie(string trustedToken) =>
        new(HttpMethod.Post, "/api/auth_cookie/portal_login")
        {
            Content = JsonContent.Create(new { UserName = ApiFixture.TestUserName, Password = ApiFixture.TestPassword, PkceChallenge = Pkce(Secret) }),
            Headers = { { "Cookie", $"mf_td={trustedToken}" } },
        };

    [Fact]
    public async Task A_trusted_browser_skips_the_code_and_its_cookie_is_replaced_on_every_use()
    {
        await Flag();
        var client = NewClient();
        var id = await StartAsync(client);
        var verified = await Verify(client, id, LatestCode(), remember: true);
        verified.StatusCode.ShouldBe(HttpStatusCode.OK);
        var token = CookieValue(verified, "mf_td");
        token.ShouldNotBeNullOrWhiteSpace();
        var cookie = SetCookies(verified).Single(c => c.StartsWith("mf_td=")).ToLowerInvariant();
        cookie.ShouldContain("httponly");
        cookie.ShouldContain("path=/api/auth_cookie");

        // The same browser logs in again: no code, and the token is replaced.
        var again = await PortalLogin(client, secret: null);
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rotated = CookieValue(again, "mf_td");
        rotated.ShouldNotBeNullOrWhiteSpace();
        rotated.ShouldNotBe(token);

        // The replaced token is dead.
        (await NewClient(cookies: false).SendAsync(PortalLoginWithCookie(token!))).StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task An_expired_or_revoked_trusted_device_asks_for_a_code_again()
    {
        await Flag();
        var client = NewClient();
        await Verify(client, await StartAsync(client), LatestCode(), remember: true);

        await Change<MfaTrustedDevice>(set => set.ExecuteUpdateAsync(s => s.SetProperty(d => d.ExpirationDate, DateTime.UtcNow.AddMinutes(-1))));
        (await PortalLogin(client)).StatusCode.ShouldBe(HttpStatusCode.Accepted);

        await Change<MfaTrustedDevice>(set => set.ExecuteUpdateAsync(s => s
            .SetProperty(d => d.ExpirationDate, DateTime.UtcNow.AddDays(10)).SetProperty(d => d.RevokedDate, DateTime.UtcNow)));
        (await PortalLogin(client)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task A_password_reset_revokes_trusted_devices()
    {
        await Flag();
        var client = NewClient();
        await Verify(client, await StartAsync(client), LatestCode(), remember: true);

        (await client.PostAsJsonAsync("/api/auth/request-password-reset", new { Identifier = ApiFixture.TestUserName })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var key = _fixture.ResetKeySender.LatestKeyFor(_fixture.TestUserId)!;
        (await client.PostAsJsonAsync("/api/auth/reset-password", new { ResetKey = key, NewPassword = GoodPassword })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await _fixture.QueryDbAsync(db => db.Set<MfaTrustedDevice>().AsNoTracking().SingleAsync())).RevokedDate.ShouldNotBeNull();
        (await PortalLogin(client, password: GoodPassword)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task The_app_gets_the_trusted_device_token_in_the_body_and_a_new_one_on_every_use()
    {
        await Flag();
        var client = NewClient(cookies: false);
        var login = await AppLogin(client);
        login.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var id = Str(await Json(login), "ChallengeId")!;

        var verified = await Verify(client, id, LatestCode(), remember: true, path: AppVerify);
        verified.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await Json(verified);
        Str(body, "SessionKey").ShouldNotBeNullOrWhiteSpace();
        var token = Str(body, "TrustedDeviceToken")!;
        token.ShouldNotBeNullOrWhiteSpace();
        SetCookies(verified).ShouldBeEmpty();

        var again = await AppLogin(client, secret: null, deviceToken: token);
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rotated = Str(await Json(again), "TrustedDeviceToken");
        rotated.ShouldNotBeNullOrWhiteSpace();
        rotated.ShouldNotBe(token);

        (await AppLogin(client, deviceToken: token)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task A_token_made_for_the_app_does_not_work_on_the_portal()
    {
        await Flag();
        var client = NewClient(cookies: false);
        var id = Str(await Json(await AppLogin(client)), "ChallengeId")!;
        var token = Str(await Json(await Verify(client, id, LatestCode(), remember: true, path: AppVerify)), "TrustedDeviceToken")!;

        (await client.SendAsync(PortalLoginWithCookie(token))).StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task Refreshing_a_session_never_asks_for_a_code()
    {
        await Flag();
        var client = NewClient();
        (await Verify(client, await StartAsync(client), LatestCode())).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await client.PostAsync("/api/auth_cookie/refresh", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_device_list_marks_the_current_device_and_a_device_can_be_revoked()
    {
        await Flag();
        var client = NewClient();
        var verified = await Verify(client, await StartAsync(client), LatestCode(), remember: true);
        Bearer(client, Str(await Json(verified), "AccessToken")!);

        var list = await Json(await client.GetAsync("/api/users/me/trusted-devices"));
        list.GetArrayLength().ShouldBe(1);
        Str(list[0], "IsCurrent").ShouldBe("True");
        Str(list[0], "Name").ShouldBe("Web browser");
        var deviceId = Str(list[0], "Id")!;

        (await client.DeleteAsync("/api/users/me/trusted-devices/999999")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.DeleteAsync($"/api/users/me/trusted-devices/{deviceId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.DeleteAsync($"/api/users/me/trusted-devices/{deviceId}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Json(await client.GetAsync("/api/users/me/trusted-devices"))).GetArrayLength().ShouldBe(0);
        (await PortalLogin(client)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    // ---- profile: enable and disable -----------------------------------------------------------

    [Fact]
    public async Task Enabling_needs_a_verified_email_and_a_code_and_ends_the_other_sessions()
    {
        var (client, currentSession) = await SignedInAsync();
        (await PortalLogin(NewClient(), secret: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SessionCountAsync(UserSessionStatus.Active)).ShouldBe(2);

        // Unverified email: refused, nothing sent.
        (await Error(await client.PostAsync("/api/users/me/mfa/enable/start", null))).Code.ShouldBe("mfa_email_not_verified");
        _fixture.MfaCodes.CodesFor(_fixture.TestUserId).ShouldBeEmpty();

        await Flag(mfa: false, verified: true);
        var start = await client.PostAsync("/api/users/me/mfa/enable/start", null);
        start.StatusCode.ShouldBe(HttpStatusCode.OK);
        var id = Str(await Json(start), "ChallengeId")!;
        var code = LatestCode();

        (await client.PostAsJsonAsync("/api/users/me/mfa/enable/confirm", new { ChallengeId = id, Code = WrongCodeFor(code) })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.PostAsJsonAsync("/api/users/me/mfa/enable/confirm", new { ChallengeId = id, Code = code })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        Str(await Json(await client.GetAsync("/api/users/me/mfa")), "IsMfaEnabled").ShouldBe("True");
        var sessions = await _fixture.QueryDbAsync(db => db.Set<UserSession>().AsNoTracking().ToListAsync());
        sessions.Single(s => s.Id.ToString() == currentSession).StatusId.ShouldBe(UserSessionStatus.Active);
        sessions.Single(s => s.Id.ToString() != currentSession).StatusId.ShouldBe(UserSessionStatus.LoggedOutByUser);
        // From now on the login asks for a code.
        (await PortalLogin(NewClient())).StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task Disabling_needs_a_code_too_and_enabling_twice_is_refused()
    {
        var (client, _) = await SignedInAsync();
        await Flag(mfa: true, verified: true);

        (await Error(await client.PostAsync("/api/users/me/mfa/enable/start", null))).Code.ShouldBe("mfa_already_enabled");

        var start = await client.PostAsync("/api/users/me/mfa/disable/start", null);
        start.StatusCode.ShouldBe(HttpStatusCode.OK);
        var id = Str(await Json(start), "ChallengeId")!;
        // A code for disabling does not enable anything, and the other way round.
        (await client.PostAsJsonAsync("/api/users/me/mfa/enable/confirm", new { ChallengeId = id, Code = LatestCode() })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.PostAsJsonAsync("/api/users/me/mfa/disable/confirm", new { ChallengeId = id, Code = LatestCode() })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        Str(await Json(await client.GetAsync("/api/users/me/mfa")), "IsMfaEnabled").ShouldBe("False");
        (await Error(await client.PostAsync("/api/users/me/mfa/disable/start", null))).Code.ShouldBe("mfa_already_disabled");
        (await PortalLogin(NewClient(), secret: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Another_users_challenge_cannot_be_confirmed()
    {
        var (client, _) = await SignedInAsync();
        await Flag(mfa: true, verified: true);
        var otherId = await AddUserAsync("other.user", "other.user@example.test", GoodPassword);
        await Change<User>(set => set.Where(u => u.Id == otherId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IsMfaEnabled, true).SetProperty(u => u.IsEmailVerified, true)));

        // The other user signs in through a code and starts disabling their own MFA.
        var otherClient = await SignInWithCodeAsync("other.user", GoodPassword, otherId);
        var start = await otherClient.PostAsync("/api/users/me/mfa/disable/start", null);
        start.StatusCode.ShouldBe(HttpStatusCode.OK);
        var foreignId = Str(await Json(start), "ChallengeId")!;
        var foreignCode = _fixture.MfaCodes.LatestFor(otherId)!;

        // The test user presents the other user's challenge and code.
        var attempt = await client.PostAsJsonAsync("/api/users/me/mfa/disable/confirm", new { ChallengeId = foreignId, Code = foreignCode });

        attempt.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await GetUserAsync(otherId)).IsMfaEnabled.ShouldBe(true);
        (await GetUserAsync(_fixture.TestUserId)).IsMfaEnabled.ShouldBe(true);
    }

    // ---- PATCH rules ---------------------------------------------------------------------------

    [Fact]
    public async Task PATCH_cannot_change_IsMfaEnabled_but_may_send_the_stored_value_back()
    {
        var (client, _) = await SignedInAsync();
        var url = $"/api/users/{_fixture.TestUserId}";

        var turnOn = await client.PatchAsJsonAsync(url, new { IsMfaEnabled = true });
        turnOn.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Error(turnOn)).Code.ShouldBe("mfa_use_profile_flow");

        // The edit dialog sends the whole form, the unchanged flag included (null counts as off).
        (await client.PatchAsJsonAsync(url, new { IsMfaEnabled = false, DisplayName = "Renamed" })).StatusCode.ShouldBe(HttpStatusCode.OK);
        var user = await GetUserAsync(_fixture.TestUserId);
        user.DisplayName.ShouldBe("Renamed");
        (user.IsMfaEnabled == true).ShouldBeFalse();

        await Flag();
        (await Error(await client.PatchAsJsonAsync(url, new { IsMfaEnabled = false }))).Code.ShouldBe("mfa_use_profile_flow");
        (await client.PatchAsJsonAsync(url, new { IsMfaEnabled = true })).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_email_is_locked_while_MFA_is_on_and_a_new_one_starts_unverified()
    {
        var (client, _) = await SignedInAsync();
        var url = $"/api/users/{_fixture.TestUserId}";
        await Flag();

        var locked = await client.PatchAsJsonAsync(url, new { Email = "new.address@example.test" });
        locked.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Error(locked)).Code.ShouldBe("mfa_email_locked");
        // The same address again (other case, a space) is not a change.
        (await client.PatchAsJsonAsync(url, new { Email = "Test.User@example.test " })).StatusCode.ShouldBe(HttpStatusCode.OK);

        await Flag(mfa: false, verified: true);
        (await client.PatchAsJsonAsync(url, new { Email = "new.address@example.test" })).StatusCode.ShouldBe(HttpStatusCode.OK);
        var user = await GetUserAsync(_fixture.TestUserId);
        user.Email.ShouldBe("new.address@example.test");
        user.IsEmailVerified.ShouldBe(false);
    }

    [Fact]
    public async Task Only_the_user_changes_their_own_email()
    {
        var (client, _) = await SignedInAsync();
        var colleague = await AddUserAsync("colleague", "colleague@example.test", GoodPassword);

        var response = await client.PatchAsJsonAsync($"/api/users/{colleague}", new { Email = "taken.over@example.test" });

        response.StatusCode.ShouldNotBe(HttpStatusCode.OK);
        (await GetUserAsync(colleague)).Email.ShouldBe("colleague@example.test");
    }

    // ---- cleanup -------------------------------------------------------------------------------

    [Fact]
    public async Task Cleanup_deletes_only_the_old_rows()
    {
        var now = DateTime.UtcNow;
        MfaChallenge Challenge(int hours) => new()
        {
            ChallengeIdHash = RandomNumberGenerator.GetBytes(32), CodeHash = RandomNumberGenerator.GetBytes(32), UserId = _fixture.TestUserId,
            KindId = MfaChallengeKind.Login, MethodId = MfaMethodType.Email,
            CreationDate = now.AddHours(-hours), LastSentDate = now.AddHours(-hours), ExpirationDate = now.AddHours(-hours + 1),
        };
        MfaTrustedDevice Device(DateTime expires, DateTime? revoked) => new()
        {
            TokenHash = RandomNumberGenerator.GetBytes(32), UserId = _fixture.TestUserId, Name = "Web browser", SessionSourceId = UserSessionSource.Login_Portal,
            CreationDate = now.AddDays(-100), LastUsedDate = now.AddDays(-100), ExpirationDate = expires, RevokedDate = revoked,
        };
        await _fixture.QueryDbAsync(async db =>
        {
            db.AddRange(Challenge(30), Challenge(2));
            db.AddRange(
                Device(now.AddDays(-31), null),            // expired long ago: goes
                Device(now.AddDays(5), now.AddDays(-31)),  // revoked long ago: goes
                Device(now.AddDays(-5), null),             // expired recently: stays
                Device(now.AddDays(5), now.AddDays(-5)),   // revoked recently: stays
                Device(now.AddDays(5), null));             // live: stays
            db.AddRange(
                new MfaEvent { UserId = _fixture.TestUserId, TypeId = MfaEventType.CodeSent, CreationDate = now.AddDays(-91) },
                new MfaEvent { UserId = _fixture.TestUserId, TypeId = MfaEventType.CodeSent, CreationDate = now.AddDays(-10) });
            await db.SaveChangesAsync();
            return 0;
        });

        var result = await _fixture.QueryDbAsync(db => MfaCleanupService.RunOnceAsync(db, new MfaOptions(), now, default));

        result.ShouldBe(new MfaCleanupResult(Challenges: 1, TrustedDevices: 2, Events: 1));
        (await CountAsync<MfaChallenge>()).ShouldBe(1);
        (await CountAsync<MfaTrustedDevice>()).ShouldBe(3);
        (await CountAsync<MfaEvent>()).ShouldBe(1);
    }
}
