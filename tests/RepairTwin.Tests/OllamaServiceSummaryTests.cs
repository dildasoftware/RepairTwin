using System.Net;
using System.Text;
using System.Text.Json;
using RepairTwin.Data;
using Xunit;

namespace RepairTwin.Tests;

public sealed class OllamaServiceSummaryTests
{
    [Fact]
    public async Task SendsOnlyTheServiceTextToTheLocalModelAndReadsTheSummary()
    {
        using var handler = new StubHandler(HttpStatusCode.OK, """{"done":true,"response":" Ekran kablosu değiştirildi. "}""");
        using var http = new HttpClient(handler);
        var result = await new OllamaServiceSummary(http).SummarizeAsync("Görüntü yok.", "Ekran kablosu değiştirildi.");

        Assert.Equal("Ekran kablosu değiştirildi.", result);
        Assert.Equal(new Uri("http://127.0.0.1:11434/api/generate"), handler.Target);
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal("gemma3:4b", body.RootElement.GetProperty("model").GetString());
        Assert.Equal("Şikâyet: Görüntü yok.\nOnarım notu: Ekran kablosu değiştirildi.", body.RootElement.GetProperty("prompt").GetString());
        Assert.False(body.RootElement.GetProperty("stream").GetBoolean());
    }

    [Theory]
    [InlineData("""{"done":true,"response":" "}""")]
    [InlineData("""{"done":true,"done_reason":"length","response":"Yarım kalan metin"}""")]
    public async Task RejectsEmptyOrTruncatedSummary(string response)
    {
        using var http = new HttpClient(new StubHandler(HttpStatusCode.OK, response));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new OllamaServiceSummary(http).SummarizeAsync("Görüntü yok.", null));
    }

    [Fact]
    public async Task ReviewsOnlyTwoSelectedRepairRecordsAndBoundsThePromptExcerpts()
    {
        using var handler = new StubHandler(HttpStatusCode.OK, """{"done":true,"response":"Görüntü bağlantısı kontrol edilebilir."}""");
        using var http = new HttpClient(handler);
        var evidence = new RecurrenceEvidence(new("RT-000002", "Görüntü kesiliyor.", new string('a', 250) + "DIŞARIDA", null),
            new("RT-000001", "Görüntü yok.", "Kablo arızası.", "Kablo değişti."));

        Assert.Equal("Görüntü bağlantısı kontrol edilebilir.", await new OllamaServiceSummary(http).ReviewRecurrenceAsync(evidence));
        using var body = JsonDocument.Parse(handler.Body!);
        var prompt = Assert.IsType<string>(body.RootElement.GetProperty("prompt").GetString());
        Assert.Contains("RT-000002", prompt);
        Assert.Contains("RT-000001", prompt);
        Assert.Contains("Kablo değişti.", prompt);
        // Model kayıtları zaman sırasıyla görür: önceki onarım önce, güncel kayıt sonra.
        Assert.True(prompt.IndexOf("RT-000001", StringComparison.Ordinal) < prompt.IndexOf("RT-000002", StringComparison.Ordinal));
        Assert.Contains("1. kayıt (önceki onarım, daha eski)", prompt);
        Assert.Contains(new string('a', 240) + "…", prompt);
        Assert.DoesNotContain("DIŞARIDA", prompt);
        Assert.DoesNotContain("Müşteri", prompt);
        Assert.Equal(new Uri("http://127.0.0.1:11434/api/generate"), handler.Target);
    }

    private sealed class StubHandler(HttpStatusCode status, string content) : HttpMessageHandler
    {
        public Uri? Target { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Target = request.RequestUri;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(content, Encoding.UTF8, "application/json") };
        }
    }
}
