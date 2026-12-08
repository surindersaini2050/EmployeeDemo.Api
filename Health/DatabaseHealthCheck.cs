using System.Text.Json;
using EmployeeDemo.Api.Data;
using EmployeeDemo.Api.Utilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EmployeeDemo.Api.Health;

/// <summary>
/// Verifies PostgreSQL / Supabase database connectivity with bounded timeouts and sanitized errors.
/// </summary>
public sealed class DatabaseHealthCheck : IHealthCheck
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    private readonly EmployeeDbContext _dbContext;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DatabaseHealthCheck> _logger;

    public DatabaseHealthCheck(
        EmployeeDbContext dbContext,
        IConfiguration configuration,
        ILogger<DatabaseHealthCheck> logger)
    {
        _dbContext = dbContext;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var isRelational = _dbContext.Database.IsRelational();
        if (isRelational)
        {
            var rawConnection = ConnectionStringHelper.ResolveRawConnectionString(_configuration);
            if (string.IsNullOrWhiteSpace(rawConnection))
            {
                return HealthCheckResult.Unhealthy(
                    "Database connection string is not configured.");
            }
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            if (isRelational)
            {
                await _dbContext.Database.ExecuteSqlRawAsync("SELECT 1", timeoutCts.Token);
            }
            else
            {
                await _dbContext.Database.CanConnectAsync(timeoutCts.Token);
            }

            return HealthCheckResult.Healthy("PostgreSQL database connection is healthy.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Database health check timed out after 5 seconds.");
            return HealthCheckResult.Unhealthy("Database health check timed out.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database health check failed.");
            return HealthCheckResult.Unhealthy("Database connectivity check failed.");
        }
    }

    /// <summary>
    /// Writes a consistent, sanitized JSON response for health check endpoints.
    /// </summary>
    public static Task WriteJsonResponseAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";

        var payload = new
        {
            status = report.Status.ToString(),
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
            timestampUtc = DateTimeOffset.UtcNow,
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                description = entry.Value.Description,
                durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 2)
            })
        };

        return context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }
}
