using System.Net;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RepairTwin.Application;
using RepairTwin.Core;
using RepairTwin.Data;

namespace RepairTwin.Api;

public static class ServiceIntakeDemo
{
    public static async Task<WebApplication> CreateAsync()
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
        builder.Services.AddScoped<IServiceRequestStore, SqliteServiceRequestStore>();
        builder.Services.AddScoped<ServiceIntake>();
        builder.Services.AddSingleton(TimeProvider.System);

        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        ServiceIntakeEndpoints.Map(app);

        try
        {
            await app.Services.GetRequiredService<SqliteConnection>().OpenAsync();
            await using var scope = app.Services.CreateAsyncScope();
            var workspace = new IntakeWorkspace(scope.ServiceProvider.GetRequiredService<RepairTwinDbContext>());
            await workspace.MigrateAsync();
            var customerId = await workspace.AddCustomerAsync("E1 Demo Müşteri", null);
            var deviceId = await workspace.AddDeviceAsync(customerId, "E1 Demo Cihaz", "E1-DEMO-001");
            app.Logger.LogInformation("Sentetik servis kabulü için cihaz numarası {DeviceId}", deviceId);
            return app;
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }
}
