using System.ComponentModel.DataAnnotations;

namespace EmployeeDemo.Api.Options;

/// <summary>
/// CORS configuration options supporting both array and CSV environment variable formats.
/// </summary>
public sealed class CorsOptions
{
    public const string SectionName = "Cors";

    public string[] AllowedOrigins { get; set; } = [];

    /// <summary>
    /// Optional comma-separated list of allowed origins (useful for Render environment variables).
    /// </summary>
    public string? AllowedOriginsCsv { get; set; }

    public bool AllowCredentials { get; set; }

    public string[] ResolveOrigins(bool isDevelopment)
    {
        var origins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var origin in AllowedOrigins)
        {
            if (!string.IsNullOrWhiteSpace(origin))
            {
                origins.Add(origin.Trim().TrimEnd('/'));
            }
        }

        if (!string.IsNullOrWhiteSpace(AllowedOriginsCsv))
        {
            foreach (var origin in AllowedOriginsCsv.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                origins.Add(origin.TrimEnd('/'));
            }
        }

        if (origins.Count == 0 && isDevelopment)
        {
            origins.Add("http://localhost:4200");
            origins.Add("https://localhost:4200");
        }

        return [.. origins];
    }
}

/// <summary>
/// Database connection, pooling, and resiliency options for Supabase PostgreSQL.
/// </summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    [Range(1, 100)]
    public int MaxPoolSize { get; set; } = 15;

    [Range(0, 50)]
    public int MinPoolSize { get; set; } = 0;

    [Range(1, 120)]
    public int ConnectionTimeoutSeconds { get; set; } = 15;

    [Range(1, 300)]
    public int CommandTimeoutSeconds { get; set; } = 30;

    [Range(0, 10)]
    public int MaxRetryCount { get; set; } = 3;

    [Range(1, 60)]
    public int MaxRetryDelaySeconds { get; set; } = 5;

    public bool ApplyMigrationsOnStartup { get; set; } = false;

    public bool CheckConnectionOnStartup { get; set; } = true;
}

/// <summary>
/// OpenAPI and Scalar UI exposure configuration options.
/// </summary>
public sealed class OpenApiOptions
{
    public const string SectionName = "OpenApi";

    public bool Enabled { get; set; }

    /// <summary>
    /// Optional shared access key header (<c>X-Docs-Key</c>) or query parameter (<c>key</c>)
    /// required when OpenAPI/Scalar is explicitly enabled outside Development.
    /// </summary>
    public string? AccessKey { get; set; }
}

/// <summary>
/// Fixed-window rate limiting configuration options.
/// </summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; set; } = true;

    [Range(1, 100_000)]
    public int PermitLimit { get; set; } = 100;

    [Range(1, 3600)]
    public int WindowSeconds { get; set; } = 60;

    [Range(0, 1000)]
    public int QueueLimit { get; set; } = 0;
}
