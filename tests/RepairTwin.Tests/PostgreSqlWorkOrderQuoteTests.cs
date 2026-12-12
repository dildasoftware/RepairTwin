using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using RepairTwin.Application;
using RepairTwin.Core;
using Xunit;

namespace RepairTwin.Tests;

public sealed class PostgreSqlWorkOrderQuoteTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters =
        {
            new JsonStringEnumConverter<QuoteLineKind>(allowIntegerValues: false),
            new JsonStringEnumConverter<CentralQuoteDecisionChannel>(allowIntegerValues: false)
        }
    };

    [PostgreSqlFact]
    public async Task QuoteVersionsAndCustomerDecisionsGateConsumptionAndRepairWithoutChangingPriorPrices()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        var operatorLogin = Login(logins, "e1-staff-1-1");
        var technicianLogin = Login(logins, "e2-technician-1-1");
        using var desk = CentralClient(origin, operatorLogin);
        using var technician = CentralClient(origin, technicianLogin);
        using var writer = RawClient(origin, operatorLogin);
        using var outsider = RawClient(origin, Login(logins, "e1-staff-1-2"));
        using var technicianHttp = RawClient(origin, technicianLogin);
        var order = await OpenOrderAsync(desk, operatorLogin.DeviceId);
        var path = $"/api/companies/1/branches/1/service-requests/{order.TrackingNumber}/work-order/quotes";
        await AssertStatusAsync(writer.GetAsync(path), HttpStatusCode.NoContent);
        await AssertStatusAsync(outsider.GetAsync(path), HttpStatusCode.Forbidden);
        await AssertStatusAsync(technicianHttp.GetAsync(path), HttpStatusCode.Forbidden);
        var initial = new SubmitCentralQuote(null,
            [new QuoteLineInput(QuoteLineKind.Labor, "Sentetik işçilik", 2, 15000), new QuoteLineInput(QuoteLineKind.Part, "Fan", 1, 3500)]);
        var submissions = await Task.WhenAll(writer.PostAsJsonAsync(path, initial, Json), writer.PostAsJsonAsync(path, initial, Json));
        try
        {
            Assert.Single(submissions, response => response.StatusCode == HttpStatusCode.Created);
            Assert.Single(submissions, response => response.StatusCode == HttpStatusCode.PreconditionFailed);
            Assert.Equal(path + "/1", Assert.Single(submissions, response => response.StatusCode == HttpStatusCode.Created).Headers.Location?.OriginalString);
        }
        finally
        {
            foreach (var response in submissions)
            {
                response.Dispose();
            }
        }

        var first = await writer.GetFromJsonAsync<CentralQuote>(path, Json);
        Assert.NotNull(first);
        Assert.Equal(33500L, first.TotalMinor);
        Assert.Equal("TRY", first.CurrencyCode);
        Assert.Null(first.Decision);
        Assert.True((await desk.ReadWorkOrderStockAsync(order.TrackingNumber, 1)).Page.QuoteApprovalRequired);
        Assert.Equal(new[] { "Sentetik işçilik", "Fan" }, first.Lines.Select(line => line.Description));
        await AssertStatusAsync(writer.PostAsJsonAsync(path, initial with { ExpectedLatestVersion = 1 }, Json), HttpStatusCode.Conflict);
        var deniedRepair = await Assert.ThrowsAsync<HttpRequestException>(
            () => technician.CompleteRepairAsync(order, "Sentetik teklif bekliyor"));
        Assert.Equal(HttpStatusCode.Conflict, deniedRepair.StatusCode);

        await MoveAsync(writer, order, PartMovementKind.Reservation, HttpStatusCode.NoContent);
        await MoveAsync(writer, order, PartMovementKind.Consumption, HttpStatusCode.Conflict);
        var rejected = new RecordCentralQuoteDecision(false, CentralQuoteDecisionChannel.Phone, "Sentetik müşteri ilk teklifi reddetti");
        await AssertStatusAsync(writer.PostAsJsonAsync(path + "/1/decision", new { channel = "Phone" }), HttpStatusCode.BadRequest);
        var decisions = await Task.WhenAll(DecideAsync(writer, path, 1, rejected), DecideAsync(writer, path, 1, rejected));
        Assert.Single(decisions, status => status == HttpStatusCode.NoContent);
        Assert.Single(decisions, status => status == HttpStatusCode.Conflict);
        await MoveAsync(writer, order, PartMovementKind.Consumption, HttpStatusCode.Conflict);

        var updated = new SubmitCentralQuote(1, [new QuoteLineInput(QuoteLineKind.Labor, "Yeni sentetik işçilik", 1, 12000)]);
        await AssertStatusAsync(writer.PostAsJsonAsync(path, updated, Json), HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.PreconditionFailed, await DecideAsync(writer, path, 1, rejected with { Approved = true }));
        var approved = new RecordCentralQuoteDecision(true, CentralQuoteDecisionChannel.Email, "Sentetik müşteri güncel teklifi onayladı");
        Assert.Equal(HttpStatusCode.NoContent, await DecideAsync(writer, path, 2, approved));
        var preserved = await writer.GetFromJsonAsync<CentralQuote>(path + "/1", Json);
        Assert.NotNull(preserved?.Decision);
        Assert.False(preserved.Decision.Approved);
        Assert.Equal(CentralQuoteDecisionChannel.Phone, preserved.Decision.Channel);
        Assert.Equal(33500L, preserved.TotalMinor);
        var second = await writer.GetFromJsonAsync<CentralQuote>(path, Json);
        Assert.NotNull(second?.Decision);
        Assert.True(second.Decision.Approved);
        Assert.Equal(CentralQuoteDecisionChannel.Email, second.Decision.Channel);
        Assert.Equal(operatorLogin.StaffId, second.Decision.RecordedBy);
        Assert.Equal(12000L, second.TotalMinor);
        Assert.False((await desk.ReadWorkOrderStockAsync(order.TrackingNumber, 1)).Page.QuoteApprovalRequired);
        await MoveAsync(writer, order, PartMovementKind.Consumption, HttpStatusCode.NoContent);
        await technician.CompleteRepairAsync(order, "Onaydan sonra sentetik onarım tamamlandı");
        Assert.Equal(ServiceStatus.Repaired, (await desk.FindAsync(order.TrackingNumber)).Status);
        await AssertStatusAsync(writer.PostAsJsonAsync(path, updated with { ExpectedLatestVersion = 2 }, Json), HttpStatusCode.Conflict);
        await AssertStatusAsync(writer.GetAsync(path + "/2"), HttpStatusCode.OK);
    }

    [PostgreSqlFact]
    public async Task FailedQuoteLineRollsBackTheWholeVersionBeforeRetry()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        var login = Login(logins, "e1-staff-1-1");
        using var desk = CentralClient(origin, login);
        using var writer = RawClient(origin, login);
        var order = await OpenOrderAsync(desk, login.DeviceId);
        var path = $"/api/companies/1/branches/1/service-requests/{order.TrackingNumber}/work-order/quotes";
        var quote = new SubmitCentralQuote(null,
            [new QuoteLineInput(QuoteLineKind.Part, "Fan", 1, 100), new QuoteLineInput(QuoteLineKind.Labor, "Sentetik işçilik", 1, 200)]);
        await AssertStatusAsync(writer.PostAsJsonAsync(path, new SubmitCentralQuote(null, [new QuoteLineInput(QuoteLineKind.Part, "Fan", 1, -1)]), Json),
            HttpStatusCode.BadRequest);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, """
            CREATE FUNCTION repairtwin_e1.reject_quote_line() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.line_no = 2 THEN RAISE EXCEPTION 'Synthetic quote line rejection'; END IF;
                RETURN NEW;
            END; $$;
            CREATE TRIGGER reject_quote_line BEFORE INSERT ON repairtwin_e1.service_quote_lines
                FOR EACH ROW EXECUTE FUNCTION repairtwin_e1.reject_quote_line();
            """);
        await AssertStatusAsync(writer.PostAsJsonAsync(path, quote, Json), HttpStatusCode.InternalServerError);
        await AssertStatusAsync(writer.GetAsync(path), HttpStatusCode.NoContent);
        await PostgreSqlTestDatabase.ExecuteAsync(database.ConnectionString, "DROP TRIGGER reject_quote_line ON repairtwin_e1.service_quote_lines");
        await AssertStatusAsync(writer.PostAsJsonAsync(path, quote, Json), HttpStatusCode.Created);
        var saved = await writer.GetFromJsonAsync<CentralQuote>(path + "/1", Json);
        Assert.Equal(300L, saved!.TotalMinor);
        Assert.Equal(2, saved.Lines.Count);
    }

    private static async Task<CentralIntakeRecord> OpenOrderAsync(CentralIntakeClient desk, int deviceId)
    {
        var tracking = await desk.SubmitAcceptanceAsync(desk.PrepareAcceptance(deviceId, "Sentetik teklif işi"));
        var technician = Assert.Single(await desk.ListWorkshopTechniciansAsync());
        await desk.AssignWorkOrderAsync(tracking, new AssignWorkOrder(technician.Id, WorkPriority.Normal), await desk.ReadWorkOrderAsync(tracking));
        await desk.StartInspectionAsync(await desk.FindAsync(tracking));
        return await desk.FindAsync(tracking);
    }

    private static async Task<HttpStatusCode> DecideAsync(HttpClient writer, string path, int version, RecordCentralQuoteDecision decision)
    {
        using var response = await writer.PostAsJsonAsync(FormattableString.Invariant($"{path}/{version}/decision"), decision, Json);
        return response.StatusCode;
    }

    private static async Task MoveAsync(HttpClient writer, CentralIntakeRecord order, PartMovementKind kind, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"/api/companies/1/branches/1/service-requests/{order.TrackingNumber}/work-order/parts/movements")
        {
            Content = JsonContent.Create(new { operationId = Guid.NewGuid(), warehouseId = 1, partId = 1, kind = kind.ToString(), quantity = 1 })
        };
        request.Headers.IfMatch.Add(order.VersionTag!);
        await AssertStatusAsync(writer.SendAsync(request), expected);
    }

    private static async Task AssertStatusAsync(Task<HttpResponseMessage> pending, HttpStatusCode expected)
    {
        using var response = await pending;
        Assert.Equal(expected, response.StatusCode);
    }

    private static DemoBranchLogin Login(IReadOnlyList<DemoBranchLogin> logins, string staffId) =>
        Assert.Single(logins, login => login.StaffId == staffId);

    private static CentralIntakeClient CentralClient(Uri origin, DemoBranchLogin login) =>
        new(origin, login.CompanyId, login.BranchId, login.Token);

    private static HttpClient RawClient(Uri origin, DemoBranchLogin login) => new()
    {
        BaseAddress = origin,
        DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", login.Token) }
    };
}
