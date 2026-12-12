using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using RepairTwin.Application;
using RepairTwin.Api.PostgreSql;
using RepairTwin.Core;

namespace RepairTwin.Api;

internal static class ServiceIntakeEndpoints
{
    private const string RequestsRoute = "/api/companies/{companyId:int}/branches/{branchId:int}/service-requests";

    public static void Map(WebApplication app, bool usePostgres)
    {
        var requests = app.MapGroup(RequestsRoute);
        requests.MapPost("", RegisterAsync)
            .RequireAuthorization(usePostgres ? DemoBranchAccess.CreateIntake : DemoBranchAccess.PolicyName);
        requests.MapGet("/{trackingNumber}", FindAsync).RequireAuthorization(DemoBranchAccess.PolicyName);
        if (usePostgres)
        {
            requests.MapPost("/idempotent", RegisterWithKeyAsync).RequireAuthorization(DemoBranchAccess.CreateIntake);
            requests.MapGet("/queue", ReadQueueAsync).RequireAuthorization(DemoBranchAccess.ReadQueue);
            requests.MapGet("/assigned-queue", ReadAssignedQueueAsync).RequireAuthorization(DemoBranchAccess.ReadAssignedQueue);
            requests.MapGet("/acceptance-outcome", ReadAcceptanceOutcomeAsync).RequireAuthorization(DemoBranchAccess.CreateIntake);
            requests.MapPatch("/{trackingNumber}", ChangeStateAsync).RequireAuthorization(DemoBranchAccess.EditServiceState);
            requests.MapGet("/{trackingNumber}/audit", FindAuditAsync).RequireAuthorization(DemoBranchAccess.ReadAcceptanceAudit);
        }
    }

    private static Task<IResult> ReadQueueAsync(int companyId, int branchId, int? limit, DateTimeOffset? beforeReceivedAt,
        int? beforeId, ClaimsPrincipal user, PostgreSqlIntakeQueue queue, CancellationToken cancellationToken) =>
        ReadQueueCoreAsync(companyId, branchId, limit, beforeReceivedAt, beforeId, user, queue, assignedOnly: false, cancellationToken);

    private static Task<IResult> ReadAssignedQueueAsync(int companyId, int branchId, int? limit, DateTimeOffset? beforeReceivedAt,
        int? beforeId, ClaimsPrincipal user, PostgreSqlIntakeQueue queue, CancellationToken cancellationToken) =>
        ReadQueueCoreAsync(companyId, branchId, limit, beforeReceivedAt, beforeId, user, queue, assignedOnly: true, cancellationToken);

    private static async Task<IResult> ReadQueueCoreAsync(int companyId, int branchId, int? limit, DateTimeOffset? beforeReceivedAt,
        int? beforeId, ClaimsPrincipal user, PostgreSqlIntakeQueue queue, bool assignedOnly, CancellationToken cancellationToken)
    {
        if (limit is < 1 or > 50 || beforeReceivedAt.HasValue != beforeId.HasValue || beforeId is <= 0)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest,
                title: "Geçerli bir sayfa boyutu ve birlikte verilen tarih ile kayıt numarası gerekir");
        }

        var actor = DemoBranchAccess.Actor(user, companyId, branchId);
        var cursor = beforeReceivedAt is { } time && beforeId is { } id ? new IntakeQueueCursor(time, id) : null;
        var result = await queue.ReadAsync(actor, limit ?? 20, cursor, assignedOnly, cancellationToken);
        return result is null ? Results.Forbid() : Results.Ok(result);
    }

    private static Task<IResult> RegisterAsync(int companyId, int branchId, RegisterServiceRequest command,
        ClaimsPrincipal user, HttpRequest request, IDemoBranchIntake intake, CancellationToken cancellationToken) =>
        RegisterCoreAsync(DemoBranchAccess.Actor(user, companyId, branchId), command, request, intake,
            requiresKey: false, cancellationToken);

    private static Task<IResult> RegisterWithKeyAsync(int companyId, int branchId, RegisterServiceRequest command,
        ClaimsPrincipal user, HttpRequest request, PostgreSqlDemoBranchIntake intake, CancellationToken cancellationToken) =>
        RegisterCoreAsync(DemoBranchAccess.Actor(user, companyId, branchId), command, request, intake,
            requiresKey: true, cancellationToken);

    private static async Task<IResult> RegisterCoreAsync(DemoIntakeActor actor, RegisterServiceRequest command,
        HttpRequest request, IDemoBranchIntake intake, bool requiresKey, CancellationToken cancellationToken)
    {
        try
        {
            var idempotencyKey = intake is PostgreSqlDemoBranchIntake ? ReadIdempotencyKey(request) : null;
            if (requiresKey && idempotencyKey is null)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Bu işlem için Idempotency-Key gerekir");
            }

            var trackingNumber = intake is PostgreSqlDemoBranchIntake postgres
                ? await postgres.RegisterAsync(actor, command, idempotencyKey, cancellationToken)
                : await intake.RegisterAsync(actor, command, cancellationToken);
            var location = FormattableString.Invariant($"/api/companies/{actor.CompanyId}/branches/{actor.BranchId}/service-requests/{trackingNumber}");
            return Results.Created(location, new { trackingNumber });
        }
        catch (ArgumentException exception)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz servis kabulü",
                detail: exception.Message);
        }
        catch (ServiceIntakeDeviceNotFoundException exception)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Cihaz bulunamadı",
                detail: exception.Message);
        }
        catch (IntakeKeyConflictException exception)
        {
            return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: exception.Message);
        }
    }

    private static string? ReadIdempotencyKey(HttpRequest request)
    {
        if (!request.Headers.TryGetValue("Idempotency-Key", out var values))
        {
            return null;
        }

        if (values.Count != 1 || values[0] is not { Length: > 0 and <= 128 } key ||
            key.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('.' or '_' or ':' or '-')))
        {
            throw new ArgumentException("Idempotency-Key 1–128 karakter olmalı ve harf, rakam, nokta, alt çizgi, iki nokta veya tire içermelidir.");
        }

        return key;
    }

    private static async Task<IResult> ReadAcceptanceOutcomeAsync(int companyId, int branchId, ClaimsPrincipal user,
        HttpRequest request, HttpResponse response, PostgreSqlDemoBranchIntake intake, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        string? reference;
        try
        {
            reference = ReadIdempotencyKey(request);
        }
        catch (ArgumentException error)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message);
        }
        if (reference is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Kabul sonucunu bulmak için işlem referansı gerekir");
        }

        var actor = DemoBranchAccess.Actor(user, companyId, branchId);
        var trackingNumber = await intake.FindAcceptanceOutcomeAsync(actor, reference, cancellationToken);
        return trackingNumber is null
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Bu oturum kapsamındaki kabul sonucu bulunamadı")
            : Results.Ok(new { trackingNumber });
    }

    private static async Task<IResult> FindAsync(int companyId, int branchId, string trackingNumber,
        ClaimsPrincipal user, HttpResponse response, IDemoBranchIntake intake, CancellationToken cancellationToken)
    {
        var request = await intake.FindAsync(DemoBranchAccess.Actor(user, companyId, branchId), trackingNumber, cancellationToken);
        if (request is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Servis kaydı bulunamadı");
        }

        if (request.Version is int version && ServiceRequest.TryParseTrackingNumber(request.TrackingNumber, out var id))
        {
            response.Headers.ETag = VersionTag(id, version);
        }

        return Results.Ok(request);
    }

    private static async Task<IResult> ChangeStateAsync(int companyId, int branchId, string trackingNumber,
        ServiceStateCommand command, ClaimsPrincipal user, HttpContext http, IAuthorizationService authorization,
        PostgreSqlDemoBranchIntake intake, PostgreSqlRepairCompletion repairs, PostgreSqlQualityDisposition disposition, PostgreSqlServiceClosure closures,
        CancellationToken cancellationToken)
    {
        var permission = command.Status switch
        {
            ServiceStatus.UnderInspection when command.RepairNote is null => DemoBranchAccess.StartInspection,
            ServiceStatus.Repaired when command.RepairNote is not null => DemoBranchAccess.CompleteRepair,
            ServiceStatus.Delivered when command.RepairNote is null => DemoBranchAccess.Deliver,
            ServiceStatus.Rework when command.RepairNote is null => DemoBranchAccess.ReturnForRepair,
            ServiceStatus.Cancelled or ServiceStatus.Unrepairable when command.RepairNote is null && command.ClosureReason is not null => DemoBranchAccess.CloseIntake,
            _ => null
        };
        if (permission is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçerli bir servis durumu gönderin");
        }
        if (!(await authorization.AuthorizeAsync(user, http, permission)).Succeeded)
        {
            return Results.Forbid();
        }
        if (!http.Request.Headers.TryGetValue("If-Match", out var values))
        {
            return Results.Problem(statusCode: StatusCodes.Status428PreconditionRequired,
                title: "Servis durumunu değiştirmek için If-Match gerekir");
        }

        if (values.Count != 1 || !TryParseVersionTag(values[0], out var taggedId, out var expectedVersion))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest,
                title: "Geçerli bir servis kaydı sürüm etiketi gerekir");
        }

        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var id))
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Servis kaydı bulunamadı");
        }

        var actor = DemoBranchAccess.Actor(user, companyId, branchId);
        var version = id == taggedId ? expectedVersion : 0;
        if (command.Status == ServiceStatus.Repaired)
        {
            return await CompleteRepairAsync(actor, id, version, command.RepairNote, repairs, http.Response, cancellationToken);
        }
        if (command.Status is ServiceStatus.Delivered or ServiceStatus.Rework)
        {
            return await ApplyQualityDispositionAsync(actor, id, version, command.Status == ServiceStatus.Delivered, disposition,
                http.Response, cancellationToken);
        }
        if (command.Status is ServiceStatus.Cancelled or ServiceStatus.Unrepairable)
        {
            return await CloseServiceAsync(actor, id, version, command.Status, command.ClosureReason!, closures, http.Response, cancellationToken);
        }

        var result = await intake.StartInspectionAsync(actor, id, version, cancellationToken);
        switch (result)
        {
            case InspectionResult.Started:
                http.Response.Headers.ETag = VersionTag(id, expectedVersion + 1);
                return Results.NoContent();
            case InspectionResult.Stale:
                return Results.Problem(statusCode: StatusCodes.Status412PreconditionFailed, title: "Servis kaydı sürümü değişti");
            case InspectionResult.InvalidTransition:
                return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Servis kaydı incelemeye alınamaz");
            default:
                return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Servis kaydı bulunamadı");
        }
    }

    private static async Task<IResult> ApplyQualityDispositionAsync(DemoIntakeActor actor, int id, int expectedVersion, bool deliver,
        PostgreSqlQualityDisposition disposition, HttpResponse response, CancellationToken cancellationToken)
    {
        var result = await disposition.ApplyAsync(actor, id, expectedVersion, deliver, cancellationToken);
        if (result.Version is int version)
        {
            response.Headers.ETag = VersionTag(id, version);
            return Results.NoContent();
        }

        return result.Outcome switch
        {
            QualityDispositionOutcome.Forbidden => Results.Forbid(),
            QualityDispositionOutcome.Stale => Results.Problem(statusCode: StatusCodes.Status412PreconditionFailed, title: "Servis kaydı sürümü değişti"),
            QualityDispositionOutcome.QualityRequired => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: deliver
                ? "Teslim için son onarımın kalite kontrolü başarılı olmalıdır"
                : "Atölyeye dönüş için son onarımın kalite kontrolü başarısız olmalıdır"),
            QualityDispositionOutcome.AlreadyDelivered => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Servis kaydı önceden teslim edildi"),
            _ => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Servis kaydı bulunamadı")
        };
    }

    private static async Task<IResult> CompleteRepairAsync(DemoIntakeActor actor, int id, int expectedVersion, string? repairNote,
        PostgreSqlRepairCompletion repairs, HttpResponse response, CancellationToken cancellationToken)
    {
        string note;
        try
        {
            note = ServiceRequest.NormalizeRepairNote(repairNote ?? string.Empty);
        }
        catch (ArgumentException error)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçerli bir onarım notu yazın", detail: error.Message);
        }

        var result = await repairs.CompleteAsync(actor, id, expectedVersion, note, cancellationToken);
        if (result.Version is { } version)
        {
            response.Headers.ETag = VersionTag(id, version);
            return Results.NoContent();
        }

        return result.Outcome switch
        {
            RepairCompletionOutcome.Forbidden => Results.Forbid(),
            RepairCompletionOutcome.Stale => Results.Problem(statusCode: StatusCodes.Status412PreconditionFailed, title: "Servis kaydı sürümü değişti"),
            RepairCompletionOutcome.NotReady => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Servis kaydı onarımı tamamlamaya uygun değil"),
            RepairCompletionOutcome.PendingPartReservations => Results.Problem(statusCode: StatusCodes.Status409Conflict,
                title: "Açık parça rezervasyonları sonuçlandırılmalı"),
            RepairCompletionOutcome.QuoteApprovalRequired => Results.Problem(statusCode: StatusCodes.Status409Conflict,
                title: "Geçerli teklif onaylanmalı"),
            _ => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Servis kaydı bulunamadı")
        };
    }

    private static async Task<IResult> CloseServiceAsync(DemoIntakeActor actor, int id, int expectedVersion, ServiceStatus outcome,
        string reason, PostgreSqlServiceClosure closures, HttpResponse response, CancellationToken cancellationToken)
    {
        try
        {
            reason = ServiceRequest.NormalizeClosureReason(reason);
        }
        catch (ArgumentException error)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçerli bir kapanış gerekçesi gerekir", detail: error.Message);
        }

        var result = await closures.CloseAsync(actor, id, expectedVersion, outcome, reason, cancellationToken);
        if (result.Version is int version)
        {
            response.Headers.ETag = VersionTag(id, version);
            return Results.NoContent();
        }

        return result.Outcome switch
        {
            ServiceClosureOutcome.Forbidden => Results.Forbid(),
            ServiceClosureOutcome.Stale => Results.Problem(statusCode: StatusCodes.Status412PreconditionFailed, title: "Servis kaydı sürümü değişti"),
            ServiceClosureOutcome.InvalidTransition => Results.Problem(statusCode: StatusCodes.Status409Conflict,
                title: "Servis kaydı bu sonuçla kapatılamaz"),
            _ => Results.NotFound()
        };
    }

    internal static string VersionTag(int id, int version) => FormattableString.Invariant($"\"rt-{id}-v{version}\"");

    internal static bool TryParseVersionTag(string? header, out int id, out int version)
    {
        id = 0;
        version = 0;
        var tag = header.AsSpan().Trim();
        if (tag.Length < 9 || !tag.StartsWith("\"rt-", StringComparison.Ordinal) || tag[^1] != '"')
        {
            return false;
        }

        var separator = tag.IndexOf("-v", StringComparison.Ordinal);
        return separator > 4 && separator < tag.Length - 3 &&
            int.TryParse(tag[4..separator], NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0 &&
            int.TryParse(tag[(separator + 2)..^1], NumberStyles.None, CultureInfo.InvariantCulture, out version) && version > 0 &&
            tag.SequenceEqual(VersionTag(id, version));
    }

    private static async Task<IResult> FindAuditAsync(int companyId, int branchId, string trackingNumber,
        ClaimsPrincipal user, PostgreSqlDemoBranchIntake intake, CancellationToken cancellationToken)
    {
        var audit = await intake.FindAuditAsync(DemoBranchAccess.Actor(user, companyId, branchId), trackingNumber, cancellationToken);
        return audit is null
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Kabul denetim kaydı bulunamadı")
            : Results.Ok(audit);
    }

    private sealed record ServiceStateCommand(ServiceStatus Status, string? RepairNote = null, string? ClosureReason = null);
}
