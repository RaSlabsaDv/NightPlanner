# Build context: repository root (needs global.json, Directory.*.props and the referenced projects).
# The SDK tag equals global.json's sdk.version (rollForward: latestPatch); bump both together (a test checks it).
FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS build
WORKDIR /src

# Restore first, from project files only, so the layer is cached until a dependency changes.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/NightPlanner.Domain/NightPlanner.Domain.csproj src/NightPlanner.Domain/
COPY src/NightPlanner.Scheduling/NightPlanner.Scheduling.csproj src/NightPlanner.Scheduling/
COPY src/NightPlanner.Infrastructure/NightPlanner.Infrastructure.csproj src/NightPlanner.Infrastructure/
COPY src/NightPlanner.Api/NightPlanner.Api.csproj src/NightPlanner.Api/
RUN dotnet restore src/NightPlanner.Api/NightPlanner.Api.csproj

COPY src/ src/
RUN dotnet publish src/NightPlanner.Api/NightPlanner.Api.csproj -c Release --no-restore -o /app/publish -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "NightPlanner.Api.dll"]
