using System.Text;
using Npgsql;
using RepairTwin.Api;
using Xunit;

namespace RepairTwin.Tests;

internal class PostgreSqlFactAttribute : FactAttribute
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

    public async Task InstallThroughAsync(int lastVersion)
    {
        var assembly = typeof(ServiceIntakeDemo).Assembly;
        var names = assembly.GetManifestResourceNames();
        var script = new StringBuilder("""
            CREATE SCHEMA repairtwin_e1;
            CREATE TABLE repairtwin_e1.schema_versions (version integer PRIMARY KEY);
            """);
        for (var version = 1; version <= lastVersion; version++)
        {
            var prefix = FormattableString.Invariant($"RepairTwin.Api.PostgreSql.{version:D3}_");
            var name = names.Single(item => item.StartsWith(prefix, StringComparison.Ordinal));
            await using var migration = assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($"Migration {name} is missing from the test assembly.");
            using var reader = new StreamReader(migration);
            script.AppendLine().AppendLine(await reader.ReadToEndAsync());
            script.AppendLine(FormattableString.Invariant($"INSERT INTO repairtwin_e1.schema_versions VALUES ({version});"));
        }

        await ExecuteAsync(ConnectionString, script.ToString());
    }

    public static async Task ExecuteAsync(string connectionString, string statement)
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        await using var command = source.CreateCommand(statement);
        await command.ExecuteNonQueryAsync();
    }
}
