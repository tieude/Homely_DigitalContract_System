using Homely.Client.Admin.Popups;
using Homely.Client.Shared.UI;
using Homely.Client.User.Api;
using Homely.Client.User.Dtos;

namespace Homely.Client.User.Popups;

/// <summary>Popup Cư dân đăng ký dịch vụ tùy chọn mới (#16A34A).</summary>
public sealed class UserSubscribeServicePopup : Form
{
    private readonly List<UserAvailableServiceDto> _services;
    private readonly ComboBox _cboService = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = HomelyUi.FontBody };
    private readonly Label _lblQty = new() { Text = "Số lượng *", AutoSize = true, Font = HomelyUi.FontBodyBold, ForeColor = ThemeHelper.TextPrimary, UseMnemonic = false };
    private readonly NumericUpDown _numQty = new() { Minimum = 1, Maximum = 10, Value = 1, Font = HomelyUi.FontBody };
    private readonly NumericUpDown _numDuration = new() { Minimum = 1, Maximum = 365, Value = 1, Font = HomelyUi.FontBody };
    private readonly Label _lblDurationCaption = new() { AutoSize = true, Font = HomelyUi.FontBodyBold, ForeColor = ThemeHelper.TextPrimary, UseMnemonic = false };
    private readonly Label _lblPlate = new() { Text = "Biển số xe *", AutoSize = true, Font = HomelyUi.FontBodyBold, ForeColor = ThemeHelper.TextPrimary, UseMnemonic = false };
    private readonly TextBox _txtPlate = new() { MaxLength = 20, PlaceholderText = "VD: 59A1-12345", Font = HomelyUi.FontBody };
    private readonly DateTimePicker _dtpStart = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy HH:mm", Font = HomelyUi.FontBody };
    private readonly Label _lblInfo;
    private readonly Label _lblCalc;
    private readonly Button _btnSubmit;

    public UserSubscribeServicePopup(List<UserAvailableServiceDto> available, long? preselectServiceId = null)
    {
        _services = available
            .Where(s => !s.IsMetered && s.RequiresSubscription && !string.Equals(s.ServiceType, "Fixed", StringComparison.OrdinalIgnoreCase) && s.IsSubscribed == 0 && s.AvailableSlots > 0)
            .ToList();

        Text = "Đăng ký dịch vụ tùy chọn mới";
        Size = new Size(560, 610);
        MinimumSize = new Size(500, 520);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeHelper.PageBg;
        ShowInTaskbar = false;

        _dtpStart.Value = DateTime.Now.AddDays(1).Date.AddHours(8);

        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 18, 16, 14) };
        var tbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        foreach (var s in _services)
        {
            var slotText = s.AvailableSlots >= 900 ? string.Empty : $" (Còn {s.AvailableSlots} chỗ)";
            _cboService.Items.Add($"{s.ServiceName} — {HomelyUi.FormatVnd(s.UnitPrice)}/{s.BillingUnit}{slotText}");
        }

        ServiceUiHelper.AddField(tbl, "Chọn dịch vụ tùy chọn *", _cboService);

        _lblInfo = ServiceUiHelper.MakeLabel("—", HomelyUi.FontBody, ThemeHelper.TextMuted);
        _lblInfo.MaximumSize = new Size(480, 0);
        _lblInfo.Margin = new Padding(0, 0, 0, 10);
        tbl.RowCount++;
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.Controls.Add(_lblInfo, 0, tbl.RowCount - 1);

        // Số lượng (ẩn/hiện động theo cho_phep_chon_so_luong)
        tbl.RowCount += 2;
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _lblQty.Margin = new Padding(0, 0, 0, 4);
        _numQty.Dock = DockStyle.Fill;
        _numQty.Margin = new Padding(0, 0, 0, 10);
        tbl.Controls.Add(_lblQty, 0, tbl.RowCount - 2);
        tbl.Controls.Add(_numQty, 0, tbl.RowCount - 1);

        // Thời lượng + đơn vị động
        tbl.RowCount += 2;
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _lblDurationCaption.Text = "Thời lượng sử dụng (Tháng) *";
        _lblDurationCaption.Margin = new Padding(0, 0, 0, 4);
        _numDuration.Dock = DockStyle.Fill;
        _numDuration.Margin = new Padding(0, 0, 0, 10);
        tbl.Controls.Add(_lblDurationCaption, 0, tbl.RowCount - 2);
        tbl.Controls.Add(_numDuration, 0, tbl.RowCount - 1);

        // Biển số xe (ẩn/hiện động)
        tbl.RowCount += 2;
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _lblPlate.Margin = new Padding(0, 0, 0, 4);
        _txtPlate.Dock = DockStyle.Fill;
        _txtPlate.Margin = new Padding(0, 0, 0, 10);
        tbl.Controls.Add(_lblPlate, 0, tbl.RowCount - 2);
        tbl.Controls.Add(_txtPlate, 0, tbl.RowCount - 1);

        ServiceUiHelper.AddField(tbl, "Thời gian bắt đầu sử dụng (Ngày & Giờ) *", _dtpStart);

        _lblCalc = ServiceUiHelper.MakeLabel("—", HomelyUi.FontBodyBold, ThemeHelper.UserGreen.Primary);
        _lblCalc.MaximumSize = new Size(480, 0);
        _lblCalc.Margin = new Padding(0, 4, 0, 8);
        tbl.RowCount++;
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.Controls.Add(_lblCalc, 0, tbl.RowCount - 1);

        body.Controls.Add(tbl);

        var footer = ServiceUiHelper.MakeFooter(out var flow);
        _btnSubmit = ServiceUiHelper.MakePrimaryBtn("Xác nhận & Tạo hóa đơn", ThemeHelper.UserGreen);
        var btnClose = ServiceUiHelper.MakeOutlineBtn("Đóng");
        btnClose.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _btnSubmit.Click += async (_, _) => await SubmitAsync();
        flow.Controls.Add(_btnSubmit);
        flow.Controls.Add(btnClose);

        // Header xanh lá có wrap text tránh cắt/đè chữ
        var header = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = ThemeHelper.UserGreen.Primary, Padding = new Padding(20, 12, 20, 10) };
        var hTitle = new Label { Text = "Đăng ký dịch vụ tùy chọn mới", Font = new Font("Segoe UI", 13.5F, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, UseMnemonic = false, Location = new Point(20, 10) };
        var hSub = new Label { Text = "Chọn dịch vụ, thời gian bắt đầu & thời lượng. Hệ thống tự tạo hóa đơn cần thanh toán trước giờ bắt đầu.", Font = HomelyUi.FontSubtitle, ForeColor = Color.FromArgb(235, 250, 240), AutoSize = true, MaximumSize = new Size(500, 0), UseMnemonic = false, Location = new Point(20, 38) };
        header.Controls.AddRange(new Control[] { hTitle, hSub });

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(header);

        _cboService.SelectedIndexChanged += (_, _) => OnServiceChanged();
        _numQty.ValueChanged += (_, _) => UpdateCalculation();
        _numDuration.ValueChanged += (_, _) => UpdateCalculation();
        _dtpStart.ValueChanged += (_, _) => UpdateCalculation();

        if (_cboService.Items.Count > 0)
        {
            int preIdx = preselectServiceId.HasValue ? _services.FindIndex(s => s.ServiceId == preselectServiceId.Value) : -1;
            _cboService.SelectedIndex = preIdx >= 0 ? preIdx : 0;
        }
        else
        {
            _lblInfo.Text = "Bạn đã đăng ký tất cả dịch vụ tùy chọn khả dụng hoặc chưa có dịch vụ mới.";
            _lblPlate.Visible = false;
            _txtPlate.Visible = false;
            _btnSubmit.Enabled = false;
        }
    }

    private void OnServiceChanged()
    {
        if (_cboService.SelectedIndex < 0 || _cboService.SelectedIndex >= _services.Count) return;
        var s = _services[_cboService.SelectedIndex];
        bool isParking = s.RequiresVehiclePlate || string.Equals(s.Category, "PARKING", StringComparison.OrdinalIgnoreCase);

        _lblQty.Visible = s.ChoPhepChonSoLuong;
        _numQty.Visible = s.ChoPhepChonSoLuong;
        if (!s.ChoPhepChonSoLuong) _numQty.Value = 1;

        _lblPlate.Visible = isParking;
        _txtPlate.Visible = isParking;
        if (!isParking) _txtPlate.Clear();

        _lblDurationCaption.Text = $"Thời lượng sử dụng ({s.BillingUnit}) *";
        var slotInfo = s.AvailableSlots >= 900 ? string.Empty : $"  |  Còn {s.AvailableSlots} chỗ";
        _lblInfo.Text = $"Mô tả: {s.Description ?? "Dịch vụ tiện ích tòa nhà"}\nĐơn giá: {HomelyUi.FormatVnd(s.UnitPrice)} / {s.BillingUnit}{slotInfo}";
        UpdateCalculation();
    }

    private void UpdateCalculation()
    {
        if (_cboService.SelectedIndex < 0 || _cboService.SelectedIndex >= _services.Count) return;
        var s = _services[_cboService.SelectedIndex];
        int dur = (int)_numDuration.Value;
        int qty = s.ChoPhepChonSoLuong ? (int)_numQty.Value : 1;
        DateTime start = _dtpStart.Value;
        DateTime end = s.BillingUnit switch
        {
            "Ngày" => start.AddDays(dur),
            "Năm" => start.AddYears(dur),
            _ => start.AddMonths(dur)
        };
        decimal total = s.UnitPrice * dur * qty;
        var qtySuffix = s.ChoPhepChonSoLuong ? $" × {qty}" : string.Empty;
        _lblCalc.Text =
            $"Thời gian kết thúc dự kiến: {end:dd/MM/yyyy HH:mm}\n" +
            $"Hạn chót thanh toán: Trước {start:dd/MM/yyyy HH:mm}\n" +
            $"Tổng tiền cần đóng: {HomelyUi.FormatVnd(total)} ({dur} {s.BillingUnit}{qtySuffix})";
    }

    private async Task SubmitAsync()
    {
        if (_cboService.SelectedIndex < 0 || _cboService.SelectedIndex >= _services.Count) return;
        var s = _services[_cboService.SelectedIndex];
        bool isParking = s.RequiresVehiclePlate || string.Equals(s.Category, "PARKING", StringComparison.OrdinalIgnoreCase);

        string? plate = null;
        if (isParking)
        {
            plate = _txtPlate.Text.Trim().ToUpperInvariant();
            if (plate.Length < 5 || plate.Length > 15)
            {
                HomelyUi.ShowError("Vui lòng nhập biển số xe hợp lệ (5–15 ký tự, VD: 59A1-12345).");
                _txtPlate.Focus();
                return;
            }
        }

        _btnSubmit.Enabled = false;
        try
        {
            int qty = s.ChoPhepChonSoLuong ? (int)_numQty.Value : 1;
            await UserApi.SubscribeServiceAsync(
                s.ServiceId,
                qty,
                (int)_numDuration.Value,
                plate,
                _dtpStart.Value.ToString("yyyy-MM-ddTHH:mm:ss"));
            HomelyUi.ShowInfo($"Đã đăng ký \"{s.ServiceName}\" (Chờ thanh toán). Vui lòng thanh toán hóa đơn trước {_dtpStart.Value:dd/MM/yyyy HH:mm}.");
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        finally { if (!IsDisposed) _btnSubmit.Enabled = true; }
    }
}

/// <summary>Popup xem lịch sử chỉ số điện / nước theo từng kỳ tại căn hộ của cư dân (#16A34A).</summary>
public sealed class UserMeterHistoryPopup : Form
{
    private readonly DataGridView _grid = new();

    public UserMeterHistoryPopup()
    {
        Text = "Lịch sử chỉ số sử dụng điện / nước";
        Size = new Size(780, 480);
        MinimumSize = new Size(640, 380);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeHelper.PageBg;
        ShowInTaskbar = false;

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16) };
        HomelyUi.StyleGrid(_grid, ThemeHelper.UserGreen);
        _grid.Dock = DockStyle.Fill;
        body.Controls.Add(_grid);

        var footer = ServiceUiHelper.MakeFooter(out var flow);
        var btnClose = ServiceUiHelper.MakeOutlineBtn("Đóng");
        btnClose.Click += (_, _) => Close();
        flow.Controls.Add(btnClose);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(ServiceUiHelper.MakeHeader("Lịch sử chỉ số điện / nước", "Theo dõi chỉ số cũ, chỉ số mới, sản lượng tiêu thụ và thành tiền theo từng kỳ.", ThemeHelper.UserGreen));

        Load += async (_, _) =>
        {
            try
            {
                var items = await UserApi.ListMyMeterReadingsAsync() ?? new();
                _grid.DataSource = items.Select(x => new
                {
                    Ky = x.PeriodLabel,
                    Phong = x.RoomCode,
                    DichVu = x.ServiceName,
                    ChiSoCu = x.PreviousIndex,
                    ChiSoMoi = x.CurrentIndex,
                    SanLuong = $"{x.UsageAmount:0.##} {x.Unit}",
                    DonGia = HomelyUi.FormatVnd(x.UnitPrice),
                    ThanhTien = HomelyUi.FormatVnd(x.TotalAmount)
                }).ToList();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
    }
}
