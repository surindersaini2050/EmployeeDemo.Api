using Microsoft.Extensions.Configuration;

namespace EmployeeDemo.Api.Utilities;

/// <summary>
/// Parses local <c>.env</c> files into ASP.NET Core configuration key-value pairs without mutating process environment variables.
/// </summary>
public static class DotEnvLoader
{
    /// <summary>
    /// Parses lines from a <c>.env</c> file into configuration keys (converting <c>__</c> to <c>:</c>).
    /// </summary>
    public static Dictionary<string, string?> ParseFile(string filePath)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        if (!File.Exists(filePath))
        {
            return values;
        }

        foreach (var rawLine in File.ReadAllLines(filePath))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith("export ", StringComparison.OrdinalIgnoreCase))
            {
                line = line[7..].TrimStart();
            }

            var equalsIndex = line.IndexOf('=');
            if (equalsIndex <= 0)
            {
                continue;
            }

            var rawKey = line[..equalsIndex].Trim();
            if (string.IsNullOrEmpty(rawKey))
            {
                continue;
            }

            var rawValue = line[(equalsIndex + 1)..].Trim();
            var parsedValue = UnquoteValue(rawValue);
            var configKey = rawKey.Replace("__", ":", StringComparison.Ordinal);

            values[configKey] = parsedValue;
        }

        return values;
    }

    /// <summary>
    /// Registers local <c>appsettings.Local.json</c>, <c>appsettings.{Environment}.local.json</c>, and
    /// development <c>.env</c> files before environment variables and command-line sources so explicit
    /// deployment environment variables always retain higher precedence.
    /// </summary>
    public static void AddLocalConfigurationSources(
        IConfigurationBuilder configurationBuilder,
        IHostEnvironment environment)
    {
        var insertIndex = FindInsertIndexAfterAppSettings(configurationBuilder.Sources);

        var tempBuilder = new ConfigurationBuilder();

        tempBuilder.AddJsonFile(
            environment.ContentRootFileProvider,
            "appsettings.Local.json",
            optional: true,
            reloadOnChange: true);
        tempBuilder.AddJsonFile(
            environment.ContentRootFileProvider,
            $"appsettings.{environment.EnvironmentName}.local.json",
            optional: true,
            reloadOnChange: true);

        if (environment.IsDevelopment())
        {
            var envEntries = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in ParseFile(Path.Combine(environment.ContentRootPath, ".env")))
            {
                envEntries[entry.Key] = entry.Value;
            }

            foreach (var entry in ParseFile(Path.Combine(environment.ContentRootPath, $".env.{environment.EnvironmentName}")))
            {
                envEntries[entry.Key] = entry.Value;
            }

            if (envEntries.Count > 0)
            {
                tempBuilder.AddInMemoryCollection(envEntries);
            }
        }

        foreach (var source in tempBuilder.Sources)
        {
            configurationBuilder.Sources.Insert(insertIndex++, source);
        }
    }

    private static int FindInsertIndexAfterAppSettings(IList<IConfigurationSource> sources)
    {
        var lastAppSettingsIndex = -1;
        for (var i = 0; i < sources.Count; i++)
        {
            if (sources[i] is Microsoft.Extensions.Configuration.Json.JsonConfigurationSource jsonSource &&
                !string.IsNullOrWhiteSpace(jsonSource.Path) &&
                jsonSource.Path.StartsWith("appsettings.", StringComparison.OrdinalIgnoreCase))
            {
                lastAppSettingsIndex = i;
            }
        }

        if (lastAppSettingsIndex >= 0)
        {
            return lastAppSettingsIndex + 1;
        }

        for (var i = sources.Count - 1; i >= 0; i--)
        {
            var typeName = sources[i].GetType().Name;
            if (typeName.Contains("EnvironmentVariables", StringComparison.Ordinal))
            {
                return i;
            }
        }

        return sources.Count;
    }

    private static string UnquoteValue(string value)
    {
        if (value.Length >= 2 &&
            ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
        {
            return value[1..^1];
        }

        var commentIndex = value.IndexOf(" #", StringComparison.Ordinal);
        return commentIndex >= 0 ? value[..commentIndex].TrimEnd() : value;
    }
}
