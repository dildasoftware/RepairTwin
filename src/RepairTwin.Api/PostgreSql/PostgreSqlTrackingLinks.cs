using System.Buffers.Text;
using System.Security.Cryptography;
using Npgsql;
using RepairTwin.Core;

namespace RepairTwin.Api.PostgreSql;

/// <summary>
/// Müşteriye verilen girişsiz takip bağlantıları (T2, 1. dilim). Anahtar 256 bit rastgeledir, yalnız bir kez gösterilir
/// ve veritabanında SHA-256 özeti olarak tutulur. Süresi dolan veya iptal edilen bağlantı, hiç olmamış bağlantıyla aynı yanıtı alır.
/// </summary>
internal sealed class PostgreSqlTrackingLinks(NpgsqlDataSource source, TimeProvider clock)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);
    private const int TokenBytes = 32;
    private const int TokenLength = 43; // 32 baytın dolgusuz base64url karşılığı

    /// <summary>Personelin erişebildiği kayıt için yeni bağlantı açar; kayıt yoksa veya erişim yoksa <c>null</c>.</summary>
    public async Task<TrackingLinkIssued?> IssueAsync(DemoIntakeActor actor, string trackingNumber, CancellationToken cancellationToken)
    {
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var id))
        {
            return null;
        }

        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        var now = clock.GetUtcNow();
        var expiresAt = now + Lifetime;
        await using var sql = source.CreateCommand("""
            INSERT INTO repairtwin_e1.customer_tracking_links
                (token_sha256, company_id, branch_id, request_id, created_by_staff_id, created_at, expires_at)
            SELECT $1, r.company_id, r.branch_id, r.request_id, m.staff_id, $5, $6
            FROM repairtwin_e1.service_requests r
            JOIN repairtwin_e1.staff_memberships m USING (company_id, branch_id)
            WHERE r.company_id = $2 AND r.branch_id = $3 AND m.staff_id = $4 AND m.active AND r.request_id = $7
            """);
        sql.Parameters.Add(new NpgsqlParameter { Value = Hash(token) });
        sql.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        sql.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        sql.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        sql.Parameters.Add(new NpgsqlParameter { Value = now });
        sql.Parameters.Add(new NpgsqlParameter { Value = expiresAt });
        sql.Parameters.Add(new NpgsqlParameter { Value = id });
        return await sql.ExecuteNonQueryAsync(cancellationToken) == 1 ? new TrackingLinkIssued(token, expiresAt) : null;
    }

    /// <summary>Kaydın bütün geçerli bağlantılarını iptal eder ve iptal edilen bağlantı sayısını döner.</summary>
    public async Task<int> RevokeAllAsync(DemoIntakeActor actor, string trackingNumber, CancellationToken cancellationToken)
    {
        if (!ServiceRequest.TryParseTrackingNumber(trackingNumber, out var id))
        {
            return 0;
        }

        await using var sql = source.CreateCommand("""
            UPDATE repairtwin_e1.customer_tracking_links l SET revoked_at = $5
            FROM repairtwin_e1.staff_memberships m
            WHERE l.company_id = $1 AND l.branch_id = $2 AND l.request_id = $4 AND l.revoked_at IS NULL AND l.expires_at > $5
              AND m.company_id = l.company_id AND m.branch_id = l.branch_id AND m.staff_id = $3 AND m.active
            """);
        sql.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        sql.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        sql.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        sql.Parameters.Add(new NpgsqlParameter { Value = id });
        sql.Parameters.Add(new NpgsqlParameter { Value = clock.GetUtcNow() });
        return await sql.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Geçerli bağlantının kaydını bulur. Kayıt, bağlantıyı açan personelin şube üyeliğiyle okunur; o üyelik sonradan
    /// pasifleşmişse şubenin etkin bir üyeliği kullanılır, böylece müşterinin bağlantısı personel değişikliğinden etkilenmez.
    /// </summary>
    public async Task<TrackingTarget?> ResolveAsync(string token, CancellationToken cancellationToken)
    {
        if (token.Length != TokenLength || !Base64Url.IsValid(token))
        {
            return null;
        }

        await using var sql = source.CreateCommand("""
            SELECT l.company_id, l.branch_id, reader.staff_id, l.request_id, l.link_id
            FROM repairtwin_e1.customer_tracking_links l
            CROSS JOIN LATERAL (
                SELECT m.staff_id FROM repairtwin_e1.staff_memberships m
                WHERE m.company_id = l.company_id AND m.branch_id = l.branch_id AND m.active
                ORDER BY m.staff_id = l.created_by_staff_id DESC, m.staff_id
                LIMIT 1) reader
            WHERE l.token_sha256 = $1 AND l.revoked_at IS NULL AND l.expires_at > $2
            """);
        sql.Parameters.Add(new NpgsqlParameter { Value = Hash(token) });
        sql.Parameters.Add(new NpgsqlParameter { Value = clock.GetUtcNow() });
        await using var row = await sql.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new TrackingTarget(new DemoIntakeActor(row.GetInt32(0), row.GetInt32(1), row.GetString(2)), row.GetInt32(3), row.GetInt64(4));
    }

    private static byte[] Hash(string token) => SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(token));
}

internal sealed record TrackingLinkIssued(string Token, DateTimeOffset ExpiresAt);

internal sealed record TrackingTarget(DemoIntakeActor Reader, int RequestId, long LinkId)
{
    public string TrackingNumber => ServiceRequest.FormatTrackingNumber(RequestId);
}
