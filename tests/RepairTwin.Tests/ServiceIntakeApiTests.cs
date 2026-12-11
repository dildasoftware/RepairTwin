using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using RepairTwin.Api;
using Xunit;

namespace RepairTwin.Tests;

public sealed class ServiceIntakeApiTests
{
    private const string Requests = "/api/service-requests";

    [Fact]
    public async Task RegistersAndReadsBackIntakeThroughItsLocation()
    {
        await using var app = await ServiceIntakeDemo.CreateAsync();
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };
        Assert.Equal(IPAddress.Loopback.ToString(), client.BaseAddress.Host);

        using var created = await client.PostAsJsonAsync(Requests, new
        {
            deviceId = 1,
            faultDescription = "  Ekran açılmıyor  ",
            condition = new { appearance = "VisibleDamage", accessories = "Kablo", note = "Kasada çatlak" }
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal($"{Requests}/RT-000001", created.Headers.Location?.OriginalString);
        var createdBody = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("RT-000001", createdBody.GetProperty("trackingNumber").GetString());

        using var found = await client.GetAsync(created.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        var record = await found.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("RT-000001", record.GetProperty("trackingNumber").GetString());
        Assert.Equal(1, record.GetProperty("deviceId").GetInt32());
        Assert.Equal("Ekran açılmıyor", record.GetProperty("faultDescription").GetString());
        Assert.Equal("Received", record.GetProperty("status").GetString());
        var condition = record.GetProperty("condition");
        Assert.Equal("VisibleDamage", condition.GetProperty("appearance").GetString());
        Assert.Equal("Kablo", condition.GetProperty("accessories").GetString());
        Assert.Equal("Kasada çatlak", condition.GetProperty("note").GetString());
        var history = Assert.Single(record.GetProperty("history").EnumerateArray());
        Assert.Equal("Received", history.GetProperty("status").GetString());
        var receivedAt = record.GetProperty("receivedAt").GetDateTimeOffset();
        Assert.Equal(TimeSpan.Zero, receivedAt.Offset);
        Assert.Equal(receivedAt, history.GetProperty("changedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task RejectsInvalidIntakesAndTrackingNumbersWithoutCreatingRecords()
    {
        await using var app = await ServiceIntakeDemo.CreateAsync();
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };

        using var invalidJson = new StringContent("{", Encoding.UTF8, "application/json");
        using var malformed = await client.PostAsync(Requests, invalidJson);
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);

        using var blank = await client.PostAsJsonAsync(Requests, new { deviceId = 1, faultDescription = " " });
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal("application/problem+json", blank.Content.Headers.ContentType?.MediaType);

        using var damageWithoutNote = await client.PostAsJsonAsync(Requests, new
        {
            deviceId = 1, faultDescription = "Ekran açılmıyor", condition = new { appearance = "VisibleDamage" }
        });
        Assert.Equal(HttpStatusCode.BadRequest, damageWithoutNote.StatusCode);

        using var missingDevice = await client.PostAsJsonAsync(Requests, new { deviceId = 999, faultDescription = "Ekran açılmıyor" });
        Assert.Equal(HttpStatusCode.NotFound, missingDevice.StatusCode);
        var problem = await missingDevice.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Cihaz bulunamadı", problem.GetProperty("title").GetString());

        using var malformedTracking = await client.GetAsync($"{Requests}/invalid");
        using var unassignedTracking = await client.GetAsync($"{Requests}/RT-000001");
        Assert.Equal(HttpStatusCode.NotFound, malformedTracking.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unassignedTracking.StatusCode);
    }
}
