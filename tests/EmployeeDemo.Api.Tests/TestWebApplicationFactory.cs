using System.Data.Common;
using EmployeeDemo.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EmployeeDemo.Api.Tests;

/// <summary>
/// Isolated WebApplicationFactory backed by a per-instance SQLite in-memory relational database.
/// </summary>
public sealed class TestWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _sqliteConnection;
    private readonly string _environmentName;
    private readonly Dictionary<string, string?> _configOverrides;
    private readonly bool _useUnconfiguredPostgres;

    public TestWebApplicationFactory(
        string environmentName = "Development",
        Dictionary<string, string?>? configOverrides = null,
        bool useUnconfiguredPostgres = false)
    {
        _environmentName = environmentName;
        _configOverrides = configOverrides ?? new Dictionary<string, string?>();
        _useUnconfiguredPostgres = useUnconfiguredPostgres;
        _sqliteConnection = new SqliteConnection("DataSource=:memory:");
        _sqliteConnection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environmentName);

        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            var settings = new Dictionary<string, string?>(_configOverrides);
            if (_useUnconfiguredPostgres)
            {
                settings["ConnectionStrings:DefaultConnection"] = string.Empty;
                settings["DATABASE_URL"] = string.Empty;
            }
            else if (!settings.ContainsKey("ConnectionStrings:DefaultConnection"))
            {
                settings["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=test";
            }

            configBuilder.AddInMemoryCollection(settings);
        });

        if (_useUnconfiguredPostgres)
        {
            return;
        }

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<EmployeeDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<EmployeeDbContext>>();
            services.RemoveAll<DbConnection>();

            services.AddDbContext<EmployeeDbContext>(options =>
                options.UseSqlite(_sqliteConnection));

            using var scope = services.BuildServiceProvider().CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<EmployeeDbContext>();
            dbContext.Database.EnsureCreated();
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _sqliteConnection.Dispose();
        }
    }
}
