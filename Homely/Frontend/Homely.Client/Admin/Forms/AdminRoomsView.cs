using Homely.Client.Admin.Api;
using Homely.Client.Admin.Dtos;
using Homely.Client.Admin.Popups;
using Homely.Client.Shared.UI;

namespace Homely.Client.Admin.Forms;

public sealed class AdminRoomsView : UserControl
{
    private readonly Label _lblTotal;
    private readonly Label _lblAvail;
    private readonly Label _lblReg;
    private readonly Label _lblMaint;

    private readonly ComboBox _cboBlock = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly ComboBox _cboFloor = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly ComboBox _cboStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 135 };
    private readonly TextBox _txtSearch = new() { Width = 190, PlaceholderText = "Mã phòng, tên phòng..." };
    private readonly DataGridView _grid = new();
    private readonly Label _lblPaging = new();
    private readonly Button _btnPrev = HomelyUi.MakeOutlineButton("< Trước", 82, 30);
    private readonly Button _btnNext = HomelyUi.MakeOutlineButton("Sau >", 82, 30);

    // Right Detail Panel
    private readonly Label _lblDetTitle = new();
    private readonly Label _lblDetName = new();
    private readonly Label _lblDetBlockFloor = new();
    private readonly Label _lblDetArea = new();
    private readonly Label _lblDetPrice = new();
    private readonly Label _lblDetMaxOcc = new();
    private readonly Label _lblDetStatus = new();
    private readonly Label _lblDetAmenities = new();
    private readonly Label _lblDetDesc = new();

    private List<RoomDto> _items = new();
    private List<int> _floors = new();
    private int _page = 1;
    private const int PageSize = 15;
    private long _total;

    public AdminRoomsView()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 94));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 114));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // 1. Header + 5 Action Buttons
        var header = new Panel { Dock = DockStyle.Fill };
        header.Controls.Add(new Label { Text = "Quản lý phòng ở", Font = HomelyUi.FontTitle, ForeColor = ThemeHelper.TextPrimary, Location = new Point(0, 0), AutoSize = true });
        header.Controls.Add(new Label { Text = "Quản lý danh sách phòng, giá thuê, trạng thái và cư dân đang ở.", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Location = new Point(0, 30), AutoSize = true });

        var toolbar = new FlowLayoutPanel { Location = new Point(0, 54), Size = new Size(980, 36), WrapContents = false };
        var btnAdd = HomelyUi.MakePrimaryButton("+ Thêm phòng", ThemeHelper.AdminBlue, 125, 32);
        var btnEdit = HomelyUi.MakeOutlineButton("Sửa thông tin", 115, 32);
        var btnStatus = HomelyUi.MakeOutlineButton("Đổi trạng thái", 115, 32);
        var btnResidents = HomelyUi.MakeOutlineButton("Xem cư dân", 110, 32);
        var btnDelete = HomelyUi.MakeDangerOutlineButton("Xóa phòng", 105, 32);

        foreach (Button b in new[] { btnAdd, btnEdit, btnStatus, btnResidents, btnDelete })
        {
            b.AutoSize = true;
            b.Padding = new Padding(8, 0, 8, 0);
        }
        toolbar.Controls.AddRange(new Control[] { btnAdd, btnEdit, btnStatus, btnResidents, btnDelete });
        header.Controls.Add(toolbar);

        // 2. KPI Row
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Padding = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Tổng số phòng", out _lblTotal, "Toàn tòa nhà", ThemeHelper.AdminBlue, true), 0, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Phòng trống", out _lblAvail, "Sẵn sàng cho thuê", ThemeHelper.AdminBlue), 1, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Đã đăng ký", out _lblReg, "Đang có cư dân", ThemeHelper.AdminBlue), 2, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Bảo trì", out _lblMaint, "Tạm ngừng", ThemeHelper.AdminBlue), 3, 0);

        // 3. Split Workspace: Left 62% table + Right 38% room details
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));

        var leftCard = HomelyUi.MakeCardPanel(new Padding(14));
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 10, 0);

        var leftTop = new Panel { Dock = DockStyle.Top, Height = 76 };
        var lblTitle = new Label { Text = "Danh sách phòng ở", Font = HomelyUi.FontSection, Location = new Point(0, 2), AutoSize = true };
        var btnReload = HomelyUi.MakeOutlineButton("Tải lại", 76, 28);
        btnReload.AutoSize = true;
        btnReload.Location = new Point(156, 0);

        var filterFlow = new FlowLayoutPanel { Location = new Point(0, 36), Size = new Size(780, 36), WrapContents = false };
        _cboStatus.Items.AddRange(new object[] { "Trạng thái: Tất cả", "AVAILABLE", "REGISTERED", "MAINTENANCE" });
        _cboStatus.SelectedIndex = 0;
        var btnSearch = HomelyUi.MakePrimaryButton("Tìm", ThemeHelper.AdminBlue, 68, 28);
        var btnClearFilter = HomelyUi.MakeOutlineButton("Xóa lọc", 78, 28);
        btnSearch.AutoSize = true;
        btnClearFilter.AutoSize = true;
        filterFlow.Controls.AddRange(new Control[] { _cboBlock, _cboFloor, _cboStatus, _txtSearch, btnSearch, btnClearFilter });
        leftTop.Controls.AddRange(new Control[] { lblTitle, btnReload, filterFlow });

        HomelyUi.StyleGrid(_grid, ThemeHelper.AdminBlue);
        _grid.Dock = DockStyle.Fill;
        _grid.SelectionChanged += (_, _) => BindDetail();

        var leftBottom = new Panel { Dock = DockStyle.Bottom, Height = 38, Padding = new Padding(0, 6, 0, 0) };
        _btnPrev.AutoSize = true;
        _btnNext.AutoSize = true;
        _btnPrev.Location = new Point(0, 6);
        _btnNext.Location = new Point(92, 6);
        _lblPaging.Location = new Point(186, 12);
        _lblPaging.AutoSize = true;
        _lblPaging.Font = HomelyUi.FontSubtitle;
        _lblPaging.ForeColor = ThemeHelper.TextMuted;
        leftBottom.Controls.AddRange(new Control[] { _btnPrev, _btnNext, _lblPaging });

        leftCard.Controls.Add(_grid);
        leftCard.Controls.Add(leftBottom);
        leftCard.Controls.Add(leftTop);

        // Right Detail Card
        var rightCard = HomelyUi.MakeCardPanel(new Padding(16));
        rightCard.Dock = DockStyle.Fill;
        rightCard.AutoScroll = true;

        _lblDetTitle.Text = "Chi tiết phòng";
        _lblDetTitle.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
        _lblDetTitle.Location = new Point(16, 14);
        _lblDetTitle.AutoSize = true;

        int y = 50;
        AddDetailRow(rightCard, "Tên phòng", _lblDetName, ref y);
        AddDetailRow(rightCard, "Tòa / Tầng", _lblDetBlockFloor, ref y);
        AddDetailRow(rightCard, "Diện tích", _lblDetArea, ref y);
        AddDetailRow(rightCard, "Giá thuê", _lblDetPrice, ref y);
        AddDetailRow(rightCard, "Số người tối đa", _lblDetMaxOcc, ref y);
        AddDetailRow(rightCard, "Trạng thái", _lblDetStatus, ref y);
        AddDetailRow(rightCard, "Tiện ích", _lblDetAmenities, ref y);
        AddDetailRow(rightCard, "Mô tả", _lblDetDesc, ref y);

        rightCard.Controls.Add(_lblDetTitle);

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightCard, 1, 0);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(kpiRow, 0, 1);
        layout.Controls.Add(split, 0, 2);
        Controls.Add(layout);

        // Events
        btnReload.Click += async (_, _) => await LoadDataAsync();
        btnSearch.Click += async (_, _) => { _page = 1; await LoadDataAsync(); };
        btnClearFilter.Click += async (_, _) =>
        {
            if (_cboBlock.Items.Count > 0) _cboBlock.SelectedIndex = 0;
            if (_cboFloor.Items.Count > 0) _cboFloor.SelectedIndex = 0;
            _cboStatus.SelectedIndex = 0;
            _txtSearch.Clear();
            _page = 1;
            await LoadDataAsync();
        };
        _btnPrev.Click += async (_, _) => { if (_page > 1) { _page--; await LoadDataAsync(); } };
        _btnNext.Click += async (_, _) => { if (_page * PageSize < _total) { _page++; await LoadDataAsync(); } };

        btnAdd.Click += async (_, _) =>
        {
            using var dlg = new RoomEditDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                await LoadFiltersAsync();
                await LoadDataAsync();
            }
        };
        btnEdit.Click += async (_, _) =>
        {
            var sel = SelectedRoom();
            if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 phòng."); return; }
            using var dlg = new RoomEditDialog(sel);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadDataAsync();
        };
        btnStatus.Click += async (_, _) =>
        {
            var sel = SelectedRoom();
            if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 phòng."); return; }
            using var dlg = new RoomStatusDialog(sel);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadDataAsync();
        };
        btnResidents.Click += async (_, _) =>
        {
            var sel = SelectedRoom();
            if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 phòng."); return; }
            try
            {
                var data = await AdminApi.GetRoomResidentsAsync(sel.RoomId);
                if (data == null) return;
                using var dlg = new RoomResidentsDialog(sel.RoomCode, data);
                dlg.ShowDialog(this);
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        btnDelete.Click += async (_, _) =>
        {
            var sel = SelectedRoom();
            if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 phòng."); return; }
            if (!HomelyUi.Confirm($"Xác nhận xóa phòng {sel.RoomCode}?")) return;
            try
            {
                await AdminApi.DeleteRoomAsync(sel.RoomId);
                await LoadDataAsync();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };

        Load += async (_, _) =>
        {
            await LoadFiltersAsync();
            await LoadDataAsync();
        };
    }

    private static void AddDetailRow(Control parent, string caption, Label valLabel, ref int y)
    {
        parent.Controls.Add(new Label { Text = caption, Font = new Font("Segoe UI", 8.5F), ForeColor = ThemeHelper.TextMuted, Location = new Point(16, y), AutoSize = true });
        valLabel.Location = new Point(16, y + 17);
        valLabel.MaximumSize = new Size(340, 0);
        valLabel.AutoSize = true;
        valLabel.Font = HomelyUi.FontBodyBold;
        valLabel.Text = "—";
        parent.Controls.Add(valLabel);
        y += 44;
    }

    private RoomDto? SelectedRoom()
    {
        if (_grid.CurrentRow == null || _grid.CurrentRow.Index < 0 || _grid.CurrentRow.Index >= _items.Count) return null;
        return _items[_grid.CurrentRow.Index];
    }

    private void BindDetail()
    {
        var r = SelectedRoom();
        if (r == null)
        {
            _lblDetTitle.Text = "Chi tiết phòng";
            _lblDetName.Text = _lblDetBlockFloor.Text = _lblDetArea.Text = _lblDetPrice.Text = _lblDetMaxOcc.Text = _lblDetStatus.Text = _lblDetAmenities.Text = _lblDetDesc.Text = "—";
            return;
        }
        _lblDetTitle.Text = $"Chi tiết phòng: {r.RoomCode}";
        _lblDetName.Text = string.IsNullOrWhiteSpace(r.RoomName) ? $"Phòng {r.RoomCode}" : r.RoomName;
        _lblDetBlockFloor.Text = $"Tòa {r.BuildingBlock} — Tầng {r.FloorNo}";
        _lblDetArea.Text = $"{r.AreaM2:N0} m2";
        _lblDetPrice.Text = $"{HomelyUi.FormatVnd(r.RentPrice)}/tháng";
        _lblDetMaxOcc.Text = $"{r.MaxOccupants} người";
        _lblDetStatus.Text = FormatRoomStatus(r.Status);
        _lblDetAmenities.Text = string.IsNullOrWhiteSpace(r.Amenities) ? "—" : r.Amenities;
        _lblDetDesc.Text = string.IsNullOrWhiteSpace(r.Description) ? "—" : r.Description;
    }

    private static string FormatRoomStatus(string status) => status switch
    {
        "AVAILABLE" => "Trống",
        "REGISTERED" => "Đã đăng ký",
        "MAINTENANCE" => "Bảo trì",
        _ => status
    };

    private async Task LoadFiltersAsync()
    {
        try
        {
            var f = await AdminApi.GetRoomFiltersAsync();
            _cboBlock.Items.Clear();
            _cboBlock.Items.Add("Tòa: Tất cả");
            if (f != null)
            {
                foreach (var b in f.BuildingBlocks) _cboBlock.Items.Add(b);
            }
            _cboBlock.SelectedIndex = 0;

            _floors = f?.Floors ?? new();
            _cboFloor.Items.Clear();
            _cboFloor.Items.Add("Tầng: Tất cả");
            foreach (var fl in _floors) _cboFloor.Items.Add($"Tầng {fl}");
            _cboFloor.SelectedIndex = 0;
        }
        catch { }
    }

    private async Task LoadDataAsync()
    {
        try
        {
            var stats = await AdminApi.GetRoomStatsAsync();
            if (stats != null)
            {
                _lblTotal.Text = stats.TotalRooms.ToString();
                _lblAvail.Text = stats.AvailableRooms.ToString();
                _lblReg.Text = stats.RegisteredRooms.ToString();
                _lblMaint.Text = stats.MaintenanceRooms.ToString();
            }

            string? block = _cboBlock.SelectedIndex <= 0 ? null : _cboBlock.SelectedItem?.ToString();
            int? floor = _cboFloor.SelectedIndex <= 0 || _cboFloor.SelectedIndex - 1 >= _floors.Count ? null : _floors[_cboFloor.SelectedIndex - 1];
            string? st = _cboStatus.SelectedIndex <= 0 ? null : _cboStatus.SelectedItem?.ToString();

            var res = await AdminApi.ListRoomsAsync(block, floor, st, _txtSearch.Text.Trim(), _page, PageSize);
            _items = res?.Items ?? new();
            _total = res?.Total ?? 0;

            _grid.DataSource = _items.Select(r => new
            {
                MaPhong = r.RoomCode,
                TenPhong = r.RoomName ?? $"Phòng {r.RoomCode}",
                Toa = r.BuildingBlock,
                Tang = r.FloorNo,
                DienTich = $"{r.AreaM2:N0} m2",
                GiaThue = HomelyUi.FormatVnd(r.RentPrice),
                TrangThai = FormatRoomStatus(r.Status)
            }).ToList();

            _lblPaging.Text = $"Trang {_page} — {_items.Count}/{_total} bản ghi";
            _btnPrev.Enabled = _page > 1;
            _btnNext.Enabled = _page * PageSize < _total;

            BindDetail();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }
}
