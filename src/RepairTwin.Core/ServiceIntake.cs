using System.Globalization;

namespace RepairTwin.Core;

public sealed class ServiceIntake(IServiceRequestStore store, TimeProvider clock)
{
    public async Task<ServiceRequest> OpenAsync(int deviceId, string faultDescription, CancellationToken cancellationToken = default)
    {
        var request = ServiceRequest.Receive(deviceId, faultDescription, clock.GetUtcNow());
        if (!await store.DeviceExistsAsync(deviceId, cancellationToken))
        {
            throw new InvalidOperationException("Seçilen cihaz kaydı bulunamadı.");
        }

        store.Add(request);
        await store.SaveChangesAsync(cancellationToken);
        return request;
    }

    public Task<ServiceRequest?> FindAsync(string? trackingNumber, CancellationToken cancellationToken = default)
    {
        var number = trackingNumber.AsSpan().Trim();
        var prefix = ServiceRequest.TrackingPrefix;
        if (!number.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            !int.TryParse(number[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
        {
            return Task.FromResult<ServiceRequest?>(null);
        }

        return store.FindAsync(id, cancellationToken);
    }

    public async Task<bool> BeginInspectionAsync(string? trackingNumber, CancellationToken cancellationToken = default)
    {
        var request = await FindAsync(trackingNumber, cancellationToken);
        if (request is null)
        {
            return false;
        }

        request.BeginInspection(clock.GetUtcNow());
        await store.SaveChangesAsync(cancellationToken);
        return true;
    }
}
