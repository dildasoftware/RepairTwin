using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using RepairTwin.Api;
using RepairTwin.ApiClient;
using RepairTwin.Application;
using RepairTwin.Core;
using Xunit;

namespace RepairTwin.Tests;

/// <summary>T2, 2. dilim: müşterinin takip bağlantısından teklif onayı.</summary>
public sealed class PostgreSqlOnlineQuoteApprovalTests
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
    public async Task CustomerApprovesOnlyTheCurrentQuoteOnceThroughTheLinkAndStaffCannotClaimThatChannel()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, logins) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        var origin = new Uri(Assert.Single(app.Urls));
        var operatorLogin = logins.Single(login => login.StaffId == "e1-staff-1-1");
        using var desk = new CentralIntakeClient(origin, operatorLogin.CompanyId, operatorLogin.BranchId, operatorLogin.Token);
        using var writer = new HttpClient { BaseAddress = origin };
        writer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", operatorLogin.Token);
        var order = await OpenOrderAsync(desk, operatorLogin.DeviceId);
        var quotesPath = $"/api/companies/1/branches/1/service-requests/{order.TrackingNumber}/work-order/quotes";
        using (var submitted = await writer.PostAsJsonAsync(quotesPath, new SubmitCentralQuote(null,
            [new QuoteLineInput(QuoteLineKind.Labor, "Sentetik işçilik", 2, 15000), new QuoteLineInput(QuoteLineKind.Part, "Fan", 1, 3500)]), Json))
        {
            Assert.Equal(HttpStatusCode.Created, submitted.StatusCode);
        }

        await MoveAsync(writer, order, PartMovementKind.Reservation, HttpStatusCode.NoContent);
        var link = (await desk.CreateTrackingLinkAsync(order.TrackingNumber)).Address.AbsolutePath;
        using var customer = new HttpClient { BaseAddress = origin };

        using (var quote = await customer.GetAsync(link + "/quote"))
        {
            Assert.Equal(HttpStatusCode.OK, quote.StatusCode);
            var body = await quote.Content.ReadAsStringAsync();
            Assert.DoesNotContain("e1-staff", body);
            Assert.DoesNotContain("Sentetik teklif işi", body);
            var json = JsonDocument.Parse(body).RootElement;
            Assert.Equal(1, json.GetProperty("version").GetInt32());
            Assert.Equal(33500, json.GetProperty("totalMinor").GetInt64());
            Assert.True(json.GetProperty("canDecide").GetBoolean());
        }

        using var browser = new HttpClient { BaseAddress = origin };
        browser.DefaultRequestHeaders.Accept.ParseAdd("text/html");
        using (var page = await browser.GetAsync(link))
        {
            var html = await page.Content.ReadAsStringAsync();
            Assert.Contains("Onarım teklifi (sürüm 1)", html);
            Assert.Contains("335,00 TL tutarındaki teklifi onaylıyorum", html);
            Assert.Contains($"action=\"{link}/teklif/1\"", html);
            Assert.Contains("form-action 'self'", Assert.Single(page.Headers.GetValues("Content-Security-Policy")));
            Assert.DoesNotContain("Sentetik teklif işi", html);
        }

        // Sürüm uyuşmazlığı ve geçersiz seçim karar yazmaz.
        await AssertStatusAsync(HttpStatusCode.Conflict, customer.PostAsJsonAsync(link + "/quote/2/decision", new { approved = true }));
        await AssertStatusAsync(HttpStatusCode.BadRequest, customer.PostAsJsonAsync(link + "/quote/1/decision", new { }));
        await AssertStatusAsync(HttpStatusCode.BadRequest, browser.PostAsync(link + "/teklif/1",
            new FormUrlEncodedContent([new KeyValuePair<string, string>("karar", "belki")])));

        using (var approved = await browser.PostAsync(link + "/teklif/1", new FormUrlEncodedContent([new KeyValuePair<string, string>("karar", "onay")])))
        {
            Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
            Assert.Contains("Teklifi onayladınız", await approved.Content.ReadAsStringAsync());
        }

        // Aynı kararın tekrarı ikinci kayıt oluşturmaz; farklı karar reddedilir.
        await AssertStatusAsync(HttpStatusCode.OK, customer.PostAsJsonAsync(link + "/quote/1/decision", new { approved = true }));
        await AssertStatusAsync(HttpStatusCode.Conflict, customer.PostAsJsonAsync(link + "/quote/1/decision", new { approved = false }));
        await using (var connection = new NpgsqlConnection(database.ConnectionString))
        {
            await connection.OpenAsync();
            await using var count = new NpgsqlCommand("""
                SELECT count(*), bool_and(channel = 4 AND recorded_by IS NULL AND tracking_link_id IS NOT NULL)
                FROM repairtwin_e1.service_quote_decisions
                """, connection);
            await using var row = await count.ExecuteReaderAsync();
            Assert.True(await row.ReadAsync());
            Assert.Equal(1L, row.GetInt64(0));
            Assert.True(row.GetBoolean(1));
        }

        var staffView = await writer.GetFromJsonAsync<CentralQuote>(quotesPath, Json);
        Assert.NotNull(staffView?.Decision);
        Assert.True(staffView.Decision.Approved);
        Assert.Equal(CentralQuoteDecisionChannel.OnlineLink, staffView.Decision.Channel);
        Assert.Null(staffView.Decision.RecordedBy);
        await MoveAsync(writer, order, PartMovementKind.Consumption, HttpStatusCode.NoContent);

        using (var page = await browser.GetAsync(link))
        {
            var html = await page.Content.ReadAsStringAsync();
            Assert.Contains("Bu teklifi onayladınız", html);
            Assert.DoesNotContain("<form", html);
        }

        // Personel "takip bağlantısı" kanalını iddia edemez.
        using (var submitted = await writer.PostAsJsonAsync(quotesPath, new SubmitCentralQuote(1,
            [new QuoteLineInput(QuoteLineKind.Labor, "Ek sentetik işçilik", 1, 5000)]), Json))
        {
            Assert.Equal(HttpStatusCode.Created, submitted.StatusCode);
        }
        await AssertStatusAsync(HttpStatusCode.BadRequest, writer.PostAsJsonAsync(quotesPath + "/2/decision",
            new RecordCentralQuoteDecision(true, CentralQuoteDecisionChannel.OnlineLink, null), Json));

        Assert.Equal(1, await desk.RevokeTrackingLinksAsync(order.TrackingNumber));
        await AssertStatusAsync(HttpStatusCode.NotFound, customer.PostAsJsonAsync(link + "/quote/2/decision", new { approved = true }));
        await AssertStatusAsync(HttpStatusCode.NotFound, customer.GetAsync(link + "/quote"));
    }

    [PostgreSqlFact]
    public async Task PublicDecisionEndpointIsRateLimitedPerAddress()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var (host, _) = await ServiceIntakeDemo.CreateAsync(database.ConnectionString);
        await using var app = host;
        await app.StartAsync();
        using var customer = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };
        var unknown = "/t/" + new string('C', 43) + "/quote/1/decision";
        for (var attempt = 1; attempt <= 10; attempt++)
        {
            await AssertStatusAsync(HttpStatusCode.NotFound, customer.PostAsJsonAsync(unknown, new { approved = true }));
        }

        using var limited = await customer.PostAsJsonAsync(unknown, new { approved = true });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    private static async Task<CentralIntakeRecord> OpenOrderAsync(CentralIntakeClient desk, int deviceId)
    {
        var tracking = await desk.SubmitAcceptanceAsync(desk.PrepareAcceptance(deviceId, "Sentetik teklif işi"));
        var technician = Assert.Single(await desk.ListWorkshopTechniciansAsync());
        await desk.AssignWorkOrderAsync(tracking, new AssignWorkOrder(technician.Id, WorkPriority.Normal), await desk.ReadWorkOrderAsync(tracking));
        await desk.StartInspectionAsync(await desk.FindAsync(tracking));
        return await desk.FindAsync(tracking);
    }

    private static async Task MoveAsync(HttpClient writer, CentralIntakeRecord order, PartMovementKind kind, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"/api/companies/1/branches/1/service-requests/{order.TrackingNumber}/work-order/parts/movements")
        {
            Content = JsonContent.Create(new { operationId = Guid.NewGuid(), warehouseId = 1, partId = 1, kind = kind.ToString(), quantity = 1 })
        };
        request.Headers.IfMatch.Add(order.VersionTag!);
        await AssertStatusAsync(expected, writer.SendAsync(request));
    }

    private static async Task AssertStatusAsync(HttpStatusCode expected, Task<HttpResponseMessage> request)
    {
        using var response = await request;
        Assert.Equal(expected, response.StatusCode);
    }
}
