using System.Net;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Core;
using RepairTwin.Data;

namespace RepairTwin.Api;

public static class ServiceIntakeDemo
{
    public static async Task<(WebApplication App, IReadOnlyList<DemoBranchLogin> Logins)> CreateAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(options =>
        {
            // The demo controls its sole listener, including when host configuration contains other endpoints.
            options.Configure(new ConfigurationManager(), reloadOnChange: false);
            options.Listen(IPAddress.Loopback, 0);
        });
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
        builder.Services.AddProblemDetails();
        builder.Services.AddAuthentication(DemoBranchAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, DemoBranchAuthentication>(DemoBranchAuthentication.SchemeName, _ => { });
        builder.Services.AddAuthorizationBuilder().AddPolicy(DemoBranchAccess.PolicyName, policy => policy
            .RequireAuthenticatedUser().RequireAssertion(DemoBranchAccess.MatchesRoute));
        builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<DeviceAppearance>(allowIntegerValues: false));
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<ServiceStatus>(allowIntegerValues: false));
        });

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = $"RepairTwin-E1-{Guid.NewGuid():N}",
            Mode = SqliteOpenMode.Memory,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true,
            Pooling = false
        }.ToString();

        // The host owns the connection that keeps the database alive between request scopes.
        builder.Services.AddSingleton(_ => new SqliteConnection(connectionString));
        builder.Services.AddDbContext<RepairTwinDbContext>(options => options.UseSqlite(connectionString));
        builder.Services.AddSingleton<DemoBranchDirectory>();
        builder.Services.AddScoped<DemoBranchIntake>();
        builder.Services.AddSingleton(TimeProvider.System);

        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseAuthentication();
        app.UseAuthorization();
        ServiceIntakeEndpoints.Map(app);

        try
        {
            await app.Services.GetRequiredService<SqliteConnection>().OpenAsync();
            await using var scope = app.Services.CreateAsyncScope();
            var workspace = new IntakeWorkspace(scope.ServiceProvider.GetRequiredService<RepairTwinDbContext>());
            await workspace.MigrateAsync();
            var directory = app.Services.GetRequiredService<DemoBranchDirectory>();
            await directory.SeedAsync(workspace);
            return (app, directory.Logins);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }
}
