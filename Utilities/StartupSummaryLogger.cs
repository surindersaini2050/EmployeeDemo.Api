using System.Reflection;
using System.Text;
using EmployeeDemo.Api.Data;
using EmployeeDemo.Api.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EmployeeDemo.Api.Utilities;

/// <summary>
/// Checks startup database connectivity and prints a clear startup diagnostic summary to the console.
/// </summary>
public static class StartupSummaryLogger
{
    public static async Task LogStartupSummaryAsync(
        WebApplication app,
        bool docsMapped,
        CancellationToken cancellationToken)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
        var dbOptions = app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        var metadata = ConnectionStringHelper.GetSafeMetadata(app.Configuration, dbOptions);

        var (dbStatus, startupStatus) = await ProbeDatabaseStatusAsync(
            app.Services,
            app.Configuration,
            dbOptions,
            cancellationToken);

        var assembly = typeof(Program).Assembly;
        var appName = assembly.GetName().Name ?? "EmployeeDemo.Api";
        var appVersion = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion?.Split('+')[0]
            ?? assembly.GetName().Version?.ToString()
            ?? "1.0.0";

        var boundUrls = app.Urls.Count > 0 ? app.Urls.ToArray() : ["Not bound"];
        var primaryUrl = SelectPrimaryUrl(boundUrls);
        var openApiUrl = docsMapped
            ? (primaryUrl is not null ? $"{primaryUrl}/openapi/v1.json" : "/openapi/v1.json")
            : "Disabled";
        var scalarUrl = docsMapped
            ? (primaryUrl is not null ? $"{primaryUrl}/scalar" : "/scalar")
            : "Disabled";

        logger.LogInformation(
            "{AppName} v{Version} | Environment={Environment} | StartupStatus={StartupStatus} | Database={DatabaseStatus} | Host={DbHost} | Port={DbPort} | Urls={Urls}",
            appName,
            appVersion,
            app.Environment.EnvironmentName,
            startupStatus,
            dbStatus,
            metadata.Host ?? "N/A",
            metadata.Port?.ToString() ?? "N/A",
            string.Join(", ", boundUrls));

        if (app.Environment.IsDevelopment())
        {
            var sb = new StringBuilder();
            sb.AppendLine();
            sb.AppendLine("============================================================");
            sb.AppendLine($"  Application : {appName} v{appVersion}");
            sb.AppendLine($"  Environment : {app.Environment.EnvironmentName}");
            sb.AppendLine($"  App URL(s)  : {string.Join(", ", boundUrls)}");
            sb.AppendLine($"  OpenAPI JSON: {openApiUrl}");
            sb.AppendLine($"  Scalar UI   : {scalarUrl}");
            sb.AppendLine($"  Database    : {dbStatus}");
            sb.AppendLine($"  Status      : {startupStatus}");
            sb.AppendLine("============================================================");
            Console.WriteLine(sb.ToString());
        }
    }

    private static async Task<(string DatabaseStatus, string StartupStatus)> ProbeDatabaseStatusAsync(
        IServiceProvider services,
        IConfiguration configuration,
        DatabaseOptions dbOptions,
        CancellationToken cancellationToken)
    {
        using var scope = services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EmployeeDbContext>();
        var isRelational = dbContext.Database.IsRelational();

        var rawConnection = ConnectionStringHelper.ResolveRawConnectionString(configuration);
        if (isRelational && string.IsNullOrWhiteSpace(rawConnection))
        {
            return ("Not Configured (set ConnectionStrings:DefaultConnection or DATABASE_URL)", "Started (Degraded - Database Not Configured)");
        }

        if (!dbOptions.CheckConnectionOnStartup)
        {
            return ("Configured (startup probe skipped)", "Started");
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            if (isRelational)
            {
                await dbContext.Database.ExecuteSqlRawAsync("SELECT 1", timeoutCts.Token);
            }
            else
            {
                await dbContext.Database.CanConnectAsync(timeoutCts.Token);
            }

            return ("Connected (PostgreSQL)", "Started (Healthy)");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ("Unavailable (connection probe timed out)", "Started (Degraded - Database Timeout)");
        }
        catch
        {
            return ("Unavailable (connection check failed)", "Started (Degraded - Database Unavailable)");
        }
    }

    private static string? SelectPrimaryUrl(string[] urls)
    {
        var validUrls = urls
            .Where(u => u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (validUrls.Length == 0)
        {
            return null;
        }

        var chosen = validUrls.FirstOrDefault(u => u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                     ?? validUrls[0];

        return chosen
            .Replace("://0.0.0.0:", "://localhost:", StringComparison.OrdinalIgnoreCase)
            .Replace("://[::]:", "://localhost:", StringComparison.OrdinalIgnoreCase)
            .Replace("://+:", "://localhost:", StringComparison.OrdinalIgnoreCase)
            .TrimEnd('/');
    }
}
