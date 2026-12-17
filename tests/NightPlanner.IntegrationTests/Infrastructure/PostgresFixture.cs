using Microsoft.EntityFrameworkCore;
using NightPlanner.Infrastructure.Persistence;
using NightPlanner.IntegrationTests.Infrastructure;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace NightPlanner.IntegrationTests.Infrastructure;

/// <summary>
/// One PostgreSQL container per test run. The schema is migrated once into a template database;
/// every test gets its own database cloned from it (CREATE DATABASE … TEMPLATE), so tests never share state.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string Image = "postgres:17-alpine";
    private const string TemplateDatabase = "nightplanner_template";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image).Build();
    private readonly SemaphoreSlim _createLock = new(1, 1);
    private int _counter;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await ExecuteAdminAsync($"CREATE DATABASE {TemplateDatabase}", CancellationToken.None);

        var templateConnection = ConnectionStringFor(TemplateDatabase);
        await using (var context = CreateContext(templateConnection))
            await context.Database.MigrateAsync();

        // A template cannot be cloned while anyone is connected to it.
        NpgsqlConnection.ClearAllPools();
    }

    public async ValueTask DisposeAsync()
    {
        _createLock.Dispose();
        await _container.DisposeAsync();
    }

    /// <summary>Creates a fresh, fully migrated database and returns its connection string.</summary>
    public async Task<string> CreateDatabaseAsync(CancellationToken cancellationToken)
    {
        var name = $"test_{Interlocked.Increment(ref _counter)}";
        await _createLock.WaitAsync(cancellationToken);
        try
        {
            await ExecuteAdminAsync($"CREATE DATABASE {name} TEMPLATE {TemplateDatabase}", cancellationToken);
        }
        finally
        {
            _createLock.Release();
        }
        return ConnectionStringFor(name);
    }

    /// <summary>Creates an empty database (no schema) and returns its connection string.</summary>
    public async Task<string> CreateEmptyDatabaseAsync(CancellationToken cancellationToken)
    {
        var name = $"empty_{Interlocked.Increment(ref _counter)}";
        await ExecuteAdminAsync($"CREATE DATABASE {name}", cancellationToken);
        return ConnectionStringFor(name);
    }

    public static NightPlannerDbContext CreateContext(string connectionString)
    {
        var builder = new DbContextOptionsBuilder<NightPlannerDbContext>();
        NightPlannerDbContext.Configure(builder, connectionString);
        return new NightPlannerDbContext(builder.Options);
    }

    /// <summary>
    /// Pooling is off: every test has its own database, so pooled idle connections would accumulate per database
    /// and exhaust PostgreSQL's max_connections (100) once the suite has a few hundred tests ("53300: too many clients").
    /// </summary>
    private string ConnectionStringFor(string database) =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = database, Pooling = false }.ConnectionString;

    private async Task ExecuteAdminAsync(string sql, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(ConnectionStringFor("postgres"));
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
