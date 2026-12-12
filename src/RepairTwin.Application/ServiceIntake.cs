using RepairTwin.Core;

namespace RepairTwin.Application;

public sealed class ServiceIntake(IServiceRequestStore store, TimeProvider clock)
{
    public async Task<string> RegisterAsync(RegisterServiceRequest command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var request = await OpenAsync(command.DeviceId, command.FaultDescription, cancellationToken, command.Condition);
        return request.TrackingNumber;
    }

    public async Task<ServiceRequest> OpenAsync(int deviceId, string faultDescription, CancellationToken cancellationToken = default,
        IntakeConditionInput? condition = null)
    {
        var request = ServiceRequest.Receive(deviceId, faultDescription, clock.GetUtcNow(), condition);
        if (!await store.DeviceExistsAsync(deviceId, cancellationToken))
        {
            throw new ServiceIntakeDeviceNotFoundException();
        }

        store.Add(request);
        await store.SaveChangesAsync(cancellationToken);
        return request;
    }

    public Task<ServiceRequest?> FindAsync(string? trackingNumber, CancellationToken cancellationToken = default)
    {
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var id))
        {
            return Task.FromResult<ServiceRequest?>(null);
        }

        return store.FindAsync(id, cancellationToken);
    }

    public Task<bool> BeginInspectionAsync(string? trackingNumber, CancellationToken cancellationToken = default) =>
        ChangeStatusAsync(trackingNumber, static (request, now) => request.BeginInspection(now), cancellationToken);

    public Task<bool> CompleteRepairAsync(string? trackingNumber, string repairNote, CancellationToken cancellationToken = default) =>
        store.InWriteTransactionAsync(async () =>
        {
            var request = await FindAsync(trackingNumber, cancellationToken);
            if (request is null)
            {
                return false;
            }
            if (await store.HasUnapprovedLatestQuoteAsync(request.Id, cancellationToken))
            {
                throw new InvalidOperationException("Onarımı tamamlamak için son teklifin onayını kaydedin.");
            }
            if (await store.HasOpenPartReservationsAsync(request.Id, cancellationToken))
            {
                throw new InvalidOperationException("Onarımı tamamlamadan önce ayrılmış parçaları kullanın veya rezervasyonu çözün.");
            }

            request.CompleteRepair(repairNote, clock.GetUtcNow());
            await store.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);

    public Task<bool> DeliverAsync(string? trackingNumber, CancellationToken cancellationToken = default) =>
        store.InWriteTransactionAsync(async () =>
        {
            var request = await FindAsync(trackingNumber, cancellationToken);
            if (request is null)
            {
                return false;
            }
            var now = clock.GetUtcNow();
            if (request.Status == ServiceStatus.Repaired)
            {
                var check = await store.FindLatestQualityCheckAsync(request.Id, cancellationToken);
                if (check is not { Passed: true } || !request.IsCurrentRepairCheck(check))
                {
                    throw new InvalidOperationException("Teslimden önce başarılı bir kalite kontrolü kaydedin.");
                }
                if (now < check.CheckedAt)
                {
                    throw new ArgumentOutOfRangeException(nameof(now), "Teslim zamanı kalite kontrolünden önce olamaz.");
                }
            }

            request.Deliver(now);
            await store.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);

    public Task<bool> CloseAsync(string? trackingNumber, int expectedHistoryId, ServiceStatus outcome, string reason,
        CancellationToken cancellationToken = default) =>
        store.InWriteTransactionAsync(async () =>
        {
            var request = await FindAsync(trackingNumber, cancellationToken);
            if (request is null)
            {
                return false;
            }
            if (expectedHistoryId <= 0 || request.History.LastOrDefault()?.Id != expectedHistoryId)
            {
                throw new InvalidOperationException("Servis kaydı değişti. Güncel bilgileri yeniden açın.");
            }

            var changedAt = clock.GetUtcNow();
            request.Close(outcome, reason, changedAt);
            await store.ReleaseOpenReservationsForClosureAsync(request.Id, changedAt, cancellationToken);
            await store.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);

    private async Task<bool> ChangeStatusAsync(string? trackingNumber,
        Action<ServiceRequest, DateTimeOffset> change, CancellationToken cancellationToken)
    {
        var request = await FindAsync(trackingNumber, cancellationToken);
        if (request is null)
        {
            return false;
        }

        change(request, clock.GetUtcNow());
        await store.SaveChangesAsync(cancellationToken);
        return true;
    }
}
