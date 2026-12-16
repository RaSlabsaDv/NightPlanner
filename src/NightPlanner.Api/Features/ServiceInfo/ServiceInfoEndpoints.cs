using System.Reflection;
using Microsoft.AspNetCore.Http.HttpResults;

namespace NightPlanner.Api.Features.ServiceInfo;

/// <summary>
/// Placeholder feature that fixes the endpoint pattern: one static class per feature, one MapGroup, handlers as
/// static methods with injected dependencies. Also exposes the server's notion of "now" (via TimeProvider).
/// </summary>
public static class ServiceInfoEndpoints
{
    private static readonly string Version =
        typeof(ServiceInfoEndpoints).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "unknown";

    public static IEndpointRouteBuilder MapServiceInfoEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/info").WithTags("Info");
        group.MapGet("/", GetInfo)
            .WithName("GetServiceInfo")
            .WithSummary("Service name, version and current server time (UTC).");
        return app;
    }

    internal static Ok<ServiceInfoResponse> GetInfo(TimeProvider timeProvider) =>
        TypedResults.Ok(new ServiceInfoResponse("NightPlanner", Version, timeProvider.GetUtcNow()));
}

public sealed record ServiceInfoResponse(string Name, string Version, DateTimeOffset ServerTimeUtc);
