using System.Net;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RepairTwin.Api.PostgreSql;
using RepairTwin.Application;
using RepairTwin.Core;
using RepairTwin.Data;

namespace RepairTwin.Api;

public static class ServiceIntakeDemo
{
    public static async Task<(WebApplication App, IReadOnlyList<DemoBranchLogin> Logins)> CreateAsync(string? postgres = null,
        ApiListenerOptions? listener = null)
    {
        listener?.Validated();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(options =>
        {
            // The demo controls its sole listener, including when host configuration contains other endpoints.
            options.Configure(new ConfigurationManager(), reloadOnChange: false);
            if (listener is null)
            {
                options.Listen(IPAddress.Loopback, 0);
            }
            else
            {
                listener.Apply(options);
            }
        });
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
        builder.Services.AddProblemDetails();
        builder.Services.AddAuthentication(DemoBranchAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, DemoBranchAuthentication>(DemoBranchAuthentication.SchemeName, _ => { });
        var authorization = builder.Services.AddAuthorizationBuilder().AddPolicy(DemoBranchAccess.PolicyName, policy => policy
            .RequireAuthenticatedUser().RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context)));
        builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<DeviceAppearance>(allowIntegerValues: false));
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<ServiceStatus>(allowIntegerValues: false));
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<WorkPriority>(allowIntegerValues: false));
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<QualityTestKind>(allowIntegerValues: false));
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<PartMovementKind>(allowIntegerValues: false));
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<QuoteLineKind>(allowIntegerValues: false));
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<CentralQuoteDecisionChannel>(allowIntegerValues: false));
        });

        var usePostgres = !string.IsNullOrWhiteSpace(postgres);
        if (usePostgres)
        {
            authorization.AddPolicy(DemoBranchAccess.CreateIntake, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.CreateIntake)));
            authorization.AddPolicy(StaffAdministrationEndpoints.ManageStaff, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, StaffAdministrationEndpoints.ManageStaff)));
            authorization.AddPolicy(DemoBranchAccess.StartInspection, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.StartInspection)));
            authorization.AddPolicy(DemoBranchAccess.CompleteRepair, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.CompleteRepair)));
            authorization.AddPolicy(DemoBranchAccess.Deliver, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.Deliver)));
            authorization.AddPolicy(DemoBranchAccess.ReturnForRepair, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.ReturnForRepair)));
            authorization.AddPolicy(DemoBranchAccess.CloseIntake, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.CloseIntake)));
            authorization.AddPolicy(DemoBranchAccess.EditServiceState, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(async context => await DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.StartInspection) ||
                    await DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.CompleteRepair) ||
                    await DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.Deliver) ||
                    await DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.ReturnForRepair) ||
                    await DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.CloseIntake)));
            authorization.AddPolicy(DemoBranchAccess.ReadAcceptanceAudit, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.ReadAcceptanceAudit)));
            authorization.AddPolicy(DemoBranchAccess.ReadQueue, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.ReadQueue)));
            authorization.AddPolicy(DemoBranchAccess.PlanWorkOrder, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.PlanWorkOrder)));
            authorization.AddPolicy(DemoBranchAccess.ReadWorkOrderHistory, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.ReadWorkOrderHistory)));
            authorization.AddPolicy(DemoBranchAccess.ReadAssignedQueue, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.ReadAssignedQueue)));
            authorization.AddPolicy(DemoBranchAccess.ReadQuality, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.ReadQuality)));
            authorization.AddPolicy(DemoBranchAccess.RecordQuality, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.RecordQuality)));
            authorization.AddPolicy(DemoBranchAccess.ReadInventory, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.ReadInventory)));
            authorization.AddPolicy(DemoBranchAccess.AllocateInventory, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.AllocateInventory)));
            authorization.AddPolicy(DemoBranchAccess.ReadQuotes, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.ReadQuotes)));
            authorization.AddPolicy(DemoBranchAccess.SubmitQuote, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.SubmitQuote)));
            authorization.AddPolicy(DemoBranchAccess.DecideQuote, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.DecideQuote)));
            authorization.AddPolicy(DemoBranchAccess.ReadOperations, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.ReadOperations)));
            authorization.AddPolicy(DemoBranchAccess.ReadCustomers, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => DemoBranchAccess.MatchesRouteAsync(context, DemoBranchAccess.ReadCustomers)));
            builder.Services.AddSingleton(_ => PostgreSqlDemo.CreateDataSource(postgres!));
            builder.Services.AddScoped<PostgreSqlDemoBranchIntake>();
            builder.Services.AddScoped<PostgreSqlIntakeQueue>();
            builder.Services.AddScoped<PostgreSqlWorkshop>();
            builder.Services.AddScoped<PostgreSqlWorkOrderPlans>();
            builder.Services.AddScoped<PostgreSqlRepairCompletion>();
            builder.Services.AddScoped<PostgreSqlServiceQuality>();
            builder.Services.AddScoped<PostgreSqlQualityDisposition>();
            builder.Services.AddScoped<PostgreSqlServiceClosure>();
            builder.Services.AddScoped<PostgreSqlWarehouseInventory>();
            builder.Services.AddScoped<PostgreSqlWorkOrderPartMovements>();
            builder.Services.AddScoped<PostgreSqlWorkOrderStock>();
            builder.Services.AddScoped<PostgreSqlWorkOrderQuotes>();
            builder.Services.AddScoped<PostgreSqlOperationsSummary>();
            builder.Services.AddScoped<PostgreSqlDeviceDirectory>();
            builder.Services.AddScoped<PostgreSqlStaffSessions>();
            builder.Services.AddScoped<PostgreSqlTrackingLinks>();
            builder.Services.AddScoped<PostgreSqlStaffAdministration>();
            StaffSessionEndpoints.AddSignInRateLimit(builder.Services);
            builder.Services.AddScoped<IDemoBranchIntake>(services => services.GetRequiredService<PostgreSqlDemoBranchIntake>());
        }
        else
        {
            ConfigureSqlite(builder.Services);
        }
        builder.Services.AddSingleton<DemoBranchDirectory>();
        builder.Services.AddSingleton(TimeProvider.System);

        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseAuthentication();
        app.UseAuthorization();
        if (usePostgres)
        {
            app.UseRateLimiter();
        }

        ServiceIntakeEndpoints.Map(app, usePostgres);
        if (usePostgres)
        {
            WorkshopEndpoints.Map(app);
            WorkOrderPlanEndpoints.Map(app);
            ServiceQualityEndpoints.Map(app);
            WarehouseInventoryEndpoints.Map(app);
            WorkOrderPartMovementEndpoints.Map(app);
            WorkOrderStockEndpoints.Map(app);
            WorkOrderQuoteEndpoints.Map(app);
            OperationsSummaryEndpoints.Map(app);
            DeviceDirectoryEndpoints.Map(app);
            StaffSessionEndpoints.Map(app);
            TrackingLinkEndpoints.Map(app);
            StaffAdministrationEndpoints.Map(app);
        }

        try
        {
            var directory = app.Services.GetRequiredService<DemoBranchDirectory>();
            if (usePostgres)
            {
                await PostgreSqlDemo.InitializeAsync(app.Services.GetRequiredService<NpgsqlDataSource>(), directory);
            }
            else
            {
                await app.Services.GetRequiredService<SqliteConnection>().OpenAsync();
                await using var scope = app.Services.CreateAsyncScope();
                var workspace = new IntakeWorkspace(scope.ServiceProvider.GetRequiredService<RepairTwinDbContext>());
                await workspace.MigrateAsync();
                await directory.SeedAsync(workspace);
            }
            return (app, directory.Logins);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Yerel sentetik PostgreSQL profilindeki bir personele parola atar ve açık oturumlarını kapatır (ADR-001).
    /// Şema en az bir kez API açılışıyla oluşturulmuş olmalıdır.
    /// </summary>
    public static async Task SetStaffPasswordAsync(string postgres, string staffId, string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(staffId);
        PostgreSqlStaffSessions.ValidateNewPassword(password);
        await using var source = PostgreSqlDemo.CreateDataSource(postgres);
        try
        {
            await PostgreSqlStaffSessions.SetPasswordAsync(source, staffId, password, TimeProvider.System.GetUtcNow(), cancellationToken);
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            throw new ArgumentException("Bu kimlikte bir personel bulunamadı.", nameof(staffId), error);
        }
    }

    private static void ConfigureSqlite(IServiceCollection services)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = $"RepairTwin-E1-{Guid.NewGuid():N}",
            Mode = SqliteOpenMode.Memory,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true,
            Pooling = false
        }.ToString();

        // The host owns the connection that keeps the database alive between request scopes.
        services.AddSingleton(_ => new SqliteConnection(connectionString));
        services.AddDbContext<RepairTwinDbContext>(options => options.UseSqlite(connectionString));
        services.AddScoped<IDemoBranchIntake, SqliteDemoBranchIntake>();
    }
}
