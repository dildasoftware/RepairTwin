using System.Diagnostics;
using Npgsql;

namespace RepairTwin.Tests;

internal sealed class PostgreSqlBackupFactAttribute : PostgreSqlFactAttribute
{
    public PostgreSqlBackupFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgreSqlBackupTools.EnvironmentVariable)))
        {
            Skip ??= $"Set {PostgreSqlBackupTools.EnvironmentVariable} to the PostgreSQL tools directory.";
        }
    }
}

internal static class PostgreSqlBackupTools
{
    public const string EnvironmentVariable = "REPAIRTWIN_E1_POSTGRES_TOOLS";

    public static Task DumpAsync(PostgreSqlTestDatabase source, string archive) => RunAsync("pg_dump", source,
        ["--format=custom", "--schema=repairtwin_e1", "--file", archive]);

    public static Task RestoreAsync(PostgreSqlTestDatabase target, string archive) => RunAsync("pg_restore", target,
        ["--single-transaction", "--exit-on-error", "--no-owner", "--no-privileges", archive]);

    private static async Task RunAsync(string tool, PostgreSqlTestDatabase database, string[] arguments)
    {
        var directory = Environment.GetEnvironmentVariable(EnvironmentVariable)
            ?? throw new InvalidOperationException("The PostgreSQL tools directory is missing.");
        var executable = Path.Combine(Path.GetFullPath(directory), tool + (OperatingSystem.IsWindows() ? ".exe" : ""));
        if (!File.Exists(executable))
        {
            throw new FileNotFoundException($"PostgreSQL tool {tool} was not found.", executable);
        }

        var settings = new NpgsqlConnectionStringBuilder(database.ConnectionString);
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        string[] connectionArguments = ["--host", settings.Host!, "--port", settings.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--username", settings.Username!, "--dbname", settings.Database!, "--no-password"];
        foreach (var argument in connectionArguments.Concat(arguments))
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Remove("PGHOSTADDR");
        start.Environment.Remove("PGSERVICE");
        start.Environment.Remove("PGOPTIONS");
        start.Environment["PGPASSWORD"] = settings.Password ?? "";
        start.Environment["PGSSLMODE"] = settings.SslMode switch
        {
            SslMode.VerifyCA => "verify-ca",
            SslMode.VerifyFull => "verify-full",
            _ => settings.SslMode.ToString().ToLowerInvariant()
        };

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {tool}.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill();
                await process.WaitForExitAsync();
            }
            throw new TimeoutException($"{tool} did not finish in 45 seconds.");
        }

        await output;
        var diagnostic = await errors;
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{tool} exited with code {process.ExitCode}: {diagnostic}");
        }
    }
}
