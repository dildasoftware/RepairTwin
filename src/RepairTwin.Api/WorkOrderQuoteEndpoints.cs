using System.Security.Claims;
using RepairTwin.Api.PostgreSql;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.Api;

internal static class WorkOrderQuoteEndpoints
{
    private const string Route = "/api/companies/{companyId:int}/branches/{branchId:int}/service-requests/{trackingNumber}/work-order/quotes";

    public static void Map(WebApplication app)
    {
        var endpoints = app.MapGroup(Route);
        endpoints.MapGet("", ReadAsync).RequireAuthorization(DemoBranchAccess.ReadQuotes);
        endpoints.MapGet("/{quoteVersion:int}", ReadAsync).RequireAuthorization(DemoBranchAccess.ReadQuotes);
        endpoints.MapPost("", SubmitAsync).RequireAuthorization(DemoBranchAccess.SubmitQuote);
        endpoints.MapPost("/{quoteVersion:int}/decision", DecideAsync).RequireAuthorization(DemoBranchAccess.DecideQuote);
    }

    private static async Task<IResult> ReadAsync(int companyId, int branchId, string trackingNumber, int? quoteVersion, ClaimsPrincipal user,
        HttpResponse response, PostgreSqlWorkOrderQuotes quotes, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var requestId) || quoteVersion is < 1)
        {
            return Results.NotFound();
        }

        var actor = DemoBranchAccess.Actor(user, companyId, branchId);
        var result = await quotes.ReadAsync(actor, requestId, quoteVersion, cancellationToken);
        if (!result.Allowed)
        {
            return Results.Forbid();
        }
        if (result.Quote is { } quote)
        {
            return Results.Ok(quote);
        }

        return result.OrderExists && quoteVersion is null ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> SubmitAsync(int companyId, int branchId, string trackingNumber, SubmitCentralQuote command,
        ClaimsPrincipal user, HttpResponse response, PostgreSqlWorkOrderQuotes quotes, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var requestId))
        {
            return Results.NotFound();
        }
        if (command.ExpectedLatestVersion is < 1 || command.Lines is not { Count: >= 1 and <= ServiceQuote.MaxLines } ||
            command.Lines.Any(line => line is null))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Teklif sürümü veya kalemleri geçersiz");
        }

        try
        {
            var actor = DemoBranchAccess.Actor(user, companyId, branchId);
            var result = await quotes.SubmitAsync(actor, requestId, command, cancellationToken);
            return result.Version is int version
                ? Results.Created(FormattableString.Invariant($"/api/companies/{companyId}/branches/{branchId}/service-requests/{ServiceRequest.FormatTrackingNumber(requestId)}/work-order/quotes/{version}"),
                    new { version })
                : Failure(result.Outcome);
        }
        catch (ArgumentException error)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Teklif kalemi geçersiz", detail: error.Message);
        }
    }

    private static async Task<IResult> DecideAsync(int companyId, int branchId, string trackingNumber, int quoteVersion,
        RecordCentralQuoteDecision command, ClaimsPrincipal user, HttpResponse response, PostgreSqlWorkOrderQuotes quotes,
        CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var requestId) || quoteVersion < 1)
        {
            return Results.NotFound();
        }
        // Takip bağlantısı kanalı yalnız müşterinin kendi kararında kullanılır; personel bu kanalı iddia edemez.
        if (!Enum.IsDefined(command.Channel) || command.Channel == CentralQuoteDecisionChannel.OnlineLink)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçerli bir müşteri karar kanalı gerekir");
        }

        try
        {
            var actor = DemoBranchAccess.Actor(user, companyId, branchId);
            var result = await quotes.DecideAsync(actor, requestId, quoteVersion, command, cancellationToken);
            return result.Outcome == QuoteWriteOutcome.Saved ? Results.NoContent() : Failure(result.Outcome);
        }
        catch (ArgumentException error)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Teklif kararı geçersiz", detail: error.Message);
        }
    }

    private static IResult Failure(QuoteWriteOutcome outcome) => outcome switch
    {
        QuoteWriteOutcome.Forbidden => Results.Forbid(),
        QuoteWriteOutcome.Stale => Results.Problem(statusCode: StatusCodes.Status412PreconditionFailed, title: "Teklif sürümü değişti"),
        QuoteWriteOutcome.Closed => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "İş emri teklif işlemine açık değil"),
        QuoteWriteOutcome.AwaitingDecision => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Önce güncel teklifin kararı gerekir"),
        QuoteWriteOutcome.AlreadyDecided => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Bu teklif sürümüne karar verildi"),
        _ => Results.NotFound()
    };
}
