using api_server.Auth;
using api_server.Medias;
using api_server.Controllers.Test;
using api_server.core;
using Asp.Versioning;
using exs.commons.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using mf.aiApi.mainDatabase.DatabaseContext;
using Npgsql;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using System.Reflection;
using System.Text;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

var directoryName = Path.GetDirectoryName(Assembly.GetEntryAssembly()?.Location);
// Load configs directory
if (Directory.Exists(directoryName + "/configs"))
{
    foreach (var jsonFilename in Directory.EnumerateFiles(directoryName + "/configs", "*.json", SearchOption.AllDirectories))
    {
        Console.WriteLine($"Loading /configs configuration: {jsonFilename}");
        builder.Configuration.AddJsonFile(jsonFilename, optional: false, reloadOnChange: false);
    }
}
if (builder.Environment.IsDevelopment())
{
    // Load all configuration files from local_configs first
    if (Directory.Exists(directoryName + "/local_configs"))
    {
        foreach (var jsonFilename in Directory.EnumerateFiles(directoryName + "/local_configs", "*.json", SearchOption.AllDirectories))
        {
            Console.WriteLine($"Loading dev /local_configs configuration: {jsonFilename}");
            builder.Configuration.AddJsonFile(jsonFilename, optional: false, reloadOnChange: false);
        }
    }
}
else
{
    // Load all configuration files from local_configs first
    if (Directory.Exists(directoryName + "/../local_configs"))
    {
        foreach (var jsonFilename in Directory.EnumerateFiles(directoryName + "/../local_configs", "*.json", SearchOption.AllDirectories))
        {
            Console.WriteLine($"Loading prod /local_configs configuration: {jsonFilename}");
            builder.Configuration.AddJsonFile(jsonFilename, optional: false, reloadOnChange: false);
        }
    }
}
builder.Configuration.AddJsonFile(directoryName + "/code-version.json", optional: true, reloadOnChange: false);

try
{
    // Configure Serilog AFTER loading all configurations
    builder.Host.UseSerilog((context, services, configuration) =>
    {
        configuration
            .ReadFrom.Configuration(context.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .Enrich.WithEnvironmentUserName()
            .Enrich.WithMachineName()
            .Enrich.WithProperty("Application", "base-server-side API");
    });

    // Add services to the container.

    builder.Services.AddControllers().AddJsonOptions(options =>
    {
        ConfigureJson.FillSerializerSettings(options.JsonSerializerOptions);
    });

    // AddOpenApi()'s schema generator reads Microsoft.AspNetCore.Http.Json.JsonOptions,
    // not the MVC JsonOptions configured above — without this, the generated OpenAPI
    // document (and anything code-generated from it, e.g. the SPA's typed client)
    // describes camelCase properties while the wire format above is actually PascalCase.
    builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(options =>
    {
        ConfigureJson.FillSerializerSettings(options.SerializerOptions);
    });


    builder.Services.Configure<ApiBehaviorOptions>(options =>
    {
        var defaultFactory = options.InvalidModelStateResponseFactory;
        options.InvalidModelStateResponseFactory = context =>
        {
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>();
            var errors = context.ModelState
                .Where(kvp => kvp.Value?.Errors.Count > 0)
                .Select(kvp => $"{kvp.Key}: {string.Join(", ", kvp.Value!.Errors.Select(e => e.ErrorMessage))}");
            logger.LogWarning("Invalid request params for {Path}: {Errors}", context.HttpContext.Request.Path, string.Join("; ", errors));
            return defaultFactory(context);
        };
    });

    DiHelper.RegisterServices(builder.Services, builder.Configuration);

    // RFC 7807 error responses everywhere; every problem carries the traceId so it
    // can be looked up in the telemetry backend.
    builder.Services.AddProblemDetails(options =>
    {
        options.CustomizeProblemDetails = ctx =>
        {
            ctx.ProblemDetails.Extensions["traceId"] =
                System.Diagnostics.Activity.Current?.TraceId.ToString() ?? ctx.HttpContext.TraceIdentifier;
            // Every error carries a `code`: Fail/FailFields set their own (it is set after this runs, so it wins);
            // model validation, empty NotFound()/StatusCode(410) and the rest get the generic code of their status.
            ProblemCodes.EnsureCode(ctx.ProblemDetails);
        };
    });
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

    // /health/live = process up; /health/ready = dependencies (DB) answer.
    builder.Services.AddHealthChecks()
        .AddCheck<DbReadyHealthCheck>("database", tags: ["ready"]);

    // Login brute-force protection: fixed window per client IP. Sized via config so
    // tests/load environments can raise it (RateLimiting:Login:PermitLimit).
    var loginPermitLimit = builder.Configuration.GetValue("RateLimiting:Login:PermitLimit", 5);
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        // A rejected request gets the same ProblemDetails body as every other error (with code and traceId).
        options.OnRejected = (context, _) =>
            context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context.HttpContext,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too many attempts",
                    Detail = "Too many attempts. Please wait a minute and try again.",
                    Extensions = { [ProblemCodes.Key] = ProblemCodes.TooManyRequests },
                },
            });
        options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = loginPermitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }));
        // Registration and password reset get buckets of their own, so spamming them cannot
        // exhaust the login budget of everyone behind the same IP. The limit is read per request
        // (not captured at startup) so it follows configuration, e.g. RateLimiting:Register:PermitLimit.
        void AddPerIpPolicy(string policyName, string configKey, int defaultLimit) =>
            options.AddPolicy(policyName, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = context.RequestServices.GetRequiredService<IConfiguration>().GetValue(configKey, defaultLimit),
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        AddPerIpPolicy("register", "RateLimiting:Register:PermitLimit", 5);
        AddPerIpPolicy("password-reset-request", "RateLimiting:PasswordResetRequest:PermitLimit", 5);
        AddPerIpPolicy("password-reset", "RateLimiting:PasswordReset:PermitLimit", 10);
        // Verifying and resending MFA codes: separate from "login", so a wrong-code storm does not use up the login budget (and the other way round).
        AddPerIpPolicy("mfa", "RateLimiting:Mfa:PermitLimit", 10);
        // The refresh endpoints are [AllowAnonymous] and write to the DB on every call, so unbounded they would be an
        // easy DB-write-amplification target even though the rotation keys are not guessable. The limit is per IP,
        // and many legitimate phones can share one (a fleet depot's Wi-Fi, carrier NAT) and refresh together at shift
        // start. So this is a coarse flood guard, not a per-user quota: a token bucket that absorbs such a burst
        // (PermitLimit tokens) and then allows a steady ReplenishPerMinute. Per-session misuse is caught by the
        // rotation replay detection, not here.
        //   "refresh"          - the app/portal session chain: refresh, check-session, check-app-session.
        //   "location-refresh" - the background location chain, in a bucket of its own so a tracker stuck retrying
        //                        cannot use up the app's budget (or the other way round).
        void AddPerIpTokenBucketPolicy(string policyName, string configSection, int defaultPermitLimit, int defaultReplenishPerMinute) =>
            options.AddPolicy(policyName, context =>
            {
                var section = context.RequestServices.GetRequiredService<IConfiguration>().GetSection(configSection);
                var permitLimit = Math.Max(1, section.GetValue("PermitLimit", defaultPermitLimit));
                var replenishPerMinute = Math.Max(1, section.GetValue("ReplenishPerMinute", defaultReplenishPerMinute));
                return RateLimitPartition.GetTokenBucketLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = permitLimit,
                        // Refilled every 10 s rather than once a minute, so a drained bucket recovers smoothly.
                        ReplenishmentPeriod = TimeSpan.FromSeconds(10),
                        TokensPerPeriod = Math.Max(1, (int)Math.Ceiling(replenishPerMinute / 6.0)),
                        AutoReplenishment = true,
                        QueueLimit = 0,
                    });
            });
        AddPerIpTokenBucketPolicy("refresh", "RateLimiting:Refresh", defaultPermitLimit: 200, defaultReplenishPerMinute: 100);
        AddPerIpTokenBucketPolicy("location-refresh", "RateLimiting:LocationRefresh", defaultPermitLimit: 200, defaultReplenishPerMinute: 100);
    });

    // Unversioned calls map to v1, so current SPA routes keep working; future
    // breaking changes add [ApiVersion("2.0")] instead of new route trees.
    builder.Services.AddApiVersioning(options =>
    {
        options.DefaultApiVersion = new ApiVersion(1, 0);
        options.AssumeDefaultVersionWhenUnspecified = true;
        options.ReportApiVersions = true;
    });

    // Honors X-Forwarded-For/-Proto from a reverse proxy. Only loopback is trusted by default; when the
    // proxy lives elsewhere, list it in configuration: ForwardedHeaders:KnownProxies (addresses) and
    // ForwardedHeaders:KnownNetworks (CIDR, e.g. "10.0.0.0/8"). Without that, behind a non-loopback proxy
    // every client shares the proxy's address (one rate-limit partition) and Request.IsHttps is false.
    // Rate limiting and HTTPS detection depend on this being correct.
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

        var forwarded = builder.Configuration.GetSection("ForwardedHeaders");
        foreach (var proxy in forwarded.GetSection("KnownProxies").Get<string[]>() ?? [])
        {
            options.KnownProxies.Add(System.Net.IPAddress.Parse(proxy));
        }
        foreach (var network in forwarded.GetSection("KnownNetworks").Get<string[]>() ?? [])
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        }
    });

    builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
    builder.Services.AddSingleton<TokenService>();

    var jwtOptions = builder.Configuration.GetSection("Jwt").Get<JwtOptions>()
        ?? throw new InvalidOperationException("Missing required 'Jwt' configuration section.");
    if (string.IsNullOrWhiteSpace(jwtOptions.SigningKey))
    {
        throw new InvalidOperationException("Missing required 'Jwt:SigningKey' configuration value.");
    }

    // Two bearer schemes, identical except for the audience they accept: the default one takes the API access
    // tokens, LocationReport takes only the location-report tokens (TokenService.AccessTokenKind). A token is
    // therefore refused by every endpoint that is not of its kind; see AuthSchemes.
    builder.Services.AddAuthentication(AuthSchemes.Api)
        .AddJwtBearer(AuthSchemes.Api, options => ConfigureAccessTokenBearer(options, jwtOptions.Audience))
        .AddJwtBearer(AuthSchemes.LocationReport, options => ConfigureAccessTokenBearer(options, jwtOptions.LocationReportAudience));

    void ConfigureAccessTokenBearer(JwtBearerOptions options, string audience)
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
        };

        // The access token lives in SPA memory and is sent as a normal
        // "Authorization: Bearer <token>" header — the default JwtBearer
        // token retrieval already handles that, so no cookie lookup here.
        options.Events = new JwtBearerEvents
        {
            // Only tokens issued as access tokens (token_use=access) are accepted; anything
            // else signed with this key is refused here (e.g. mixup).
            OnTokenValidated = context =>
            {
                if (context.Principal?.FindFirst("token_use")?.Value != "access")
                {
                    context.Fail("Token is not an access token.");
                }
                return Task.CompletedTask;
            },
        };
    }

    // OpenTelemetry: traces + metrics. Logs stay with Serilog (its output templates
    // carry {TraceId} so log lines join to traces). The OTLP exporter is registered
    // only when an endpoint is configured — via the standard OTEL_EXPORTER_OTLP_ENDPOINT
    // environment variable or an "OpenTelemetry:OtlpEndpoint" key in configs/ — so
    // machines without a telemetry backend pay nothing and log no export errors.
    var configOtlpEndpoint = builder.Configuration["OpenTelemetry:OtlpEndpoint"];
    var otlpEnabled = configOtlpEndpoint is not null
        || builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] is not null;

    // Only the configs/-file key is applied explicitly; when the standard
    // OTEL_EXPORTER_OTLP_* environment variables are used, the SDK reads them itself
    // (endpoint, protocol, headers), so ops keep the full standard surface.
    Action<OpenTelemetry.Exporter.OtlpExporterOptions> configureOtlp = options =>
    {
        if (configOtlpEndpoint is not null)
        {
            options.Endpoint = new Uri(configOtlpEndpoint);
        }
    };

    builder.Services.AddOpenTelemetry()
        .ConfigureResource(resource => resource.AddService(
            serviceName: "base-server-side",
            serviceVersion: Assembly.GetExecutingAssembly().GetName().Version?.ToString(),
            serviceInstanceId: Environment.MachineName))
        .WithTracing(tracing =>
        {
            tracing
                .AddSource(Telemetry.SourceName) // custom spans (see core/Telemetry.cs)
                .AddAspNetCoreInstrumentation(options =>
                {
                    // The client-log intake receives large diagnostic payloads on a
                    // throttle; tracing it adds volume without diagnostic value.
                    options.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/api/client-log");
                })
                .AddHttpClientInstrumentation()
                .AddNpgsql();
            if (otlpEnabled)
            {
                tracing.AddOtlpExporter(configureOtlp);
            }
        })
        .WithMetrics(metrics =>
        {
            metrics
                .AddMeter(Telemetry.SourceName) // custom metrics (see core/Telemetry.cs)
                .AddMeter(exs.Geocoding.Geocoder.MeterName) // address lookup: provider calls and cache hits
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation();
            if (otlpEnabled)
            {
                metrics.AddOtlpExporter(configureOtlp);
            }
        });

    // A browser's Origin header never ends with "/", and the policy compares as plain text, so "https://host:5174/" in the config would never match.
    var allowedOrigins = (builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? []).Select(o => o.Trim().TrimEnd('/')).ToArray();
    builder.Services.AddCors(options =>
    {
        options.AddPolicy("SpaPolicy", policy =>
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials(); // required so the browser sends the auth cookie
        });
    });

    // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
    builder.Services.AddOpenApi(options =>
    {
        options.AddSchemaTransformer<OptionalPropertySchemaTransformer>();
        options.AddSchemaTransformer<UnixDateTimeSchemaTransformer>();
        options.AddSchemaTransformer<PlainNullableSchemaTransformer>();
        options.AddSchemaTransformer<FloatingPointSchemaTransformer>();
    });
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
        {
            Title = "base-server-side API",
            Version = "v1",
            Description = "API for base-server-side"
        });
    });

    var app = builder.Build();

    // PasswordHasher builds its dummy hash (a full Argon2 run) when first created; do it now so
    // the first login attempt does not take longer than the rest.
    app.Services.GetRequiredService<PasswordHasher>();

    if (app.Environment.IsDevelopment() && builder.Configuration.GetValue("Database:MigrateOnStartup", true))
    {
        using var migrationScope = app.Services.CreateScope();
        migrationScope.ServiceProvider.GetRequiredService<MainDatabaseContext>().Database.Migrate();
    }

    if (!app.Environment.IsDevelopment() && app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<JwtOptions>>().Value.AllowInsecureRefreshCookie)
    {
        app.Logger.LogWarning("Jwt:AllowInsecureRefreshCookie is enabled in the {Environment} environment: the refresh cookie may be sent without the Secure flag. Only development and tests should do this.", app.Environment.EnvironmentName);
    }

    app.UseForwardedHeaders();
    app.UseExceptionHandler();
    // One structured summary line per request (method, path, status, elapsed).
    app.UseSerilogRequestLogging();

    // Configure the HTTP request pipeline.
    if (app.Environment.IsDevelopment())
    {
		app.UseSwagger();
		app.UseSwaggerUI(options =>
		{
			options.SwaggerEndpoint("/swagger/v1/swagger.json", "base-server-side API v1");
			options.RoutePrefix = string.Empty; // Serve Swagger UI at the app's root
		});

		var mediaSettings = builder.Configuration.GetSection("Media").Get<MediaSettings>()
		?? throw new InvalidOperationException("Missing required 'Media' configuration section.");

		var uploadFolder = mediaSettings.UploadFolder
			?? throw new InvalidOperationException("Missing required 'Media:UploadFolder' configuration value.");
		// PhysicalFileProvider throws if the folder is missing (fresh machine / first run).
		Directory.CreateDirectory(uploadFolder);

		app.UseStaticFiles(new StaticFileOptions
		{
			FileProvider = new PhysicalFileProvider(uploadFolder),
			RequestPath = "/media",
			// The static files are served before UseCors below, so the map icons' CORS header (and their cache and safety headers) is set here.
			OnPrepareResponse = context => api_server.MapIcons.MapIconMediaHeaders.Apply(context.Context, allowedOrigins)
		});

		app.MapOpenApi();
	}

	else
	{
		app.UseHsts();
	}

	app.UseCors("SpaPolicy");
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();

    // Liveness: process responds. Readiness: tagged dependency checks (DB) pass.
    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
    app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = r => r.Tags.Contains("ready") });

    if (TestEmailEnabledAttribute.IsEnabled(app.Configuration))
    {
        Log.Warning("{Key} is true: /api/test/email can send mail from the configured email sender account to any address for any logged-in user. Keep it off everywhere except a dev machine.", TestEmailEnabledAttribute.ConfigKey);
    }
    var codeVersion = builder.Configuration.GetSection("CodeVersion").Get<string>() ?? "unknown";
    var gitHash = builder.Configuration.GetSection("GitHash").Get<string>() ?? "unknown";

    Log.Information($"Application CodeVersion: {codeVersion}, GitHash: {gitHash} starting up... ");
    app.Run();


}
catch (Exception ex)
{
    Console.WriteLine($"FATAL ERROR: {ex.Message}");
    Console.WriteLine($"Stack Trace: {ex.StackTrace}");
    Log.Fatal(ex, "Application terminated unexpectedly");
    // A swallowed fatal error must not look like a clean exit to the orchestrator.
    Environment.ExitCode = 1;
}
finally
{
    Log.Information("Application shutting down...");
    Log.CloseAndFlush();
}

// Makes the implicit Program class visible to WebApplicationFactory<Program> in tests.
public partial class Program { }
