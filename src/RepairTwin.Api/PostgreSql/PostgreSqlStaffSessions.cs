using System.Data;
using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Npgsql;

namespace RepairTwin.Api.PostgreSql;

/// <summary>
/// Parola doğrulaması, hesap kilidi ve opak oturum anahtarlarının yaşam döngüsü (ADR-001).
/// Düz parola ve düz anahtar hiçbir tabloya yazılmaz; anahtarın yalnızca SHA-256 özeti saklanır.
/// </summary>
internal sealed class PostgreSqlStaffSessions(NpgsqlDataSource source, TimeProvider clock)
{
    public const int MinimumPasswordLength = 12;
    public const int MaximumPasswordLength = 128;
    public const int MaximumFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);
    private const string SignInSucceeded = "sign_in_succeeded";
    private const string SignInRejected = "sign_in_rejected";
    private const string AccountLocked = "account_locked";
    private const string PasswordChanged = "password_changed";
    private const string PasswordChangeRejected = "password_change_rejected";
    private const int TokenBytes = 32;
    private static readonly PasswordHasher<string> Hasher = new();
    // Bilinmeyen kullanıcıda da aynı maliyetli doğrulamayı çalıştırmak için sabit bir özet.
    private static readonly string TimingEqualizer = Hasher.HashPassword(string.Empty, RandomNumberGenerator.GetHexString(32));

    public async Task<StaffSession?> SignInAsync(int companyId, int branchId, string staffId, string password,
        IPAddress? clientAddress, CancellationToken cancellationToken)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var now = clock.GetUtcNow();
        // Her deneme, sonucu ne olursa olsun denetim kaydına yazılır; istemciye ayrım gösterilmez.
        async Task<StaffSession?> RejectAsync(string kind = SignInRejected)
        {
            await RecordAsync(connection, transaction, now, kind, companyId, branchId, staffId, clientAddress, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        if (password.Length is < 1 or > MaximumPasswordLength)
        {
            Hasher.VerifyHashedPassword(string.Empty, TimingEqualizer, "x");
            return await RejectAsync();
        }

        await using var find = new NpgsqlCommand("""
            SELECT c.password_hash, c.failed_attempts, c.locked_until
            FROM repairtwin_e1.staff_credentials c
            JOIN repairtwin_e1.staff_memberships m ON m.staff_id = c.staff_id
            WHERE m.company_id = $1 AND m.branch_id = $2 AND m.staff_id = $3 AND m.active
            FOR UPDATE OF c
            """, connection, transaction);
        find.Parameters.Add(new NpgsqlParameter { Value = companyId });
        find.Parameters.Add(new NpgsqlParameter { Value = branchId });
        find.Parameters.Add(new NpgsqlParameter { Value = staffId });
        string? hash = null;
        var failedAttempts = 0;
        DateTimeOffset? lockedUntil = null;
        await using (var row = await find.ExecuteReaderAsync(cancellationToken))
        {
            if (await row.ReadAsync(cancellationToken))
            {
                hash = row.GetString(0);
                failedAttempts = row.GetInt32(1);
                lockedUntil = row.IsDBNull(2) ? null : row.GetFieldValue<DateTimeOffset>(2);
            }
        }

        if (hash is null)
        {
            Hasher.VerifyHashedPassword(string.Empty, TimingEqualizer, password);
            return await RejectAsync();
        }

        if (lockedUntil > now)
        {
            Hasher.VerifyHashedPassword(string.Empty, TimingEqualizer, password);
            return await RejectAsync();
        }

        var result = Hasher.VerifyHashedPassword(staffId, hash, password);
        if (result == PasswordVerificationResult.Failed)
        {
            var attempts = failedAttempts + 1;
            var locks = attempts >= MaximumFailedAttempts;
            await using var fail = new NpgsqlCommand("""
                UPDATE repairtwin_e1.staff_credentials SET failed_attempts = $2, locked_until = $3 WHERE staff_id = $1
                """, connection, transaction);
            fail.Parameters.Add(new NpgsqlParameter { Value = staffId });
            fail.Parameters.Add(new NpgsqlParameter { Value = locks ? 0 : attempts });
            fail.Parameters.Add(new NpgsqlParameter { Value = locks ? now + LockoutDuration : DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.TimestampTz });
            await fail.ExecuteNonQueryAsync(cancellationToken);
            return await RejectAsync(locks ? AccountLocked : SignInRejected);
        }

        await using var reset = new NpgsqlCommand("""
            UPDATE repairtwin_e1.staff_credentials
            SET failed_attempts = 0, locked_until = NULL, password_hash = COALESCE($2, password_hash)
            WHERE staff_id = $1
            """, connection, transaction);
        reset.Parameters.Add(new NpgsqlParameter { Value = staffId });
        reset.Parameters.Add(new NpgsqlParameter
        {
            Value = result == PasswordVerificationResult.SuccessRehashNeeded ? Hasher.HashPassword(staffId, password) : DBNull.Value,
            NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Text
        });
        await reset.ExecuteNonQueryAsync(cancellationToken);

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(TokenBytes));
        var expiresAt = now + SessionLifetime;
        await using var open = new NpgsqlCommand("""
            INSERT INTO repairtwin_e1.staff_sessions (session_id, token_hash, company_id, branch_id, staff_id, created_at, expires_at)
            VALUES ($1, $2, $3, $4, $5, $6, $7)
            """, connection, transaction);
        open.Parameters.Add(new NpgsqlParameter { Value = Guid.NewGuid() });
        open.Parameters.Add(new NpgsqlParameter { Value = HashToken(token) });
        open.Parameters.Add(new NpgsqlParameter { Value = companyId });
        open.Parameters.Add(new NpgsqlParameter { Value = branchId });
        open.Parameters.Add(new NpgsqlParameter { Value = staffId });
        open.Parameters.Add(new NpgsqlParameter { Value = now });
        open.Parameters.Add(new NpgsqlParameter { Value = expiresAt });
        await open.ExecuteNonQueryAsync(cancellationToken);
        await RecordAsync(connection, transaction, now, SignInSucceeded, companyId, branchId, staffId, clientAddress, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new StaffSession(token, expiresAt);
    }

    public async Task<SessionPrincipal?> AuthenticateAsync(string token, CancellationToken cancellationToken)
    {
        if (!IsWellFormed(token))
        {
            return null;
        }

        await using var find = source.CreateCommand("""
            SELECT s.company_id, s.branch_id, s.staff_id
            FROM repairtwin_e1.staff_sessions s
            JOIN repairtwin_e1.staff_memberships m USING (company_id, branch_id, staff_id)
            WHERE s.token_hash = $1 AND s.revoked_at IS NULL AND s.expires_at > $2 AND m.active
            """);
        find.Parameters.Add(new NpgsqlParameter { Value = HashToken(token) });
        find.Parameters.Add(new NpgsqlParameter { Value = clock.GetUtcNow() });
        await using var row = await find.ExecuteReaderAsync(cancellationToken);
        return await row.ReadAsync(cancellationToken) ? new SessionPrincipal(row.GetInt32(0), row.GetInt32(1), row.GetString(2)) : null;
    }

    public async Task<bool> RevokeAsync(string token, IPAddress? clientAddress, CancellationToken cancellationToken)
    {
        if (!IsWellFormed(token))
        {
            return false;
        }

        // İptal ve çıkış kaydı tek ifadede yazılır; yalnızca gerçekten kapanan oturum kayıt üretir.
        await using var revoke = source.CreateCommand("""
            WITH revoked AS (
                UPDATE repairtwin_e1.staff_sessions SET revoked_at = $2 WHERE token_hash = $1 AND revoked_at IS NULL
                RETURNING company_id, branch_id, staff_id)
            INSERT INTO repairtwin_e1.staff_auth_events (occurred_at, event_kind, company_id, branch_id, staff_id, client_address)
            SELECT $2, 'signed_out', company_id, branch_id, staff_id, $3 FROM revoked
            """);
        revoke.Parameters.Add(new NpgsqlParameter { Value = HashToken(token) });
        revoke.Parameters.Add(new NpgsqlParameter { Value = clock.GetUtcNow() });
        revoke.Parameters.Add(AddressParameter(clientAddress));
        return await revoke.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public static async Task SetPasswordAsync(NpgsqlDataSource source, string staffId, string password, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ValidateNewPassword(password);
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await WritePasswordAsync(connection, transaction, staffId, password, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Parolayı yazar, kilidi açar ve personelin açık oturumlarını kapatır. <paramref name="keepTokenHash"/> verilirse
    /// yalnız o oturum açık kalır (kişinin kendi parolasını değiştirdiği oturum).
    /// </summary>
    internal static async Task WritePasswordAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string staffId,
        string password, DateTimeOffset now, CancellationToken cancellationToken, byte[]? keepTokenHash = null)
    {
        ValidateNewPassword(password);
        await using var upsert = new NpgsqlCommand("""
            INSERT INTO repairtwin_e1.staff_credentials (staff_id, password_hash, changed_at) VALUES ($1, $2, $3)
            ON CONFLICT (staff_id) DO UPDATE SET password_hash = EXCLUDED.password_hash, changed_at = EXCLUDED.changed_at,
                failed_attempts = 0, locked_until = NULL
            """, connection, transaction);
        upsert.Parameters.Add(new NpgsqlParameter { Value = staffId });
        upsert.Parameters.Add(new NpgsqlParameter { Value = Hasher.HashPassword(staffId, password) });
        upsert.Parameters.Add(new NpgsqlParameter { Value = now });
        await upsert.ExecuteNonQueryAsync(cancellationToken);
        // Parola değişince açık oturumlar kapanır.
        await using var revoke = new NpgsqlCommand("""
            UPDATE repairtwin_e1.staff_sessions SET revoked_at = $2
            WHERE staff_id = $1 AND revoked_at IS NULL AND ($3::bytea IS NULL OR token_hash <> $3)
            """, connection, transaction);
        revoke.Parameters.Add(new NpgsqlParameter { Value = staffId });
        revoke.Parameters.Add(new NpgsqlParameter { Value = now });
        revoke.Parameters.Add(new NpgsqlParameter { Value = (object?)keepTokenHash ?? DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Bytea });
        await revoke.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Oturumu açık personelin kendi parolasını değiştirmesi. Mevcut parola doğrulanır; yanlış deneme giriş kilidine sayılır.
    /// Başarıda bu oturum açık kalır, diğer bütün oturumlar kapanır.
    /// </summary>
    public async Task<PasswordChangeResult> ChangePasswordAsync(string token, string currentPassword, string newPassword,
        IPAddress? clientAddress, CancellationToken cancellationToken)
    {
        try
        {
            ValidateNewPassword(newPassword);
        }
        catch (ArgumentException)
        {
            return PasswordChangeResult.WeakPassword;
        }

        if (!IsWellFormed(token) || currentPassword.Length is < 1 or > MaximumPasswordLength)
        {
            return PasswordChangeResult.Rejected;
        }

        var tokenHash = HashToken(token);
        var now = clock.GetUtcNow();
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await using var find = new NpgsqlCommand("""
            SELECT s.company_id, s.branch_id, s.staff_id, c.password_hash, c.failed_attempts, c.locked_until
            FROM repairtwin_e1.staff_sessions s
            JOIN repairtwin_e1.staff_memberships m USING (company_id, branch_id, staff_id)
            JOIN repairtwin_e1.staff_credentials c ON c.staff_id = s.staff_id
            WHERE s.token_hash = $1 AND s.revoked_at IS NULL AND s.expires_at > $2 AND m.active
            FOR UPDATE OF c
            """, connection, transaction);
        find.Parameters.Add(new NpgsqlParameter { Value = tokenHash });
        find.Parameters.Add(new NpgsqlParameter { Value = now });
        int companyId, branchId, failedAttempts;
        string staffId, hash;
        DateTimeOffset? lockedUntil;
        await using (var row = await find.ExecuteReaderAsync(cancellationToken))
        {
            if (!await row.ReadAsync(cancellationToken))
            {
                return PasswordChangeResult.Rejected;
            }

            (companyId, branchId, staffId, hash, failedAttempts) = (row.GetInt32(0), row.GetInt32(1), row.GetString(2), row.GetString(3), row.GetInt32(4));
            lockedUntil = row.IsDBNull(5) ? null : row.GetFieldValue<DateTimeOffset>(5);
        }

        if (lockedUntil > now || Hasher.VerifyHashedPassword(staffId, hash, currentPassword) == PasswordVerificationResult.Failed)
        {
            if (lockedUntil is null || lockedUntil <= now)
            {
                var attempts = failedAttempts + 1;
                var locks = attempts >= MaximumFailedAttempts;
                await using var fail = new NpgsqlCommand("""
                    UPDATE repairtwin_e1.staff_credentials SET failed_attempts = $2, locked_until = $3 WHERE staff_id = $1
                    """, connection, transaction);
                fail.Parameters.Add(new NpgsqlParameter { Value = staffId });
                fail.Parameters.Add(new NpgsqlParameter { Value = locks ? 0 : attempts });
                fail.Parameters.Add(new NpgsqlParameter { Value = locks ? now + LockoutDuration : DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.TimestampTz });
                await fail.ExecuteNonQueryAsync(cancellationToken);
            }

            await RecordAsync(connection, transaction, now, PasswordChangeRejected, companyId, branchId, staffId, clientAddress, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return PasswordChangeResult.Rejected;
        }

        await WritePasswordAsync(connection, transaction, staffId, newPassword, now, cancellationToken, keepTokenHash: tokenHash);
        await RecordAsync(connection, transaction, now, PasswordChanged, companyId, branchId, staffId, clientAddress, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return PasswordChangeResult.Changed;
    }

    public static void ValidateNewPassword(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length is < MinimumPasswordLength or > MaximumPasswordLength || string.IsNullOrWhiteSpace(password))
        {
            throw new ArgumentException(
                FormattableString.Invariant($"Parola {MinimumPasswordLength}–{MaximumPasswordLength} karakter olmalıdır."), nameof(password));
        }
    }

    private static async Task RecordAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, DateTimeOffset now, string kind,
        int companyId, int branchId, string staffId, IPAddress? clientAddress, CancellationToken cancellationToken)
    {
        await using var record = new NpgsqlCommand("""
            INSERT INTO repairtwin_e1.staff_auth_events (occurred_at, event_kind, company_id, branch_id, staff_id, client_address)
            VALUES ($1, $2, $3, $4, $5, $6)
            """, connection, transaction);
        record.Parameters.Add(new NpgsqlParameter { Value = now });
        record.Parameters.Add(new NpgsqlParameter { Value = kind });
        record.Parameters.Add(new NpgsqlParameter { Value = companyId });
        record.Parameters.Add(new NpgsqlParameter { Value = branchId });
        record.Parameters.Add(new NpgsqlParameter { Value = staffId });
        record.Parameters.Add(AddressParameter(clientAddress));
        await record.ExecuteNonQueryAsync(cancellationToken);
    }

    private static NpgsqlParameter AddressParameter(IPAddress? address) => new()
    {
        Value = address is null ? DBNull.Value : address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address,
        NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Inet
    };

    private static bool IsWellFormed(string? token) => token is { Length: TokenBytes * 2 } && token.All(char.IsAsciiHexDigit);

    private static byte[] HashToken(string token) => SHA256.HashData(Convert.FromHexString(token));
}

internal sealed record StaffSession(string Token, DateTimeOffset ExpiresAt);

internal enum PasswordChangeResult
{
    Changed,
    Rejected,
    WeakPassword
}

internal sealed record SessionPrincipal(int CompanyId, int BranchId, string StaffId);
