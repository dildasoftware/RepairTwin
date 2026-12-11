using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RepairTwin.Api;
using RepairTwin.Application;
using RepairTwin.Core;
using RepairTwin.Data;
using Xunit;

namespace RepairTwin.Tests;

public sealed class PostgreSqlIntakeTransferTests
{
    private const string BranchOne = "/api/companies/1/branches/1/service-requests";
    private const string BranchTwo = "/api/companies/1/branches/2/service-requests";
    private static readonly DateTimeOffset ReceivedAt = new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero).AddTicks(12347);

    [PostgreSqlFact]
    public async Task PreservesTrackingNumbersAndReconcilesBothBranchesAfterCommit()
    {
        using var source = new SyntheticSqlite();
        var mapping = await source.SeedAsync();
        var sourceHash = source.Hash();
        await using var target = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(target.ConnectionString);
        await using var server = app;
        await server.StartAsync();

        var report = await IntakeTransferRehearsal.RunAsync(source.Path, target.ConnectionString, mapping, commit: true);
        Assert.Equal(2, report.SourceCount);
        Assert.Equal(2, report.TimestampAdjustments);
        Assert.Equal(2, report.TargetRows.Count);
        Assert.Equal(new[] { "RT-000001", "RT-000002" }, report.TargetRows.Select(row => ServiceRequest.FormatTrackingNumber(row.RequestId)));
        Assert.Equal(new[] { 2, 1 }, report.TargetRows.Select(row => row.Device.BranchId));
        Assert.Equal((2L, 0L, 2L), await CountsAsync(target));

        using var first = Client(Assert.Single(server.Urls), logins.Single(login => login.StaffId == "e1-staff-1-1"));
        using var second = Client(Assert.Single(server.Urls), logins.Single(login => login.StaffId == "e1-staff-1-2"));
        using var imported = await second.GetAsync($"{BranchTwo}/RT-000001");
        using var otherBranch = await first.GetAsync($"{BranchOne}/RT-000001");
        using var secondImported = await first.GetAsync($"{BranchOne}/RT-000002");
        Assert.Equal(HttpStatusCode.OK, imported.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondImported.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherBranch.StatusCode);
        var body = await imported.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, body.GetProperty("deviceId").GetInt32());
        Assert.Equal("Ekran açılmıyor", body.GetProperty("faultDescription").GetString());
        Assert.Equal(ReceivedAt.AddTicks(-7), body.GetProperty("receivedAt").GetDateTimeOffset());
        Assert.Equal("Received", Assert.Single(body.GetProperty("history").EnumerateArray()).GetProperty("status").GetString());
        var condition = body.GetProperty("condition");
        Assert.Equal("VisibleDamage", condition.GetProperty("appearance").GetString());
        Assert.Equal("Adaptör", condition.GetProperty("accessories").GetString());
        Assert.Equal("Kasada çatlak", condition.GetProperty("note").GetString());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            IntakeTransferRehearsal.RunAsync(source.Path, target.ConnectionString, mapping, commit: true));
        Assert.Equal((2L, 0L, 2L), await CountsAsync(target));
        await AssertNextTrackingNumberAsync(first, "RT-000003");
        Assert.Equal((3L, 1L, 2L), await CountsAsync(target));
        Assert.Equal(sourceHash, source.Hash());
    }

    [PostgreSqlFact]
    public async Task RollbackRestoresRowsMembershipsAndTheNextTrackingNumber()
    {
        using var source = new SyntheticSqlite();
        var mapping = await source.SeedAsync();
        var sourceHash = source.Hash();
        await using var target = await PostgreSqlTestDatabase.CreateAsync();
        var (app, logins) = await ServiceIntakeDemo.CreateAsync(target.ConnectionString);
        await using var server = app;
        await server.StartAsync();

        var report = await IntakeTransferRehearsal.RunAsync(source.Path, target.ConnectionString, mapping, commit: false);
        Assert.Equal(2, report.SourceCount);
        Assert.Equal(2, report.TargetRows.Count);
        Assert.Equal((0L, 0L, 0L), await CountsAsync(target));
        using var first = Client(Assert.Single(server.Urls), logins.Single(login => login.StaffId == "e1-staff-1-1"));
        await AssertNextTrackingNumberAsync(first, "RT-000001");
        Assert.Equal(sourceHash, source.Hash());
    }

    [PostgreSqlFact]
    public async Task InvalidSecondDeviceRollsBackTheEntireTransfer()
    {
        using var source = new SyntheticSqlite();
        var mapping = await source.SeedAsync();
        var sourceHash = source.Hash();
        mapping[2] = new TargetIntakeDevice(1, 1, 999);
        await using var target = await PostgreSqlTestDatabase.CreateAsync();
        var (app, _) = await ServiceIntakeDemo.CreateAsync(target.ConnectionString);
        await using var server = app;

        var failure = await Assert.ThrowsAsync<PostgresException>(() =>
            IntakeTransferRehearsal.RunAsync(source.Path, target.ConnectionString, mapping, commit: true));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, failure.SqlState);
        Assert.Equal("service_request_device_scope", failure.ConstraintName);
        Assert.Equal((0L, 0L, 0L), await CountsAsync(target));
        Assert.Equal(sourceHash, source.Hash());
    }

    [Fact]
    public async Task RejectsLaterServiceHistoryBeforeOpeningTheTarget()
    {
        using var source = new SyntheticSqlite();
        var mapping = await source.SeedAsync();
        await using (var db = source.Open())
        {
            var intake = new ServiceIntake(new SqliteServiceRequestStore(db), new FixedClock(ReceivedAt.AddMinutes(1)));
            Assert.True(await intake.BeginInspectionAsync("RT-000001"));
        }

        var sourceHash = source.Hash();
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            IntakeTransferRehearsal.RunAsync(source.Path, "invalid connection setting", mapping, commit: true));
        Assert.Contains("without later service history", failure.Message);
        Assert.Equal(sourceHash, source.Hash());
    }

    private static async Task AssertNextTrackingNumberAsync(HttpClient staff, string expected)
    {
        using var result = await staff.PostAsJsonAsync(BranchOne, new { deviceId = 1, faultDescription = "Prova sonrası kabul" });
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        Assert.Equal($"{BranchOne}/{expected}", result.Headers.Location?.OriginalString);
    }

    private static async Task<(long Requests, long AuditEntries, long ImportMemberships)> CountsAsync(PostgreSqlTestDatabase target)
    {
        await using var source = NpgsqlDataSource.Create(target.ConnectionString);
        await using var command = source.CreateCommand("""
            SELECT (SELECT count(*) FROM repairtwin_e1.service_requests),
                   (SELECT count(*) FROM repairtwin_e1.service_request_acceptance_audit),
                   (SELECT count(*) FROM repairtwin_e1.staff_memberships WHERE staff_id = $1)
            """);
        command.Parameters.Add(new NpgsqlParameter { Value = IntakeTransferRehearsal.ImportStaff });
        await using var row = await command.ExecuteReaderAsync();
        Assert.True(await row.ReadAsync());
        return (row.GetInt64(0), row.GetInt64(1), row.GetInt64(2));
    }

    private static HttpClient Client(string address, DemoBranchLogin login) => new()
    {
        BaseAddress = new Uri(address),
        DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", login.Token) }
    };

    private sealed class FixedClock(DateTimeOffset timestamp) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => timestamp;
    }

    private sealed class SyntheticSqlite : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"repairtwin-e1-{Guid.NewGuid():N}.sqlite");

        public RepairTwinDbContext Open()
        {
            var settings = new SqliteConnectionStringBuilder { DataSource = Path, Pooling = false, ForeignKeys = true };
            return new RepairTwinDbContext(new DbContextOptionsBuilder<RepairTwinDbContext>().UseSqlite(settings.ConnectionString).Options);
        }

        public async Task<Dictionary<int, TargetIntakeDevice>> SeedAsync()
        {
            await using var db = Open();
            var workspace = new IntakeWorkspace(db);
            await workspace.MigrateAsync();
            var customerId = await workspace.AddCustomerAsync("Sentetik E1 müşterisi", null);
            var firstDevice = await workspace.AddDeviceAsync(customerId, "E1 cihaz A", "E1-IMPORT-A");
            var secondDevice = await workspace.AddDeviceAsync(customerId, "E1 cihaz B", "E1-IMPORT-B");
            var intake = new ServiceIntake(new SqliteServiceRequestStore(db), new FixedClock(ReceivedAt));
            await intake.OpenAsync(firstDevice, "Ekran açılmıyor",
                condition: new IntakeConditionInput(DeviceAppearance.VisibleDamage, "Adaptör", "Kasada çatlak"));
            await intake.OpenAsync(secondDevice, "Güç düğmesi çalışmıyor");
            return new Dictionary<int, TargetIntakeDevice> { [firstDevice] = new(1, 2, 2), [secondDevice] = new(1, 1, 1) };
        }

        public string Hash() => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path)));

        public void Dispose() => File.Delete(Path);
    }
}
