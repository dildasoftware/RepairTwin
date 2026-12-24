using System.Text.RegularExpressions;
using Npgsql;

namespace RepairTwin.Api.PostgreSql;

/// <summary>
/// Şube yöneticisinin personel ve rol yönetimi (ADR-001, 3. dilim). Her işlem yalnız yöneticinin oturum açtığı şubeyi etkiler
/// ve <c>staff_admin_events</c> tablosuna yazılır. Parola yalnız özet olarak saklanır.
/// </summary>
internal sealed partial class PostgreSqlStaffAdministration(NpgsqlDataSource source, TimeProvider clock)
{
    public const string ManagerRole = "branch_manager";
    public const string TechnicianRole = "repair_technician";

    public async Task<StaffDirectory> ListAsync(DemoIntakeActor actor, CancellationToken cancellationToken)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        var roles = new List<string>();
        await using (var all = new NpgsqlCommand("SELECT role_code FROM repairtwin_e1.branch_roles ORDER BY role_code", connection))
        await using (var row = await all.ExecuteReaderAsync(cancellationToken))
        {
            while (await row.ReadAsync(cancellationToken))
            {
                roles.Add(row.GetString(0));
            }
        }

        await using var members = new NpgsqlCommand("""
            SELECT m.staff_id, m.active,
                   COALESCE(array_agg(r.role_code ORDER BY r.role_code) FILTER (WHERE r.role_code IS NOT NULL), '{}'),
                   c.staff_id IS NOT NULL, c.locked_until > $3
            FROM repairtwin_e1.staff_memberships m
            LEFT JOIN repairtwin_e1.staff_membership_roles r USING (company_id, branch_id, staff_id)
            LEFT JOIN repairtwin_e1.staff_credentials c ON c.staff_id = m.staff_id
            WHERE m.company_id = $1 AND m.branch_id = $2
            GROUP BY m.staff_id, m.active, c.staff_id, c.locked_until
            ORDER BY m.staff_id
            """, connection);
        members.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        members.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        members.Parameters.Add(new NpgsqlParameter { Value = clock.GetUtcNow() });
        var staff = new List<StaffMember>();
        await using (var row = await members.ExecuteReaderAsync(cancellationToken))
        {
            while (await row.ReadAsync(cancellationToken))
            {
                staff.Add(new StaffMember(row.GetString(0), row.GetBoolean(1), row.GetFieldValue<string[]>(2), row.GetBoolean(3),
                    !row.IsDBNull(4) && row.GetBoolean(4)));
            }
        }

        return new StaffDirectory(staff, roles);
    }

    public async Task<StaffChange> AddAsync(DemoIntakeActor actor, string staffId, IReadOnlyCollection<string> roles, string password,
        string? displayName, CancellationToken cancellationToken)
    {
        if (!IsValidStaffId(staffId))
        {
            return StaffChange.Invalid("Personel kodu 3–64 karakter olmalı; küçük harf, rakam, nokta, tire veya alt çizgi içerebilir.");
        }

        if (Validate(roles, password, displayName) is { } invalid)
        {
            return invalid;
        }

        var now = clock.GetUtcNow();
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var staff = new NpgsqlCommand(
            "INSERT INTO repairtwin_e1.staff (staff_id) VALUES ($1) ON CONFLICT DO NOTHING", connection, transaction))
        {
            staff.Parameters.Add(new NpgsqlParameter { Value = staffId });
            if (await staff.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return StaffChange.Conflict("Bu personel kodu zaten kullanılıyor.");
            }
        }

        await using (var membership = new NpgsqlCommand(
            "INSERT INTO repairtwin_e1.staff_memberships (company_id, branch_id, staff_id) VALUES ($1, $2, $3)", connection, transaction))
        {
            membership.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
            membership.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
            membership.Parameters.Add(new NpgsqlParameter { Value = staffId });
            await membership.ExecuteNonQueryAsync(cancellationToken);
        }

        if (!await ReplaceRolesAsync(connection, transaction, actor, staffId, roles, displayName, cancellationToken))
        {
            return StaffChange.Invalid("Tanımsız rol seçildi.");
        }

        await PostgreSqlStaffSessions.WritePasswordAsync(connection, transaction, staffId, password, now, cancellationToken);
        await RecordAsync(connection, transaction, now, actor, staffId, "staff_added", roles, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return StaffChange.Done;
    }

    public async Task<StaffChange> SetRolesAsync(DemoIntakeActor actor, string staffId, IReadOnlyCollection<string> roles,
        string? displayName, CancellationToken cancellationToken)
    {
        if (Validate(roles, password: null, displayName) is { } invalid)
        {
            return invalid;
        }

        if (staffId == actor.StaffId && !roles.Contains(ManagerRole))
        {
            return StaffChange.Conflict("Kendi şube yöneticisi rolünüzü kaldıramazsınız.");
        }

        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await LockMemberAsync(connection, transaction, actor, staffId, cancellationToken))
        {
            return StaffChange.NotFound;
        }

        if (!await ReplaceRolesAsync(connection, transaction, actor, staffId, roles, displayName, cancellationToken))
        {
            return StaffChange.Invalid("Tanımsız rol seçildi.");
        }

        await RecordAsync(connection, transaction, clock.GetUtcNow(), actor, staffId, "roles_changed", roles, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return StaffChange.Done;
    }

    /// <summary>Üyeliği pasifleştirir veya yeniden açar. Pasifleşen üyeliğin açık oturumları hemen kapanır.</summary>
    public async Task<StaffChange> SetActiveAsync(DemoIntakeActor actor, string staffId, bool active, CancellationToken cancellationToken)
    {
        if (staffId == actor.StaffId)
        {
            return StaffChange.Conflict("Kendi üyeliğinizi pasifleştiremezsiniz.");
        }

        var now = clock.GetUtcNow();
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await LockMemberAsync(connection, transaction, actor, staffId, cancellationToken))
        {
            return StaffChange.NotFound;
        }

        await using (var update = new NpgsqlCommand("""
            UPDATE repairtwin_e1.staff_memberships SET active = $4 WHERE company_id = $1 AND branch_id = $2 AND staff_id = $3
            """, connection, transaction))
        {
            AddScope(update, actor, staffId);
            update.Parameters.Add(new NpgsqlParameter { Value = active });
            await update.ExecuteNonQueryAsync(cancellationToken);
        }

        if (!active)
        {
            await using var revoke = new NpgsqlCommand("""
                UPDATE repairtwin_e1.staff_sessions SET revoked_at = $4
                WHERE company_id = $1 AND branch_id = $2 AND staff_id = $3 AND revoked_at IS NULL
                """, connection, transaction);
            AddScope(revoke, actor, staffId);
            revoke.Parameters.Add(new NpgsqlParameter { Value = now });
            await revoke.ExecuteNonQueryAsync(cancellationToken);
        }

        await RecordAsync(connection, transaction, now, actor, staffId, active ? "reactivated" : "deactivated", null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return StaffChange.Done;
    }

    /// <summary>
    /// Yönetici, şubesindeki personele yeni parola verir. Parola bütün şubelerde geçerli olduğundan, personelin başka şubede
    /// üyeliği varsa işlem reddedilir; bir şubenin yöneticisi başka şubedeki hesabı ele geçiremez.
    /// </summary>
    public async Task<StaffChange> ResetPasswordAsync(DemoIntakeActor actor, string staffId, string password, CancellationToken cancellationToken)
    {
        if (Validate([], password, null) is { } invalid)
        {
            return invalid;
        }

        var now = clock.GetUtcNow();
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await LockMemberAsync(connection, transaction, actor, staffId, cancellationToken))
        {
            return StaffChange.NotFound;
        }

        await using (var elsewhere = new NpgsqlCommand("""
            SELECT EXISTS (SELECT 1 FROM repairtwin_e1.staff_memberships
                           WHERE staff_id = $3 AND (company_id <> $1 OR branch_id <> $2))
            """, connection, transaction))
        {
            AddScope(elsewhere, actor, staffId);
            if ((bool)(await elsewhere.ExecuteScalarAsync(cancellationToken))!)
            {
                return StaffChange.Conflict("Bu personelin başka şubede de üyeliği var; parolasını yalnız kendisi değiştirebilir.");
            }
        }

        await PostgreSqlStaffSessions.WritePasswordAsync(connection, transaction, staffId, password, now, cancellationToken);
        await RecordAsync(connection, transaction, now, actor, staffId, "password_reset", null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return StaffChange.Done;
    }

    public static bool IsValidStaffId(string? staffId) => staffId is not null && StaffIdPattern().IsMatch(staffId);

    private static StaffChange? Validate(IReadOnlyCollection<string> roles, string? password, string? displayName)
    {
        if (roles.Count > 10 || roles.Any(role => role is not { Length: > 0 and <= 64 }) || roles.Distinct().Count() != roles.Count)
        {
            return StaffChange.Invalid("Rol listesi geçersiz.");
        }

        if (displayName is { } name && (string.IsNullOrWhiteSpace(name) || name.Length > 100))
        {
            return StaffChange.Invalid("Görünen ad 1–100 karakter olmalıdır.");
        }

        if (password is not null)
        {
            try
            {
                PostgreSqlStaffSessions.ValidateNewPassword(password);
            }
            catch (ArgumentException error)
            {
                return StaffChange.Invalid(error.Message.Split(" (")[0]);
            }
        }

        return null;
    }

    private static async Task<bool> LockMemberAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, DemoIntakeActor actor,
        string staffId, CancellationToken cancellationToken)
    {
        await using var find = new NpgsqlCommand("""
            SELECT 1 FROM repairtwin_e1.staff_memberships WHERE company_id = $1 AND branch_id = $2 AND staff_id = $3 FOR UPDATE
            """, connection, transaction);
        AddScope(find, actor, staffId);
        return await find.ExecuteScalarAsync(cancellationToken) is not null;
    }

    private static async Task<bool> ReplaceRolesAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, DemoIntakeActor actor,
        string staffId, IReadOnlyCollection<string> roles, string? displayName, CancellationToken cancellationToken)
    {
        await using (var known = new NpgsqlCommand(
            "SELECT count(*) FROM repairtwin_e1.branch_roles WHERE role_code = ANY($1)", connection, transaction))
        {
            known.Parameters.Add(new NpgsqlParameter { Value = roles.ToArray() });
            if ((long)(await known.ExecuteScalarAsync(cancellationToken))! != roles.Count)
            {
                return false;
            }
        }

        await using (var clear = new NpgsqlCommand("""
            DELETE FROM repairtwin_e1.staff_membership_roles WHERE company_id = $1 AND branch_id = $2 AND staff_id = $3
            """, connection, transaction))
        {
            AddScope(clear, actor, staffId);
            await clear.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var grant = new NpgsqlCommand("""
            INSERT INTO repairtwin_e1.staff_membership_roles (company_id, branch_id, staff_id, role_code)
            SELECT $1, $2, $3, unnest($4::text[])
            """, connection, transaction))
        {
            AddScope(grant, actor, staffId);
            grant.Parameters.Add(new NpgsqlParameter { Value = roles.ToArray() });
            await grant.ExecuteNonQueryAsync(cancellationToken);
        }

        // Teknisyen rolü iş emri atama listesinde görünmek için atölye kaydı ister; atama geçmişi korunsun diye kayıt silinmez.
        if (roles.Contains(TechnicianRole))
        {
            await using var technician = new NpgsqlCommand("""
                INSERT INTO repairtwin_e1.branch_technicians (company_id, branch_id, staff_id, display_name) VALUES ($1, $2, $3, $4)
                ON CONFLICT (company_id, branch_id, staff_id) DO UPDATE SET display_name = COALESCE($5, branch_technicians.display_name)
                """, connection, transaction);
            AddScope(technician, actor, staffId);
            technician.Parameters.Add(new NpgsqlParameter { Value = (displayName ?? staffId).Trim() });
            technician.Parameters.Add(new NpgsqlParameter { Value = (object?)displayName?.Trim() ?? DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Varchar });
            await technician.ExecuteNonQueryAsync(cancellationToken);
        }

        return true;
    }

    private static async Task RecordAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, DateTimeOffset now,
        DemoIntakeActor actor, string staffId, string action, IReadOnlyCollection<string>? roles, CancellationToken cancellationToken)
    {
        await using var record = new NpgsqlCommand("""
            INSERT INTO repairtwin_e1.staff_admin_events (occurred_at, company_id, branch_id, actor_staff_id, target_staff_id, action, roles)
            VALUES ($1, $2, $3, $4, $5, $6, $7)
            """, connection, transaction);
        record.Parameters.Add(new NpgsqlParameter { Value = now });
        record.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        record.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        record.Parameters.Add(new NpgsqlParameter { Value = actor.StaffId });
        record.Parameters.Add(new NpgsqlParameter { Value = staffId });
        record.Parameters.Add(new NpgsqlParameter { Value = action });
        record.Parameters.Add(new NpgsqlParameter
        {
            Value = roles is null ? DBNull.Value : roles.Order(StringComparer.Ordinal).ToArray(),
            NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text
        });
        await record.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void AddScope(NpgsqlCommand command, DemoIntakeActor actor, string staffId)
    {
        command.Parameters.Add(new NpgsqlParameter { Value = actor.CompanyId });
        command.Parameters.Add(new NpgsqlParameter { Value = actor.BranchId });
        command.Parameters.Add(new NpgsqlParameter { Value = staffId });
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{2,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex StaffIdPattern();
}

internal sealed record StaffDirectory(IReadOnlyList<StaffMember> Staff, IReadOnlyList<string> AvailableRoles);

internal sealed record StaffMember(string StaffId, bool Active, IReadOnlyList<string> Roles, bool HasPassword, bool Locked);

internal sealed record StaffChange(int StatusCode, string? Problem)
{
    public static readonly StaffChange Done = new(StatusCodes.Status204NoContent, null);
    public static readonly StaffChange NotFound = new(StatusCodes.Status404NotFound, "Bu şubede böyle bir personel yok.");
    public static StaffChange Invalid(string problem) => new(StatusCodes.Status400BadRequest, problem);
    public static StaffChange Conflict(string problem) => new(StatusCodes.Status409Conflict, problem);
}
