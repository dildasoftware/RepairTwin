using RepairTwin.Application;
using RepairTwin.Core;
using Xunit;

namespace RepairTwin.Tests;

/// <summary>24 Aralık yerel akış denemesinde bulunan sayaç ve saat hatalarının gerilemesini önler.</summary>
public sealed class LocalFlowRegressionTests
{
    [Fact]
    public void DeliveredCounterExcludesCancelledAndUnrepairableRequests()
    {
        var counts = IntakeDashboardCounts.From([
            ServiceStatus.Delivered, ServiceStatus.Delivered, ServiceStatus.Cancelled, ServiceStatus.Unrepairable,
            ServiceStatus.Received, ServiceStatus.UnderInspection, ServiceStatus.Repaired, ServiceStatus.Rework
        ]);

        Assert.Equal(new IntakeDashboardCounts(Open: 4, Delivered: 2), counts);
    }

    [Fact]
    public void ReceiptTimesAreWrittenInTurkeyTimeRegardlessOfInputOffset()
    {
        // 24 Aralık 21:08 UTC, Türkiye'de 25 Aralık 00:08'dir; müşteri fişinde önceki gün görünmemelidir.
        var utc = new DateTimeOffset(2026, 12, 24, 21, 8, 0, TimeSpan.Zero);
        Assert.Equal("25.12.2026 00:08 (TSİ)", TurkeyTime.Format(utc));
        Assert.Equal("25.12.2026 00:08 (TSİ)", TurkeyTime.Format(utc.ToOffset(TimeSpan.FromHours(-5))));
    }
}

public sealed class UserMessageTests
{
    [Fact]
    public void ValidationMessagesHideTheTechnicalParameterSuffix()
    {
        var error = new ArgumentOutOfRangeException("endsOn", "Garanti bitişi teslim gününden sonra olmalıdır.");
        Assert.Contains("endsOn", error.Message);
        Assert.Equal("Garanti bitişi teslim gününden sonra olmalıdır.", UserMessage.From(error));
        Assert.Equal("Değer gerekli.", UserMessage.From(new ArgumentOutOfRangeException("x", 5, "Değer gerekli.")));
        Assert.Equal("Düz hata", UserMessage.From(new InvalidOperationException("Düz hata")));
    }
}
