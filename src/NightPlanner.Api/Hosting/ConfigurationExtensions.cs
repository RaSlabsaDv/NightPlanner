using System.Globalization;

namespace NightPlanner.Api.Hosting;

internal static class ConfigurationExtensions
{
    public const string ConnectionStringName = "Default";

    /// <summary>Reads <c>ConnectionStrings:Default</c> (env <c>ConnectionStrings__Default</c>); throws if it is missing.</summary>
    public static string GetRequiredConnectionString(this IConfiguration configuration)
    {
        var value = configuration.GetConnectionString(ConnectionStringName);
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is not configured. Set the ConnectionStrings__{ConnectionStringName} environment variable.")
            : value;
    }

    /// <summary>
    /// Boolean switch. Missing or empty (e.g. <c>Database__MigrateOnStartup=</c>) means false; any other value must be
    /// <c>true</c>/<c>false</c> (case-insensitive), otherwise startup fails instead of guessing.
    /// </summary>
    public static bool GetFlag(this IConfiguration configuration, string key)
    {
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value))
            return false;
        return bool.TryParse(value.Trim(), out var flag)
            ? flag
            : throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"Configuration '{key}' must be 'true' or 'false', was '{value}'."));
    }
}
