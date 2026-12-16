namespace NightPlanner.Api.Hosting;

internal static class OpenApiExtensions
{
    public const string DocumentPath = "/openapi/v1.json";

    /// <summary>Built-in OpenAPI document at /openapi/v1.json and Swagger UI at /swagger reading it.</summary>
    public static WebApplication MapOpenApiWithSwaggerUi(this WebApplication app)
    {
        app.MapOpenApi();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint(DocumentPath, "NightPlanner v1");
            options.RoutePrefix = "swagger";
        });
        return app;
    }
}
