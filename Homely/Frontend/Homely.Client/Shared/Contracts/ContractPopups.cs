using System.Text.Json;
using Homely.Client.Admin.Dtos;
using Homely.Client.Shared.Auth;
using Homely.Client.Shared.UI;

namespace Homely.Client.Shared.Contracts;

internal static class ContractUi
{
    public static Label MakeLabel(string text, Font font, Color color, bool autoSize = true) => new()
    {
        Text = text,
        Font = font,
        ForeColor = color,
        AutoSize = autoSize,
        UseMnemonic = false,
        BackColor = Color.Transparent
    };

    public static Button MakePrimaryBtn(string text, ThemePalette palette)
    {
        var btn = HomelyUi.MakePrimaryButton(text, palette, 95, 36);
        btn.AutoSize = true;
        btn.MinimumSize = new Size(95, 36);
        btn.Padding = new Padding(12, 0, 12, 0);
        return btn;
    }

    public static Button MakeOutlineBtn(string text, ThemePalette? accent = null)
    {
        var btn = HomelyUi.MakeOutlineButton(text, 95, 36);
        btn.AutoSize = true;
        btn.MinimumSize = new Size(95, 36);
        btn.Padding = new Padding(12, 0, 12, 0);
        if (accent != null)
        {
            btn.ForeColor = accent.Primary;
            btn.FlatAppearance.BorderColor = accent.Primary;
        }
        return btn;
    }

    public static Button MakeDangerBtn(string text)
    {
        var btn = HomelyUi.MakeDangerOutlineButton(text, 95, 36);
        btn.AutoSize = true;
        btn.MinimumSize = new Size(95, 36);
        btn.Padding = new Padding(12, 0, 12, 0);
        return btn;
    }

    public static Panel MakeHeader(string title, string subtitle, ThemePalette palette)
    {
        var p = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = palette.Primary, Padding = new Padding(20, 10, 20, 8) };
        var lbl1 = MakeLabel(title, new Font("Segoe UI", 13.5F, FontStyle.Bold), Color.White);
        lbl1.Location = new Point(20, 10);
        var lbl2 = MakeLabel(subtitle, HomelyUi.FontSubtitle, Color.FromArgb(235, 245, 255));
        lbl2.Location = new Point(22, 40);
        p.Controls.Add(lbl1);
        p.Controls.Add(lbl2);
        return p;
    }

    public static Panel MakeFooter(out FlowLayoutPanel flow)
    {
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Color.White, Padding = new Padding(16, 12, 16, 12) };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeHelper.Border);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };
        flow = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        footer.Controls.Add(flow);
        return footer;
    }

    public static void AddFieldRow(TableLayoutPanel tbl, string caption, Control input, int bottomMargin = 10)
    {
        int row = tbl.RowCount;
        tbl.RowCount = row + 2;
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lbl = MakeLabel(caption, HomelyUi.FontBodyBold, ThemeHelper.TextPrimary);
        lbl.Margin = new Padding(0, 0, 0, 4);
        input.Margin = new Padding(0, 0, 0, bottomMargin);
        input.Dock = DockStyle.Fill;

        tbl.Controls.Add(lbl, 0, row);
        tbl.Controls.Add(input, 0, row + 1);
    }

    public static string FormatDateTime(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso)) return "—";
        return DateTimeOffset.TryParse(iso, out var dto) ? dto.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss") : iso;
    }
}

/// <summary>Popup tạo mới hoặc chỉnh sửa hợp đồng (Draft).</summary>
public sealed class ContractEditorPopup : Form
{
    private sealed record OptionItem(long Id, string Display, decimal Rent, decimal Deposit);

    private readonly ThemePalette _palette;
    private readonly ContractDetailDto? _editing;
    private readonly ComboBox _cboRoom = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = HomelyUi.FontBody };
    private readonly ComboBox _cboResident = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = HomelyUi.FontBody };
    private readonly TextBox _txtTitle = new() { MaxLength = 255, Font = HomelyUi.FontBody };
    private readonly DateTimePicker _dtpStart = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy", Font = HomelyUi.FontBody };
    private readonly DateTimePicker _dtpEnd = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy", Font = HomelyUi.FontBody };
    private readonly NumericUpDown _numPrice = new() { Maximum = 500_000_000, Increment = 100_000, ThousandsSeparator = true, Font = HomelyUi.FontBody };
    private readonly NumericUpDown _numDeposit = new() { Maximum = 500_000_000, Increment = 100_000, ThousandsSeparator = true, Font = HomelyUi.FontBody };
    private readonly NumericUpDown _numCycle = new() { Minimum = 1, Maximum = 24, Value = 1, Font = HomelyUi.FontBody };
    private readonly TextBox _txtTerms = new() { Multiline = true, Height = 190, ScrollBars = ScrollBars.Vertical, Font = HomelyUi.FontBody };
    private readonly List<OptionItem> _rooms = new();
    private readonly List<OptionItem> _residents = new();
    private readonly Button _btnSave;

    public ContractEditorPopup(
        ThemePalette palette,
        List<RoomDto> rooms,
        List<AdminUserDto> residents,
        ContractDetailDto? editing = null)
    {
        _palette = palette;
        _editing = editing;

        Text = editing == null ? "Tạo hợp đồng thuê mới" : $"Sửa hợp đồng {editing.ContractCode}";
        Size = new Size(760, 720);
        MinimumSize = new Size(640, 540);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeHelper.PageBg;
        ShowInTaskbar = false;

        foreach (var r in rooms)
        {
            var opt = new OptionItem(r.RoomId, $"{r.RoomCode} — {r.RoomName ?? "Căn hộ"} ({HomelyUi.FormatVnd(r.RentPrice)})", r.RentPrice, r.DepositAmount);
            _rooms.Add(opt);
            _cboRoom.Items.Add(opt.Display);
        }
        foreach (var u in residents.Where(x => !x.IsDeleted && string.Equals(x.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase)))
        {
            var opt = new OptionItem(u.UserId, $"{u.FullName} ({u.Email ?? u.Phone ?? "-"})", 0, 0);
            _residents.Add(opt);
            _cboResident.Items.Add(opt.Display);
        }

        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 16, 14) };
        var tbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1 };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        ContractUi.AddFieldRow(tbl, "Tiêu đề hợp đồng *", _txtTitle);
        ContractUi.AddFieldRow(tbl, "Căn hộ *", _cboRoom);
        ContractUi.AddFieldRow(tbl, "Cư dân thuê *", _cboResident);

        var dates = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 0, 0, 10) };
        dates.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        dates.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        dates.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dates.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dates.Controls.Add(ContractUi.MakeLabel("Ngày bắt đầu *", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary), 0, 0);
        dates.Controls.Add(ContractUi.MakeLabel("Ngày kết thúc *", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary), 1, 0);
        _dtpStart.Dock = DockStyle.Fill;
        _dtpStart.Margin = new Padding(0, 4, 10, 0);
        _dtpEnd.Dock = DockStyle.Fill;
        _dtpEnd.Margin = new Padding(10, 4, 0, 0);
        dates.Controls.Add(_dtpStart, 0, 1);
        dates.Controls.Add(_dtpEnd, 1, 1);
        tbl.RowCount++;
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.Controls.Add(dates, 0, tbl.RowCount - 1);

        var money = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = new Padding(0, 0, 0, 10) };
        money.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        money.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        money.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24));
        money.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        money.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        money.Controls.Add(ContractUi.MakeLabel("Tiền thuê / tháng (VNĐ) *", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary), 0, 0);
        money.Controls.Add(ContractUi.MakeLabel("Tiền cọc (VNĐ) *", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary), 1, 0);
        money.Controls.Add(ContractUi.MakeLabel("Chu kỳ TT (tháng)", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary), 2, 0);
        _numPrice.Dock = DockStyle.Fill;
        _numPrice.Margin = new Padding(0, 4, 10, 0);
        _numDeposit.Dock = DockStyle.Fill;
        _numDeposit.Margin = new Padding(0, 4, 10, 0);
        _numCycle.Dock = DockStyle.Fill;
        _numCycle.Margin = new Padding(0, 4, 0, 0);
        money.Controls.Add(_numPrice, 0, 1);
        money.Controls.Add(_numDeposit, 1, 1);
        money.Controls.Add(_numCycle, 2, 1);
        tbl.RowCount++;
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.Controls.Add(money, 0, tbl.RowCount - 1);

        ContractUi.AddFieldRow(tbl, "Nội dung & điều khoản hợp đồng *", _txtTerms, 4);
        body.Controls.Add(tbl);

        var footer = ContractUi.MakeFooter(out var flow);
        _btnSave = ContractUi.MakePrimaryBtn(editing == null ? "Tạo hợp đồng" : "Lưu thay đổi", _palette);
        var btnCancel = ContractUi.MakeOutlineBtn("Đóng");
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _btnSave.Click += async (_, _) => await SaveAsync();
        flow.Controls.Add(_btnSave);
        flow.Controls.Add(btnCancel);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(ContractUi.MakeHeader(Text, "Hợp đồng sau khi tạo ở trạng thái Bản nháp (Draft) để kiểm tra trước khi gửi ký số.", _palette));

        _cboRoom.SelectedIndexChanged += (_, _) =>
        {
            if (_editing != null || _cboRoom.SelectedIndex < 0) return;
            var r = _rooms[_cboRoom.SelectedIndex];
            _numPrice.Value = Math.Min(_numPrice.Maximum, Math.Max(0, r.Rent));
            _numDeposit.Value = Math.Min(_numDeposit.Maximum, Math.Max(0, r.Deposit));
        };

        FillInitialData();
    }

    private void FillInitialData()
    {
        if (_editing == null)
        {
            _dtpStart.Value = DateTime.Today;
            _dtpEnd.Value = DateTime.Today.AddYears(1);
            _txtTerms.Text =
                "Điều 1: Bên A đồng ý cho Bên B thuê căn hộ theo đúng hiện trạng bàn giao.\r\n" +
                "Điều 2: Bên B thanh toán tiền thuê đúng hạn vào ngày 05 hàng tháng.\r\n" +
                "Điều 3: Hai bên cam kết tuân thủ nội quy chung cư Homely và ký số xác nhận điện tử.";
            if (_cboRoom.Items.Count > 0) _cboRoom.SelectedIndex = 0;
            if (_cboResident.Items.Count > 0) _cboResident.SelectedIndex = 0;
            return;
        }

        _txtTitle.Text = _editing.Title;
        var rIdx = _rooms.FindIndex(x => x.Id == _editing.RoomId);
        if (rIdx >= 0) _cboRoom.SelectedIndex = rIdx;
        var uIdx = _residents.FindIndex(x => x.Id == _editing.ResidentId);
        if (uIdx >= 0) _cboResident.SelectedIndex = uIdx;
        if (DateTime.TryParse(_editing.StartDate, out var sd)) _dtpStart.Value = sd;
        if (DateTime.TryParse(_editing.EndDate, out var ed)) _dtpEnd.Value = ed;
        _numPrice.Value = Math.Min(_numPrice.Maximum, Math.Max(0, _editing.MonthlyPrice));
        _numDeposit.Value = Math.Min(_numDeposit.Maximum, Math.Max(0, _editing.DepositAmount));
        _numCycle.Value = Math.Min(_numCycle.Maximum, Math.Max(1, _editing.PaymentCycleMonths));
        _txtTerms.Text = _editing.TermsContent;
    }

    private async Task SaveAsync()
    {
        if (_txtTitle.Text.Trim().Length < 3) { HomelyUi.ShowError("Tiêu đề hợp đồng phải có ít nhất 3 ký tự."); return; }
        if (_cboRoom.SelectedIndex < 0) { HomelyUi.ShowError("Vui lòng chọn căn hộ."); return; }
        if (_cboResident.SelectedIndex < 0) { HomelyUi.ShowError("Vui lòng chọn cư dân."); return; }
        if (_dtpEnd.Value.Date <= _dtpStart.Value.Date) { HomelyUi.ShowError("Ngày kết thúc phải sau ngày bắt đầu."); return; }
        if (_txtTerms.Text.Trim().Length < 5) { HomelyUi.ShowError("Vui lòng nhập nội dung điều khoản hợp đồng."); return; }

        _btnSave.Enabled = false;
        try
        {
            var roomId = _rooms[_cboRoom.SelectedIndex].Id;
            var resId = _residents[_cboResident.SelectedIndex].Id;
            if (_editing == null)
            {
                await ContractApi.CreateAsync(new
                {
                    title = _txtTitle.Text.Trim(),
                    room_id = roomId,
                    resident_id = resId,
                    start_date = _dtpStart.Value.ToString("yyyy-MM-dd"),
                    end_date = _dtpEnd.Value.ToString("yyyy-MM-dd"),
                    monthly_price = _numPrice.Value,
                    deposit_amount = _numDeposit.Value,
                    payment_cycle_months = (int)_numCycle.Value,
                    terms_content = _txtTerms.Text.Trim()
                });
                HomelyUi.ShowInfo("Đã tạo bản nháp hợp đồng thành công.");
            }
            else
            {
                await ContractApi.UpdateAsync(_editing.ContractId, new
                {
                    title = _txtTitle.Text.Trim(),
                    room_id = roomId,
                    resident_id = resId,
                    start_date = _dtpStart.Value.ToString("yyyy-MM-dd"),
                    end_date = _dtpEnd.Value.ToString("yyyy-MM-dd"),
                    monthly_price = _numPrice.Value,
                    deposit_amount = _numDeposit.Value,
                    payment_cycle_months = (int)_numCycle.Value,
                    terms_content = _txtTerms.Text.Trim()
                });
                HomelyUi.ShowInfo("Đã cập nhật hợp đồng thành công.");
            }
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            HomelyUi.ShowError(ex.Message);
        }
        finally
        {
            if (!IsDisposed) _btnSave.Enabled = true;
        }
    }
}

/// <summary>Popup ký số hợp đồng qua CA (cổng 5050): kiểm tra cert -> gửi OTP -> ký số.</summary>
public sealed class ContractSignOtpPopup : Form
{
    public static async Task<bool> SignWithOtpAsync(IWin32Window? owner, ThemePalette palette, ContractDetailDto contract, bool isAdmin)
    {
        var signerEmail = (isAdmin ? contract.AdminEmail : contract.ResidentEmail) ?? string.Empty;
        var roleStr = isAdmin ? "Admin" : "Resident";

        JsonElement firstRes;
        try
        {
            firstRes = await ContractApi.RequestOtpAsync(contract.ContractId, roleStr);
        }
        catch (Exception ex)
        {
            HomelyUi.ShowError(ex.Message, "Không gửi được OTP ký số");
            return false;
        }

        static (int exp, int resend, string? debugOtp, string? emailTo) ParseOtpMeta(JsonElement el)
        {
            int exp = 300, resend = 60;
            string? dbg = null, emailTo = null;
            if (el.ValueKind == JsonValueKind.Object)
            {
                if (el.TryGetProperty("expires_in_seconds", out var pExp) && pExp.TryGetInt32(out var vExp)) exp = vExp;
                if (el.TryGetProperty("resend_after_seconds", out var pRes) && pRes.TryGetInt32(out var vRes)) resend = vRes;
                if (el.TryGetProperty("debug_otp", out var pDbg)) dbg = pDbg.GetString();
                if (string.IsNullOrWhiteSpace(dbg) && el.TryGetProperty("dev_otp", out var pDev)) dbg = pDev.GetString();
                if (el.TryGetProperty("email_sent_to", out var pEm)) emailTo = pEm.GetString();
            }
            return (exp, resend, dbg, emailTo);
        }

        var meta = ParseOtpMeta(firstRes);
        string? signMessage = null;

        using var dlg = new OtpVerificationDialog(
            palette,
            isAdmin ? "Admin ký số hợp đồng (CA 5050)" : "Cư dân ký số hợp đồng (CA 5050)",
            $"Hợp đồng: {contract.ContractCode} ({contract.RoomCode}) — CA Server (5050) đã gửi 1 mã OTP.",
            string.IsNullOrWhiteSpace(signerEmail) ? (meta.emailTo ?? "") : signerEmail,
            async otp =>
            {
                var res = isAdmin
                    ? await ContractApi.AdminSignAsync(contract.ContractId, otp, "123456")
                    : await ContractApi.UserSignAsync(contract.ContractId, otp, "123456");
                signMessage = res?.Message ?? "Ký số hợp đồng thành công.";
            },
            async () =>
            {
                var again = await ContractApi.RequestOtpAsync(contract.ContractId, roleStr);
                var m = ParseOtpMeta(again);
                return new OtpResendResult
                {
                    ExpiresInSeconds = m.exp,
                    ResendAfterSeconds = m.resend,
                    DebugOtp = m.debugOtp
                };
            },
            meta.exp,
            meta.resend,
            meta.debugOtp);

        if (dlg.ShowDialog(owner) == DialogResult.OK)
        {
            HomelyUi.ShowInfo(signMessage ?? "Ký số hợp đồng thành công.");
            return true;
        }
        return false;
    }

    private readonly ThemePalette _palette;
    private readonly ContractDetailDto _contract;
    private readonly bool _isAdmin;
    private readonly Label _lblCertStatus;
    private readonly TextBox _txtOtp = new() { MaxLength = 12, Font = new Font("Segoe UI", 12F, FontStyle.Bold), TextAlign = HorizontalAlignment.Center };
    private readonly TextBox _txtPin = new() { MaxLength = 12, UseSystemPasswordChar = true, Text = "123456", Font = HomelyUi.FontBody };
    private readonly Button _btnSendOtp;
    private readonly Button _btnSign;

    public ContractSignOtpPopup(ThemePalette palette, ContractDetailDto contract, bool isAdmin)
    {
        _palette = palette;
        _contract = contract;
        _isAdmin = isAdmin;

        Text = isAdmin ? "Admin ký số hợp đồng (CA 5050)" : "Cư dân ký số hợp đồng (CA 5050)";
        Size = new Size(540, 490);
        MinimumSize = new Size(480, 440);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeHelper.PageBg;
        ShowInTaskbar = false;

        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 16, 14) };
        var tbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1 };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var signerCccd = isAdmin ? contract.AdminCccd : contract.ResidentCccd;
        var signerName = isAdmin ? contract.AdminName : contract.ResidentName;
        var signerEmail = isAdmin ? contract.AdminEmail : contract.ResidentEmail;

        var infoLbl = ContractUi.MakeLabel(
            $"Hợp đồng: {contract.ContractCode} ({contract.RoomCode})\nNgười ký: {signerName}\nEmail nhận OTP: {signerEmail ?? "-"}\nCCCD: {signerCccd ?? "Chưa cập nhật"}",
            HomelyUi.FontBody,
            ThemeHelper.TextPrimary);
        infoLbl.MaximumSize = new Size(460, 0);
        infoLbl.Margin = new Padding(0, 0, 0, 10);
        tbl.RowCount++;
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.Controls.Add(infoLbl, 0, 0);

        _lblCertStatus = ContractUi.MakeLabel("Đang kiểm tra chứng thư số trên CA (5050)...", HomelyUi.FontBodyBold, ThemeHelper.TextMuted);
        _lblCertStatus.MaximumSize = new Size(460, 0);
        _lblCertStatus.Margin = new Padding(0, 0, 0, 8);
        tbl.RowCount++;
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.Controls.Add(_lblCertStatus, 0, 1);

        var btnRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 12) };
        _btnSendOtp = ContractUi.MakeOutlineBtn("Gửi mã OTP ký số", _palette);
        _btnSendOtp.Margin = new Padding(0, 0, 10, 4);
        btnRow.Controls.Add(_btnSendOtp);
        tbl.RowCount++;
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.Controls.Add(btnRow, 0, 2);

        ContractUi.AddFieldRow(tbl, "Mã OTP xác nhận từ CA *", _txtOtp);
        ContractUi.AddFieldRow(tbl, "Mã PIN chứng thư số (mặc định 123456)", _txtPin, 4);

        body.Controls.Add(tbl);

        var footer = ContractUi.MakeFooter(out var flow);
        _btnSign = ContractUi.MakePrimaryBtn("Xác nhận ký số", _palette);
        var btnClose = ContractUi.MakeOutlineBtn("Đóng");
        btnClose.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        flow.Controls.Add(_btnSign);
        flow.Controls.Add(btnClose);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(ContractUi.MakeHeader("Ký số hợp đồng điện tử", "Kết nối cổng CA 5050 để ký RSA-2048 trên mã băm SHA-256.", _palette));

        _btnSendOtp.Click += async (_, _) => await SendOtpAsync();
        _btnSign.Click += async (_, _) => await SignAsync();
        Load += async (_, _) => await CheckCertAsync();
    }

    private async Task CheckCertAsync()
    {
        var cccd = _isAdmin ? _contract.AdminCccd : _contract.ResidentCccd;
        if (string.IsNullOrWhiteSpace(cccd))
        {
            _lblCertStatus.Text = "⚠ Tài khoản chưa có số CCCD trong Hồ sơ cá nhân.";
            _lblCertStatus.ForeColor = ThemeHelper.Danger;
            return;
        }
        try
        {
            var st = await ContractApi.GetCertStatusAsync(cccd);
            if (st?.HasCertificate == true && string.Equals(st.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            {
                _lblCertStatus.Text = $"✔ Chứng thư số đang hoạt động (Serial: {st.SerialNumber})";
                _lblCertStatus.ForeColor = _palette.Primary;
            }
            else
            {
                _lblCertStatus.Text = "⚠ Tài khoản chưa có chứng thư số ACTIVE trên CA 5050.";
                _lblCertStatus.ForeColor = ThemeHelper.Warning;
            }
        }
        catch (Exception ex)
        {
            _lblCertStatus.Text = "⚠ Không kiểm tra được CA (5050): " + ex.Message;
            _lblCertStatus.ForeColor = ThemeHelper.Danger;
        }
    }

    private async Task SendOtpAsync()
    {
        _btnSendOtp.Enabled = false;
        try
        {
            var res = await ContractApi.RequestOtpAsync(_contract.ContractId, _isAdmin ? "Admin" : "Resident");
            string? devOtp = null;
            if (res.ValueKind == JsonValueKind.Object && res.TryGetProperty("dev_otp", out var p)) devOtp = p.GetString();
            if (string.IsNullOrWhiteSpace(devOtp) && res.ValueKind == JsonValueKind.Object && res.TryGetProperty("otp_code", out var p2)) devOtp = p2.GetString();
            if (!string.IsNullOrWhiteSpace(devOtp))
            {
                _txtOtp.Text = devOtp;
                HomelyUi.ShowInfo($"Đã gửi OTP ký số. Mã OTP test từ CA: {devOtp}");
            }
            else
            {
                HomelyUi.ShowInfo("Đã gửi mã OTP ký số tới email của bạn. Vui lòng kiểm tra hộp thư.");
            }
        }
        catch (Exception ex)
        {
            HomelyUi.ShowError(ex.Message, "Không gửi được OTP ký số");
        }
        finally
        {
            if (!IsDisposed) _btnSendOtp.Enabled = true;
        }
    }

    private async Task SignAsync()
    {
        var otp = _txtOtp.Text.Trim();
        var pin = _txtPin.Text.Trim();
        if (otp.Length < 4) { HomelyUi.ShowError("Vui lòng nhập mã OTP nhận từ CA."); return; }
        if (string.IsNullOrEmpty(pin)) pin = "123456";

        _btnSign.Enabled = false;
        try
        {
            var res = _isAdmin
                ? await ContractApi.AdminSignAsync(_contract.ContractId, otp, pin)
                : await ContractApi.UserSignAsync(_contract.ContractId, otp, pin);
            HomelyUi.ShowInfo(res?.Message ?? "Ký số hợp đồng thành công.");
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            HomelyUi.ShowError(ex.Message, "Ký số thất bại");
        }
        finally
        {
            if (!IsDisposed) _btnSign.Enabled = true;
        }
    }
}

/// <summary>Popup gia hạn hợp đồng.</summary>
public sealed class ContractRenewPopup : Form
{
    private readonly ContractDetailDto _contract;
    private readonly DateTimePicker _dtpNewEnd = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy", Font = HomelyUi.FontBody };
    private readonly NumericUpDown _numNewPrice = new() { Maximum = 500_000_000, Increment = 100_000, ThousandsSeparator = true, Font = HomelyUi.FontBody };
    private readonly TextBox _txtNotes = new() { Multiline = true, Height = 90, Font = HomelyUi.FontBody };
    private readonly Button _btnSave;

    public ContractRenewPopup(ThemePalette palette, ContractDetailDto contract)
    {
        _contract = contract;
        Text = $"Gia hạn hợp đồng {contract.ContractCode}";
        Size = new Size(480, 420);
        MinimumSize = new Size(420, 380);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeHelper.PageBg;
        ShowInTaskbar = false;

        if (DateTime.TryParse(contract.EndDate, out var curEnd)) _dtpNewEnd.Value = curEnd.AddYears(1);
        _numNewPrice.Value = Math.Min(_numNewPrice.Maximum, Math.Max(0, contract.MonthlyPrice));

        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 16, 14) };
        var tbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ContractUi.AddFieldRow(tbl, $"Ngày kết thúc mới (hiện tại: {contract.EndDate}) *", _dtpNewEnd);
        ContractUi.AddFieldRow(tbl, "Giá thuê mới (VNĐ/tháng)", _numNewPrice);
        ContractUi.AddFieldRow(tbl, "Ghi chú gia hạn", _txtNotes, 4);
        body.Controls.Add(tbl);

        var footer = ContractUi.MakeFooter(out var flow);
        _btnSave = ContractUi.MakePrimaryBtn("Xác nhận gia hạn", palette);
        var btnClose = ContractUi.MakeOutlineBtn("Đóng");
        btnClose.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _btnSave.Click += async (_, _) => await SaveAsync();
        flow.Controls.Add(_btnSave);
        flow.Controls.Add(btnClose);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(ContractUi.MakeHeader("Gia hạn hợp đồng", $"Hợp đồng {contract.ContractCode} — Phòng {contract.RoomCode}", palette));
    }

    private async Task SaveAsync()
    {
        _btnSave.Enabled = false;
        try
        {
            await ContractApi.RenewAsync(_contract.ContractId, _dtpNewEnd.Value.ToString("yyyy-MM-dd"), _numNewPrice.Value, _txtNotes.Text.Trim());
            HomelyUi.ShowInfo("Gia hạn hợp đồng thành công.");
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        finally { if (!IsDisposed) _btnSave.Enabled = true; }
    }
}

/// <summary>Popup thanh lý hoặc hủy hợp đồng (đồng bộ trạng thái phòng).</summary>
public sealed class ContractLiquidatePopup : Form
{
    private readonly ContractDetailDto _contract;
    private readonly ComboBox _cboAction = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = HomelyUi.FontBody };
    private readonly TextBox _txtReason = new() { Multiline = true, Height = 100, Font = HomelyUi.FontBody };
    private readonly Button _btnConfirm;

    public ContractLiquidatePopup(ThemePalette palette, ContractDetailDto contract)
    {
        _contract = contract;
        Text = $"Thanh lý / Hủy hợp đồng {contract.ContractCode}";
        Size = new Size(480, 380);
        MinimumSize = new Size(420, 340);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeHelper.PageBg;
        ShowInTaskbar = false;

        _cboAction.Items.AddRange(new object[] { "Thanh lý hợp đồng (Liquidated)", "Hủy hợp đồng (Cancelled)" });
        _cboAction.SelectedIndex = 0;

        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 16, 14) };
        var tbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ContractUi.AddFieldRow(tbl, "Hình thức xử lý *", _cboAction);
        ContractUi.AddFieldRow(tbl, "Lý do thanh lý / hủy *", _txtReason, 4);
        body.Controls.Add(tbl);

        var footer = ContractUi.MakeFooter(out var flow);
        _btnConfirm = ContractUi.MakeDangerBtn("Xác nhận thực hiện");
        var btnClose = ContractUi.MakeOutlineBtn("Đóng");
        btnClose.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _btnConfirm.Click += async (_, _) => await ConfirmAsync();
        flow.Controls.Add(_btnConfirm);
        flow.Controls.Add(btnClose);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(ContractUi.MakeHeader("Thanh lý / Hủy hợp đồng", $"Phòng {contract.RoomCode} sẽ chuyển về AVAILABLE nếu không còn hợp đồng hiệu lực.", palette));
    }

    private async Task ConfirmAsync()
    {
        if (_txtReason.Text.Trim().Length < 3) { HomelyUi.ShowError("Vui lòng nhập lý do (ít nhất 3 ký tự)."); return; }
        if (!HomelyUi.Confirm($"Xác nhận xử lý hợp đồng {_contract.ContractCode}?")) return;

        _btnConfirm.Enabled = false;
        try
        {
            var action = _cboAction.SelectedIndex == 0 ? "LIQUIDATE" : "CANCEL";
            var res = await ContractApi.LiquidateAsync(_contract.ContractId, action, _txtReason.Text.Trim());
            HomelyUi.ShowInfo(res?.Message ?? "Đã xử lý hợp đồng.");
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        finally { if (!IsDisposed) _btnConfirm.Enabled = true; }
    }
}

/// <summary>Popup cư dân từ chối ký hợp đồng.</summary>
public sealed class ContractRejectPopup : Form
{
    private readonly ContractDetailDto _contract;
    private readonly TextBox _txtReason = new() { Multiline = true, Height = 120, Font = HomelyUi.FontBody };
    private readonly Button _btnSubmit;

    public ContractRejectPopup(ThemePalette palette, ContractDetailDto contract)
    {
        _contract = contract;
        Text = $"Từ chối ký hợp đồng {contract.ContractCode}";
        Size = new Size(460, 340);
        MinimumSize = new Size(400, 300);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeHelper.PageBg;
        ShowInTaskbar = false;

        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 16, 14) };
        var tbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ContractUi.AddFieldRow(tbl, "Lý do từ chối ký / đề nghị chỉnh sửa *", _txtReason, 4);
        body.Controls.Add(tbl);

        var footer = ContractUi.MakeFooter(out var flow);
        _btnSubmit = ContractUi.MakeDangerBtn("Gửi từ chối");
        var btnClose = ContractUi.MakeOutlineBtn("Đóng");
        btnClose.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _btnSubmit.Click += async (_, _) => await SubmitAsync();
        flow.Controls.Add(_btnSubmit);
        flow.Controls.Add(btnClose);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(ContractUi.MakeHeader("Từ chối ký hợp đồng", "Hợp đồng sẽ chuyển về Bản nháp để Ban Quản Lý chỉnh sửa.", palette));
    }

    private async Task SubmitAsync()
    {
        if (_txtReason.Text.Trim().Length < 3) { HomelyUi.ShowError("Vui lòng nhập lý do (ít nhất 3 ký tự)."); return; }
        _btnSubmit.Enabled = false;
        try
        {
            var res = await ContractApi.UserRejectAsync(_contract.ContractId, _txtReason.Text.Trim());
            HomelyUi.ShowInfo(res?.Message ?? "Đã từ chối ký.");
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        finally { if (!IsDisposed) _btnSubmit.Enabled = true; }
    }
}

/// <summary>Popup xem chi tiết hợp đồng + chữ ký số + xuất PDF / JSON.</summary>
public sealed class ContractViewerPopup : Form
{
    public ContractViewerPopup(ThemePalette palette, ContractDetailDto c)
    {
        Text = $"Chi tiết hợp đồng {c.ContractCode}";
        Size = new Size(820, 720);
        MinimumSize = new Size(660, 520);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeHelper.PageBg;
        ShowInTaskbar = false;

        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 16, 14) };
        var tbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void AddInfo(string title, string value)
        {
            var card = HomelyUi.MakeCardPanel(new Padding(14));
            card.Dock = DockStyle.Fill;
            card.AutoSize = true;
            card.Margin = new Padding(0, 0, 0, 12);
            var inner = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            inner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            inner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            inner.Controls.Add(ContractUi.MakeLabel(title, HomelyUi.FontSection, palette.Primary), 0, 0);
            var lblVal = ContractUi.MakeLabel(value, HomelyUi.FontBody, ThemeHelper.TextPrimary);
            lblVal.MaximumSize = new Size(720, 0);
            lblVal.Margin = new Padding(0, 6, 0, 0);
            inner.Controls.Add(lblVal, 0, 1);
            card.Controls.Add(inner);
            tbl.RowCount++;
            tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tbl.Controls.Add(card, 0, tbl.RowCount - 1);
        }

        AddInfo("Thông tin chung",
            $"Mã hợp đồng: {c.ContractCode}\n" +
            $"Tiêu đề: {c.Title}\n" +
            $"Căn hộ: {c.RoomCode} (Tòa {c.BuildingBlock ?? "-"}, Tầng {c.FloorNo?.ToString() ?? "-"})\n" +
            $"Thời hạn: {c.StartDate} -> {c.EndDate}\n" +
            $"Giá thuê: {HomelyUi.FormatVnd(c.MonthlyPrice)}/tháng  |  Tiền cọc: {HomelyUi.FormatVnd(c.DepositAmount)}  |  Chu kỳ: {c.PaymentCycleMonths} tháng\n" +
            $"Trạng thái: {ContractUiHelperText(c.Status)}");

        AddInfo("Thông tin chữ ký số & CA",
            $"Mã băm SHA-256: {c.ContractHashSha256 ?? "Chưa phát hành"}\n" +
            $"Tổ chức CA: {c.CaIssuer ?? "Homely Root CA"}  |  Đã xác thực: {(c.IsVerified ? "Có" : "Chưa")}\n" +
            $"Bên A (BQL): {c.AdminSignerName ?? c.AdminName} ({c.AdminEmail ?? "-"}) — Serial: {c.AdminCertSerial ?? "Chưa ký"} — Lúc: {ContractUi.FormatDateTime(c.AdminSignedAt)}\n" +
            $"Bên B (Cư dân): {c.ResidentSignerName ?? c.ResidentName} ({c.ResidentEmail ?? "-"}) — Serial: {c.ResidentCertSerial ?? "Chưa ký"} — Lúc: {ContractUi.FormatDateTime(c.ResidentSignedAt)}");

        AddInfo("Điều khoản hợp đồng", c.TermsContent);
        body.Controls.Add(tbl);

        var footer = ContractUi.MakeFooter(out var flow);
        bool isSigned = ContractApi.IsSignedLegalState(c.Status);
        if (isSigned)
        {
            AddInfo("DẤU XÁC NHẬN ĐÃ KÝ SỐ 2 BÊN (X.509 CA 5050)",
                "✔ BÊN A (BAN QUẢN LÝ): ĐÃ KÝ SỐ XÁC THỰC\n" +
                "✔ BÊN B (CƯ DÂN): ĐÃ KÝ SỐ XÁC THỰC\n" +
                $"Trạng thái pháp lý: {ContractApi.FormatStatus(c.Status)}");
        }
        var btnPdf = ContractUi.MakePrimaryBtn("Xuất PDF", palette);
        var btnJson = ContractUi.MakeOutlineBtn("Xuất chứng từ JSON", palette);
        btnPdf.Visible = isSigned;
        btnJson.Visible = isSigned;
        var btnClose = ContractUi.MakeOutlineBtn("Đóng");
        btnClose.Click += (_, _) => Close();

        btnPdf.Click += async (_, _) =>
        {
            try
            {
                var bytes = await ContractApi.ExportPdfAsync(c.ContractId);
                using var sfd = new SaveFileDialog { FileName = $"HopDong_{c.ContractCode}.pdf", Filter = "PDF|*.pdf" };
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    await File.WriteAllBytesAsync(sfd.FileName, bytes);
                    HomelyUi.ShowInfo("Đã xuất file PDF thành công.");
                }
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        btnJson.Click += async (_, _) =>
        {
            try
            {
                var json = await ContractApi.ExportJsonAsync(c.ContractId);
                using var sfd = new SaveFileDialog { FileName = $"ChungTu_{c.ContractCode}.json", Filter = "JSON|*.json" };
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    await File.WriteAllTextAsync(sfd.FileName, JsonSerializer.Serialize(json, new JsonSerializerOptions { WriteIndented = true }));
                    HomelyUi.ShowInfo("Đã xuất file chứng từ JSON thành công.");
                }
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };

        flow.Controls.Add(btnPdf);
        flow.Controls.Add(btnJson);
        flow.Controls.Add(btnClose);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(ContractUi.MakeHeader($"Hợp đồng {c.ContractCode}", c.Title, palette));
    }

    private static string ContractUiHelperText(string? s) => ContractApi.FormatStatus(s);
}
