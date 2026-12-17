using Microsoft.AspNetCore.Http.HttpResults;
using NightPlanner.Infrastructure.Seeding;

namespace NightPlanner.Api.Features.Dev;

/// <summary>Development-only helpers; not mapped in any other environment.</summary>
public static class DevEndpoints
{
    public static IEndpointRouteBuilder MapDevEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/dev").WithTags("Dev");
        group.MapPost("/seed", SeedSmall)
            .WithName("SeedSmallDataset")
            .WithSummary("Development only: generate the small dataset (same seed → same data). 409 if the database is not empty and reset is false.");
        return app;
    }

    internal static async Task<Results<Ok<SeedResult>, ProblemHttpResult>> SeedSmall(
        DatabaseSeeder seeder, CancellationToken cancellationToken, long seed = 42, bool reset = false, DateOnly? start = null)
    {
        try
        {
            var parameters = new SeedParameters(SeedScale.Small, seed, start ?? SeedParameters.DefaultSemesterStart);
            return TypedResults.Ok(await seeder.SeedAsync(parameters, reset, cancellationToken));
        }
        catch (DatabaseNotEmptyException ex)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Database is not empty",
                detail: ex.Message,
                extensions: new Dictionary<string, object?> { ["code"] = "database_not_empty" });
        }
    }
}
