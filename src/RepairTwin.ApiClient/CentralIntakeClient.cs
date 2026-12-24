using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using RepairTwin.Application;
using RepairTwin.Core;

namespace RepairTwin.ApiClient;

public sealed class CentralIntakeClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters =
        {
            new JsonStringEnumConverter<ServiceStatus>(allowIntegerValues: false),
            new JsonStringEnumConverter<DeviceAppearance>(allowIntegerValues: false),
            new JsonStringEnumConverter<WorkPriority>(allowIntegerValues: false),
            new JsonStringEnumConverter<QualityTestKind>(allowIntegerValues: false),
            new JsonStringEnumConverter<PartMovementKind>(allowIntegerValues: false),
            new JsonStringEnumConverter<QuoteLineKind>(allowIntegerValues: false),
            new JsonStringEnumConverter<CentralQuoteDecisionChannel>(allowIntegerValues: false)
        }
    };

    private const string SessionsPath = "api/auth/sessions";
    private readonly HttpClient http;
    private readonly AuthenticationHeaderValue authorization;
    private readonly string branchPath;
    private readonly string requestsPath;
    private readonly Guid sessionId = Guid.NewGuid();

    public CentralIntakeClient(Uri endpoint, int companyId, int branchId, string token)
    {
        var origin = LoopbackOrigin(endpoint);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(companyId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(branchId);
        if (token is not { Length: 64 } || !token.All(char.IsAsciiHexDigit))
        {
            throw new ArgumentException("Sentetik oturum anahtarı 64 onaltılık karakter içermelidir.", nameof(token));
        }

        authorization = new AuthenticationHeaderValue("Bearer", token);
        branchPath = FormattableString.Invariant($"api/companies/{companyId}/branches/{branchId}/");
        requestsPath = branchPath + "service-requests/";
        http = CreateHttp(origin);
    }

    /// <summary>Parolayla açılan personel oturumunun bitiş zamanı; sentetik demo anahtarında boştur.</summary>
    public DateTimeOffset? SessionExpiresAt { get; private init; }

    /// <summary>
    /// Personel parolasıyla tek bir şirket ve şubeye bağlı oturum açar (ADR-001). Parola yalnızca bu istekte gönderilir
    /// ve saklanmaz. Sunucu bilinmeyen personel, yanlış parola, kilitli hesap ve pasif üyelik için aynı yanıtı verir;
    /// bu durumda <see langword="null"/> döner.
    /// </summary>
    public static async Task<CentralIntakeClient?> SignInAsync(Uri endpoint, int companyId, int branchId, string staffId, string password,
        CancellationToken cancellationToken = default)
    {
        var origin = LoopbackOrigin(endpoint);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(companyId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(branchId);
        if (string.IsNullOrWhiteSpace(staffId) || staffId.Length > 128)
        {
            throw new ArgumentException("Personel kimliğini girin.", nameof(staffId));
        }

        if (string.IsNullOrEmpty(password))
        {
            throw new ArgumentException("Parolayı girin.", nameof(password));
        }

        using var http = CreateHttp(origin);
        using var response = await http.PostAsJsonAsync(SessionsPath, new SignInCommand(companyId, branchId, staffId.Trim(), password),
            JsonOptions, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<SignInResult>(JsonOptions, cancellationToken).ConfigureAwait(false);
        if (session is not { Token: { Length: 64 } token } || !token.All(char.IsAsciiHexDigit))
        {
            throw new InvalidDataException("Sunucu geçerli bir oturum döndürmedi.");
        }

        return new CentralIntakeClient(endpoint, companyId, branchId, token) { SessionExpiresAt = session.ExpiresAt };
    }

    /// <summary>Oturumu sunucuda iptal eder. Sonraki istekler <c>401</c> alır.</summary>
    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, SessionsPath + "/current");
        request.Headers.Authorization = authorization;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// İzin verilen iki köken: aynı makinedeki API için <c>http://127.0.0.1:port</c> ve ağdaki API için
    /// <c>https://sunucu-adı[:port]</c>. Ağ üzerinden düz HTTP kabul edilmez. HTTPS için sertifika adı doğrulanabilsin diye
    /// IP değil DNS adı istenir; sertifika işletim sisteminin güven deposuyla doğrulanır, doğrulamayı atlayan bir seçenek yoktur.
    /// </summary>
    private static string LoopbackOrigin(Uri endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (endpoint.IsAbsoluteUri && endpoint.Scheme == Uri.UriSchemeHttps)
        {
            return SecureOrigin(endpoint);
        }

        if (!endpoint.IsAbsoluteUri || endpoint.Port is < 1 or > 65535)
        {
            throw new ArgumentException("API adresine 127.0.0.1 ve port numarası girin.", nameof(endpoint));
        }

        var origin = FormattableString.Invariant($"http://127.0.0.1:{endpoint.Port}");
        if (!string.Equals(endpoint.OriginalString, origin, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(endpoint.OriginalString, origin + "/", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("API adresi http://127.0.0.1 ile başlamalı ve yalnızca port numarası içermelidir.", nameof(endpoint));
        }

        return origin;
    }

    private static string SecureOrigin(Uri endpoint)
    {
        if (endpoint.HostNameType != UriHostNameType.Dns || endpoint.UserInfo.Length > 0 || endpoint.AbsolutePath != "/" ||
            endpoint.Query.Length > 0 || endpoint.Fragment.Length > 0 || endpoint.OriginalString.Contains('#', StringComparison.Ordinal) ||
            endpoint.OriginalString.Contains('?', StringComparison.Ordinal))
        {
            throw new ArgumentException("Ağdaki API adresi https://sunucu-adı:port biçiminde olmalı; IP adresi, yol veya ek bilgi içermemelidir.",
                nameof(endpoint));
        }

        return FormattableString.Invariant($"https://{endpoint.IdnHost}:{endpoint.Port}");
    }

    private static HttpClient CreateHttp(string origin) =>
        new(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false })
        {
            BaseAddress = new Uri(origin + "/"),
            Timeout = TimeSpan.FromSeconds(10)
        };

    public async Task<CentralIntakeRecord> FindAsync(string trackingNumber, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Get, trackingNumber);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var details = await response.Content.ReadFromJsonAsync<IntakeDetails>(JsonOptions, cancellationToken).ConfigureAwait(false);
        if (details is null || details.History is null || string.IsNullOrWhiteSpace(details.TrackingNumber))
        {
            throw new InvalidOperationException("API geçerli bir servis kaydı döndürmedi.");
        }

        var tag = response.Headers.ETag;
        return new CentralIntakeRecord(details.TrackingNumber, details.DeviceId, details.FaultDescription, details.Status,
            details.History.AsReadOnly(), tag is { IsWeak: false } && !tag.Equals(EntityTagHeaderValue.Any) ? tag : null);
    }

    public CentralIntakeSubmission PrepareAcceptance(int deviceId, string faultDescription, IntakeConditionInput? condition = null)
    {
        var validated = ServiceRequest.Receive(deviceId, faultDescription, DateTimeOffset.UnixEpoch, condition);
        return new CentralIntakeSubmission(sessionId, new RegisterServiceRequest(validated.DeviceId, validated.FaultDescription, condition));
    }

    public Task<IntakeQueuePage> ReadQueueAsync(IntakeQueueCursor? cursor = null, int limit = 20,
        CancellationToken cancellationToken = default) => ReadQueuePageAsync("queue", cursor, limit, cancellationToken);

    public Task<IntakeQueuePage> ReadAssignedQueueAsync(IntakeQueueCursor? cursor = null, int limit = 20,
        CancellationToken cancellationToken = default) => ReadQueuePageAsync("assigned-queue", cursor, limit, cancellationToken);

    private async Task<IntakeQueuePage> ReadQueuePageAsync(string queue, IntakeQueueCursor? cursor, int limit,
        CancellationToken cancellationToken)
    {
        var route = FormattableString.Invariant($"{requestsPath}{queue}?limit={limit}");
        if (cursor is not null)
        {
            var time = Uri.EscapeDataString(FormattableString.Invariant($"{cursor.ReceivedAt:O}"));
            route += FormattableString.Invariant($"&beforeReceivedAt={time}&beforeId={cursor.RequestId}");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, route);
        request.Headers.Authorization = authorization;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var page = await response.Content.ReadFromJsonAsync<IntakeQueuePage>(JsonOptions, cancellationToken).ConfigureAwait(false);
        return page is { Items: not null } ? page : throw new InvalidDataException("İş kuyruğu sunucudan okunamadı.");
    }

    public async Task<string> SubmitAcceptanceAsync(CentralIntakeSubmission submission, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(submission);
        if (submission.SessionId != sessionId)
        {
            throw new InvalidOperationException("Kabul taslağı yalnız oluşturulduğu oturumdan gönderilebilir.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, requestsPath + "idempotent");
        request.Headers.Authorization = authorization;
        request.Headers.Add("Idempotency-Key", submission.RecoveryReference);
        request.Content = JsonContent.Create(submission.Command, options: JsonOptions);

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != HttpStatusCode.Created)
        {
            throw new InvalidDataException("Sunucu kabulün oluşturulduğunu doğrulamadı.");
        }

        var trackingNumber = await ReadTrackingNumberAsync(response, cancellationToken).ConfigureAwait(false);
        var location = response.Headers.Location;
        if (location is null || location.IsAbsoluteUri || location.OriginalString != "/" + requestsPath + trackingNumber)
        {
            throw new InvalidDataException("Sunucu takip numarasını ve kabul adresini doğrulamadı.");
        }

        return trackingNumber;
    }

    public async Task<string?> FindAcceptanceOutcomeAsync(string reference, CancellationToken cancellationToken = default)
    {
        if (reference is not { Length: > 0 and <= 128 } ||
            reference.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('.' or '_' or ':' or '-')))
        {
            throw new ArgumentException("Geçerli bir kabul işlem referansı girin.", nameof(reference));
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, requestsPath + "acceptance-outcome");
        request.Headers.Authorization = authorization;
        request.Headers.Add("Idempotency-Key", reference);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidDataException("Sunucu kabul sonucunu doğrulamadı.");
        }

        return await ReadTrackingNumberAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> ReadTrackingNumberAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var result = await response.Content.ReadFromJsonAsync<AcceptanceResult>(JsonOptions, cancellationToken).ConfigureAwait(false);
        var trackingNumber = result?.TrackingNumber;
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var id) || trackingNumber != ServiceRequest.FormatTrackingNumber(id))
        {
            throw new InvalidDataException("Sunucu geçerli bir takip numarası döndürmedi.");
        }

        return trackingNumber;
    }

    public Task StartInspectionAsync(CentralIntakeRecord record, CancellationToken cancellationToken = default) =>
        ChangeStateAsync(record, new ServiceStateCommand(ServiceStatus.UnderInspection), cancellationToken);

    public Task CompleteRepairAsync(CentralIntakeRecord record, string repairNote, CancellationToken cancellationToken = default) =>
        ChangeStateAsync(record, new ServiceStateCommand(ServiceStatus.Repaired, ServiceRequest.NormalizeRepairNote(repairNote)), cancellationToken);

    public Task DeliverAsync(CentralIntakeRecord record, CancellationToken cancellationToken = default) =>
        ChangeStateAsync(record, new ServiceStateCommand(ServiceStatus.Delivered), cancellationToken);

    public Task ReturnForRepairAsync(CentralIntakeRecord record, CancellationToken cancellationToken = default) =>
        ChangeStateAsync(record, new ServiceStateCommand(ServiceStatus.Rework), cancellationToken);

    public Task CloseAsync(CentralIntakeRecord record, ServiceStatus outcome, string reason, CancellationToken cancellationToken = default)
    {
        if (outcome is not (ServiceStatus.Cancelled or ServiceStatus.Unrepairable))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome));
        }

        return ChangeStateAsync(record, new ServiceStateCommand(outcome, ClosureReason: ServiceRequest.NormalizeClosureReason(reason)),
            cancellationToken);
    }

    private async Task ChangeStateAsync(CentralIntakeRecord record, ServiceStateCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.VersionTag is not { IsWeak: false } tag || tag.Equals(EntityTagHeaderValue.Any))
        {
            throw new InvalidOperationException("Durumu değiştirmek için sürümlü bir servis kaydı açın.");
        }

        using var request = CreateRequest(HttpMethod.Patch, record.TrackingNumber);
        request.Headers.IfMatch.Add(tag);
        request.Content = JsonContent.Create(command, options: JsonOptions);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Şube yöneticisi için personel listesi ve atanabilir roller. Parola veya özet dönmez.</summary>
    public async Task<CentralStaffDirectory> ReadStaffAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, branchPath + "staff");
        request.Headers.Authorization = authorization;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSucceededAsync(response, cancellationToken).ConfigureAwait(false);
        return await response.Content.ReadFromJsonAsync<CentralStaffDirectory>(JsonOptions, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("Personel listesi alınamadı.");
    }

    public Task AddStaffAsync(string staffId, IReadOnlyCollection<string> roles, string initialPassword, string? displayName,
        CancellationToken cancellationToken = default) =>
        SendStaffAsync(HttpMethod.Post, "staff", new { staffId, roles, password = initialPassword, displayName }, cancellationToken);

    public Task SetStaffRolesAsync(string staffId, IReadOnlyCollection<string> roles, string? displayName = null,
        CancellationToken cancellationToken = default) =>
        SendStaffAsync(HttpMethod.Put, StaffPath(staffId) + "/roles", new { roles, displayName }, cancellationToken);

    public Task SetStaffActiveAsync(string staffId, bool active, CancellationToken cancellationToken = default) =>
        SendStaffAsync(HttpMethod.Put, StaffPath(staffId) + "/active", new { active }, cancellationToken);

    public Task ResetStaffPasswordAsync(string staffId, string newPassword, CancellationToken cancellationToken = default) =>
        SendStaffAsync(HttpMethod.Post, StaffPath(staffId) + "/password", new { newPassword }, cancellationToken);

    /// <summary>Oturum sahibinin kendi parolasını değiştirir; bu oturum açık kalır, diğer oturumları kapanır.</summary>
    public async Task ChangeOwnPasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/password")
        {
            Content = JsonContent.Create(new { currentPassword, newPassword }, options: JsonOptions)
        };
        request.Headers.Authorization = authorization;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSucceededAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private static string StaffPath(string staffId) => "staff/" + Uri.EscapeDataString(staffId);

    private async Task SendStaffAsync(HttpMethod method, string path, object body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, branchPath + path) { Content = JsonContent.Create(body, options: JsonOptions) };
        request.Headers.Authorization = authorization;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSucceededAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Başarısız yanıtta sunucunun Türkçe sorun başlığını hata metni yapar.</summary>
    private static async Task EnsureSucceededAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string? title = null;
        try
        {
            title = (await response.Content.ReadFromJsonAsync<ProblemTitle>(JsonOptions, cancellationToken).ConfigureAwait(false))?.Title;
        }
        catch (Exception error) when (error is JsonException or NotSupportedException or InvalidOperationException)
        {
        }

        throw new HttpRequestException(string.IsNullOrWhiteSpace(title) ? $"Sunucu isteği reddetti ({(int)response.StatusCode})." : title,
            null, response.StatusCode);
    }

    private sealed record ProblemTitle(string? Title);

    /// <summary>Kayıt için müşteriye verilecek yeni takip bağlantısı açar. Bağlantı yalnız bu yanıtta görülür.</summary>
    public async Task<CentralTrackingLink> CreateTrackingLinkAsync(string trackingNumber, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Post, trackingNumber, "/tracking-links");
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var link = await response.Content.ReadFromJsonAsync<TrackingLinkPayload>(JsonOptions, cancellationToken).ConfigureAwait(false);
        var path = link?.Path;
        if (link is null || path is not { Length: 46 } || !path.StartsWith("/t/", StringComparison.Ordinal) ||
            path.AsSpan(3).ContainsAnyExcept(TrackingTokenCharacters))
        {
            throw new InvalidDataException("API geçerli bir takip bağlantısı döndürmedi.");
        }

        return new CentralTrackingLink(new Uri(http.BaseAddress!, path), link.ExpiresAt);
    }

    /// <summary>Kaydın bütün geçerli takip bağlantılarını iptal eder ve iptal edilen bağlantı sayısını döner.</summary>
    public async Task<int> RevokeTrackingLinksAsync(string trackingNumber, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Delete, trackingNumber, "/tracking-links");
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<TrackingLinkRevocationPayload>(JsonOptions, cancellationToken).ConfigureAwait(false);
        return result?.Revoked ?? throw new InvalidDataException("API iptal sonucunu döndürmedi.");
    }

    private static readonly System.Buffers.SearchValues<char> TrackingTokenCharacters =
        System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_");

    private sealed record TrackingLinkPayload(string? Path, DateTimeOffset ExpiresAt);

    private sealed record TrackingLinkRevocationPayload(int Revoked);

    public async Task<IReadOnlyList<WorkshopTechnician>> ListWorkshopTechniciansAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, branchPath + "workshop/technicians");
        request.Headers.Authorization = authorization;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<WorkshopTechnician[]>(JsonOptions, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("İş emrine atanabilir teknisyen listesi alınamadı.");
    }

    public async Task<CentralWorkOrderView> ReadWorkOrderAsync(string trackingNumber, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Get, trackingNumber, "/work-order");
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return new CentralWorkOrderView(null, null);
        }

        return await ReadWorkOrderViewAsync(response, trackingNumber, HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
    }

    public async Task<WorkOrderHistoryPage> ReadWorkOrderHistoryAsync(string trackingNumber, int? beforeRevision = null,
        CancellationToken cancellationToken = default)
    {
        var suffix = beforeRevision is int revision
            ? FormattableString.Invariant($"/work-order/history?beforeRevision={revision}") : "/work-order/history";
        using var request = CreateRequest(HttpMethod.Get, trackingNumber, suffix);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var page = await response.Content.ReadFromJsonAsync<WorkOrderHistoryPage>(JsonOptions, cancellationToken).ConfigureAwait(false);
        return page is { Entries: not null } ? page : throw new InvalidDataException("İş emri atama geçmişi okunamadı.");
    }

    public async Task<CentralQualityCheck> ReadQualityAsync(string trackingNumber, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Get, trackingNumber, "/quality");
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var check = await response.Content.ReadFromJsonAsync<CentralQualityCheck>(JsonOptions, cancellationToken).ConfigureAwait(false);
        return check is { RepairVersion: > 0, Checklist.Count: > 0 } ? check : throw new InvalidDataException("Kalite kontrol listesi alınamadı.");
    }

    public async Task<CentralQualityHistoryPage> ReadQualityHistoryAsync(string trackingNumber, int? beforeRepairVersion = null,
        CancellationToken cancellationToken = default)
    {
        var suffix = beforeRepairVersion is int version
            ? FormattableString.Invariant($"/quality/history?beforeRepairVersion={version}") : "/quality/history";
        using var request = CreateRequest(HttpMethod.Get, trackingNumber, suffix);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var page = await response.Content.ReadFromJsonAsync<CentralQualityHistoryPage>(JsonOptions, cancellationToken).ConfigureAwait(false);
        return page is { Entries: not null } && page.Entries.All(entry => entry is { RepairVersion: > 0, Result.Items: not null })
            ? page : throw new InvalidDataException("Kalite geçmişi okunamadı.");
    }

    public async Task RecordQualityAsync(string trackingNumber, RecordCentralQualityCheck command,
        CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Post, trackingNumber, "/quality");
        request.Content = JsonContent.Create(command, options: JsonOptions);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != HttpStatusCode.NoContent)
        {
            throw new InvalidDataException("Kalite kontrolünün kaydı doğrulanamadı.");
        }
    }

    public async Task<CentralWorkOrderView> AssignWorkOrderAsync(string trackingNumber, AssignWorkOrder assignment,
        CentralWorkOrderView previous, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        ArgumentNullException.ThrowIfNull(previous);
        using var request = CreateRequest(HttpMethod.Put, trackingNumber, "/work-order");
        var creating = previous.Order is null;
        if (creating)
        {
            request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        }
        else if (previous.VersionTag is { IsWeak: false } tag && !tag.Equals(EntityTagHeaderValue.Any))
        {
            request.Headers.IfMatch.Add(tag);
        }
        else
        {
            throw new InvalidOperationException("Atamadan önce iş emri sürümünü yenileyin.");
        }

        request.Content = JsonContent.Create(assignment, options: JsonOptions);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await ReadWorkOrderViewAsync(response, trackingNumber, creating ? HttpStatusCode.Created : HttpStatusCode.OK,
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task<CentralWorkOrderView> ReadWorkOrderViewAsync(HttpResponseMessage response, string trackingNumber,
        HttpStatusCode expectedStatus, CancellationToken cancellationToken)
    {
        if (response.StatusCode != expectedStatus || response.Headers.ETag is not { IsWeak: false } tag ||
            tag.Equals(EntityTagHeaderValue.Any))
        {
            throw new InvalidDataException("Sunucu geçerli iş emri sürümünü döndürmedi.");
        }

        var order = await response.Content.ReadFromJsonAsync<CentralWorkOrder>(JsonOptions, cancellationToken).ConfigureAwait(false);
        if (order is null || order.Revision < 1 || !ServiceRequest.TryParseTrackingNumber(trackingNumber, out var id) ||
            order.TrackingNumber != ServiceRequest.FormatTrackingNumber(id))
        {
            throw new InvalidDataException("Sunucudan alınan iş emri servis kaydıyla eşleşmedi.");
        }

        return new CentralWorkOrderView(order, tag);
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string trackingNumber, string suffix = "")
    {
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var id))
        {
            throw new ArgumentException("Geçerli bir RT takip numarası girin.", nameof(trackingNumber));
        }

        var route = FormattableString.Invariant($"{requestsPath}RT-{id:D6}{suffix}");
        var request = new HttpRequestMessage(method, route);
        request.Headers.Authorization = authorization;
        return request;
    }

    public async Task<IReadOnlyList<CentralWarehouse>> ListWarehousesAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, branchPath + "warehouses");
        request.Headers.Authorization = authorization;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var warehouses = await response.Content.ReadFromJsonAsync<CentralWarehouse[]>(JsonOptions, cancellationToken).ConfigureAwait(false);
        return warehouses ?? throw new InvalidDataException("Şube depoları okunamadı.");
    }

    public async Task<CentralWarehouseStockPage> ReadWarehouseStockAsync(int warehouseId, int? afterPartId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(warehouseId);
        var path = FormattableString.Invariant($"{branchPath}warehouses/{warehouseId}/stock");
        if (afterPartId is int cursor)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cursor);
            path += FormattableString.Invariant($"?afterPartId={cursor}");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = authorization;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var page = await response.Content.ReadFromJsonAsync<CentralWarehouseStockPage>(JsonOptions, cancellationToken).ConfigureAwait(false);
        return page is { Warehouse.Id: var id, Items: not null } && id == warehouseId
            ? page : throw new InvalidDataException("Sunucudan alınan stok sayfası seçilen depoyla eşleşmedi.");
    }

    public async Task<CentralWorkOrderStockView> ReadWorkOrderStockAsync(string trackingNumber, int warehouseId, int? afterPartId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(warehouseId);
        var suffix = FormattableString.Invariant($"/work-order/parts?warehouseId={warehouseId}");
        if (afterPartId is int cursor)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cursor);
            suffix += FormattableString.Invariant($"&afterPartId={cursor}");
        }

        using var request = CreateRequest(HttpMethod.Get, trackingNumber, suffix);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var page = await response.Content.ReadFromJsonAsync<CentralWorkOrderStockPage>(JsonOptions, cancellationToken).ConfigureAwait(false);
        var tag = response.Headers.ETag;
        if (page is not { Warehouse.Id: var actualWarehouse, RequestVersion: > 0, Items: not null } || actualWarehouse != warehouseId ||
            !ServiceRequest.TryParseTrackingNumber(trackingNumber, out var id) || page.TrackingNumber != ServiceRequest.FormatTrackingNumber(id) ||
            tag is not { IsWeak: false } || tag.Tag != FormattableString.Invariant($"\"rt-{id}-v{page.RequestVersion}\""))
        {
            throw new InvalidDataException("Sunucudan alınan parça sayfası servis kaydıyla eşleşmedi.");
        }

        return new CentralWorkOrderStockView(page, tag);
    }

    public async Task RecordPartMovementAsync(string trackingNumber, EntityTagHeaderValue versionTag, RecordCentralPartMovement movement,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(versionTag);
        using var request = CreateRequest(HttpMethod.Post, trackingNumber, "/work-order/parts/movements");
        request.Headers.IfMatch.Add(versionTag);
        request.Content = JsonContent.Create(movement, options: JsonOptions);

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != HttpStatusCode.NoContent)
        {
            throw new InvalidDataException("Parça hareketinin kaydı doğrulanamadı.");
        }
    }

    public async Task<CentralQuote?> ReadQuoteAsync(string trackingNumber, int? version = null, CancellationToken cancellationToken = default)
    {
        var path = version is int value ? FormattableString.Invariant($"/work-order/quotes/{value}") : "/work-order/quotes";
        using var request = CreateRequest(HttpMethod.Get, trackingNumber, path);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode == HttpStatusCode.NoContent && version is null)
        {
            return null;
        }

        var quote = await response.Content.ReadFromJsonAsync<CentralQuote>(JsonOptions, cancellationToken).ConfigureAwait(false);
        if (quote is not { Version: > 0, Lines.Count: > 0 } || (version.HasValue && quote.Version != version) ||
            !ServiceRequest.TryParseTrackingNumber(trackingNumber, out var id) || quote.TrackingNumber != ServiceRequest.FormatTrackingNumber(id))
        {
            throw new InvalidDataException("Sunucudan alınan teklif servis kaydıyla eşleşmedi.");
        }

        return quote;
    }

    public async Task SubmitQuoteAsync(string trackingNumber, SubmitCentralQuote quote, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Post, trackingNumber, "/work-order/quotes");
        request.Content = JsonContent.Create(quote, options: JsonOptions);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != HttpStatusCode.Created)
        {
            throw new InvalidDataException("Teklifin kaydı doğrulanamadı.");
        }
    }

    public async Task RecordQuoteDecisionAsync(string trackingNumber, int version, RecordCentralQuoteDecision decision,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        using var request = CreateRequest(HttpMethod.Post, trackingNumber, FormattableString.Invariant($"/work-order/quotes/{version}/decision"));
        request.Content = JsonContent.Create(decision, options: JsonOptions);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != HttpStatusCode.NoContent)
        {
            throw new InvalidDataException("Müşteri kararının kaydı doğrulanamadı.");
        }
    }

    public async Task<CentralDevicePage> ReadDevicesAsync(int? afterDeviceId = null, int limit = 40,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 100);
        var path = FormattableString.Invariant($"{branchPath}devices?limit={limit}");
        if (afterDeviceId is int cursor)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cursor);
            path += FormattableString.Invariant($"&afterDeviceId={cursor}");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = authorization;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var page = await response.Content.ReadFromJsonAsync<CentralDevicePage>(JsonOptions, cancellationToken).ConfigureAwait(false);
        if (page is not { Items: not null } || page.Items.Count > limit || page.Items.Any(item => !IsValidDevice(item)) ||
            !IsAscending(page.Items, afterDeviceId ?? 0) ||
            (page.AfterDeviceId is int next && (page.Items.Count == 0 || next != page.Items[^1].DeviceId)))
        {
            throw new InvalidDataException("Sunucudan alınan cihaz sayfası geçersiz.");
        }

        return page;
    }

    public async Task<CentralDeviceServiceHistory> ReadDeviceHistoryAsync(int deviceId, IntakeQueueCursor? before = null, int limit = 20,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(deviceId);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 100);
        var path = FormattableString.Invariant($"{branchPath}devices/{deviceId}/service-history?limit={limit}");
        if (before is not null)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(before.RequestId);
            var time = Uri.EscapeDataString(FormattableString.Invariant($"{before.ReceivedAt:O}"));
            path += FormattableString.Invariant($"&beforeReceivedAt={time}&beforeId={before.RequestId}");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = authorization;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var history = await response.Content.ReadFromJsonAsync<CentralDeviceServiceHistory>(JsonOptions, cancellationToken)
            .ConfigureAwait(false);
        if (history is not { Device: not null, Visits: not null } || history.Device.DeviceId != deviceId || !IsValidDevice(history.Device) ||
            history.Visits.Count > limit || history.Visits.Any(visit => !IsCanonicalTrackingNumber(visit.TrackingNumber)) ||
            (history.NextCursor is { RequestId: < 1 }) || (history.NextCursor is not null && history.Visits.Count == 0))
        {
            throw new InvalidDataException("Sunucudan alınan servis geçmişi seçilen cihazla eşleşmedi.");
        }

        return history;
    }

    private static bool IsValidDevice(CentralDeviceProfile? device) =>
        device is { DeviceId: > 0 } && !string.IsNullOrWhiteSpace(device.Model) &&
        (device.CustomerId is null ? device.CustomerName is null : device.CustomerId > 0 && !string.IsNullOrWhiteSpace(device.CustomerName));

    private static bool IsAscending(IReadOnlyList<CentralDeviceProfile> items, int after)
    {
        foreach (var item in items)
        {
            if (item.DeviceId <= after)
            {
                return false;
            }
            after = item.DeviceId;
        }

        return true;
    }

    private static bool IsCanonicalTrackingNumber(string? trackingNumber) =>
        trackingNumber is not null && ServiceRequest.TryParseTrackingNumber(trackingNumber, out var id) &&
        trackingNumber == ServiceRequest.FormatTrackingNumber(id);

    public async Task<CentralOperationsSummary> ReadOperationsSummaryAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, branchPath + "operations/summary");
        request.Headers.Authorization = authorization;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<CentralOperationsSummary>(JsonOptions, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("Şube operasyon özeti okunamadı.");
    }

    public void Dispose() => http.Dispose();

    private sealed record IntakeDetails(string TrackingNumber, int DeviceId, string FaultDescription, ServiceStatus Status,
        List<CentralIntakeStatus> History);

    private sealed record ServiceStateCommand(ServiceStatus Status,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RepairNote = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClosureReason = null);

    private sealed record AcceptanceResult(string TrackingNumber);

    private sealed record SignInCommand(int CompanyId, int BranchId, string StaffId, string Password);

    private sealed record SignInResult(string? Token, DateTimeOffset ExpiresAt);
}
