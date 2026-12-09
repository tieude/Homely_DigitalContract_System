using Homely.Client.Admin.Api;
using Homely.Client.Admin.Dtos;
using Homely.Client.Shared.UI;

namespace Homely.Client.Admin.Popups;

internal static class ServiceUiHelper
{
    public static Label MakeLabel(string text, Font font, Color color) => new()
    {
        Text = text,
        Font = font,
        ForeColor = color,
        AutoSize = true,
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

    public static void AddField(TableLayoutPanel tbl, string caption, Control input, int bottom = 10)
    {
        int r = tbl.RowCount;
        tbl.RowCount = r + 2;
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var lbl = MakeLabel(caption, HomelyUi.FontBodyBold, ThemeHelper.TextPrimary);
        lbl.Margin = new Padding(0, 0, 0, 4);
        input.Dock = DockStyle.Fill;
        input.Margin = new Padding(0, 0, 0, bottom);
        tbl.Controls.Add(lbl, 0, r);
        tbl.Controls.Add(input, 0, r + 1);
    }

    public static Panel MakeHeader(string title, string subtitle, ThemePalette palette)
    {
        var p = new Panel { Dock = DockStyle.Top, Height = 66, BackColor = palette.Primary, Padding = new Padding(20, 10, 20, 8) };
        var l1 = MakeLabel(title, new Font("Segoe UI", 13.5F, FontStyle.Bold), Color.White);
        l1.Location = new Point(20, 10);
        var l2 = MakeLabel(subtitle, HomelyUi.FontSubtitle, Color.FromArgb(235, 245, 255));
        l2.Location = new Point(22, 38);
        p.Controls.AddRange(new Control[] { l1, l2 });
        return p;
    }

    public static Panel MakeFooter(out FlowLayoutPanel flow)
    {
        var f = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Color.White, Padding = new Padding(16, 12, 16, 12) };
        f.Paint += (_, e) => { using var pen = new Pen(ThemeHelper.Border); e.Graphics.DrawLine(pen, 0, 0, f.Width, 0); };
        flow = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        f.Controls.Add(flow);
        return f;
    }
}

/// <summary>Popup Thêm / Sửa dịch vụ (Admin #2563EB).</summary>
public sealed class ServiceFormPopup : Form
{
    private readonly ServiceDto? _editing;
    private readonly TextBox _txtCode = new() { MaxLength = 30, Font = HomelyUi.FontBody };
    private readonly TextBox _txtName = new() { MaxLength = 100, Font = HomelyUi.FontBody };
    private readonly ComboBox _cboType = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = HomelyUi.FontBody };
    private readonly ComboBox _cboCategory = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = HomelyUi.FontBody };
    private readonly ComboBox _cboBillingUnit = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = HomelyUi.FontBody };
    private readonly CheckBox _chkVehiclePlate = new() { Text = "Yêu cầu nhập biển số xe (chỉ bật cho gửi xe)", AutoSize = true, Font = HomelyUi.FontBody };
    private readonly CheckBox _chkAllowQty = new() { Text = "Cho phép cư dân chọn số lượng khi đăng ký", AutoSize = true, Font = HomelyUi.FontBody };
    private readonly TextBox _txtUnit = new() { MaxLength = 30, Font = HomelyUi.FontBody };
    private readonly NumericUpDown _numPrice = new() { Maximum = 100_000_000, Increment = 10_000, ThousandsSeparator = true, Font = HomelyUi.FontBody };
    private readonly NumericUpDown _numMaxSlots = new() { Minimum = 0, Maximum = 5000, Font = HomelyUi.FontBody };
    private readonly ComboBox _cboStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = HomelyUi.FontBody };
    private readonly TextBox _txtDesc = new() { Multiline = true, Height = 80, Font = HomelyUi.FontBody };
    private readonly Button _btnSave;

    public ServiceFormPopup(ServiceDto? editing = null)
    {
        _editing = editing;
        Text = editing == null ? "Thêm dịch vụ mới" : $"Sửa dịch vụ: {editing.ServiceName}";
        Size = new Size(560, 640);
        MinimumSize = new Size(480, 500);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeHelper.PageBg;
        ShowInTaskbar = false;

        _cboType.Items.AddRange(new object[]
        {
            "Tùy chọn (Cư dân tự đăng ký)",
            "Cố định (Áp dụng toàn tòa nhà)",
            "Theo chỉ số đồng hồ (Điện/Nước)"
        });
        _cboCategory.Items.AddRange(new object[] { "AMENITY", "PARKING", "UTILITY", "OTHER" });
        _cboBillingUnit.Items.AddRange(new object[] { "Ngày", "Tháng", "Năm" });
        _cboStatus.Items.AddRange(new object[] { "ACTIVE", "INACTIVE" });

        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 16, 14) };
        var tbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        ServiceUiHelper.AddField(tbl, "Mã dịch vụ (IN HOA, VD: GYM_YOGA) *", _txtCode);
        ServiceUiHelper.AddField(tbl, "Tên dịch vụ *", _txtName);
        ServiceUiHelper.AddField(tbl, "Loại dịch vụ *", _cboType);
        ServiceUiHelper.AddField(tbl, "Nhóm dịch vụ (Category) *", _cboCategory);
        ServiceUiHelper.AddField(tbl, "Chu kỳ / Đơn vị thời gian (Option) *", _cboBillingUnit);
        ServiceUiHelper.AddField(tbl, "Đơn vị tính (VD: tháng, kWh, m3, xe/tháng) *", _txtUnit);
        ServiceUiHelper.AddField(tbl, "Đơn giá (VNĐ) *", _numPrice);
        ServiceUiHelper.AddField(tbl, "Ràng buộc phương tiện", _chkVehiclePlate);
        var qtyPanel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        qtyPanel.Controls.Add(_chkAllowQty);
        qtyPanel.Controls.Add(new Label { Text = "Tick nếu tính theo số xe/người; bỏ tick nếu tính trọn gói 1 căn/tháng", AutoSize = true, Font = new Font("Segoe UI", 8.5F, FontStyle.Italic), ForeColor = ThemeHelper.TextMuted, UseMnemonic = false });
        ServiceUiHelper.AddField(tbl, "Tùy chọn số lượng", qtyPanel);
        ServiceUiHelper.AddField(tbl, "Số chỗ tối đa (0 = không giới hạn)", _numMaxSlots);
        ServiceUiHelper.AddField(tbl, "Trạng thái *", _cboStatus);
        ServiceUiHelper.AddField(tbl, "Mô tả / Phạm vi áp dụng", _txtDesc, 4);
        body.Controls.Add(tbl);

        var footer = ServiceUiHelper.MakeFooter(out var flow);
        _btnSave = ServiceUiHelper.MakePrimaryBtn(editing == null ? "Lưu dịch vụ" : "Cập nhật", ThemeHelper.AdminBlue);
        var btnCancel = ServiceUiHelper.MakeOutlineBtn("Đóng");
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _btnSave.Click += async (_, _) => await SaveAsync();
        flow.Controls.Add(_btnSave);
        flow.Controls.Add(btnCancel);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(ServiceUiHelper.MakeHeader(Text, "Thiết lập danh mục dịch vụ và đơn giá áp dụng cho tòa nhà.", ThemeHelper.AdminBlue));

        if (editing == null)
        {
            _cboType.SelectedIndex = 0;
            _cboCategory.SelectedIndex = 0;
            _cboBillingUnit.SelectedIndex = 1; // Tháng
            _cboStatus.SelectedIndex = 0;
        }
        else
        {
            _txtCode.Text = editing.ServiceCode;
            _txtCode.ReadOnly = true;
            _txtName.Text = editing.ServiceName;
            _cboType.SelectedIndex = editing.IsMetered ? 2 : (editing.RequiresSubscription ? 0 : 1);
            var catIdx = _cboCategory.Items.IndexOf(editing.Category);
            _cboCategory.SelectedIndex = catIdx >= 0 ? catIdx : 0;
            var buIdx = _cboBillingUnit.Items.IndexOf(editing.BillingUnit);
            _cboBillingUnit.SelectedIndex = buIdx >= 0 ? buIdx : 1;
            _chkVehiclePlate.Checked = editing.RequiresVehiclePlate;
            _chkAllowQty.Checked = editing.ChoPhepChonSoLuong;
            _txtUnit.Text = editing.Unit;
            _numPrice.Value = Math.Min(_numPrice.Maximum, Math.Max(0, editing.UnitPrice));
            _numMaxSlots.Value = editing.MaxSlots.HasValue ? Math.Min(_numMaxSlots.Maximum, editing.MaxSlots.Value) : 0;
            _cboStatus.SelectedIndex = editing.Status == "INACTIVE" ? 1 : 0;
            _txtDesc.Text = editing.Description ?? string.Empty;
        }
    }

    private async Task SaveAsync()
    {
        var code = _txtCode.Text.Trim().ToUpperInvariant();
        var name = _txtName.Text.Trim();
        var unit = _txtUnit.Text.Trim();
        if (string.IsNullOrWhiteSpace(code) || code.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_')))
        {
            HomelyUi.ShowError("Mã dịch vụ chỉ gồm chữ cái IN HOA, chữ số và dấu gạch dưới (_).");
            return;
        }
        if (name.Length < 2 || string.IsNullOrWhiteSpace(unit))
        {
            HomelyUi.ShowError("Vui lòng nhập đầy đủ Tên dịch vụ và Đơn vị tính.");
            return;
        }

        bool isMetered = _cboType.SelectedIndex == 2;
        bool reqSub = _cboType.SelectedIndex == 0;
        bool confirmNextMonth = true;
        if (_editing != null && _numPrice.Value != _editing.UnitPrice && _editing.SubscriberCount > 0)
        {
            if (!HomelyUi.Confirm("Giá mới sẽ áp dụng từ kỳ tháng sau cho cư dân đang dùng. Bạn có chắc muốn cập nhật?"))
                return;
        }

        _btnSave.Enabled = false;
        try
        {
            int? maxSlots = _numMaxSlots.Value > 0 ? (int)_numMaxSlots.Value : null;
            if (_editing == null)
            {
                await AdminApi.CreateServiceAsync(new
                {
                    service_code = code,
                    service_name = name,
                    category = _cboCategory.SelectedItem?.ToString() ?? "OTHER",
                    service_type = reqSub ? "Option" : "Fixed",
                    billing_unit = _cboBillingUnit.SelectedItem?.ToString() ?? "Tháng",
                    requires_vehicle_plate = _chkVehiclePlate.Checked,
                    unit,
                    description = _txtDesc.Text.Trim(),
                    is_metered = isMetered,
                    requires_subscription = reqSub,
                    cho_phep_chon_so_luong = _chkAllowQty.Checked,
                    max_slots = maxSlots,
                    unit_price = _numPrice.Value,
                    status = _cboStatus.SelectedItem?.ToString() ?? "ACTIVE"
                });
                HomelyUi.ShowInfo("Đã thêm dịch vụ mới thành công.");
            }
            else
            {
                await AdminApi.UpdateServiceAsync(_editing.ServiceId, new
                {
                    service_name = name,
                    category = _cboCategory.SelectedItem?.ToString() ?? "OTHER",
                    service_type = reqSub ? "Option" : "Fixed",
                    billing_unit = _cboBillingUnit.SelectedItem?.ToString() ?? "Tháng",
                    requires_vehicle_plate = _chkVehiclePlate.Checked,
                    unit,
                    description = _txtDesc.Text.Trim(),
                    is_metered = isMetered,
                    requires_subscription = reqSub,
                    cho_phep_chon_so_luong = _chkAllowQty.Checked,
                    max_slots = maxSlots,
                    status = _cboStatus.SelectedItem?.ToString() ?? "ACTIVE",
                    unit_price = _numPrice.Value,
                    confirm_next_month_price = confirmNextMonth
                });
                HomelyUi.ShowInfo("Đã cập nhật dịch vụ thành công.");
            }
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        finally { if (!IsDisposed) _btnSave.Enabled = true; }
    }
}

/// <summary>Popup ghi chỉ số sử dụng dịch vụ theo kỳ &amp; căn hộ (Admin #2563EB).</summary>
public sealed class MeterReadingPopup : Form
{
    private readonly ComboBox _cboRoom = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = HomelyUi.FontBody };
    private readonly ComboBox _cboService = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = HomelyUi.FontBody };
    private readonly ComboBox _cboCycle = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = HomelyUi.FontBody };
    private readonly NumericUpDown _numPrev = new() { Maximum = 1_000_000, DecimalPlaces = 2, Font = HomelyUi.FontBody };
    private readonly NumericUpDown _numCurr = new() { Maximum = 1_000_000, DecimalPlaces = 2, Font = HomelyUi.FontBody };
    private readonly TextBox _txtNote = new() { MaxLength = 300, Font = HomelyUi.FontBody };
    private readonly Label _lblCalc;
    private readonly DataGridView _grid = new();
    private readonly Button _btnSave;

    private List<AdminRoomOptionDto> _rooms = new();
    private List<MeteredServiceOptionDto> _services = new();
    private List<BillingCycleOptionDto> _cycles = new();

    public MeterReadingPopup()
    {
        Text = "Ghi chỉ số sử dụng dịch vụ (Điện / Nước)";
        Size = new Size(880, 680);
        MinimumSize = new Size(720, 540);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeHelper.PageBg;
        ShowInTaskbar = false;

        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 16, 14) };
        var root = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var formTbl = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3 };
        for (int i = 0; i < 3; i++) formTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        formTbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        formTbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        formTbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        formTbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        AddCell(formTbl, 0, 0, "Căn hộ *", _cboRoom);
        AddCell(formTbl, 1, 0, "Dịch vụ theo chỉ số *", _cboService);
        AddCell(formTbl, 2, 0, "Kỳ ghi chỉ số *", _cboCycle);
        AddCell(formTbl, 0, 2, "Chỉ số cũ *", _numPrev);
        AddCell(formTbl, 1, 2, "Chỉ số mới *", _numCurr);
        AddCell(formTbl, 2, 2, "Ghi chú", _txtNote);

        _lblCalc = ServiceUiHelper.MakeLabel("Sản lượng tiêu thụ: 0  |  Thành tiền dự kiến: 0đ", HomelyUi.FontBodyBold, ThemeHelper.AdminBlue.Primary);
        _lblCalc.Margin = new Padding(0, 6, 0, 10);

        HomelyUi.StyleGrid(_grid, ThemeHelper.AdminBlue);
        _grid.Height = 270;
        _grid.Dock = DockStyle.Top;

        root.RowCount = 4;
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 280));
        root.Controls.Add(formTbl, 0, 0);
        root.Controls.Add(_lblCalc, 0, 1);
        root.Controls.Add(ServiceUiHelper.MakeLabel("Lịch sử chỉ số đã ghi", HomelyUi.FontSection, ThemeHelper.TextPrimary), 0, 2);
        root.Controls.Add(_grid, 0, 3);
        body.Controls.Add(root);

        var footer = ServiceUiHelper.MakeFooter(out var flow);
        _btnSave = ServiceUiHelper.MakePrimaryBtn("Lưu chỉ số", ThemeHelper.AdminBlue);
        var btnClose = ServiceUiHelper.MakeOutlineBtn("Đóng");
        btnClose.Click += (_, _) => Close();
        _btnSave.Click += async (_, _) => await SaveAsync();
        flow.Controls.Add(_btnSave);
        flow.Controls.Add(btnClose);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(ServiceUiHelper.MakeHeader("Ghi & Cập nhật chỉ số dịch vụ", "Tự động tính sản lượng = Chỉ số mới - Chỉ số cũ và quy đổi thành tiền.", ThemeHelper.AdminBlue));

        _numPrev.ValueChanged += (_, _) => UpdateCalc();
        _numCurr.ValueChanged += (_, _) => UpdateCalc();
        _cboService.SelectedIndexChanged += (_, _) => UpdateCalc();

        Load += async (_, _) => await LoadDataAsync();
    }

    private static void AddCell(TableLayoutPanel tbl, int col, int rowStart, string caption, Control input)
    {
        var lbl = ServiceUiHelper.MakeLabel(caption, HomelyUi.FontBodyBold, ThemeHelper.TextPrimary);
        lbl.Margin = new Padding(0, 0, 10, 4);
        input.Dock = DockStyle.Fill;
        input.Margin = new Padding(0, 0, 10, 10);
        tbl.Controls.Add(lbl, col, rowStart);
        tbl.Controls.Add(input, col, rowStart + 1);
    }

    private void UpdateCalc()
    {
        var usage = _numCurr.Value - _numPrev.Value;
        decimal price = _cboService.SelectedIndex >= 0 && _cboService.SelectedIndex < _services.Count
            ? _services[_cboService.SelectedIndex].UnitPrice
            : 0;
        var total = Math.Max(0, usage) * price;
        _lblCalc.Text = usage < 0
            ? "⚠ Chỉ số mới phải lớn hơn hoặc bằng chỉ số cũ!"
            : $"Sản lượng tiêu thụ: {usage:0.##}  |  Đơn giá: {HomelyUi.FormatVnd(price)}  |  Thành tiền dự kiến: {HomelyUi.FormatVnd(total)}";
        _lblCalc.ForeColor = usage < 0 ? ThemeHelper.Danger : ThemeHelper.AdminBlue.Primary;
    }

    private async Task LoadDataAsync()
    {
        try
        {
            var res = await AdminApi.ListMeterReadingsAsync();
            if (res == null) return;
            _rooms = res.Rooms;
            _services = res.MeteredServices;
            _cycles = res.BillingCycles;

            _cboRoom.Items.Clear();
            foreach (var r in _rooms) _cboRoom.Items.Add($"{r.RoomCode} ({r.Status})");
            if (_cboRoom.Items.Count > 0) _cboRoom.SelectedIndex = 0;

            _cboService.Items.Clear();
            foreach (var s in _services) _cboService.Items.Add($"{s.ServiceName} ({s.Unit})");
            if (_cboService.Items.Count > 0) _cboService.SelectedIndex = 0;

            _cboCycle.Items.Clear();
            foreach (var c in _cycles) _cboCycle.Items.Add($"{c.PeriodLabel} ({c.Status})");
            if (_cboCycle.Items.Count > 0) _cboCycle.SelectedIndex = 0;

            _grid.DataSource = res.Items.Select(x => new
            {
                Ky = x.PeriodLabel,
                Phong = x.RoomCode,
                DichVu = x.ServiceName,
                ChiSoCu = x.PreviousIndex,
                ChiSoMoi = x.CurrentIndex,
                SanLuong = $"{x.UsageAmount:0.##} {x.Unit}",
                ThanhTien = HomelyUi.FormatVnd(x.TotalAmount),
                NguoiGhi = x.RecordedByName ?? "-"
            }).ToList();
            UpdateCalc();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task SaveAsync()
    {
        if (_cboRoom.SelectedIndex < 0 || _cboService.SelectedIndex < 0 || _cboCycle.SelectedIndex < 0)
        {
            HomelyUi.ShowError("Vui lòng chọn đầy đủ Căn hộ, Dịch vụ và Kỳ ghi.");
            return;
        }
        if (_numCurr.Value < _numPrev.Value)
        {
            HomelyUi.ShowError("Chỉ số mới không được nhỏ hơn chỉ số cũ.");
            return;
        }

        _btnSave.Enabled = false;
        try
        {
            var res = await AdminApi.RecordMeterReadingAsync(new
            {
                room_id = _rooms[_cboRoom.SelectedIndex].RoomId,
                service_id = _services[_cboService.SelectedIndex].ServiceId,
                billing_cycle_id = _cycles[_cboCycle.SelectedIndex].BillingCycleId,
                previous_index = _numPrev.Value,
                current_index = _numCurr.Value,
                note = _txtNote.Text.Trim()
            });
            HomelyUi.ShowInfo(res?.Message ?? "Đã ghi nhận chỉ số thành công.");
            await LoadDataAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        finally { if (!IsDisposed) _btnSave.Enabled = true; }
    }
}

/// <summary>Popup quản lý, duyệt/từ chối đăng ký dịch vụ của cư dân và gán dịch vụ cho căn hộ.</summary>
public sealed class ServiceSubscriptionsManagePopup : Form
{
    private readonly ComboBox _cboStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160, Font = HomelyUi.FontBody };
    private readonly DataGridView _grid = new();
    private readonly ComboBox _cboAssignRoom = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170, Font = HomelyUi.FontBody };
    private readonly ComboBox _cboAssignService = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220, Font = HomelyUi.FontBody };
    private List<AdminServiceSubscriptionDto> _items = new();
    private List<RoomDto> _rooms = new();
    private List<ServiceDto> _services = new();

    public ServiceSubscriptionsManagePopup()
    {
        Text = "Quản lý & Duyệt đăng ký dịch vụ căn hộ";
        Size = new Size(940, 640);
        MinimumSize = new Size(760, 500);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeHelper.PageBg;
        ShowInTaskbar = false;

        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(18, 12, 18, 12) };

        var topFilter = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8) };
        _cboStatus.Items.AddRange(new object[] { "Tất cả", "PENDING (Chờ duyệt)", "ACTIVE (Đang dùng)", "REJECTED (Từ chối)", "CANCELLED (Đã hủy)" });
        _cboStatus.SelectedIndex = 0;
        var btnApprove = ServiceUiHelper.MakePrimaryBtn("Duyệt đăng ký", ThemeHelper.AdminBlue);
        var btnReject = ServiceUiHelper.MakeDangerBtn("Từ chối");
        var btnRefresh = ServiceUiHelper.MakeOutlineBtn("Làm mới");
        _cboStatus.Margin = new Padding(0, 4, 10, 4);
        btnApprove.Margin = btnReject.Margin = new Padding(0, 0, 8, 4);
        topFilter.Controls.AddRange(new Control[] { _cboStatus, btnApprove, btnReject, btnRefresh });

        HomelyUi.StyleGrid(_grid, ThemeHelper.AdminBlue);
        _grid.Dock = DockStyle.Fill;

        var assignPanel = HomelyUi.MakeCardPanel(new Padding(12));
        assignPanel.Dock = DockStyle.Bottom;
        assignPanel.Height = 82;
        assignPanel.Margin = new Padding(0, 10, 0, 0);
        var assignFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        var btnAssign = ServiceUiHelper.MakePrimaryBtn("Gán dịch vụ cho phòng", ThemeHelper.AdminBlue);
        var btnRemove = ServiceUiHelper.MakeDangerBtn("Gỡ khỏi phòng");
        _cboAssignRoom.Margin = _cboAssignService.Margin = new Padding(0, 4, 10, 4);
        btnAssign.Margin = new Padding(0, 0, 8, 0);
        assignFlow.Controls.AddRange(new Control[]
        {
            ServiceUiHelper.MakeLabel("Gán/Gỡ nhanh:", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary),
            _cboAssignRoom, _cboAssignService, btnAssign, btnRemove
        });
        assignPanel.Controls.Add(assignFlow);

        var gridWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 8) };
        gridWrap.Controls.Add(_grid);

        body.Controls.Add(gridWrap);
        body.Controls.Add(assignPanel);
        body.Controls.Add(topFilter);

        var footer = ServiceUiHelper.MakeFooter(out var flow);
        var btnClose = ServiceUiHelper.MakeOutlineBtn("Đóng");
        btnClose.Click += (_, _) => Close();
        flow.Controls.Add(btnClose);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(ServiceUiHelper.MakeHeader("Quản lý đăng ký dịch vụ", "Duyệt / từ chối yêu cầu của cư dân hoặc gán/gỡ dịch vụ cho từng căn hộ.", ThemeHelper.AdminBlue));

        _cboStatus.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) await LoadGridAsync(); };
        btnRefresh.Click += async (_, _) => await LoadGridAsync();
        btnApprove.Click += async (_, _) => await ApproveAsync();
        btnReject.Click += async (_, _) => await RejectAsync();
        btnAssign.Click += async (_, _) => await AssignAsync("ASSIGN");
        btnRemove.Click += async (_, _) => await AssignAsync("REMOVE");

        Load += async (_, _) => await LoadAllAsync();
    }

    private async Task LoadAllAsync()
    {
        try
        {
            var rRes = await AdminApi.ListRoomsAsync(page: 1, pageSize: 100);
            _rooms = rRes?.Items ?? new();
            _cboAssignRoom.Items.Clear();
            foreach (var r in _rooms) _cboAssignRoom.Items.Add($"{r.RoomCode} ({r.Status})");
            if (_cboAssignRoom.Items.Count > 0) _cboAssignRoom.SelectedIndex = 0;

            _services = await AdminApi.ListServicesAsync("OPTIONAL") ?? new();
            _cboAssignService.Items.Clear();
            foreach (var s in _services) _cboAssignService.Items.Add($"{s.ServiceName}");
            if (_cboAssignService.Items.Count > 0) _cboAssignService.SelectedIndex = 0;
        }
        catch { }
        await LoadGridAsync();
    }

    private async Task LoadGridAsync()
    {
        var st = _cboStatus.SelectedIndex switch
        {
            1 => "PENDING",
            2 => "ACTIVE",
            3 => "REJECTED",
            4 => "CANCELLED",
            _ => "ALL"
        };
        try
        {
            _items = await AdminApi.ListAllServiceSubscriptionsAsync(st) ?? new();
            _grid.DataSource = _items.Select(x => new
            {
                ID = x.SubscriptionId,
                Phong = x.RoomCode ?? "-",
                CuDan = x.FullName,
                DichVu = x.ServiceName,
                SL = x.Quantity,
                BienSo = x.LicensePlate ?? "-",
                BatDau = x.StartDate ?? "-",
                TrangThai = x.Status
            }).ToList();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private AdminServiceSubscriptionDto? Selected()
    {
        if (_grid.CurrentRow == null || _grid.CurrentRow.Index < 0 || _grid.CurrentRow.Index >= _items.Count) return null;
        return _items[_grid.CurrentRow.Index];
    }

    private async Task ApproveAsync()
    {
        var s = Selected();
        if (s == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 đăng ký."); return; }
        try
        {
            var res = await AdminApi.ApproveServiceSubscriptionAsync(s.SubscriptionId);
            HomelyUi.ShowInfo(res?.Message ?? "Đã duyệt đăng ký.");
            await LoadGridAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task RejectAsync()
    {
        var s = Selected();
        if (s == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 đăng ký."); return; }
        var reason = Microsoft.VisualBasic.Interaction.InputBox("Nhập lý do từ chối đăng ký:", "Từ chối đăng ký dịch vụ");
        if (string.IsNullOrWhiteSpace(reason)) return;
        try
        {
            var res = await AdminApi.RejectServiceSubscriptionAsync(s.SubscriptionId, reason.Trim());
            HomelyUi.ShowInfo(res?.Message ?? "Đã từ chối đăng ký.");
            await LoadGridAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task AssignAsync(string action)
    {
        if (_cboAssignRoom.SelectedIndex < 0 || _cboAssignService.SelectedIndex < 0) return;
        try
        {
            var res = await AdminApi.AssignRoomServiceAsync(
                _rooms[_cboAssignRoom.SelectedIndex].RoomId,
                _services[_cboAssignService.SelectedIndex].ServiceId,
                1,
                action);
            HomelyUi.ShowInfo(res?.Message ?? "Thao tác thành công.");
            await LoadGridAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }
}
