using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using EmployeeDemo.Api.Data;
using EmployeeDemo.Api.Health;
using EmployeeDemo.Api.Middleware;
using EmployeeDemo.Api.Options;
using EmployeeDemo.Api.Services;
using EmployeeDemo.Api.Utilities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Scalar.AspNetCore;
using Serilog;
using Serilog.Events;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    DotEnvLoader.AddLocalConfigurationSources(builder.Configuration, builder.Environment);

    // Bind to Render's assigned PORT (defaulting to 10000 in containers) when ASPNETCORE_URLS is not explicitly set.
    var portEnv = Environment.GetEnvironmentVariable("PORT");
    var aspnetcoreUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
    var aspnetcoreHttpPorts = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");
    if (string.IsNullOrWhiteSpace(aspnetcoreUrls))
    {
        if (int.TryParse(portEnv, out var port) && port is > 0 and <= 65535)
        {
            builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
        }
        else if (string.IsNullOrWhiteSpace(aspnetcoreHttpPorts) &&
                 string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase))
        {
            builder.WebHost.UseUrls("http://0.0.0.0:10000");
        }
    }

    builder.WebHost.ConfigureKestrel(kestrel =>
    {
        kestrel.AddServerHeader = false;
        kestrel.Limits.MaxRequestBodySize = 1_048_576; // 1 MB
        kestrel.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(15);
        kestrel.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(120);
    });

    builder.Services.AddSerilog((services, loggerConfiguration) =>
    {
        loggerConfiguration
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Application", builder.Environment.ApplicationName)
            .Enrich.WithProperty("Environment", builder.Environment.EnvironmentName)
            .WriteTo.Console();

        if (builder.Environment.IsDevelopment())
        {
            loggerConfiguration.WriteTo.File(
                path: Path.Combine(builder.Environment.ContentRootPath, "logs", "employeedemo-dev-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                shared: true);
        }
    }, preserveStaticLogger: true);

    builder.Services.Configure<HostOptions>(options =>
    {
        options.ShutdownTimeout = TimeSpan.FromSeconds(20);
    });

    // Strongly-typed configuration options with startup validation.
    builder.Services
        .AddOptions<DatabaseOptions>()
        .BindConfiguration(DatabaseOptions.SectionName)
        .ValidateDataAnnotations()
        .ValidateOnStart();

    builder.Services
        .AddOptions<CorsOptions>()
        .BindConfiguration(CorsOptions.SectionName)
        .ValidateDataAnnotations()
        .ValidateOnStart();

    builder.Services
        .AddOptions<OpenApiOptions>()
        .BindConfiguration(OpenApiOptions.SectionName)
        .ValidateDataAnnotations()
        .ValidateOnStart();

    builder.Services
        .AddOptions<RateLimitingOptions>()
        .BindConfiguration(RateLimitingOptions.SectionName)
        .ValidateDataAnnotations()
        .ValidateOnStart();

    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 2;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });

    builder.Services.AddProblemDetails(options =>
    {
        options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Instance ??= context.HttpContext.Request.Path;
            context.ProblemDetails.Extensions.TryAdd("traceId", context.HttpContext.TraceIdentifier);
        };
    });
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

    builder.Services.Configure<RouteOptions>(options =>
    {
        options.LowercaseUrls = true;
    });

    builder.Services.AddControllers()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        });

    builder.Services.AddOpenApi("v1", options =>
    {
        options.AddDocumentTransformer(async (document, context, _) =>
        {
            document.Info = new OpenApiInfo
            {
                Title = "EmployeeDemo API",
                Version = "v1",
                Description = "RESTful Employee Management API powered by ASP.NET Core (.NET 10) and Supabase PostgreSQL."
            };

            var authSchemeProvider = context.ApplicationServices.GetService<IAuthenticationSchemeProvider>();
            if (authSchemeProvider is not null &&
                await authSchemeProvider.GetSchemeAsync("Bearer") is not null)
            {
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    Description = "JWT Authorization header using the Bearer scheme."
                };
            }
        });
    });

    builder.Services.AddDbContext<EmployeeDbContext>((serviceProvider, options) =>
    {
        var configuration = serviceProvider.GetRequiredService<IConfiguration>();
        var dbOptions = serviceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        var connectionString = ConnectionStringHelper.BuildNormalizedConnectionString(configuration, dbOptions);

        options.UseNpgsql(connectionString, npgsqlOptions =>
        {
            npgsqlOptions.CommandTimeout(dbOptions.CommandTimeoutSeconds);
            if (dbOptions.MaxRetryCount > 0)
            {
                npgsqlOptions.EnableRetryOnFailure(
                    maxRetryCount: dbOptions.MaxRetryCount,
                    maxRetryDelay: TimeSpan.FromSeconds(dbOptions.MaxRetryDelaySeconds),
                    errorCodesToAdd: null);
            }
        });
    });

    builder.Services.AddScoped<IEmployeeService, EmployeeService>();

    // CORS configuration for local Angular dev and Vercel production frontend (bound lazily after Build).
    builder.Services.AddCors();
    builder.Services.AddOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>()
        .Configure<IOptions<EmployeeDemo.Api.Options.CorsOptions>, IHostEnvironment, IConfiguration>((cors, appCorsAccessor, env, config) =>
        {
            var appCors = appCorsAccessor.Value;
            var allowedOrigins = appCors.ResolveOrigins(env.IsDevelopment());
            var envOriginsCsv = config["ALLOWED_ORIGINS"];
            if (!string.IsNullOrWhiteSpace(envOriginsCsv))
            {
                allowedOrigins =
                [
                    .. allowedOrigins
                        .Concat(envOriginsCsv
                            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                            .Select(o => o.TrimEnd('/')))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                ];
            }

            cors.AddPolicy("FrontendCors", policy =>
            {
                if (allowedOrigins.Length > 0)
                {
                    policy
                        .WithOrigins(allowedOrigins)
                        .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS")
                        .WithHeaders("Content-Type", "Authorization", "Accept", "X-Requested-With")
                        .WithExposedHeaders("X-Total-Count", "X-Page", "X-Page-Size", "X-Total-Pages", "Location");

                    if (appCors.AllowCredentials)
                    {
                        policy.AllowCredentials();
                    }
                }
                else
                {
                    policy.SetIsOriginAllowed(_ => false);
                }
            });
        });

    // IP-partitioned fixed-window rate limiting (bound lazily after Build).
    builder.Services.AddRateLimiter();
    builder.Services.AddOptions<RateLimiterOptions>()
        .Configure<IOptions<RateLimitingOptions>>((options, rateLimitingAccessor) =>
        {
            var rateLimitingOptions = rateLimitingAccessor.Value;
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                var retryAfterSeconds = rateLimitingOptions.WindowSeconds;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
                }

                context.HttpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString();
                context.HttpContext.Response.ContentType = "application/problem+json; charset=utf-8";

                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too Many Requests",
                    Detail = "Rate limit exceeded. Please retry later.",
                    Instance = context.HttpContext.Request.Path
                };
                problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
                problem.Extensions["retryAfterSeconds"] = retryAfterSeconds;

                await context.HttpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
            };

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
            {
                var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: clientIp,
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = Math.Max(1, rateLimitingOptions.PermitLimit),
                        Window = TimeSpan.FromSeconds(Math.Max(1, rateLimitingOptions.WindowSeconds)),
                        QueueLimit = Math.Max(0, rateLimitingOptions.QueueLimit),
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        AutoReplenishment = true
                    });
            });
        });

    builder.Services.AddRequestTimeouts(options =>
    {
        options.DefaultPolicy = new RequestTimeoutPolicy
        {
            Timeout = TimeSpan.FromSeconds(30)
        };
    });

    builder.Services.AddHealthChecks()
        .AddCheck("self", () => HealthCheckResult.Healthy("Application is running."), tags: ["live"])
        .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

    var app = builder.Build();

    app.UseForwardedHeaders();
    app.UseMiddleware<SecurityHeadersMiddleware>();

    app.UseSerilogRequestLogging(options =>
    {
        options.GetLevel = (httpContext, _, ex) =>
        {
            if (ex is not null || httpContext.Response.StatusCode >= 500)
            {
                return LogEventLevel.Error;
            }

            if (httpContext.Request.Path.StartsWithSegments("/health"))
            {
                return LogEventLevel.Verbose;
            }

            return LogEventLevel.Information;
        };
    });

    app.UseExceptionHandler();
    app.UseStatusCodePages();

    var configuredUrls = builder.Configuration[WebHostDefaults.ServerUrlsKey] ?? string.Empty;
    var hasExplicitHttpsPort = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_HTTPS_PORT"))
                               || configuredUrls.Contains("https://", StringComparison.OrdinalIgnoreCase);
    if (hasExplicitHttpsPort)
    {
        app.UseHttpsRedirection();
    }

    app.UseCors("FrontendCors");

    var rateLimitingRuntimeOptions = app.Services.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
    if (rateLimitingRuntimeOptions.Enabled)
    {
        app.UseRateLimiter();
    }

    app.UseRequestTimeouts();

    // Optional startup migrations only when explicitly enabled.
    var dbRuntimeOptions = app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value;
    if (dbRuntimeOptions.ApplyMigrationsOnStartup)
    {
        var rawConn = ConnectionStringHelper.ResolveRawConnectionString(app.Configuration);
        if (!string.IsNullOrWhiteSpace(rawConn))
        {
            using var scope = app.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<EmployeeDbContext>();
            if (dbContext.Database.IsRelational())
            {
                await dbContext.Database.MigrateAsync();
            }
        }
        else
        {
            app.Logger.LogWarning("Skipping automatic EF Core migrations because no database connection string is configured.");
        }
    }

    // OpenAPI and Scalar configuration with Production access protection.
    var openApiOptions = app.Services.GetRequiredService<IOptions<OpenApiOptions>>().Value;
    var docsEnabled = app.Environment.IsDevelopment()
                      || (openApiOptions.Enabled &&
                          (!app.Environment.IsProduction() || !string.IsNullOrWhiteSpace(openApiOptions.AccessKey)));

    if (!app.Environment.IsDevelopment() &&
        app.Environment.IsProduction() &&
        openApiOptions.Enabled &&
        string.IsNullOrWhiteSpace(openApiOptions.AccessKey))
    {
        app.Logger.LogWarning(
            "OpenApi:Enabled is true in Production without OpenApi:AccessKey configured; documentation endpoints will remain disabled.");
    }

    if (docsEnabled)
    {
        if (!app.Environment.IsDevelopment() && !string.IsNullOrWhiteSpace(openApiOptions.AccessKey))
        {
            var expectedKeyBytes = Encoding.UTF8.GetBytes(openApiOptions.AccessKey);
            app.Use(async (context, next) =>
            {
                if (context.Request.Path.StartsWithSegments("/openapi") ||
                    context.Request.Path.StartsWithSegments("/scalar"))
                {
                    var providedKey = context.Request.Headers["X-Docs-Key"].FirstOrDefault();
                    var providedBytes = providedKey is null ? [] : Encoding.UTF8.GetBytes(providedKey);

                    if (providedBytes.Length == 0 ||
                        !CryptographicOperations.FixedTimeEquals(providedBytes, expectedKeyBytes))
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        return;
                    }
                }

                await next();
            });
        }

        app.MapOpenApi().DisableRateLimiting();
        app.MapScalarApiReference(options =>
        {
            options.WithTitle("EmployeeDemo API Reference");
            options.WithDefaultHttpClient(ScalarTarget.CSharp, ScalarClient.HttpClient);
        }).DisableRateLimiting();
    }

    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        ResponseWriter = DatabaseHealthCheck.WriteJsonResponseAsync
    }).DisableRateLimiting();

    app.MapHealthChecks("/health/live", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("live"),
        ResponseWriter = DatabaseHealthCheck.WriteJsonResponseAsync
    }).DisableRateLimiting();

    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("ready"),
        ResponseWriter = DatabaseHealthCheck.WriteJsonResponseAsync
    }).DisableRateLimiting();

    app.MapControllers();

    app.Lifetime.ApplicationStarted.Register(() =>
    {
        _ = Task.Run(() => StartupSummaryLogger.LogStartupSummaryAsync(
            app,
            docsEnabled,
            app.Lifetime.ApplicationStopping));
    });

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "EmployeeDemo.Api terminated unexpectedly during startup.");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}

/// <summary>
/// Entry point marker class exposed for WebApplicationFactory integration testing.
/// </summary>
public partial class Program
{
}
