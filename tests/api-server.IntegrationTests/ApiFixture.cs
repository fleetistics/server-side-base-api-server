using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using api_server.Auth;
using api_server.Mfa;
using db_model.Companies;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using mf.aiApi.mainDatabase.DatabaseContext;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Respawn;
using Testcontainers.PostgreSql;

namespace api_server.IntegrationTests;

/// <summary>
/// Boots the real application (WebApplicationFactory) against a real PostgreSQL
/// running in a disposable container. Shared by all test classes in the "api"
/// collection: the container and host start once; ResetDatabaseAsync() wipes and
/// re-seeds data between tests.
/// </summary>
public class ApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestUserName = "test.user";
    public const string TestPassword = "integration-test-password";

    /// <summary>
    /// What the seeded user's Password column holds. Hashed once for the whole run (Argon2 is
    /// deliberately slow); tests compare against it to check "password unchanged".
    /// </summary>
    public static readonly string TestPasswordHash = new PasswordHasher().Hash(TestPassword);

    // The app registers Npgsql with UseNetTopologySuite(), so schema creation issues
    // CREATE EXTENSION postgis — the plain postgres image doesn't ship it.
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgis/postgis:16-3.4-alpine")
        .Build();

    private Respawner? _respawner;

    public int TestUserId { get; private set; }

    /// <summary>Dedicated per-run folder MediaController writes uploads into.</summary>
    public string MediaUploadFolder { get; } =
        Path.Combine(Path.GetTempPath(), $"api-tests-media-{Guid.NewGuid():N}");

    /// <summary>Stands in for the e-mail channel so tests can read the reset keys the API issues.</summary>
    public CapturingPasswordResetKeySender ResetKeySender { get; } = new();

    /// <summary>Stands in for the MFA code email so tests can read the codes the API issues (and make sending fail).</summary>
    public CapturingMfaCodeSender MfaCodes { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IPasswordResetKeySender>(ResetKeySender);
            services.AddSingleton<IMfaCodeSender>(MfaCodes);

            // The host starts before the schema exists (EnsureCreated below needs the host's
            // context), so hosted services that query on startup — NotificationService's sweep —
            // fail once. By default that stops and disposes the whole host; here it must not.
            services.Configure<HostOptions>(o => o.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore);
        });

        // Not "Development": skips the dev-only static-files branch (which requires a
        // real Media:UploadFolder) and never loads appsettings.Development.json.
        builder.UseEnvironment("Testing");

        // Program.cs reads builder.Configuration while the WebApplicationBuilder is being
        // constructed — before WebApplicationFactory's ConfigureAppConfiguration overrides
        // are attached — and its top-level try/catch would swallow the resulting failure.
        // Process environment variables are read natively by WebApplication.CreateBuilder,
        // so they are always visible at that point.
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Testing");
        Environment.SetEnvironmentVariable("ConnectionStrings__MainDatabase", _postgres.GetConnectionString());
        Environment.SetEnvironmentVariable("Jwt__SigningKey", "integration-tests-signing-key-0123456789abcdef");
        Environment.SetEnvironmentVariable("Media__BaseUrl", "http://media.test");
        Environment.SetEnvironmentVariable("Media__UploadFolder", MediaUploadFolder);
        // Every test logs in; the brute-force limiter must not throttle the suite.
        Environment.SetEnvironmentVariable("RateLimiting__Login__PermitLimit", "100000");
        Environment.SetEnvironmentVariable("RateLimiting__Refresh__PermitLimit", "100000");
        Environment.SetEnvironmentVariable("RateLimiting__LocationRefresh__PermitLimit", "100000");
        // Same for the registration / password-reset limiters. Set as host settings (not env
        // vars) so a test can lower one through WithWebHostBuilder(UseSetting) — env vars would win.
        builder.UseSetting("RateLimiting:Register:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:PasswordResetRequest:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:PasswordReset:PermitLimit", "100000");
        // Verify and resend share one per-IP bucket; the tests make many calls from one address.
        builder.UseSetting("RateLimiting:Mfa:PermitLimit", "100000");
        // Tests talk plain http, and the refresh cookie is otherwise always Secure. As a host setting
        // so a test can switch it off again through WithWebHostBuilder(UseSetting).
        builder.UseSetting("Jwt:AllowInsecureRefreshCookie", "true");
        // Tests never call a real AI model: a generic provider with no endpoint is "not configured", so Bart answers from its built-in topics.
        builder.UseSetting("Ai:Model:Provider", "generic");
        // The production minimum response time would add a second to every reset request; the
        // test that covers it turns it back on.
        builder.UseSetting("Auth:PasswordResetMinResponseMilliseconds", "0");
        // Suites log in and fail logins as the same user many times over; the per-account lock
        // would trip on that. The tests for it switch it back on.
        builder.UseSetting("Auth:LoginMaxFailedAttempts", "0");

        // Every fixture starts from the unconfigured host, whatever fixture ran before it in this process.
        foreach (var name in NotificationEnvironmentVariables)
        {
            Environment.SetEnvironmentVariable(name, null);
        }
        ConfigureNotificationEnvironment();
    }

    /// <summary>
    /// The notification settings are read when the host is built, so they travel the same way as the rest:
    /// as process environment variables. The default is the unconfigured host (legacy queue pipeline, no email);
    /// a subclass overrides this to switch the transport. Fixtures must not run at the same time because
    /// they share the process environment (see xunit.runner.json).
    /// </summary>
    protected virtual void ConfigureNotificationEnvironment()
    {
    }

    protected static readonly string[] NotificationEnvironmentVariables =
    [
        "NotificationService__FcmTransport",
        "NotificationService__FcmSender__BaseUrl",
        "NotificationService__FcmSender__ApiKey",
        "NotificationService__FcmSender__RelayPollIntervalSeconds",
        "NotificationService__FcmSender__ResultPollIntervalSeconds",
        "NotificationService__FcmSender__AccountsByAppId__app-a",
        "NotificationService__EmailTransport",
        "NotificationService__EmailSender__BaseUrl",
        "NotificationService__EmailSender__ApiKey",
        "NotificationService__EmailSender__RelayPollIntervalSeconds",
        "NotificationService__EmailSender__ResultPollIntervalSeconds",
        // Opt-in /api/test/email endpoints: off unless a fixture turns them on.
        "TestEmail__Enabled",
    ];

    async ValueTask IAsyncLifetime.InitializeAsync()
    {
        await _postgres.StartAsync();

        // EnsureCreated still goes through LatestUpdateTriggerSqlGenerator, which emits a
        // CREATE TRIGGER referencing this function for every LatestUpdate column — but
        // EnsureCreated doesn't run migrations, so the function itself (normally created by
        // hand in InitialCreate) must be created here first.
        await ExecuteSqlAsync(
            """
            CREATE OR REPLACE FUNCTION update_latestupdate_column()
            RETURNS trigger AS $$
            BEGIN
                NEW."LatestUpdate" = now();
                RETURN NEW;
            END;
            $$ LANGUAGE plpgsql;
            """);

        // The schema is created through a throwaway host with its hosted services removed. The real host's
        // background services (log retention, media previews, the notification sweep) query their tables the
        // moment it starts, and the first one to fail stops for good (even with BackgroundServiceExceptionBehavior.Ignore
        // the notification pipeline would never run), so the tables must exist before the real host starts.
        // The schema still comes from a host's own context: NotificationsModelBuilder guards with a static flag, so a
        // standalone context built separately would come out without the notification entities.
        using (var schemaHost = WithWebHostBuilder(b => b.ConfigureTestServices(s => s.RemoveAll<IHostedService>())))
        using (var scope = schemaHost.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MainDatabaseContext>();
            await db.Database.EnsureCreatedAsync();
        }

        // LatestUpdate columns are ValueGeneratedOnAddOrUpdate: EF never sends a value and
        // expects the database to produce one. The production schema has defaults/triggers;
        // EnsureCreated does not generate them, so add the defaults here - for every table that has
        // the column, found from the schema rather than listed by hand (a list goes stale as soon as
        // a table is added or renamed, which is how this fixture once stopped starting at all).
        await ExecuteSqlAsync(
            """
            DO $$
            DECLARE t record;
            BEGIN
                FOR t IN SELECT table_name FROM information_schema.columns
                         WHERE table_schema = 'public' AND column_name = 'LatestUpdate'
                LOOP
                    EXECUTE format('ALTER TABLE %I ALTER COLUMN "LatestUpdate" SET DEFAULT now()', t.table_name);
                END LOOP;
            END $$;
            """);

        // The two "one row per slot" unique indexes of the map icons are expression indexes (COALESCE, so that a null company, kind or
        // state counts as a value and it works on PostgreSQL before 15). EF cannot model them: the MapIcons migration creates them by
        // hand, so EnsureCreated does not, and this has to stay the same SQL as the migration.
        await ExecuteSqlAsync(
            """
            CREATE UNIQUE INDEX "UX_map_icon_assignment_slot" ON map_icon_assignment (COALESCE("CompanyId", 0), "CategoryId", COALESCE("KindId", 0), COALESCE("StateId", 0));
            CREATE UNIQUE INDEX "UX_map_icon_config_version_company" ON map_icon_config_version (COALESCE("CompanyId", 0));
            """);

        await using (var connection = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await connection.OpenAsync();
            _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
            {
                DbAdapter = DbAdapter.Postgres,
                // Model-seeded (HasData) rows that code and foreign keys depend on: wiping them would break every
                // test that creates a device with a TypeId.
                TablesToIgnore = [new Respawn.Graph.Table("gps_device_type"), new Respawn.Graph.Table("gps_asset_type"), new Respawn.Graph.Table("org_unit_level"), new Respawn.Graph.Table("org_role"), new Respawn.Graph.Table("asset_type"), new Respawn.Graph.Table("asset_status"), new Respawn.Graph.Table("asset_ownership"), new Respawn.Graph.Table("asset_meter_kind"), new Respawn.Graph.Table("asset_turnover_kind"), new Respawn.Graph.Table("asset_warranty_type"), new Respawn.Graph.Table("org_transfer_kind"), new Respawn.Graph.Table("cmp_kpi_goal"), new Respawn.Graph.Table("bill_product_category"), new Respawn.Graph.Table("bill_pricing_unit"), new Respawn.Graph.Table("bill_service_level"), new Respawn.Graph.Table("bill_document_type"), new Respawn.Graph.Table("bill_document_status"), new Respawn.Graph.Table("bill_document_context"), new Respawn.Graph.Table("bill_payment_term"), new Respawn.Graph.Table("bill_shipping_method"), new Respawn.Graph.Table("bill_payment_method"), new Respawn.Graph.Table("bill_document_event_type"), new Respawn.Graph.Table("sales_pipeline_stage"), new Respawn.Graph.Table("sales_temperature"), new Respawn.Graph.Table("sales_opportunity_stage"), new Respawn.Graph.Table("map_icon_status"), new Respawn.Graph.Table("map_icon_color"), new Respawn.Graph.Table("map_icon_category"), new Respawn.Graph.Table("map_icon_kind"), new Respawn.Graph.Table("map_icon_state"), new Respawn.Graph.Table("map_icon_change_action"), new Respawn.Graph.Table("ai_assistant"), new Respawn.Graph.Table("ai_request_outcome"), new Respawn.Graph.Table("ai_bart_entry_kind"), new Respawn.Graph.Table("ai_bart_source"), new Respawn.Graph.Table("ai_bart_rating"), new Respawn.Graph.Table("ai_agent_topic"), new Respawn.Graph.Table("ai_agent_run_status"), new Respawn.Graph.Table("ai_agent_mode"), new Respawn.Graph.Table("mfa_challenge_kind"), new Respawn.Graph.Table("mfa_method_type"), new Respawn.Graph.Table("mfa_event_type"), new Respawn.Graph.Table("weather_alert_provider"), new Respawn.Graph.Table("weather_alert_category"), new Respawn.Graph.Table("weather_alert_certainty"), new Respawn.Graph.Table("weather_alert_response"), new Respawn.Graph.Table("weather_alert_severity"), new Respawn.Graph.Table("weather_alert_status"), new Respawn.Graph.Table("weather_alert_message_type"), new Respawn.Graph.Table("weather_alert_urgency"), new Respawn.Graph.Table("weather_alert_level"), new Respawn.Graph.Table("weather_alert_end_reason"), new Respawn.Graph.Table("weather_alert_device_left_reason"), new Respawn.Graph.Table("weather_alert_zone_kind"), new Respawn.Graph.Table("weather_alert_area_source"), new Respawn.Graph.Table("weather_alert_inbox_source"), new Respawn.Graph.Table("weather_alert_event_kind_status"), new Respawn.Graph.Table("weather_alert_event_kind"), new Respawn.Graph.Table("weather_alert_event_type"), new Respawn.Graph.Table("weather_alert_proximity"), new Respawn.Graph.Table("weather_alert_nearby_rule"), new Respawn.Graph.Table("audit_action_type_category"), new Respawn.Graph.Table("audit_action_type")],
            });
        }

        await SeedAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        try
        {
            Directory.Delete(MediaUploadFolder, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // No test uploaded anything — nothing to clean.
        }
    }

    /// <summary>Wipes every table and re-seeds the standard test user. Call per test.</summary>
    public async Task ResetDatabaseAsync()
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync();
        await _respawner!.ResetAsync(connection);
        ResetKeySender.Clear();
        MfaCodes.Clear();
        await SeedAsync();
    }

    /// <summary>Runs an action against the application database, in its own scope.</summary>
    public async Task<T> QueryDbAsync<T>(Func<MainDatabaseContext, Task<T>> query)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MainDatabaseContext>();
        return await query(db);
    }

    /// <summary>
    /// Logs the client in as the seeded test user on the portal login and returns the access token and the id of the session it opened. The
    /// answer is read as JSON, not as <see cref="LoginResponse"/>, whose shape no longer matches it; the session id is the token's "sid" claim.
    /// </summary>
    public async Task<(string AccessToken, string SessionId)> LoginAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/auth_cookie/portal_login",
            new { UserName = TestUserName, Password = TestPassword });
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var accessToken = body.EnumerateObject()
            .First(p => p.Name.Equals("AccessToken", StringComparison.OrdinalIgnoreCase)).Value.GetString()!;
        var payload = accessToken.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var claims = System.Text.Json.JsonDocument.Parse(Convert.FromBase64String(payload));
        return (accessToken, claims.RootElement.GetProperty("sid").GetString()!);
    }

    /// <summary>Logs in as the seeded test user and returns a client with the bearer token set.</summary>
    public async Task<HttpClient> CreateAuthenticatedClientAsync()
    {
        var client = CreateClient();
        var (accessToken, _) = await LoginAsync(client);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private async Task SeedAsync()
    {
        // The public company every user, device, session and draft mission falls back to (FKs require it). Its id is
        // fixed, so the identity sequence is moved past it: Respawn does not reset sequences, and a fresh one would
        // hand out 1 again to the next company a test creates.
        await ExecuteSqlAsync($"""
            INSERT INTO company ("Id", "Name", "KindId", "StatusId") VALUES ({CompanyConsts.PublicCompanyId}, 'Public', {CompanyKind.PublicUserCompany}, {CompanyStatus.Active});
            SELECT setval(pg_get_serial_sequence('company', 'Id'), (SELECT MAX("Id") FROM company));
            """);

        using var scope = Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository>();
        var user = new User
        {
            CompanyId = CompanyConsts.PublicCompanyId,
            UserName = TestUserName,
            Password = TestPasswordHash,
            DisplayName = "Test User",
            FirstName = "Integration Test User",
            Email = "test.user@example.test",
            Phone = "8135550100",
            StatusId = UserStatus.Active,
        };
        repository.Create(user);
        await repository.SaveAsync(CancellationToken.None);
        TestUserId = user.Id;
    }

    private async Task ExecuteSqlAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public sealed record LoginResponse(string AccessToken, int UserId, int SessionId, string? PreferredLanguage);
}

public sealed class CapturingPasswordResetKeySender : IPasswordResetKeySender
{
    private readonly ConcurrentDictionary<int, List<string>> _keys = new();
    private readonly ConcurrentDictionary<int, string?> _recipients = new();

    public Task SendAsync(User user, string? recipientEmail, string resetKey, DateTime expiresAtUtc, CancellationToken cancellationToken)
    {
        _keys.AddOrUpdate(user.Id, _ => [resetKey], (_, list) => { lock (list) { list.Add(resetKey); } return list; });
        _recipients[user.Id] = recipientEmail;
        return Task.CompletedTask;
    }

    public string? LatestKeyFor(int userId) => _keys.TryGetValue(userId, out var list) ? list[^1] : null;

    /// <summary>Every key sent to the user, oldest first.</summary>
    public IReadOnlyList<string> KeysFor(int userId) => _keys.TryGetValue(userId, out var list) ? [.. list] : [];

    public string? RecipientFor(int userId) => _recipients.GetValueOrDefault(userId);
    public bool HasKeyFor(int userId) => _keys.ContainsKey(userId);
    public void Clear() { _keys.Clear(); _recipients.Clear(); }
}

/// <summary>Takes the place of the email channel for MFA codes: keeps every code the API issued, per user, oldest first.</summary>
public sealed class CapturingMfaCodeSender : IMfaCodeSender
{
    private readonly ConcurrentDictionary<int, List<string>> _codes = new();

    /// <summary>What the next sends report; set to simulate a transport that is off.</summary>
    public MfaSendResult Result { get; set; } = MfaSendResult.Queued;

    public Task<MfaSendResult> QueueAsync(User user, string code, TimeSpan validFor, CancellationToken cancellationToken)
    {
        if (Result != MfaSendResult.Queued)
        {
            return Task.FromResult(Result);
        }
        _codes.AddOrUpdate(user.Id, _ => [code], (_, list) => { lock (list) { list.Add(code); } return list; });
        return Task.FromResult(MfaSendResult.Queued);
    }

    public string? LatestFor(int userId) => _codes.TryGetValue(userId, out var list) ? list[^1] : null;

    /// <summary>Every code sent to the user, oldest first.</summary>
    public IReadOnlyList<string> CodesFor(int userId) => _codes.TryGetValue(userId, out var list) ? [.. list] : [];

    public void Clear() { _codes.Clear(); Result = MfaSendResult.Queued; }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}
