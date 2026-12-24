using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using RepairTwin.ApiClient;

namespace RepairTwin.Desktop;

/// <summary>
/// Şube yöneticisinin personel ekranı: listeleme, yeni personel, rol değiştirme, pasifleştirme ve parola sıfırlama.
/// Yetki sunucuda denetlenir; bu ekran yalnız sunucunun izin verdiği işlemleri iletir.
/// </summary>
internal sealed class CentralStaffForm : XtraForm
{
    private readonly CentralIntakeClient client;
    private readonly ListBoxControl staffList = new() { Dock = DockStyle.Fill, AccessibleName = "Şube personeli" };
    private readonly CheckedListBoxControl roles = new() { Dock = DockStyle.Fill, CheckOnClick = true, AccessibleName = "Roller" };
    private readonly TextEdit staffId = new() { Dock = DockStyle.Fill, AccessibleName = "Yeni personel kodu" };
    private readonly TextEdit displayName = new() { Dock = DockStyle.Fill, AccessibleName = "Görünen ad" };
    private readonly TextEdit password = CentralPasswordForm.PasswordBox("İlk veya yeni parola");
    private readonly LabelControl status = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    private readonly SimpleButton saveRoles = new() { Text = "Rolleri kaydet", Dock = DockStyle.Fill };
    private readonly SimpleButton toggleActive = new() { Text = "Pasifleştir", Dock = DockStyle.Fill };
    private readonly SimpleButton resetPassword = new() { Text = "Parolayı sıfırla", Dock = DockStyle.Fill };
    private readonly SimpleButton addStaff = new() { Text = "Yeni personel ekle", Dock = DockStyle.Fill };
    private IReadOnlyList<CentralStaffMember> members = [];
    private bool canManage;

    public CentralStaffForm(CentralIntakeClient client)
    {
        this.client = client;
        Text = "Şube personeli ve yetkiler";
        ClientSize = new Size(940, 540);
        MinimumSize = new Size(860, 500);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        staffId.Properties.MaxLength = 64;
        displayName.Properties.MaxLength = 100;
        status.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        staffList.SelectedIndexChanged += (_, _) =>
        {
            // Görünen ad kutusu bir önceki işlemden kalıp başka personele yazılmasın.
            displayName.Text = "";
            ShowSelected();
        };
        saveRoles.Click += async (_, _) => await RunAsync(SaveRolesAsync);
        toggleActive.Click += async (_, _) => await RunAsync(ToggleActiveAsync);
        resetPassword.Click += async (_, _) => await RunAsync(ResetPasswordAsync);
        addStaff.Click += async (_, _) => await RunAsync(AddStaffAsync);
        Shown += async (_, _) => await RunAsync(() => ReloadAsync(null));

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 9, Padding = new Padding(12, 0, 0, 0) };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        right.Controls.Add(new LabelControl { Text = "Roller (seçili personel veya yeni personel için)" }, 0, 0);
        right.SetColumnSpan(right.GetControlFromPosition(0, 0)!, 2);
        right.Controls.Add(roles, 0, 1);
        right.SetColumnSpan(roles, 2);
        right.Controls.Add(saveRoles, 0, 2);
        right.Controls.Add(toggleActive, 1, 2);
        right.Controls.Add(new LabelControl { Text = "Yeni personel kodu" }, 0, 3);
        right.Controls.Add(new LabelControl { Text = "Görünen ad (teknisyen için)" }, 1, 3);
        right.Controls.Add(staffId, 0, 4);
        right.Controls.Add(displayName, 1, 4);
        right.Controls.Add(new LabelControl { Text = $"İlk veya yeni parola (en az {CentralPasswordForm.MinimumLength} karakter)" }, 0, 5);
        right.SetColumnSpan(right.GetControlFromPosition(0, 5)!, 2);
        right.Controls.Add(password, 0, 6);
        right.SetColumnSpan(password, 2);
        right.Controls.Add(addStaff, 0, 7);
        right.Controls.Add(resetPassword, 1, 7);
        right.Controls.Add(status, 0, 8);
        right.SetColumnSpan(status, 2);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(16) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(new LabelControl { Text = "Bu şubenin personeli" }, 0, 0);
        layout.Controls.Add(staffList, 0, 1);
        layout.Controls.Add(right, 1, 0);
        layout.SetRowSpan(right, 2);
        Controls.Add(layout);
        UpdateButtons();
    }

    internal static string RoleLabel(string role) => role switch
    {
        "intake_operator" => "Kabul operatörü",
        "acceptance_auditor" => "Kabul denetçisi",
        "repair_technician" => "Teknisyen",
        "quality_inspector" => "Kalite kontrol",
        "branch_manager" => "Şube yöneticisi",
        _ => role
    };

    internal static string Describe(CentralStaffMember member)
    {
        var flags = new List<string>();
        if (!member.Active)
        {
            flags.Add("pasif");
        }
        if (member.Locked)
        {
            flags.Add("kilitli");
        }
        if (!member.HasPassword)
        {
            flags.Add("parola yok");
        }

        // Uyarılar satır başında durur; uzun rol listesi kesilse bile pasif/kilitli bilgisi görünür.
        var roleText = member.Roles.Count == 0 ? "rol yok" : string.Join(", ", member.Roles.Select(RoleLabel));
        return member.StaffId + (flags.Count == 0 ? "" : "  [" + string.Join(", ", flags) + "]") + "  ·  " + roleText;
    }

    private CentralStaffMember? Selected => staffList.SelectedIndex is >= 0 and var index && index < members.Count ? members[index] : null;

    private async Task ReloadAsync(string? select)
    {
        var directory = await client.ReadStaffAsync();
        canManage = true;
        members = directory.Staff;
        if (roles.Items.Count == 0)
        {
            foreach (var role in directory.AvailableRoles)
            {
                roles.Items.Add(new CheckedListBoxItem(role, RoleLabel(role)));
            }
        }

        staffList.Items.Clear();
        foreach (var member in members)
        {
            staffList.Items.Add(Describe(member));
        }

        var index = select is null ? -1 : members.ToList().FindIndex(member => member.StaffId == select);
        staffList.SelectedIndex = index;
        ShowSelected();
    }

    private void ShowSelected()
    {
        var member = Selected;
        foreach (CheckedListBoxItem item in roles.Items)
        {
            item.CheckState = member is not null && member.Roles.Contains((string)item.Value) ? CheckState.Checked : CheckState.Unchecked;
        }

        toggleActive.Text = member is { Active: false } ? "Etkinleştir" : "Pasifleştir";
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var selected = canManage && Selected is not null;
        addStaff.Enabled = canManage;
        saveRoles.Enabled = selected;
        toggleActive.Enabled = selected;
        resetPassword.Enabled = selected;
    }

    private string[] CheckedRoles() =>
        roles.Items.Cast<CheckedListBoxItem>().Where(item => item.CheckState == CheckState.Checked).Select(item => (string)item.Value).ToArray();

    private async Task SaveRolesAsync()
    {
        if (Selected is not { } member)
        {
            return;
        }

        await client.SetStaffRolesAsync(member.StaffId, CheckedRoles(), string.IsNullOrWhiteSpace(displayName.Text) ? null : displayName.Text.Trim());
        displayName.Text = "";
        await ReloadAsync(member.StaffId);
        status.Text = $"{member.StaffId} rolleri kaydedildi.";
    }

    private async Task ToggleActiveAsync()
    {
        if (Selected is not { } member)
        {
            return;
        }

        if (member.Active && XtraMessageBox.Show(this, $"{member.StaffId} pasifleştirilsin mi? Açık oturumları hemen kapanır ve giriş yapamaz.",
                "Personeli pasifleştir", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        await client.SetStaffActiveAsync(member.StaffId, !member.Active);
        await ReloadAsync(member.StaffId);
        status.Text = member.Active ? $"{member.StaffId} pasifleştirildi." : $"{member.StaffId} yeniden etkinleştirildi.";
    }

    private async Task ResetPasswordAsync()
    {
        if (Selected is not { } member)
        {
            return;
        }

        if (password.Text.Length < CentralPasswordForm.MinimumLength)
        {
            status.Text = $"Yeni parola en az {CentralPasswordForm.MinimumLength} karakter olmalıdır.";
            return;
        }

        await client.ResetStaffPasswordAsync(member.StaffId, password.Text);
        password.Text = "";
        await ReloadAsync(member.StaffId);
        status.Text = $"{member.StaffId} için parola sıfırlandı; açık oturumları kapandı. Parolayı kişiye güvenli yoldan iletin.";
    }

    private async Task AddStaffAsync()
    {
        var code = staffId.Text.Trim();
        if (code.Length == 0)
        {
            status.Text = "Yeni personel kodunu girin.";
            return;
        }

        if (password.Text.Length < CentralPasswordForm.MinimumLength)
        {
            status.Text = $"İlk parola en az {CentralPasswordForm.MinimumLength} karakter olmalıdır.";
            return;
        }

        await client.AddStaffAsync(code, CheckedRoles(), password.Text, string.IsNullOrWhiteSpace(displayName.Text) ? null : displayName.Text.Trim());
        password.Text = "";
        staffId.Text = "";
        displayName.Text = "";
        await ReloadAsync(code);
        status.Text = $"{code} eklendi. İlk parolayı kişiye güvenli yoldan iletin; kişi girişten sonra kendi parolasını değiştirebilir.";
    }

    private async Task RunAsync(Func<Task> operation)
    {
        UseWaitCursor = true;
        addStaff.Enabled = false;
        saveRoles.Enabled = toggleActive.Enabled = resetPassword.Enabled = false;
        try
        {
            await operation();
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or InvalidDataException)
        {
            status.Text = error is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Forbidden }
                ? "Bu işlem için şube yöneticisi yetkisi gerekiyor."
                : error is HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound } && members.Count == 0
                    ? "Bu sunucu personel yönetimini desteklemiyor (yalnız PostgreSQL merkezî profilinde çalışır)."
                    : error.Message;
        }
        finally
        {
            UseWaitCursor = false;
            UpdateButtons();
        }
    }
}
