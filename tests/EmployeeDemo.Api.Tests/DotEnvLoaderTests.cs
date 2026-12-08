using EmployeeDemo.Api.Utilities;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace EmployeeDemo.Api.Tests;

public sealed class DotEnvLoaderTests : IDisposable
{
    private readonly string _tempDir;

    public DotEnvLoaderTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"employeedemo-env-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void ParseFile_ParsesStandardQuotedAndDoubleUnderscoreKeys()
    {
        var envPath = Path.Combine(_tempDir, ".env");
        File.WriteAllLines(envPath,
        [
            "# Comment line",
            "export ConnectionStrings__DefaultConnection=\"Host=localhost;Port=5432;Database=test\"",
            "Cors__AllowedOriginsCsv='https://app.vercel.app'",
            "RateLimiting__PermitLimit=50 # inline comment",
            "MALFORMED_LINE_WITHOUT_EQUALS"
        ]);

        var parsed = DotEnvLoader.ParseFile(envPath);

        Assert.Equal("Host=localhost;Port=5432;Database=test", parsed["ConnectionStrings:DefaultConnection"]);
        Assert.Equal("https://app.vercel.app", parsed["Cors:AllowedOriginsCsv"]);
        Assert.Equal("50", parsed["RateLimiting:PermitLimit"]);
        Assert.False(parsed.ContainsKey("MALFORMED_LINE_WITHOUT_EQUALS"));
    }

    [Fact]
    public void AddLocalConfigurationSources_LoadsEnvAndLocalJsonInDevelopment_WithoutOverridingEnvVars()
    {
        File.WriteAllText(
            Path.Combine(_tempDir, ".env"),
            "ConnectionStrings__DefaultConnection=Host=dotenv-host;Database=dotenv\nOpenApi__Enabled=true\n");

        File.WriteAllText(
            Path.Combine(_tempDir, "appsettings.Local.json"),
            """
            {
              "ConnectionStrings": {
                "DefaultConnection": "Host=local-json-host;Database=local"
              }
            }
            """);

        var configBuilder = new ConfigurationBuilder();
        configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = ""
        });
        configBuilder.AddEnvironmentVariables("EMPLOYEEDEMO_TEST_");

        var previousEnv = Environment.GetEnvironmentVariable("EMPLOYEEDEMO_TEST_OpenApi__Enabled");
        try
        {
            Environment.SetEnvironmentVariable("EMPLOYEEDEMO_TEST_OpenApi__Enabled", "false");

            var env = new TestHostEnvironment("Development", _tempDir);
            DotEnvLoader.AddLocalConfigurationSources(configBuilder, env);

            var config = configBuilder.Build();
            Assert.Equal("Host=dotenv-host;Database=dotenv", config.GetConnectionString("DefaultConnection"));
            Assert.Equal("false", config["OpenApi:Enabled"]);
        }
        finally
        {
            Environment.SetEnvironmentVariable("EMPLOYEEDEMO_TEST_OpenApi__Enabled", previousEnv);
        }
    }

    [Fact]
    public void AddLocalConfigurationSources_IgnoresDotEnvOutsideDevelopment()
    {
        File.WriteAllText(
            Path.Combine(_tempDir, ".env"),
            "ConnectionStrings__DefaultConnection=Host=dotenv-host;Database=dotenv\n");

        var configBuilder = new ConfigurationBuilder();
        var env = new TestHostEnvironment("Production", _tempDir);

        DotEnvLoader.AddLocalConfigurationSources(configBuilder, env);
        var config = configBuilder.Build();

        Assert.Null(config.GetConnectionString("DefaultConnection"));
    }

    [Fact]
    public void AddLocalConfigurationSources_WorksWithWebApplicationBuilderConfigurationManager()
    {
        File.WriteAllText(
            Path.Combine(_tempDir, "appsettings.json"),
            """{ "ConnectionStrings": { "DefaultConnection": "" } }""");

        File.WriteAllText(
            Path.Combine(_tempDir, "appsettings.Local.json"),
            """{ "ConnectionStrings": { "DefaultConnection": "Host=local-host;Database=localdb" } }""");

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development",
            ContentRootPath = _tempDir
        });

        DotEnvLoader.AddLocalConfigurationSources(builder.Configuration, builder.Environment);

        Assert.Equal("Host=local-host;Database=localdb", builder.Configuration.GetConnectionString("DefaultConnection"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public TestHostEnvironment(string environmentName, string contentRootPath)
        {
            EnvironmentName = environmentName;
            ContentRootPath = contentRootPath;
            ApplicationName = "EmployeeDemo.Api.Tests";
            ContentRootFileProvider = new PhysicalFileProvider(contentRootPath);
        }

        public string EnvironmentName { get; set; }
        public string ApplicationName { get; set; }
        public string ContentRootPath { get; set; }
        public IFileProvider ContentRootFileProvider { get; set; }
    }
}
