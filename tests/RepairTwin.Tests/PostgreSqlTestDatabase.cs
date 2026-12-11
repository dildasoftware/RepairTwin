using Npgsql;
using Xunit;

namespace RepairTwin.Tests;

internal sealed class PostgreSqlFactAttribute : FactAttribute
{
    public PostgreSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgreSqlTestDatabase.EnvironmentVariable)))
        {
            Skip = $"Set {PostgreSqlTestDatabase.EnvironmentVariable} for the local synthetic PostgreSQL integration tests.";
        }
    }
}

internal sealed class PostgreSqlTestDatabase(string adminConnectionString, string databaseName) : IAsyncDisposable
{
    public const string EnvironmentVariable = "REPAIRTWIN_E1_POSTGRES_TEST";

    public string ConnectionString => new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = databaseName }.ConnectionString;

    public static async Task<PostgreSqlTestDatabase> CreateAsync()
    {
        var setting = Environment.GetEnvironmentVariable(EnvironmentVariable)
            ?? throw new InvalidOperationException("A local synthetic PostgreSQL test connection is required.");
        var admin = new NpgsqlConnectionStringBuilder(setting) { Pooling = false };
        if (admin.Host is not ("127.0.0.1" or "::1" or "localhost") || admin.Database != "postgres")
        {
            throw new InvalidOperationException("The test connection must target the local synthetic cluster's postgres database.");
        }

        var databaseName = $"repairtwin_e1_{Guid.NewGuid():N}";
        await ExecuteAsync(admin.ConnectionString, $"CREATE DATABASE {databaseName}");
        return new PostgreSqlTestDatabase(admin.ConnectionString, databaseName);
    }

    public async ValueTask DisposeAsync() => await ExecuteAsync(adminConnectionString, $"DROP DATABASE {databaseName}");

    public static async Task ExecuteAsync(string connectionString, string statement)
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        await using var command = source.CreateCommand(statement);
        await command.ExecuteNonQueryAsync();
    }
}
