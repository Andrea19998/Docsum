using Npgsql;
using Testcontainers.PostgreSql;

namespace Docsum.IntegrationTests.Infrastructure;

/// <summary>
/// One throwaway PostgreSQL container for the whole test run. Every test gets its own empty
/// database in it (see <see cref="CreateDatabaseAsync"/>), so tests never see each other's data.
/// </summary>
public sealed class PostgresContainer : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container;

    public PostgresContainer()
    {
        UsePodmanWhenDockerIsMissing();
        _container = new PostgreSqlBuilder("docker.io/library/postgres:16-alpine") // same as the dev database
            .Build();
    }

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    public async Task<string> CreateDatabaseAsync()
    {
        var name = $"docsum_test_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(_container.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
    }

    /// <summary>
    /// Testcontainers talks to the Docker API. Rootless Podman offers the same API on a user socket
    /// (<c>systemctl --user start podman.socket</c>); point Testcontainers at it unless DOCKER_HOST is set.
    /// </summary>
    private static void UsePodmanWhenDockerIsMissing()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOCKER_HOST"))) return;
        if (File.Exists("/var/run/docker.sock")) return;

        var runtimeDir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        var podmanSocket = runtimeDir is null ? null : Path.Combine(runtimeDir, "podman", "podman.sock");
        if (podmanSocket is not null && File.Exists(podmanSocket))
            Environment.SetEnvironmentVariable("DOCKER_HOST", $"unix://{podmanSocket}");
    }
}

[CollectionDefinition(Name)]
public class DatabaseCollection : ICollectionFixture<PostgresContainer>
{
    public const string Name = "Database";
}
