using EmployeeDemo.Api.Options;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace EmployeeDemo.Api.Utilities;

/// <summary>
/// Sanitizes and normalizes PostgreSQL / Supabase connection strings from configuration or URI environment variables.
/// </summary>
public static class ConnectionStringHelper
{
    public sealed record SafeConnectionMetadata(
        bool IsConfigured,
        string? Host,
        int? Port,
        string? Database,
        string? SslMode,
        bool IsTransactionPooler);

    /// <summary>
    /// Resolves the raw connection string from <c>ConnectionStrings:DefaultConnection</c> or <c>DATABASE_URL</c>.
    /// </summary>
    public static string? ResolveRawConnectionString(IConfiguration configuration)
    {
        var defaultConn = configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(defaultConn))
        {
            return defaultConn.Trim();
        }

        var databaseUrl = configuration["DATABASE_URL"];
        return string.IsNullOrWhiteSpace(databaseUrl) ? null : databaseUrl.Trim();
    }

    /// <summary>
    /// Normalizes key-value or <c>postgres://</c> connection strings with Supabase-compatible pooling and SSL defaults.
    /// </summary>
    public static string? BuildNormalizedConnectionString(IConfiguration configuration, DatabaseOptions dbOptions)
    {
        var raw = ResolveRawConnectionString(configuration);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var builder = ParseToNpgsqlBuilder(raw, out var explicitKeys);

        if (builder.Port == 0)
        {
            builder.Port = 5432;
        }

        // Enforce SSL for non-local hosts unless the caller explicitly configured SSL Mode.
        var isLocalHost = IsLocalHost(builder.Host);
        if (!isLocalHost && builder.SslMode == SslMode.Disable)
        {
            throw new InvalidOperationException(
                "SSL Mode cannot be disabled for non-local PostgreSQL connections.");
        }

        if (!isLocalHost && !explicitKeys.Contains("sslmode"))
        {
            builder.SslMode = SslMode.Require;
        }

        // Apply pooling and timeout defaults when not explicitly overridden in the connection string.
        if (!explicitKeys.Contains("pooling"))
        {
            builder.Pooling = true;
        }

        if (!explicitKeys.Contains("minpoolsize") && !explicitKeys.Contains("minimumpoolsize"))
        {
            builder.MinPoolSize = dbOptions.MinPoolSize;
        }

        if (!explicitKeys.Contains("maxpoolsize") && !explicitKeys.Contains("maximumpoolsize"))
        {
            builder.MaxPoolSize = dbOptions.MaxPoolSize;
        }

        if (!explicitKeys.Contains("timeout") && !explicitKeys.Contains("connectiontimeout"))
        {
            builder.Timeout = dbOptions.ConnectionTimeoutSeconds;
        }

        if (!explicitKeys.Contains("commandtimeout"))
        {
            builder.CommandTimeout = dbOptions.CommandTimeoutSeconds;
        }

        // Supavisor / PgBouncer transaction pooler (port 6543) does not preserve session state or prepared statements.
        if (builder.Port == 6543)
        {
            if (!explicitKeys.Contains("maxautoprepare"))
            {
                builder.MaxAutoPrepare = 0;
            }

            if (!explicitKeys.Contains("noresetonclose"))
            {
                builder.NoResetOnClose = true;
            }
        }

        return builder.ConnectionString;
    }

    /// <summary>
    /// Extracts non-sensitive metadata from the configured connection string for diagnostics and logging.
    /// Never includes passwords or usernames.
    /// </summary>
    public static SafeConnectionMetadata GetSafeMetadata(IConfiguration configuration, DatabaseOptions dbOptions)
    {
        try
        {
            var normalized = BuildNormalizedConnectionString(configuration, dbOptions);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return new SafeConnectionMetadata(false, null, null, null, null, false);
            }

            var builder = new NpgsqlConnectionStringBuilder(normalized);
            return new SafeConnectionMetadata(
                IsConfigured: true,
                Host: builder.Host,
                Port: builder.Port,
                Database: builder.Database,
                SslMode: builder.SslMode.ToString(),
                IsTransactionPooler: builder.Port == 6543);
        }
        catch
        {
            return new SafeConnectionMetadata(true, "<invalid-format>", null, null, null, false);
        }
    }

    private static NpgsqlConnectionStringBuilder ParseToNpgsqlBuilder(
        string raw,
        out HashSet<string> explicitKeys)
    {
        explicitKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri))
            {
                throw new InvalidOperationException("PostgreSQL connection URI is malformed.");
            }

            var userInfo = uri.UserInfo.Split(':', 2);
            var username = userInfo.Length > 0 ? Uri.UnescapeDataString(userInfo[0]) : string.Empty;
            var password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty;

            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = uri.Host,
                Port = uri.Port > 0 ? uri.Port : 5432,
                Database = uri.AbsolutePath.TrimStart('/'),
                Username = username,
                Password = password
            };

            if (!string.IsNullOrWhiteSpace(uri.Query))
            {
                ApplyUriQueryParameters(builder, uri.Query, explicitKeys);
            }

            return builder;
        }

        ExtractKeyValueKeys(raw, explicitKeys);
        return new NpgsqlConnectionStringBuilder(raw);
    }

    private static void ApplyUriQueryParameters(
        NpgsqlConnectionStringBuilder builder,
        string query,
        HashSet<string> explicitKeys)
    {
        var pairs = query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
        foreach (var pair in pairs)
        {
            var kv = pair.Split('=', 2);
            var key = Uri.UnescapeDataString(kv[0]).Trim();
            var normalizedKey = NormalizeKey(key);
            if (!string.IsNullOrEmpty(normalizedKey))
            {
                explicitKeys.Add(normalizedKey);
            }

            var value = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]).Trim() : string.Empty;

            if (normalizedKey.Equals("sslmode", StringComparison.OrdinalIgnoreCase) &&
                Enum.TryParse<SslMode>(value.Replace("-", string.Empty), ignoreCase: true, out var sslMode))
            {
                builder.SslMode = sslMode;
            }
            else if (normalizedKey.Equals("pgbouncer", StringComparison.OrdinalIgnoreCase) &&
                     value.Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                builder.MaxAutoPrepare = 0;
                builder.NoResetOnClose = true;
                explicitKeys.Add("maxautoprepare");
                explicitKeys.Add("noresetonclose");
            }
        }
    }

    private static void ExtractKeyValueKeys(string raw, HashSet<string> explicitKeys)
    {
        var index = 0;
        while (index < raw.Length)
        {
            while (index < raw.Length && (raw[index] == ';' || char.IsWhiteSpace(raw[index])))
            {
                index++;
            }

            if (index >= raw.Length)
            {
                break;
            }

            var eqIndex = raw.IndexOf('=', index);
            if (eqIndex < 0)
            {
                break;
            }

            var key = NormalizeKey(raw[index..eqIndex]);
            if (!string.IsNullOrEmpty(key))
            {
                explicitKeys.Add(key);
            }

            index = eqIndex + 1;
            while (index < raw.Length && char.IsWhiteSpace(raw[index]))
            {
                index++;
            }

            if (index < raw.Length && (raw[index] == '\'' || raw[index] == '"'))
            {
                var quote = raw[index++];
                while (index < raw.Length)
                {
                    if (raw[index] == quote)
                    {
                        index++;
                        if (index < raw.Length && raw[index] == quote)
                        {
                            index++;
                            continue;
                        }

                        break;
                    }

                    index++;
                }
            }

            while (index < raw.Length && raw[index] != ';')
            {
                index++;
            }
        }
    }

    private static string NormalizeKey(string key) =>
        key.Replace(" ", string.Empty, StringComparison.Ordinal)
           .Replace("_", string.Empty, StringComparison.Ordinal)
           .Replace("-", string.Empty, StringComparison.Ordinal)
           .Trim()
           .ToLowerInvariant();

    private static bool IsLocalHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("127.0.0.1", StringComparison.Ordinal) ||
               host.Equals("::1", StringComparison.Ordinal);
    }
}
