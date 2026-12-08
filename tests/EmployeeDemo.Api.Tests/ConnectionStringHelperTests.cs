using EmployeeDemo.Api.Options;
using EmployeeDemo.Api.Utilities;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace EmployeeDemo.Api.Tests;

public sealed class ConnectionStringHelperTests
{
    [Fact]
    public void BuildNormalizedConnectionString_ReturnsNull_WhenUnconfigured()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();

        var result = ConnectionStringHelper.BuildNormalizedConnectionString(config, new DatabaseOptions());

        Assert.Null(result);
    }

    [Fact]
    public void BuildNormalizedConnectionString_EnforcesSslAndPooling_ForSupabaseSessionPooler()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Host=aws-0-ap-south-1.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.demo;Password=secret"
            })
            .Build();

        var result = ConnectionStringHelper.BuildNormalizedConnectionString(config, new DatabaseOptions());

        Assert.NotNull(result);
        var parsed = new NpgsqlConnectionStringBuilder(result);
        Assert.Equal("aws-0-ap-south-1.pooler.supabase.com", parsed.Host);
        Assert.Equal(5432, parsed.Port);
        Assert.Equal(SslMode.Require, parsed.SslMode);
        Assert.True(parsed.Pooling);
        Assert.Equal(15, parsed.MaxPoolSize);
        Assert.Equal(0, parsed.MinPoolSize);
    }

    [Fact]
    public void BuildNormalizedConnectionString_AppliesTransactionPoolerSettings_ForPort6543()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DATABASE_URL"] =
                    "postgresql://postgres.demo:p%40ss%3Aword@aws-0-ap-south-1.pooler.supabase.com:6543/postgres"
            })
            .Build();

        var result = ConnectionStringHelper.BuildNormalizedConnectionString(config, new DatabaseOptions());

        Assert.NotNull(result);
        var parsed = new NpgsqlConnectionStringBuilder(result);
        Assert.Equal(6543, parsed.Port);
        Assert.Equal("p@ss:word", parsed.Password);
        Assert.Equal(SslMode.Require, parsed.SslMode);
        Assert.Equal(0, parsed.MaxAutoPrepare);
        Assert.True(parsed.NoResetOnClose);
    }

    [Fact]
    public void BuildNormalizedConnectionString_Throws_WhenSslDisabledForRemoteHost()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Host=db.example.com;Port=5432;Database=postgres;Username=user;Password=pass;SSL Mode=Disable"
            })
            .Build();

        Assert.Throws<InvalidOperationException>(() =>
            ConnectionStringHelper.BuildNormalizedConnectionString(config, new DatabaseOptions()));
    }

    [Fact]
    public void GetSafeMetadata_NeverExposesCredentials()
    {
        const string secretPassword = "SuperSecretPassword123!";
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    $"Host=aws-0-ap-south-1.pooler.supabase.com;Port=6543;Database=postgres;Username=postgres.abc;Password={secretPassword}"
            })
            .Build();

        var metadata = ConnectionStringHelper.GetSafeMetadata(config, new DatabaseOptions());

        Assert.True(metadata.IsConfigured);
        Assert.Equal("aws-0-ap-south-1.pooler.supabase.com", metadata.Host);
        Assert.Equal(6543, metadata.Port);
        Assert.True(metadata.IsTransactionPooler);
        Assert.DoesNotContain(secretPassword, metadata.ToString());
    }
}
