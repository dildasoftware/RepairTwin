using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using RepairTwin.Api;
using Xunit;
using Xunit.Abstractions;

namespace RepairTwin.Tests;

public sealed class PostgreSqlBackupRestoreTests(ITestOutputHelper output)
{
    private const string BranchOne = "/api/companies/1/branches/1/service-requests";
    private const string BranchTwo = "/api/companies/1/branches/2/service-requests";
    private const string Plan = BranchOne + "/RT-000001/work-order";
    private static readonly string[] Tables =
    [
        "schema_versions", "companies", "branches", "staff", "staff_memberships", "devices", "branch_roles",
        "branch_role_permissions", "staff_membership_roles", "service_requests", "service_request_acceptance_audit",
        "service_request_idempotency", "service_request_inspections", "warehouses", "branch_technicians",
        "work_order_assignments", "work_order_assignment_events", "service_request_repairs",
        "service_quality_checks", "service_quality_check_items", "service_request_deliveries", "service_request_reworks",
        "inventory_parts", "warehouse_stock", "work_order_part_allocations", "work_order_part_movements", "service_request_closures",
        "service_quotes", "service_quote_lines", "service_quote_decisions", "customers", "customer_branch_links",
        "staff_credentials", "staff_sessions", "staff_auth_events", "customer_tracking_links", "staff_admin_events"
    ];

    [PostgreSqlBackupFact]
    public async Task RestoresDataConstraintsAndApiPermissionsIntoAnIndependentDatabase()
    {
        await using var source = await PostgreSqlTestDatabase.CreateAsync();
        await using var target = await PostgreSqlTestDatabase.CreateAsync();
        Assert.NotEqual(new NpgsqlConnectionStringBuilder(source.ConnectionString).Database,
            new NpgsqlConnectionStringBuilder(target.ConnectionString).Database);

        var (sourceApp, sourceLogins) = await ServiceIntakeDemo.CreateAsync(source.ConnectionString);
        await using var sourceHost = sourceApp;
        await sourceHost.StartAsync();
        var sourceAddress = Assert.Single(sourceHost.Urls);
        using var sourceOperator = Client(sourceAddress, sourceLogins, "e1-staff-1-1");
        using var secondOperator = Client(sourceAddress, sourceLogins, "e1-staff-1-2");
        // Kimlik bilgileri ve açık oturum da yedekle birlikte taşınmalıdır (ADR-001).
        await ServiceIntakeDemo.SetStaffPasswordAsync(source.ConnectionString, "e1-staff-1-1", "Sentetik-" + Guid.NewGuid().ToString("N"));
        await PostgreSqlTestDatabase.ExecuteAsync(source.ConnectionString, """
            INSERT INTO repairtwin_e1.staff_sessions (session_id, token_hash, company_id, branch_id, staff_id, created_at, expires_at)
            VALUES (gen_random_uuid(), sha256('sentetik-yedek-oturumu'::bytea), 1, 1, 'e1-staff-1-1', now(), now() + interval '8 hours');
            """);
        await AcceptAsync(sourceOperator, BranchOne, 1, "RT-000001", "backup:branch-one");
        await AcceptAsync(secondOperator, BranchTwo, 2, "RT-000002");
        using var inspection = new HttpRequestMessage(HttpMethod.Patch, $"{BranchOne}/RT-000001")
        {
            Content = JsonContent.Create(new { status = "UnderInspection" })
        };
        inspection.Headers.IfMatch.Add(new EntityTagHeaderValue("\"rt-1-v1\""));
        using var inspected = await sourceOperator.SendAsync(inspection);
        Assert.Equal(HttpStatusCode.NoContent, inspected.StatusCode);
        Assert.Equal("\"rt-1-v2\"", inspected.Headers.ETag?.Tag);
        using var plan = new HttpRequestMessage(HttpMethod.Put, Plan) { Content = JsonContent.Create(new { technicianId = 1, priority = "High" }) };
        plan.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        using var assigned = await sourceOperator.SendAsync(plan);
        Assert.Equal(HttpStatusCode.Created, assigned.StatusCode);
        using var offer = await sourceOperator.PostAsJsonAsync(Plan + "/quotes", new
        {
            lines = new[] { new { kind = "Labor", description = "Sentetik yedek işçiliği", quantity = 1, unitPriceMinor = 35000 } }
        });
        Assert.Equal(HttpStatusCode.Created, offer.StatusCode);
        using var offerDecision = await sourceOperator.PostAsJsonAsync(Plan + "/quotes/1/decision",
            new { approved = true, channel = "InPerson", note = "Sentetik yedek onayı" });
        Assert.Equal(HttpStatusCode.NoContent, offerDecision.StatusCode);
        await MoveStockAsync(sourceOperator, "Reservation");
        await MoveStockAsync(sourceOperator, "Consumption");
        using var technician = Client(sourceAddress, sourceLogins, "e2-technician-1-1");
        using var repair = new HttpRequestMessage(HttpMethod.Patch, $"{BranchOne}/RT-000001")
        {
            Content = JsonContent.Create(new { status = "Repaired", repairNote = "Sentetik yedek onarımı" })
        };
        repair.Headers.IfMatch.Add(new EntityTagHeaderValue("\"rt-1-v2\""));
        using var repaired = await technician.SendAsync(repair);
        Assert.Equal(HttpStatusCode.NoContent, repaired.StatusCode);
        Assert.Equal("\"rt-1-v3\"", repaired.Headers.ETag?.Tag);
        using var qualityInspector = Client(sourceAddress, sourceLogins, "e1-auditor-1-1");
        using var quality = await qualityInspector.PostAsJsonAsync($"{BranchOne}/RT-000001/quality", new
        {
            repairVersion = 3,
            results = new[]
            {
                new { kind = "ReportedFault", passed = true }, new { kind = "PhysicalCondition", passed = true },
                new { kind = "BasicOperation", passed = true }
            }
        });
        Assert.Equal(HttpStatusCode.NoContent, quality.StatusCode);
        using var delivery = new HttpRequestMessage(HttpMethod.Patch, $"{BranchOne}/RT-000001")
        {
            Content = JsonContent.Create(new { status = "Delivered" })
        };
        delivery.Headers.IfMatch.Add(new EntityTagHeaderValue("\"rt-1-v3\""));
        using var delivered = await sourceOperator.SendAsync(delivery);
        Assert.Equal(HttpStatusCode.NoContent, delivered.StatusCode);
        using var closure = new HttpRequestMessage(HttpMethod.Patch, $"{BranchTwo}/RT-000002")
        {
            Content = JsonContent.Create(new { status = "Cancelled", closureReason = "Sentetik yedek iptali" })
        };
        closure.Headers.IfMatch.Add(new EntityTagHeaderValue("\"rt-2-v1\""));
        using var closed = await secondOperator.SendAsync(closure);
        Assert.Equal(HttpStatusCode.NoContent, closed.StatusCode);

        // Verify backup of post-seed authorization changes, not just the migration's initial grants.
        await PostgreSqlTestDatabase.ExecuteAsync(source.ConnectionString, """
            INSERT INTO repairtwin_e1.branch_roles VALUES ('restore_reviewer');
            INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('restore_reviewer', 'intake.audit.read');
            UPDATE repairtwin_e1.staff_membership_roles SET role_code = 'restore_reviewer'
            WHERE company_id = 1 AND branch_id = 1 AND staff_id = 'e1-auditor-1-1' AND role_code = 'acceptance_auditor';
            UPDATE repairtwin_e1.staff_memberships SET active = false
            WHERE company_id = 1 AND branch_id = 2 AND staff_id = 'e1-auditor-1-2';
            UPDATE repairtwin_e1.branch_technicians SET display_name = 'Prova Teknisyeni'
            WHERE company_id = 1 AND branch_id = 1 AND staff_id = 'e2-technician-1-1';
            """);
        var sourceRights = await VerifyApiAsync(sourceAddress, sourceLogins);
        var expected = await SnapshotAsync(source);
        Assert.Equal(2, RowCount(expected["branches"]));
        Assert.Equal(2, RowCount(expected["warehouses"]));
        Assert.Equal(3, RowCount(expected["inventory_parts"]));
        Assert.Equal(4, RowCount(expected["warehouse_stock"]));
        Assert.Equal(1, RowCount(expected["work_order_part_allocations"]));
        Assert.Equal(2, RowCount(expected["work_order_part_movements"]));
        Assert.Equal(1, RowCount(expected["service_request_closures"]));
        Assert.Equal(1, RowCount(expected["service_quotes"]));
        Assert.Equal(1, RowCount(expected["service_quote_lines"]));
        Assert.Equal(1, RowCount(expected["service_quote_decisions"]));
        Assert.Equal(2, RowCount(expected["branch_technicians"]));
        Assert.Equal(6, RowCount(expected["branch_roles"])); // 025: branch_manager
        Assert.Equal(10, RowCount(expected["staff_membership_roles"])); // 025: iki sentetik şube yöneticisi
        Assert.Equal(2, RowCount(expected["service_requests"]));
        Assert.Equal(2, RowCount(expected["service_request_acceptance_audit"]));
        Assert.Equal(1, RowCount(expected["service_request_idempotency"]));
        Assert.Equal(1, RowCount(expected["service_request_inspections"]));
        Assert.Equal(1, RowCount(expected["work_order_assignments"]));
        Assert.Equal(1, RowCount(expected["work_order_assignment_events"]));
        Assert.Equal(1, RowCount(expected["service_request_repairs"]));
        Assert.Equal(1, RowCount(expected["service_quality_checks"]));
        Assert.Equal(3, RowCount(expected["service_quality_check_items"]));
        Assert.Equal(1, RowCount(expected["service_request_deliveries"]));
        Assert.Equal(2, RowCount(expected["customers"]));
        Assert.Equal(2, RowCount(expected["customer_branch_links"]));

        var temporary = Directory.CreateTempSubdirectory("repairtwin-e1-backup-");
        var archive = Path.Combine(temporary.FullName, "acceptance.backup");
        try
        {
            await PostgreSqlBackupTools.DumpAsync(source, archive);
            var size = new FileInfo(archive).Length;
            Assert.True(size > 0);
            var elapsed = Stopwatch.StartNew();
            await PostgreSqlBackupTools.RestoreAsync(target, archive);
            output.WriteLine($"Custom archive {size} bytes, restore {elapsed.Elapsed.TotalMilliseconds:F0} ms.");
        }
        finally
        {
            File.Delete(archive);
            temporary.Delete();
        }

        // Reconcile before API startup so migrations cannot mask missing backup data.
        var restored = await SnapshotAsync(target);
        foreach (var table in Tables)
        {
            Assert.Equal(expected[table], restored[table]);
        }

        var wrongAuditOwner = await Assert.ThrowsAsync<PostgresException>(() => PostgreSqlTestDatabase.ExecuteAsync(target.ConnectionString, """
            UPDATE repairtwin_e1.service_request_acceptance_audit SET branch_id = 2 WHERE request_id = 1;
            """));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, wrongAuditOwner.SqlState);
        Assert.Equal("acceptance_audit_request_owner", wrongAuditOwner.ConstraintName);

        var (targetApp, targetLogins) = await ServiceIntakeDemo.CreateAsync(target.ConnectionString);
        await using var targetHost = targetApp;
        await targetHost.StartAsync();
        var targetAddress = Assert.Single(targetHost.Urls);
        Assert.Equal(sourceRights, await VerifyApiAsync(targetAddress, targetLogins));
        using var targetOperator = Client(targetAddress, targetLogins, "e1-staff-1-1");
        using var devices = await targetOperator.GetAsync("/api/companies/1/branches/1/devices");
        Assert.Equal(HttpStatusCode.OK, devices.StatusCode);
        var restoredDevices = await devices.Content.ReadFromJsonAsync<RepairTwin.Application.CentralDevicePage>();
        Assert.Equal("Sentetik Müşteri 1", Assert.Single(restoredDevices!.Items).CustomerName);
        using var deliveredAfterRestore = await targetOperator.GetAsync($"{BranchOne}/RT-000001");
        Assert.Equal(HttpStatusCode.OK, deliveredAfterRestore.StatusCode);
        Assert.Equal("\"rt-1-v4\"", deliveredAfterRestore.Headers.ETag?.ToString());
        await AcceptAsync(targetOperator, BranchOne, 1, "RT-000001", "backup:branch-one");
        await AcceptAsync(sourceOperator, BranchOne, 1, "RT-000003");
        await AcceptAsync(targetOperator, BranchOne, 1, "RT-000003");
        using var targetAuditor = Client(targetAddress, targetLogins, "e1-auditor-1-1");
        var thirdAudit = await ReadAsync(targetAuditor.GetAsync($"{BranchOne}/RT-000003/audit"), HttpStatusCode.OK);
        using var eventBody = JsonDocument.Parse(thirdAudit);
        Assert.Equal("e1-staff-1-1", eventBody.RootElement.GetProperty("staffId").GetString());
    }

    private static async Task<string[]> VerifyApiAsync(string address, IReadOnlyList<DemoBranchLogin> logins)
    {
        using var firstOperator = Client(address, logins, "e1-staff-1-1");
        using var secondOperator = Client(address, logins, "e1-staff-1-2");
        using var auditor = Client(address, logins, "e1-auditor-1-1");
        using var inactiveAuditor = Client(address, logins, "e1-auditor-1-2");
        using var technician = Client(address, logins, "e2-technician-1-1");
        var firstIntake = await ReadAsync(firstOperator.GetAsync($"{BranchOne}/RT-000001"), HttpStatusCode.OK);
        var secondIntake = await ReadAsync(secondOperator.GetAsync($"{BranchTwo}/RT-000002"), HttpStatusCode.OK);
        var audit = await ReadAsync(auditor.GetAsync($"{BranchOne}/RT-000001/audit"), HttpStatusCode.OK);
        const string technicians = "/api/companies/1/branches/1/workshop/technicians";
        var roster = await ReadAsync(firstOperator.GetAsync(technicians), HttpStatusCode.OK);
        var plan = await ReadAsync(firstOperator.GetAsync(Plan), HttpStatusCode.OK);
        var assignmentHistory = await ReadAsync(firstOperator.GetAsync(Plan + "/history"), HttpStatusCode.OK);
        var assignedQueue = await ReadAsync(technician.GetAsync(BranchOne + "/assigned-queue"), HttpStatusCode.OK);
        var quality = await ReadAsync(firstOperator.GetAsync(BranchOne + "/RT-000001/quality"), HttpStatusCode.OK);
        const string stock = "/api/companies/1/branches/1/warehouses/1/stock";
        var inventory = await ReadAsync(firstOperator.GetAsync(stock), HttpStatusCode.OK);
        Assert.Contains("\"onHand\":6", inventory);
        await ReadAsync(secondOperator.GetAsync(stock), HttpStatusCode.Forbidden);
        var quote = await ReadAsync(firstOperator.GetAsync(Plan + "/quotes/1"), HttpStatusCode.OK);
        Assert.Contains("\"totalMinor\":35000", quote);
        await ReadAsync(secondOperator.GetAsync(Plan + "/quotes/1"), HttpStatusCode.Forbidden);
        const string summaryPath = "/api/companies/1/branches/1/operations/summary";
        var summary = await ReadAsync(firstOperator.GetAsync(summaryPath), HttpStatusCode.OK);
        using var summaryJson = JsonDocument.Parse(summary);
        Assert.Equal(1, summaryJson.RootElement.GetProperty("delivered").GetInt64());
        Assert.Equal(0, summaryJson.RootElement.GetProperty("open").GetInt64());
        await ReadAsync(secondOperator.GetAsync(summaryPath), HttpStatusCode.Forbidden);
        await ReadAsync(secondOperator.GetAsync(technicians), HttpStatusCode.Forbidden);
        await ReadAsync(firstOperator.GetAsync($"{BranchOne}/RT-000001/audit"), HttpStatusCode.Forbidden);
        await ReadAsync(inactiveAuditor.GetAsync($"{BranchTwo}/RT-000002/audit"), HttpStatusCode.Forbidden);
        await ReadAsync(auditor.GetAsync($"{BranchTwo}/RT-000002/audit"), HttpStatusCode.Forbidden);
        await ReadAsync(auditor.GetAsync($"{BranchOne}/RT-000002/audit"), HttpStatusCode.NotFound);
        await ReadAsync(auditor.PostAsJsonAsync(BranchOne, new { deviceId = 1, faultDescription = "Yetkisiz kabul" }), HttpStatusCode.Forbidden);
        return [firstIntake, secondIntake, audit, roster, plan, assignmentHistory, assignedQueue, quality, inventory, quote];
    }

    private static async Task MoveStockAsync(HttpClient staff, string kind)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Plan}/parts/movements")
        {
            Content = JsonContent.Create(new { operationId = Guid.NewGuid(), warehouseId = 1, partId = 1, kind, quantity = 2 })
        };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue("\"rt-1-v2\""));
        using var response = await staff.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<Dictionary<string, string>> SnapshotAsync(PostgreSqlTestDatabase database)
    {
        await using var dataSource = NpgsqlDataSource.Create(database.ConnectionString);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var timezone = new NpgsqlCommand("SET TIME ZONE 'UTC'", connection);
        await timezone.ExecuteNonQueryAsync();
        var values = new Dictionary<string, string>();
        foreach (var table in Tables)
        {
            // Table names are supplied only by the constant table inventory above.
            await using var select = new NpgsqlCommand($"""
                SELECT COALESCE(jsonb_agg(to_jsonb(entry) ORDER BY to_jsonb(entry)), '[]'::jsonb)::text
                FROM repairtwin_e1.{table} entry
                """, connection);
            values.Add(table, Assert.IsType<string>(await select.ExecuteScalarAsync()));
        }
        return values;
    }

    private static int RowCount(string rows)
    {
        using var document = JsonDocument.Parse(rows);
        return document.RootElement.GetArrayLength();
    }

    private static async Task AcceptAsync(HttpClient staff, string path, int deviceId, string trackingNumber, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(new
            {
                deviceId,
                faultDescription = "Yedek provası için sentetik kabul",
                condition = new { appearance = "VisibleWear", accessories = "Kablo", note = "Kasada çizik" }
            })
        };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        using var response = await staff.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"{path}/{trackingNumber}", response.Headers.Location?.OriginalString);
    }

    private static async Task<string> ReadAsync(Task<HttpResponseMessage> request, HttpStatusCode status)
    {
        using var response = await request;
        Assert.Equal(status, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static HttpClient Client(string address, IReadOnlyList<DemoBranchLogin> logins, string staffId) => new()
    {
        BaseAddress = new Uri(address),
        DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", logins.Single(login => login.StaffId == staffId).Token) }
    };
}
