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
}
