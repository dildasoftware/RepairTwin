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

    [Fact]
    public async Task RejectsAnEmptySummary()
    {
        using var http = new HttpClient(new StubHandler(HttpStatusCode.OK, """{"done":true,"response":" "}"""));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new OllamaServiceSummary(http).SummarizeAsync("Görüntü yok.", null));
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
