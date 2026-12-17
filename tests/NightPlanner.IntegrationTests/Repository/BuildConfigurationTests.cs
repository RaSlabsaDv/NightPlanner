using System.Text.Json;
using System.Text.RegularExpressions;
using NightPlanner.IntegrationTests.Infrastructure;

namespace NightPlanner.IntegrationTests.Repository;

/// <summary>Versions that live in several files and must move together.</summary>
public sealed partial class BuildConfigurationTests
{
    private static readonly string Root = FindRepositoryRoot();

    [Fact]
    public void ApiDockerfile_SdkImage_MatchesGlobalJson()
    {
        // global.json allows only latestPatch of its feature band; a floating "sdk:10.0" image moves to the next
        // band on Microsoft's schedule and then cannot build the solution.
        using var globalJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "global.json")));
        var sdk = globalJson.RootElement.GetProperty("sdk").GetProperty("version").GetString();
        var dockerfile = File.ReadAllText(Path.Combine(Root, "src", "NightPlanner.Api", "Dockerfile"));

        Assert.Equal(sdk, SdkImageTag().Match(dockerfile).Groups["tag"].Value);
    }

    [Fact]
    public void Compose_PostgresImage_MatchesTestcontainers() =>
        Assert.Contains($"image: {PostgresFixture.Image}", File.ReadAllText(Path.Combine(Root, "docker-compose.yml")));

    [Fact]
    public void Ci_NodeVersion_MatchesWebDockerfile()
    {
        var ci = File.ReadAllText(Path.Combine(Root, ".github", "workflows", "ci.yml"));
        var dockerfile = File.ReadAllText(Path.Combine(Root, "src", "NightPlanner.Web", "Dockerfile"));

        Assert.Equal(CiNodeVersion().Match(ci).Groups["v"].Value, NodeImage().Match(dockerfile).Groups["v"].Value);
    }

    [GeneratedRegex(@"FROM mcr\.microsoft\.com/dotnet/sdk:(?<tag>\S+) AS build")]
    private static partial Regex SdkImageTag();

    [GeneratedRegex(@"node-version: (?<v>\d+)")]
    private static partial Regex CiNodeVersion();

    [GeneratedRegex(@"FROM node:(?<v>\d+)")]
    private static partial Regex NodeImage();

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "NightPlanner.slnx")))
                return dir.FullName;
        }
        throw new InvalidOperationException("Repository root (NightPlanner.slnx) not found.");
    }
}
