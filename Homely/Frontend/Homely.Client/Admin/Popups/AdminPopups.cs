using Homely.Client.Admin.Api;
using Homely.Client.Admin.Dtos;
using Homely.Client.Shared.UI;

namespace Homely.Client.Admin.Popups;

public sealed class RoomEditDialog : Form
{
    private readonly TextBox _txtCode = new();
    private readonly TextBox _txtName = new();
    private readonly TextBox _txtBlock = new() { Text = "A" };
    private readonly NumericUpDown _numFloor = new() { Minimum = 1, Maximum = 50, Value = 1 };
    private readonly NumericUpDown _numArea = new() { Minimum = 10, Maximum = 500, Value = 50 };
    private readonly NumericUpDown _numPrice = new() { Minimum = 0, Maximum = 100000000, Increment = 500000, Value = 5000000 };
    private readonly NumericUpDown _numMaxOcc = new() { Minimum = 1, Maximum = 20, Value = 2 };
    private readonly TextBox _txtAmenities = new();
    private readonly TextBox _txtDesc = new() { Multiline = true, Height = 56 };
    private readonly long? _roomId;

    public RoomEditDialog(RoomDto? existing = null)
    {
        _roomId = existing?.RoomId;
        Text = existing == null ? "Thêm phòng mới" : $"Sửa phòng {existing.RoomCode}";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(440, 560);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        int y = 16;
        AddRow("Mã phòng *", _txtCode, ref y);
        AddRow("Tên phòng", _txtName, ref y);
        AddRow("Tòa / Block *", _txtBlock, ref y);
        AddRow("Tầng *", _numFloor, ref y);
        AddRow("Diện tích (m2) *", _numArea, ref y);
        AddRow("Giá thuê (VNĐ/tháng) *", _numPrice, ref y);
        AddRow("Số người tối đa", _numMaxOcc, ref y);
        AddRow("Tiện ích", _txtAmenities, ref y);
        AddRow("Mô tả", _txtDesc, ref y);

        if (existing != null)
        {
            _txtCode.Text = existing.RoomCode;
            _txtCode.ReadOnly = true;
            _txtName.Text = existing.RoomName ?? string.Empty;
            _txtBlock.Text = existing.BuildingBlock;
            _numFloor.Value = existing.FloorNo;
            _numArea.Value = existing.AreaM2;
            _numPrice.Value = existing.RentPrice;
            _numMaxOcc.Value = Math.Clamp(existing.MaxOccupants, 1, 20);
            _txtAmenities.Text = existing.Amenities ?? string.Empty;
            _txtDesc.Text = existing.Description ?? string.Empty;
        }

        var btnSave = HomelyUi.MakePrimaryButton("Lưu thông tin", ThemeHelper.AdminBlue, 380, 36);
        btnSave.AutoSize = true;
        btnSave.MinimumSize = new Size(380, 36);
        btnSave.Location = new Point(28, y + 10);
        btnSave.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_txtCode.Text) || string.IsNullOrWhiteSpace(_txtBlock.Text))
            {
                HomelyUi.ShowError("Vui lòng nhập mã phòng và tòa/block.");
                return;
            }
            btnSave.Enabled = false;
            try
            {
                if (_roomId == null)
                {
                    await AdminApi.CreateRoomAsync(new
                    {
                        room_code = _txtCode.Text.Trim(),
                        room_name = string.IsNullOrWhiteSpace(_txtName.Text) ? null : _txtName.Text.Trim(),
                        building_block = _txtBlock.Text.Trim(),
                        floor_no = (int)_numFloor.Value,
                        area_m2 = (double)_numArea.Value,
                        rent_price = (double)_numPrice.Value,
                        deposit_amount = (double)_numPrice.Value,
                        max_occupants = (int)_numMaxOcc.Value,
                        amenities = string.IsNullOrWhiteSpace(_txtAmenities.Text) ? null : _txtAmenities.Text.Trim(),
                        description = _txtDesc.Text.Trim()
                    });
                }
                else
                {
                    await AdminApi.UpdateRoomAsync(_roomId.Value, new
                    {
                        room_name = string.IsNullOrWhiteSpace(_txtName.Text) ? null : _txtName.Text.Trim(),
                        building_block = _txtBlock.Text.Trim(),
                        floor_no = (int)_numFloor.Value,
                        area_m2 = (double)_numArea.Value,
                        rent_price = (double)_numPrice.Value,
                        max_occupants = (int)_numMaxOcc.Value,
                        amenities = string.IsNullOrWhiteSpace(_txtAmenities.Text) ? null : _txtAmenities.Text.Trim(),
                        description = _txtDesc.Text.Trim()
                    });
                }
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
            finally { btnSave.Enabled = true; }
        };
        Controls.Add(btnSave);
    }

    private void AddRow(string label, Control ctrl, ref int y)
    {
        Controls.Add(new Label { Text = label, Font = HomelyUi.FontBodyBold, Location = new Point(28, y), AutoSize = true });
        ctrl.Location = new Point(28, y + 19);
        ctrl.Width = 380;
        Controls.Add(ctrl);
        y += ctrl is TextBox tb && tb.Multiline ? 80 : 49;
    }
}

public sealed class RoomStatusDialog : Form
{
    private readonly ComboBox _cboStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340 };

    public RoomStatusDialog(RoomDto room)
    {
        Text = $"Đổi trạng thái phòng {room.RoomCode}";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(400, 210);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        Controls.Add(new Label { Text = $"Phòng {room.RoomCode} — Trạng thái hiện tại: {room.Status}", Font = HomelyUi.FontBodyBold, Location = new Point(28, 22), AutoSize = true });
        Controls.Add(new Label { Text = "Chọn trạng thái mới", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Location = new Point(28, 56), AutoSize = true });

        _cboStatus.Items.AddRange(new object[] { "AVAILABLE", "REGISTERED", "MAINTENANCE" });
        _cboStatus.SelectedItem = room.Status;
        _cboStatus.Location = new Point(28, 80);

        var btnSave = HomelyUi.MakePrimaryButton("Cập nhật trạng thái", ThemeHelper.AdminBlue, 340, 36);
        btnSave.AutoSize = true;
        btnSave.MinimumSize = new Size(340, 36);
        btnSave.Location = new Point(28, 134);
        btnSave.Click += async (_, _) =>
        {
            var next = _cboStatus.SelectedItem?.ToString() ?? room.Status;
            try
            {
                await AdminApi.UpdateRoomStatusAsync(room.RoomId, next);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        Controls.AddRange(new Control[] { _cboStatus, btnSave });
    }
}

public sealed class RoomResidentsDialog : Form
{
    public RoomResidentsDialog(string roomCode, RoomResidentsResponseDto data)
    {
        Text = $"Cư dân & Hợp đồng phòng {roomCode}";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(680, 440);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        var lblHeader = new Label { Text = $"Cư dân đang ở phòng {roomCode} ({data.Total} người)", Font = HomelyUi.FontSection, Location = new Point(20, 16), AutoSize = true };
        var gridRes = new DataGridView { Location = new Point(20, 46), Size = new Size(636, 150) };
        HomelyUi.StyleGrid(gridRes, ThemeHelper.AdminBlue);
        gridRes.DataSource = data.Items.Select(r => new
        {
            HoTen = r.FullName,
            SDT = r.Phone ?? "—",
            Email = r.Email ?? "—",
            NgayVaoO = r.MoveInDate ?? "—"
        }).ToList();

        var lblCon = new Label { Text = "Hợp đồng gắn với phòng", Font = HomelyUi.FontSection, Location = new Point(20, 210), AutoSize = true };
        var gridCon = new DataGridView { Location = new Point(20, 238), Size = new Size(636, 140) };
        HomelyUi.StyleGrid(gridCon, ThemeHelper.AdminBlue);
        gridCon.DataSource = data.Contracts.Select(c => new
        {
            MaHD = c.ContractCode,
            TieuDe = c.Title,
            CuDan = c.ResidentName,
            TrangThai = c.Status
        }).ToList();

        var btnClose = HomelyUi.MakeOutlineButton("Đóng", 100, 32);
        btnClose.AutoSize = true;
        btnClose.Location = new Point(556, 392);
        btnClose.Click += (_, _) => Close();

        Controls.AddRange(new Control[] { lblHeader, gridRes, lblCon, gridCon, btnClose });
    }
}

public sealed class ServiceEditDialog : Form
{
    private readonly TextBox _txtCode = new();
    private readonly TextBox _txtName = new();
    private readonly ComboBox _cboCategory = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _txtUnit = new() { Text = "tháng" };
    private readonly NumericUpDown _numPrice = new() { Minimum = 0, Maximum = 100000000, Increment = 50000, Value = 150000 };
    private readonly CheckBox _chkOptional = new() { Text = "Dịch vụ tùy chọn (Cư dân tự đăng ký)", Checked = true };
    private readonly TextBox _txtDesc = new() { Multiline = true, Height = 56 };
    private readonly long? _serviceId;

    public ServiceEditDialog(ServiceDto? existing = null)
    {
        _serviceId = existing?.ServiceId;
        Text = existing == null ? "Thêm dịch vụ mới" : $"Cập nhật dịch vụ: {existing.ServiceName}";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(420, 460);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        _cboCategory.Items.AddRange(new object[] { "UTILITY", "PARKING", "AMENITY", "OTHER" });
        _cboCategory.SelectedIndex = 2;

        int y = 18;
        AddRow("Mã dịch vụ (IN HOA) *", _txtCode, ref y);
        AddRow("Tên dịch vụ *", _txtName, ref y);
        AddRow("Nhóm dịch vụ", _cboCategory, ref y);
        AddRow("Đơn vị tính *", _txtUnit, ref y);
        AddRow("Đơn giá (VNĐ) *", _numPrice, ref y);

        _chkOptional.Location = new Point(28, y);
        _chkOptional.AutoSize = true;
        Controls.Add(_chkOptional);
        y += 30;

        AddRow("Mô tả", _txtDesc, ref y);

        if (existing != null)
        {
            _txtCode.Text = existing.ServiceCode;
            _txtCode.ReadOnly = true;
            _txtName.Text = existing.ServiceName;
            _cboCategory.SelectedItem = existing.Category;
            _txtUnit.Text = existing.Unit;
            _numPrice.Value = existing.UnitPrice;
            _chkOptional.Checked = existing.RequiresSubscription;
            _txtDesc.Text = existing.Description ?? string.Empty;
        }

        var btnSave = HomelyUi.MakePrimaryButton("Lưu dịch vụ", ThemeHelper.AdminBlue, 360, 36);
        btnSave.Location = new Point(28, y + 18);
        btnSave.Click += async (_, _) =>
        {
            btnSave.Enabled = false;
            try
            {
                if (_serviceId == null)
                {
                    await AdminApi.CreateServiceAsync(new
                    {
                        service_code = _txtCode.Text.Trim().ToUpperInvariant(),
                        service_name = _txtName.Text.Trim(),
                        category = _cboCategory.SelectedItem?.ToString() ?? "OTHER",
                        unit = _txtUnit.Text.Trim(),
                        unit_price = (double)_numPrice.Value,
                        requires_subscription = _chkOptional.Checked,
                        description = _txtDesc.Text.Trim()
                    });
                }
                else
                {
                    await AdminApi.UpdateServiceAsync(_serviceId.Value, new
                    {
                        service_name = _txtName.Text.Trim(),
                        category = _cboCategory.SelectedItem?.ToString() ?? "OTHER",
                        unit = _txtUnit.Text.Trim(),
                        unit_price = (double)_numPrice.Value,
                        requires_subscription = _chkOptional.Checked,
                        description = _txtDesc.Text.Trim()
                    });
                }
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
            finally { btnSave.Enabled = true; }
        };
        Controls.Add(btnSave);
    }

    private void AddRow(string label, Control ctrl, ref int y)
    {
        Controls.Add(new Label { Text = label, Font = HomelyUi.FontBodyBold, Location = new Point(28, y), AutoSize = true });
        ctrl.Location = new Point(28, y + 20);
        ctrl.Width = 360;
        Controls.Add(ctrl);
        y += ctrl is TextBox tb && tb.Multiline ? 80 : 50;
    }
}

public sealed class CreateNotificationDialog : Form
{
    private readonly TextBox _txtTitle = new();
    private readonly ComboBox _cboCategory = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _cboTargetType = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckedListBox _chkRooms = new() { CheckOnClick = true, Visible = false };
    private readonly TextBox _txtContent = new() { Multiline = true, Height = 100 };
    private readonly long? _notificationId;

    public string SelectedTargetType => _cboTargetType.SelectedItem?.ToString() ?? "Toàn bộ";
    public List<string> SelectedTargetRooms =>
        SelectedTargetType == "Theo phòng"
            ? _chkRooms.CheckedItems.Cast<string>().Select(s => s.Split(' ')[0]).ToList()
            : new List<string>();

    public CreateNotificationDialog(NotificationDto? existing = null, List<NotificationTargetRoomDto>? rooms = null)
    {
        _notificationId = existing?.NotificationId;
        Text = existing == null ? "Tạo thông báo mới" : "Chỉnh sửa thông báo";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(460, 480);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        _cboCategory.Items.AddRange(new object[] { "Hệ thống", "Bảo trì", "Thu phí", "Hợp đồng", "Hóa đơn", "Quy định", "Họp cư dân", "Mất điện", "Mất nước" });
        _cboCategory.SelectedIndex = 0;

        _cboTargetType.Items.AddRange(new object[] { "Toàn bộ", "Theo phòng" });
        _cboTargetType.SelectedIndex = 0;

        if (rooms != null)
        {
            foreach (var r in rooms)
                _chkRooms.Items.Add($"{r.RoomCode} ({r.ResidentName ?? "Trống"})");
        }

        Controls.Add(new Label { Text = "Tiêu đề *", Font = HomelyUi.FontBodyBold, Location = new Point(24, 16), AutoSize = true });
        _txtTitle.Location = new Point(24, 36);
        _txtTitle.Width = 408;

        Controls.Add(new Label { Text = "Loại thông báo", Font = HomelyUi.FontBodyBold, Location = new Point(24, 70), AutoSize = true });
        _cboCategory.Location = new Point(24, 90);
        _cboCategory.Width = 196;

        Controls.Add(new Label { Text = "Đối tượng nhận", Font = HomelyUi.FontBodyBold, Location = new Point(236, 70), AutoSize = true });
        _cboTargetType.Location = new Point(236, 90);
        _cboTargetType.Width = 196;
        _cboTargetType.SelectedIndexChanged += (_, _) => _chkRooms.Visible = _cboTargetType.SelectedIndex == 1;

        _chkRooms.Location = new Point(24, 124);
        _chkRooms.Size = new Size(408, 96);

        Controls.Add(new Label { Text = "Nội dung *", Font = HomelyUi.FontBodyBold, Location = new Point(24, 228), AutoSize = true });
        _txtContent.Location = new Point(24, 248);
        _txtContent.Width = 408;

        if (existing != null)
        {
            _txtTitle.Text = existing.Title;
            if (_cboCategory.Items.Contains(existing.Category))
                _cboCategory.SelectedItem = existing.Category;
            if (existing.TargetType == "Theo phòng")
                _cboTargetType.SelectedIndex = 1;
            _txtContent.Text = existing.Content;
        }

        var btnSave = HomelyUi.MakePrimaryButton(existing == null ? "Lưu bản nháp" : "Lưu thay đổi", ThemeHelper.AdminBlue, 408, 36);
        btnSave.AutoSize = true;
        btnSave.MinimumSize = new Size(408, 36);
        btnSave.Location = new Point(24, 376);
        btnSave.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_txtTitle.Text) || string.IsNullOrWhiteSpace(_txtContent.Text))
            {
                HomelyUi.ShowError("Vui lòng nhập tiêu đề và nội dung thông báo.");
                return;
            }
            try
            {
                var body = new
                {
                    title = _txtTitle.Text.Trim(),
                    category = _cboCategory.SelectedItem?.ToString() ?? "Hệ thống",
                    content = _txtContent.Text.Trim(),
                    target_type = SelectedTargetType,
                    target_list = SelectedTargetRooms
                };
                if (_notificationId == null)
                    await AdminApi.CreateNotificationAsync(body);
                else
                    await AdminApi.UpdateNotificationAsync(_notificationId.Value, body);

                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };

        Controls.AddRange(new Control[] { _txtTitle, _cboCategory, _cboTargetType, _chkRooms, _txtContent, btnSave });
    }
}

public sealed class CreateInvoiceDialog : Form
{
    private readonly ComboBox _cboRoom = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _txtMonth = new() { Text = DateTime.Now.ToString("yyyy-MM-01") };
    private readonly TextBox _txtDue = new() { Text = DateTime.Now.AddDays(15).ToString("yyyy-MM-dd") };
    private readonly TextBox _txtNote = new();
    private readonly DataGridView _gridItems = new();
    private readonly TextBox _txtDesc = new() { PlaceholderText = "Khoản mục (VD: Tiền phòng, Điện...)" };
    private readonly NumericUpDown _numQty = new() { Minimum = 1, Maximum = 9999, Value = 1 };
    private readonly NumericUpDown _numPrice = new() { Minimum = 0, Maximum = 100000000, Increment = 1000, Value = 2000 };
    private readonly Label _lblTotal = new();
    private readonly List<(string FeeType, string Desc, decimal Qty, decimal Price, string Unit)> _lines = new();

    public CreateInvoiceDialog(List<InvoiceRoomOptionDto> rooms)
    {
        Text = "Tạo hóa đơn mới";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(560, 520);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        foreach (var r in rooms) _cboRoom.Items.Add(r);
        if (_cboRoom.Items.Count > 0) _cboRoom.SelectedIndex = 0;

        Controls.Add(new Label { Text = "Phòng & Cư dân *", Font = HomelyUi.FontBodyBold, Location = new Point(20, 16), AutoSize = true });
        _cboRoom.Location = new Point(20, 36);
        _cboRoom.Width = 250;

        Controls.Add(new Label { Text = "Kỳ hóa đơn (YYYY-MM-01)", Font = HomelyUi.FontBodyBold, Location = new Point(286, 16), AutoSize = true });
        _txtMonth.Location = new Point(286, 36);
        _txtMonth.Width = 120;

        Controls.Add(new Label { Text = "Hạn TT (YYYY-MM-DD)", Font = HomelyUi.FontBodyBold, Location = new Point(416, 16), AutoSize = true });
        _txtDue.Location = new Point(416, 36);
        _txtDue.Width = 120;

        Controls.Add(new Label { Text = "Ghi chú", Font = HomelyUi.FontBodyBold, Location = new Point(20, 70), AutoSize = true });
        _txtNote.Location = new Point(20, 90);
        _txtNote.Width = 516;

        Controls.Add(new Label { Text = "Thêm khoản mục chi tiết", Font = HomelyUi.FontBodyBold, Location = new Point(20, 126), AutoSize = true });
        _txtDesc.Location = new Point(20, 148);
        _txtDesc.Width = 220;
        _numQty.Location = new Point(248, 148);
        _numQty.Width = 70;
        _numPrice.Location = new Point(326, 148);
        _numPrice.Width = 120;
        var btnAddLine = HomelyUi.MakeOutlineButton("+ Thêm dòng", 88, 28);
        btnAddLine.AutoSize = true;
        btnAddLine.Location = new Point(452, 146);
        btnAddLine.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_txtDesc.Text)) return;
            _lines.Add(("OTHER", _txtDesc.Text.Trim(), _numQty.Value, _numPrice.Value, "lần"));
            _txtDesc.Clear();
            RefreshGrid();
        };

        HomelyUi.StyleGrid(_gridItems, ThemeHelper.AdminBlue);
        _gridItems.Location = new Point(20, 188);
        _gridItems.Size = new Size(516, 220);

        _lblTotal.Location = new Point(20, 420);
        _lblTotal.AutoSize = true;
        _lblTotal.Font = HomelyUi.FontSection;
        _lblTotal.Text = "Tổng cộng: 0đ";

        var btnCreate = HomelyUi.MakePrimaryButton("Tạo hóa đơn", ThemeHelper.AdminBlue, 160, 36);
        btnCreate.AutoSize = true;
        btnCreate.Location = new Point(376, 464);
        btnCreate.Click += async (_, _) =>
        {
            if (_cboRoom.SelectedItem is not InvoiceRoomOptionDto room)
            {
                HomelyUi.ShowError("Chưa chọn phòng.");
                return;
            }
            if (_lines.Count == 0)
            {
                HomelyUi.ShowError("Vui lòng thêm ít nhất 1 khoản mục.");
                return;
            }
            try
            {
                await AdminApi.CreateInvoiceAsync(new
                {
                    room_id = room.RoomId,
                    billing_month = _txtMonth.Text.Trim(),
                    due_date = _txtDue.Text.Trim(),
                    invoice_type = "MONTHLY",
                    note = _txtNote.Text.Trim(),
                    items = _lines.Select(l => new
                    {
                        fee_type = l.FeeType,
                        description = l.Desc,
                        quantity = (double)l.Qty,
                        unit_price = (double)l.Price,
                        unit = l.Unit
                    }).ToList()
                });
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };

        Controls.AddRange(new Control[]
        {
            _cboRoom, _txtMonth, _txtDue, _txtNote, _txtDesc, _numQty, _numPrice,
            btnAddLine, _gridItems, _lblTotal, btnCreate
        });
    }

    private void RefreshGrid()
    {
        _gridItems.DataSource = _lines.Select(l => new
        {
            MoTa = l.Desc,
            SoLuong = l.Qty,
            DonGia = HomelyUi.FormatVnd(l.Price),
            ThanhTien = HomelyUi.FormatVnd(l.Qty * l.Price)
        }).ToList();
        var sum = _lines.Sum(l => l.Qty * l.Price);
        _lblTotal.Text = $"Tổng cộng: {HomelyUi.FormatVnd(sum)}";
    }
}

public sealed class SepayHistoryDialog : Form
{
    public SepayHistoryDialog(ReconciliationResponseDto data)
    {
        Text = "Đối soát giao dịch SePay & Lịch sử thu";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(800, 480);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        var lbl1 = new Label { Text = "Giao dịch Webhook SePay", Font = HomelyUi.FontSection, Location = new Point(16, 12), AutoSize = true };
        var gridSepay = new DataGridView { Location = new Point(16, 40), Size = new Size(764, 175) };
        HomelyUi.StyleGrid(gridSepay, ThemeHelper.AdminBlue);
        gridSepay.DataSource = data.SepayTransactions.Select(x => new
        {
            MaCK = x.PaymentCode ?? "—",
            MaSepay = x.SepayTxId ?? "—",
            HoaDon = x.InvoiceCode ?? "—",
            Phong = x.RoomCode ?? "—",
            SoTien = HomelyUi.FormatVnd(x.TransferAmount),
            TrangThai = x.Status,
            ThoiGian = x.ReceivedAt
        }).ToList();

        var lbl2 = new Label { Text = "Tất cả lượt thanh toán (VietQR / Tiền mặt)", Font = HomelyUi.FontSection, Location = new Point(16, 224), AutoSize = true };
        var gridAttempts = new DataGridView { Location = new Point(16, 252), Size = new Size(764, 170) };
        HomelyUi.StyleGrid(gridAttempts, ThemeHelper.AdminBlue);
        gridAttempts.DataSource = data.PaymentAttempts.Select(x => new
        {
            MaCK = x.Reference,
            HoaDon = x.InvoiceCode,
            Phong = x.RoomCode ?? "—",
            CuDan = x.FullName ?? "—",
            SoTien = HomelyUi.FormatVnd(x.ExpectedAmount),
            TrangThai = x.Status
        }).ToList();

        var btnClose = HomelyUi.MakeOutlineButton("Đóng", 100, 32);
        btnClose.AutoSize = true;
        btnClose.Location = new Point(680, 434);
        btnClose.Click += (_, _) => Close();
        Controls.AddRange(new Control[] { lbl1, gridSepay, lbl2, gridAttempts, btnClose });
    }
}

public sealed class PriceManagementDialog : Form
{
    private readonly DataGridView _grid = new();
    private readonly TextBox _txtCode = new() { PlaceholderText = "VD: ELECTRICITY" };
    private readonly TextBox _txtName = new() { PlaceholderText = "Tên khoản phí" };
    private readonly TextBox _txtUnit = new() { Text = "tháng" };
    private readonly NumericUpDown _numPrice = new() { Minimum = 0, Maximum = 100000000, Increment = 1000 };
    private List<PricingConfigDto> _items = new();

    public PriceManagementDialog()
    {
        Text = "Quản lý bảng giá dịch vụ";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(640, 420);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        HomelyUi.StyleGrid(_grid, ThemeHelper.AdminBlue);
        _grid.Location = new Point(16, 16);
        _grid.Size = new Size(604, 210);
        _grid.SelectionChanged += (_, _) =>
        {
            if (_grid.CurrentRow == null || _grid.CurrentRow.Index < 0 || _grid.CurrentRow.Index >= _items.Count) return;
            var p = _items[_grid.CurrentRow.Index];
            _txtCode.Text = p.FeeCode;
            _txtName.Text = p.FeeName;
            _txtUnit.Text = p.Unit;
            _numPrice.Value = p.UnitPrice;
        };

        Controls.Add(new Label { Text = "Mã phí", Font = HomelyUi.FontBodyBold, Location = new Point(16, 240), AutoSize = true });
        _txtCode.Location = new Point(16, 260); _txtCode.Width = 140;

        Controls.Add(new Label { Text = "Tên khoản phí", Font = HomelyUi.FontBodyBold, Location = new Point(168, 240), AutoSize = true });
        _txtName.Location = new Point(168, 260); _txtName.Width = 190;

        Controls.Add(new Label { Text = "Đơn vị", Font = HomelyUi.FontBodyBold, Location = new Point(370, 240), AutoSize = true });
        _txtUnit.Location = new Point(370, 260); _txtUnit.Width = 90;

        Controls.Add(new Label { Text = "Đơn giá (VNĐ)", Font = HomelyUi.FontBodyBold, Location = new Point(472, 240), AutoSize = true });
        _numPrice.Location = new Point(472, 260); _numPrice.Width = 148;

        var btnSave = HomelyUi.MakePrimaryButton("Lưu bảng giá", ThemeHelper.AdminBlue, 140, 34);
        btnSave.AutoSize = true;
        btnSave.Location = new Point(16, 310);
        btnSave.Click += async (_, _) =>
        {
            try
            {
                await AdminApi.UpsertPricingAsync(new
                {
                    fee_code = _txtCode.Text.Trim(),
                    fee_name = _txtName.Text.Trim(),
                    unit = _txtUnit.Text.Trim(),
                    unit_price = (double)_numPrice.Value
                });
                await LoadAsync();
                HomelyUi.ShowInfo("Đã cập nhật bảng giá.");
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };

        var btnClose = HomelyUi.MakeOutlineButton("Đóng", 90, 34);
        btnClose.AutoSize = true;
        btnClose.Location = new Point(530, 368);
        btnClose.Click += (_, _) => Close();

        Controls.AddRange(new Control[] { _grid, _txtCode, _txtName, _txtUnit, _numPrice, btnSave, btnClose });
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            _items = await AdminApi.ListPricingAsync() ?? new();
            _grid.DataSource = _items.Select(x => new
            {
                Ma = x.FeeCode,
                TenPhi = x.FeeName,
                DonVi = x.Unit,
                DonGia = HomelyUi.FormatVnd(x.UnitPrice)
            }).ToList();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }
}

public sealed class PeriodBillingWizardDialog : Form
{
    private readonly ComboBox _cboRoom = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _txtMonth = new() { Text = DateTime.Now.ToString("yyyy-MM-01") };
    private readonly TextBox _txtDue = new() { Text = DateTime.Now.AddDays(15).ToString("yyyy-MM-dd") };
    private readonly CheckBox _chkRent = new() { Text = "Bao gồm tiền thuê phòng", Checked = true, AutoSize = true };
    private readonly CheckBox _chkMgmt = new() { Text = "Bao gồm phí quản lý & vệ sinh", Checked = true, AutoSize = true };
    private readonly NumericUpDown _numElec = new() { Minimum = 0, Maximum = 10000, Value = 100 };
    private readonly NumericUpDown _numWater = new() { Minimum = 0, Maximum = 1000, Value = 10 };
    private readonly Label _lblPreview = new();
    private readonly Dictionary<string, decimal> _prices = new();

    public PeriodBillingWizardDialog(InvoiceOptionsResponse opts)
    {
        Text = "Quy trình lập hóa đơn theo kỳ";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(460, 440);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        foreach (var p in opts.Pricing) _prices[p.FeeCode] = p.UnitPrice;
        foreach (var r in opts.Rooms) _cboRoom.Items.Add(r);
        if (_cboRoom.Items.Count > 0) _cboRoom.SelectedIndex = 0;

        Controls.Add(new Label { Text = "Chọn căn hộ *", Font = HomelyUi.FontBodyBold, Location = new Point(24, 16), AutoSize = true });
        _cboRoom.Location = new Point(24, 36); _cboRoom.Width = 408;

        Controls.Add(new Label { Text = "Kỳ hóa đơn (YYYY-MM-01)", Font = HomelyUi.FontBodyBold, Location = new Point(24, 72), AutoSize = true });
        _txtMonth.Location = new Point(24, 92); _txtMonth.Width = 196;

        Controls.Add(new Label { Text = "Hạn thanh toán (YYYY-MM-DD)", Font = HomelyUi.FontBodyBold, Location = new Point(236, 72), AutoSize = true });
        _txtDue.Location = new Point(236, 92); _txtDue.Width = 196;

        _chkRent.Location = new Point(24, 132);
        _chkMgmt.Location = new Point(24, 160);

        Controls.Add(new Label { Text = "Số điện tiêu thụ (kWh)", Font = HomelyUi.FontBodyBold, Location = new Point(24, 196), AutoSize = true });
        _numElec.Location = new Point(24, 216); _numElec.Width = 196;

        Controls.Add(new Label { Text = "Số nước tiêu thụ (m3)", Font = HomelyUi.FontBodyBold, Location = new Point(236, 196), AutoSize = true });
        _numWater.Location = new Point(236, 216); _numWater.Width = 196;

        _lblPreview.Location = new Point(24, 260);
        _lblPreview.Size = new Size(408, 92);
        _lblPreview.BackColor = ThemeHelper.AdminBlue.PrimarySoft;
        _lblPreview.Padding = new Padding(10);
        _lblPreview.Font = HomelyUi.FontBodyBold;

        _cboRoom.SelectedIndexChanged += (_, _) => UpdatePreview();
        _chkRent.CheckedChanged += (_, _) => UpdatePreview();
        _chkMgmt.CheckedChanged += (_, _) => UpdatePreview();
        _numElec.ValueChanged += (_, _) => UpdatePreview();
        _numWater.ValueChanged += (_, _) => UpdatePreview();

        var btnIssue = HomelyUi.MakePrimaryButton("Phát hành hóa đơn", ThemeHelper.AdminBlue, 408, 38);
        btnIssue.AutoSize = true;
        btnIssue.MinimumSize = new Size(408, 38);
        btnIssue.Location = new Point(24, 374);
        btnIssue.Click += async (_, _) =>
        {
            if (_cboRoom.SelectedItem is not InvoiceRoomOptionDto room) return;
            try
            {
                await AdminApi.PeriodIssueInvoiceAsync(new
                {
                    room_id = room.RoomId,
                    billing_month = _txtMonth.Text.Trim(),
                    due_date = _txtDue.Text.Trim(),
                    electric_kwh = (double)_numElec.Value,
                    water_m3 = (double)_numWater.Value,
                    include_rent = _chkRent.Checked,
                    include_management = _chkMgmt.Checked
                });
                HomelyUi.ShowInfo("Đã lập & phát hành hóa đơn theo kỳ thành công.");
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };

        Controls.AddRange(new Control[] { _cboRoom, _txtMonth, _txtDue, _chkRent, _chkMgmt, _numElec, _numWater, _lblPreview, btnIssue });
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (_cboRoom.SelectedItem is not InvoiceRoomOptionDto room) return;
        decimal rent = _chkRent.Checked ? room.RentPrice : 0;
        decimal mgmt = _chkMgmt.Checked ? _prices.GetValueOrDefault("MANAGEMENT", 250000m) : 0;
        decimal elec = _numElec.Value * _prices.GetValueOrDefault("ELECTRICITY", 3500m);
        decimal water = _numWater.Value * _prices.GetValueOrDefault("WATER", 15000m);
        decimal total = rent + mgmt + elec + water;
        _lblPreview.Text = $"Dự tính hóa đơn phòng {room.RoomCode}:\r\nTiền phòng: {HomelyUi.FormatVnd(rent)} · Quản lý: {HomelyUi.FormatVnd(mgmt)}\r\nĐiện: {HomelyUi.FormatVnd(elec)} · Nước: {HomelyUi.FormatVnd(water)}\r\nTỔNG CỘNG: {HomelyUi.FormatVnd(total)}";
    }
}

public sealed class RoomDebtsDialog : Form
{
    public RoomDebtsDialog(List<RoomDebtDto> items)
    {
        Text = "Công nợ theo căn hộ";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(520, 360);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        var grid = new DataGridView { Location = new Point(16, 16), Size = new Size(484, 280) };
        HomelyUi.StyleGrid(grid, ThemeHelper.AdminBlue);
        grid.DataSource = items.Select(x => new
        {
            Phong = x.RoomCode,
            SoHoaDonNo = x.UnpaidCount,
            TongCongNo = HomelyUi.FormatVnd(x.Outstanding)
        }).ToList();

        var btnClose = HomelyUi.MakeOutlineButton("Đóng", 90, 32);
        btnClose.AutoSize = true;
        btnClose.Location = new Point(410, 310);
        btnClose.Click += (_, _) => Close();
        Controls.AddRange(new Control[] { grid, btnClose });
    }
}

public sealed class InvoiceAdjustmentDialog : Form
{
    private readonly TextBox _txtNote = new() { Multiline = true, Height = 70 };
    private readonly TextBox _txtDue = new();

    public InvoiceAdjustmentDialog(AdminInvoiceDetailDto inv)
    {
        Text = $"Điều chỉnh / hủy hóa đơn {inv.InvoiceCode}";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(440, 310);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        Controls.Add(new Label { Text = $"Hóa đơn {inv.InvoiceCode} — Phòng {inv.RoomCode} ({HomelyUi.FormatVnd(inv.TotalAmount)})", Font = HomelyUi.FontBodyBold, Location = new Point(20, 18), AutoSize = true });
        Controls.Add(new Label { Text = "Hạn thanh toán (YYYY-MM-DD)", Font = HomelyUi.FontBodyBold, Location = new Point(20, 52), AutoSize = true });
        _txtDue.Location = new Point(20, 74); _txtDue.Width = 396; _txtDue.Text = inv.DueDate;

        Controls.Add(new Label { Text = "Ghi chú hóa đơn", Font = HomelyUi.FontBodyBold, Location = new Point(20, 112), AutoSize = true });
        _txtNote.Location = new Point(20, 134); _txtNote.Width = 396; _txtNote.Text = inv.Note ?? "";

        var btnSave = HomelyUi.MakePrimaryButton("Lưu điều chỉnh", ThemeHelper.AdminBlue, 130, 34);
        var btnCash = HomelyUi.MakeOutlineButton("Thu tiền mặt", 120, 34);
        var btnCancel = HomelyUi.MakeDangerOutlineButton("Hủy hóa đơn", 120, 34);
        foreach (Button b in new[] { btnSave, btnCash, btnCancel }) b.AutoSize = true;

        btnSave.Location = new Point(20, 232);
        btnCash.Location = new Point(158, 232);
        btnCancel.Location = new Point(290, 232);

        btnSave.Click += async (_, _) =>
        {
            try
            {
                await AdminApi.UpdateInvoiceAsync(inv.InvoiceId, new { due_date = _txtDue.Text.Trim(), note = _txtNote.Text.Trim() });
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        btnCash.Click += async (_, _) =>
        {
            if (!HomelyUi.Confirm($"Xác nhận đã thu tiền mặt {HomelyUi.FormatVnd(inv.RemainingAmount)}?")) return;
            try
            {
                await AdminApi.MarkInvoicePaidCashAsync(inv.InvoiceId);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        btnCancel.Click += async (_, _) =>
        {
            if (!HomelyUi.Confirm($"Xác nhận hủy hóa đơn {inv.InvoiceCode}?")) return;
            try
            {
                await AdminApi.CancelInvoiceAsync(inv.InvoiceId);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };

        Controls.AddRange(new Control[] { _txtDue, _txtNote, btnSave, btnCash, btnCancel });
    }
}

public sealed class ChangePasswordDialog : Form
{
    private readonly TextBox _txtCurrent = new() { UseSystemPasswordChar = true };
    private readonly TextBox _txtNew = new() { UseSystemPasswordChar = true };
    private readonly TextBox _txtConfirm = new() { UseSystemPasswordChar = true };

    public ChangePasswordDialog()
    {
        Text = "Đổi mật khẩu";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(380, 280);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        Controls.Add(new Label { Text = "Mật khẩu hiện tại", Font = HomelyUi.FontBodyBold, Location = new Point(24, 20), AutoSize = true });
        _txtCurrent.Location = new Point(24, 42);
        _txtCurrent.Width = 328;

        Controls.Add(new Label { Text = "Mật khẩu mới (>= 6 ký tự)", Font = HomelyUi.FontBodyBold, Location = new Point(24, 80), AutoSize = true });
        _txtNew.Location = new Point(24, 102);
        _txtNew.Width = 328;

        Controls.Add(new Label { Text = "Nhập lại mật khẩu mới", Font = HomelyUi.FontBodyBold, Location = new Point(24, 140), AutoSize = true });
        _txtConfirm.Location = new Point(24, 162);
        _txtConfirm.Width = 328;

        var btnSave = HomelyUi.MakePrimaryButton("Cập nhật mật khẩu", ThemeHelper.AdminBlue, 328, 36);
        btnSave.Location = new Point(24, 214);
        btnSave.Click += async (_, _) =>
        {
            if (_txtNew.Text != _txtConfirm.Text)
            {
                HomelyUi.ShowError("Mật khẩu xác nhận không khớp.");
                return;
            }
            try
            {
                await AdminApi.ChangePasswordAsync(_txtCurrent.Text, _txtNew.Text);
                HomelyUi.ShowInfo("Đổi mật khẩu thành công.");
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        Controls.AddRange(new Control[] { _txtCurrent, _txtNew, _txtConfirm, btnSave });
    }
}

public sealed class UserEditDialog : Form
{
    private readonly TextBox _txtFullName = new();
    private readonly TextBox _txtEmail = new();
    private readonly TextBox _txtPassword = new() { UseSystemPasswordChar = true, Text = "Password@123" };
    private readonly TextBox _txtPhone = new();
    private readonly TextBox _txtCccd = new();
    private readonly TextBox _txtDob = new() { PlaceholderText = "YYYY-MM-DD (VD: 1999-08-20)" };
    private readonly ComboBox _cboGender = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _txtAddress = new();
    private readonly long? _userId;

    public UserEditDialog(AdminUserDto? existing = null)
    {
        _userId = existing?.UserId;
        Text = existing == null ? "Tạo tài khoản cư dân mới" : $"Chỉnh sửa hồ sơ: {existing.FullName}";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(430, existing == null ? 510 : 460);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        _cboGender.Items.AddRange(new object[] { "", "MALE", "FEMALE", "OTHER" });
        _cboGender.SelectedIndex = 0;

        int y = 16;
        AddRow("Họ và tên *", _txtFullName, ref y);
        AddRow("Email *", _txtEmail, ref y);
        if (existing == null)
            AddRow("Mật khẩu (>= 6 ký tự) *", _txtPassword, ref y);
        AddRow("Số điện thoại", _txtPhone, ref y);
        AddRow("Số CCCD", _txtCccd, ref y);
        AddRow("Ngày sinh (YYYY-MM-DD)", _txtDob, ref y);
        AddRow("Giới tính", _cboGender, ref y);
        AddRow("Địa chỉ", _txtAddress, ref y);

        if (existing != null)
        {
            _txtFullName.Text = existing.FullName;
            _txtEmail.Text = existing.Email ?? string.Empty;
            _txtPhone.Text = existing.Phone ?? string.Empty;
            _txtCccd.Text = existing.Cccd ?? string.Empty;
            _txtDob.Text = existing.DateOfBirth ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(existing.Gender))
                _cboGender.SelectedItem = existing.Gender;
            _txtAddress.Text = existing.Address ?? string.Empty;
        }

        var btnSave = HomelyUi.MakePrimaryButton(existing == null ? "Tạo tài khoản" : "Lưu thay đổi", ThemeHelper.AdminBlue, 370, 36);
        btnSave.Location = new Point(28, y + 8);
        btnSave.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_txtFullName.Text) || string.IsNullOrWhiteSpace(_txtEmail.Text))
            {
                HomelyUi.ShowError("Vui lòng nhập đầy đủ họ tên và email.");
                return;
            }
            btnSave.Enabled = false;
            try
            {
                var dob = string.IsNullOrWhiteSpace(_txtDob.Text) ? null : _txtDob.Text.Trim();
                var gender = string.IsNullOrWhiteSpace(_cboGender.SelectedItem?.ToString()) ? null : _cboGender.SelectedItem?.ToString();
                if (_userId == null)
                {
                    await AdminApi.CreateUserAsync(new
                    {
                        full_name = _txtFullName.Text.Trim(),
                        email = _txtEmail.Text.Trim(),
                        password = _txtPassword.Text,
                        phone = string.IsNullOrWhiteSpace(_txtPhone.Text) ? null : _txtPhone.Text.Trim(),
                        cccd = string.IsNullOrWhiteSpace(_txtCccd.Text) ? null : _txtCccd.Text.Trim(),
                        date_of_birth = dob,
                        gender,
                        address = string.IsNullOrWhiteSpace(_txtAddress.Text) ? null : _txtAddress.Text.Trim()
                    });
                }
                else
                {
                    await AdminApi.UpdateUserAsync(_userId.Value, new
                    {
                        full_name = _txtFullName.Text.Trim(),
                        email = _txtEmail.Text.Trim(),
                        phone = string.IsNullOrWhiteSpace(_txtPhone.Text) ? null : _txtPhone.Text.Trim(),
                        cccd = string.IsNullOrWhiteSpace(_txtCccd.Text) ? null : _txtCccd.Text.Trim(),
                        date_of_birth = dob,
                        gender,
                        address = string.IsNullOrWhiteSpace(_txtAddress.Text) ? null : _txtAddress.Text.Trim()
                    });
                }
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
            finally { btnSave.Enabled = true; }
        };
        Controls.Add(btnSave);
    }

    private void AddRow(string label, Control ctrl, ref int y)
    {
        Controls.Add(new Label { Text = label, Font = HomelyUi.FontBodyBold, Location = new Point(28, y), AutoSize = true });
        ctrl.Location = new Point(28, y + 19);
        ctrl.Width = 370;
        Controls.Add(ctrl);
        y += 50;
    }
}
