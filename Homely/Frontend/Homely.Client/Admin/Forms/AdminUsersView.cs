using Homely.Client.Admin.Api;
using Homely.Client.Admin.Dtos;
using Homely.Client.Admin.Popups;
using Homely.Client.Shared.UI;

namespace Homely.Client.Admin.Forms;

public sealed class AdminUsersView : UserControl
{
    private readonly Label _lblTotal;
    private readonly Label _lblActive;
    private readonly Label _lblLocked;
    private readonly Label _lblMonth;

    private readonly Button _btnDeletedMode;
    private readonly Button _btnRestore;
    private readonly ComboBox _cboRoom = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly ComboBox _cboStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 125 };
    private readonly TextBox _txtSearch = new() { Width = 220, PlaceholderText = "Tên, email, SĐT..." };
    private readonly DataGridView _grid = new();
    private readonly Label _lblPaging = new();
    private readonly Button _btnPrev = HomelyUi.MakeOutlineButton("< Trước", 82, 30);
    private readonly Button _btnNext = HomelyUi.MakeOutlineButton("Sau >", 82, 30);

    // Right top: Hồ sơ cư dân
    private readonly Label _lblProfName = new();
    private readonly Label _lblProfSub = new();
    private readonly Label _lblProfEmail = new();
    private readonly Label _lblProfPhone = new();
    private readonly Label _lblProfCccd = new();
    private readonly Label _lblProfDob = new();
    private readonly Label _lblProfAddress = new();
    private readonly Label _lblProfVerified = new();

    // Right bottom: Thao tác hàng loạt
    private readonly Label _lblBulkSummary = new();
    private readonly Button _btnBulkLock = HomelyUi.MakeOutlineButton("Khóa", 76, 30);
    private readonly Button _btnBulkUnlock = HomelyUi.MakeOutlineButton("Mở khóa", 86, 30);
    private readonly Button _btnBulkDelete = HomelyUi.MakeDangerOutlineButton("Xóa", 70, 30);

    private List<AdminUserDto> _items = new();
    private List<AdminRoomOptionDto> _rooms = new();
    private int _page = 1;
    private const int PageSize = 15;
    private long _total;
    private bool _includeDeleted;
    private string _bulkAction = "LOCK";
    private bool _suppressCellCheck;

    public AdminUsersView()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 114));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // 1. Header + 6 top buttons (matching reference screenshot)
        var header = new Panel { Dock = DockStyle.Fill };
        header.Controls.Add(new Label
        {
            Text = "Quản lý cư dân",
            Font = HomelyUi.FontTitle,
            ForeColor = ThemeHelper.TextPrimary,
            Location = new Point(0, 0),
            AutoSize = true
        });
        header.Controls.Add(new Label
        {
            Text = "Tạo tài khoản, tìm kiếm và quản lý cư dân.",
            Font = HomelyUi.FontSubtitle,
            ForeColor = ThemeHelper.TextMuted,
            Location = new Point(0, 30),
            AutoSize = true
        });

        var toolbar = new FlowLayoutPanel
        {
            Location = new Point(0, 54),
            Size = new Size(1050, 38),
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };
        var btnCreate = HomelyUi.MakePrimaryButton("+ Tạo tài khoản", ThemeHelper.AdminBlue, 130, 32);
        var btnTestRes = HomelyUi.MakeOutlineButton("Thiết lập cư trú TEST", 155, 32);
        var btnToggleLock = HomelyUi.MakeOutlineButton("Khóa / mở khóa", 125, 32);
        var btnVerifyEmail = HomelyUi.MakeOutlineButton("Xác minh email", 118, 32);
        _btnDeletedMode = HomelyUi.MakeOutlineButton("Đã xóa", 84, 32);
        _btnRestore = HomelyUi.MakePrimaryButton("Khôi phục", ThemeHelper.AdminBlue, 96, 32);
        _btnRestore.Visible = false;
        var btnDelete = HomelyUi.MakeDangerOutlineButton("Xóa cư dân", 105, 32);

        toolbar.Controls.AddRange(new Control[]
        {
            btnCreate, btnTestRes, btnToggleLock, btnVerifyEmail, _btnDeletedMode, _btnRestore, btnDelete
        });
        header.Controls.Add(toolbar);

        // 2. KPI Row
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Padding = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Tổng tài khoản", out _lblTotal, "Tất cả cư dân", ThemeHelper.AdminBlue, true), 0, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Đang hoạt động", out _lblActive, "Có thể đăng nhập", ThemeHelper.AdminBlue), 1, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Đã khóa", out _lblLocked, "Tạm ngưng truy cập", ThemeHelper.AdminBlue), 2, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Tạo trong tháng", out _lblMonth, "Theo ngày tạo", ThemeHelper.AdminBlue), 3, 0);

        // 3. Split Workspace: Left 65% table + Right 35% Profile & Bulk
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));

        // Left Card
        var leftCard = HomelyUi.MakeCardPanel(new Padding(14));
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 10, 0);

        var leftTop = new Panel { Dock = DockStyle.Top, Height = 76 };
        var lblListTitle = new Label { Text = "Danh sách cư dân", Font = HomelyUi.FontSection, Location = new Point(0, 2), AutoSize = true };
        var btnReload = HomelyUi.MakeOutlineButton("Tải lại", 76, 28);
        btnReload.Location = new Point(142, 0);

        var filterFlow = new FlowLayoutPanel { Location = new Point(0, 36), Size = new Size(760, 36), WrapContents = false };
        _cboStatus.Items.AddRange(new object[] { "Trạng thái", "ACTIVE", "LOCKED", "PENDING" });
        _cboStatus.SelectedIndex = 0;
        var btnSearch = HomelyUi.MakePrimaryButton("Tìm", ThemeHelper.AdminBlue, 68, 28);
        filterFlow.Controls.AddRange(new Control[] { _cboRoom, _cboStatus, _txtSearch, btnSearch });

        leftTop.Controls.AddRange(new Control[] { lblListTitle, btnReload, filterFlow });

        ConfigureGrid();
        _grid.Dock = DockStyle.Fill;

        var leftBottom = new Panel { Dock = DockStyle.Bottom, Height = 38, Padding = new Padding(0, 6, 0, 0) };
        _btnPrev.Location = new Point(0, 6);
        _btnNext.Location = new Point(88, 6);
        _lblPaging.Location = new Point(182, 12);
        _lblPaging.AutoSize = true;
        _lblPaging.Font = HomelyUi.FontSubtitle;
        _lblPaging.ForeColor = ThemeHelper.TextMuted;
        _lblPaging.Text = "Trang 1 — 0/0 bản ghi";
        leftBottom.Controls.AddRange(new Control[] { _btnPrev, _btnNext, _lblPaging });

        leftCard.Controls.Add(_grid);
        leftCard.Controls.Add(leftBottom);
        leftCard.Controls.Add(leftTop);

        // Right Column: Top Profile + Bottom Bulk Actions
        var rightStack = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 38));

        var profCard = HomelyUi.MakeCardPanel(new Padding(16));
        profCard.Dock = DockStyle.Fill;
        profCard.Margin = new Padding(0, 0, 0, 10);
        profCard.AutoScroll = true;

        var lblProfTitle = new Label { Text = "Hồ sơ cư dân", Font = HomelyUi.FontSection, Location = new Point(16, 12), AutoSize = true };
        _lblProfName.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
        _lblProfName.Location = new Point(16, 40);
        _lblProfName.Size = new Size(340, 24);
        _lblProfName.Text = "Chưa chọn cư dân";

        _lblProfSub.Font = HomelyUi.FontSubtitle;
        _lblProfSub.ForeColor = ThemeHelper.TextMuted;
        _lblProfSub.Location = new Point(16, 64);
        _lblProfSub.Size = new Size(340, 20);
        _lblProfSub.Text = "-";

        AddKvRow(profCard, "Email", _lblProfEmail, 16, 94);
        AddKvRow(profCard, "SĐT", _lblProfPhone, 16, 118);
        AddKvRow(profCard, "CCCD", _lblProfCccd, 16, 142);
        AddKvRow(profCard, "Ngày sinh", _lblProfDob, 16, 166);
        AddKvRow(profCard, "Địa chỉ", _lblProfAddress, 16, 190);
        AddKvRow(profCard, "Email xác minh", _lblProfVerified, 16, 214);

        var btnEditProfile = HomelyUi.MakeOutlineButton("Chỉnh sửa hồ sơ", 136, 32);
        btnEditProfile.Location = new Point(16, 246);
        profCard.Controls.AddRange(new Control[] { lblProfTitle, _lblProfName, _lblProfSub, btnEditProfile });

        var bulkCard = HomelyUi.MakeCardPanel(new Padding(16));
        bulkCard.Dock = DockStyle.Fill;
        var lblBulkTitle = new Label { Text = "Thao tác hàng loạt", Font = HomelyUi.FontSection, Location = new Point(16, 12), AutoSize = true };
        _lblBulkSummary.Location = new Point(16, 40);
        _lblBulkSummary.Size = new Size(340, 26);
        _lblBulkSummary.BackColor = ThemeHelper.AdminBlue.PrimarySoft;
        _lblBulkSummary.ForeColor = ThemeHelper.AdminBlue.PrimaryText;
        _lblBulkSummary.Font = HomelyUi.FontSubtitle;
        _lblBulkSummary.TextAlign = ContentAlignment.MiddleLeft;
        _lblBulkSummary.Padding = new Padding(8, 0, 8, 0);

        _btnBulkLock.Location = new Point(16, 76);
        _btnBulkUnlock.Location = new Point(98, 76);
        _btnBulkDelete.Location = new Point(190, 76);

        var btnBulkApply = HomelyUi.MakePrimaryButton("Áp dụng", ThemeHelper.AdminBlue, 96, 32);
        btnBulkApply.Location = new Point(16, 116);
        var btnBulkClear = HomelyUi.MakeOutlineButton("Bỏ chọn", 88, 32);
        btnBulkClear.Location = new Point(118, 116);

        bulkCard.Controls.AddRange(new Control[]
        {
            lblBulkTitle, _lblBulkSummary, _btnBulkLock, _btnBulkUnlock, _btnBulkDelete, btnBulkApply, btnBulkClear
        });

        rightStack.Controls.Add(profCard, 0, 0);
        rightStack.Controls.Add(bulkCard, 0, 1);

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightStack, 1, 0);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(kpiRow, 0, 1);
        layout.Controls.Add(split, 0, 2);
        Controls.Add(layout);

        // Wire events
        btnReload.Click += async (_, _) => await LoadDataAsync();
        btnSearch.Click += async (_, _) => { _page = 1; await LoadDataAsync(); };
        _cboRoom.SelectedIndexChanged += async (_, _) => { if (_cboRoom.Focused) { _page = 1; await LoadDataAsync(); } };
        _cboStatus.SelectedIndexChanged += async (_, _) => { if (_cboStatus.Focused) { _page = 1; await LoadDataAsync(); } };
        _btnPrev.Click += async (_, _) => { if (_page > 1) { _page--; await LoadDataAsync(); } };
        _btnNext.Click += async (_, _) => { if (_page * PageSize < _total) { _page++; await LoadDataAsync(); } };

        btnCreate.Click += async (_, _) =>
        {
            using var dlg = new UserEditDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadDataAsync();
        };
        btnEditProfile.Click += async (_, _) =>
        {
            var sel = SelectedUser();
            if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 cư dân."); return; }
            using var dlg = new UserEditDialog(sel);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadDataAsync();
        };
        btnTestRes.Click += async (_, _) =>
        {
            var sel = SelectedUser();
            if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 cư dân."); return; }
            try
            {
                var res = await AdminApi.AssignTestResidencyAsync(sel.UserId);
                HomelyUi.ShowInfo(res?.Message ?? "Đã thiết lập cư trú TEST.");
                await LoadDataAsync();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        btnToggleLock.Click += async (_, _) =>
        {
            var sel = SelectedUser();
            if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 cư dân."); return; }
            try
            {
                var res = await AdminApi.ToggleLockUserAsync(sel.UserId);
                HomelyUi.ShowInfo(res?.Message ?? "Đã đổi trạng thái khóa.");
                await LoadDataAsync();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        btnVerifyEmail.Click += async (_, _) =>
        {
            var sel = SelectedUser();
            if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 cư dân."); return; }
            try
            {
                var res = await AdminApi.VerifyUserEmailAsync(sel.UserId);
                HomelyUi.ShowInfo(res?.Message ?? "Đã xác minh email.");
                await LoadDataAsync();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        _btnDeletedMode.Click += async (_, _) =>
        {
            _includeDeleted = !_includeDeleted;
            _btnDeletedMode.BackColor = _includeDeleted ? ThemeHelper.AdminBlue.PrimarySoft : Color.White;
            _btnDeletedMode.ForeColor = _includeDeleted ? ThemeHelper.AdminBlue.Primary : ThemeHelper.TextPrimary;
            _btnRestore.Visible = _includeDeleted;
            _page = 1;
            await LoadDataAsync();
        };
        _btnRestore.Click += async (_, _) =>
        {
            var sel = SelectedUser();
            if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 cư dân trong danh sách đã xóa."); return; }
            try
            {
                var res = await AdminApi.RestoreUserAsync(sel.UserId);
                HomelyUi.ShowInfo(res?.Message ?? "Đã khôi phục tài khoản.");
                await LoadDataAsync();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        btnDelete.Click += async (_, _) =>
        {
            var sel = SelectedUser();
            if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 cư dân."); return; }
            if (!HomelyUi.Confirm($"Xác nhận xóa cư dân {sel.FullName}?")) return;
            try
            {
                await AdminApi.DeleteUserAsync(sel.UserId);
                await LoadDataAsync();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };

        _btnBulkLock.Click += (_, _) => SetBulkAction("LOCK");
        _btnBulkUnlock.Click += (_, _) => SetBulkAction("UNLOCK");
        _btnBulkDelete.Click += (_, _) => SetBulkAction("DELETE");
        btnBulkClear.Click += (_, _) => ClearAllChecks();
        btnBulkApply.Click += async (_, _) => await ApplyBulkAsync();

        SetBulkAction("LOCK");
        Load += async (_, _) =>
        {
            await LoadRoomsAsync();
            await LoadDataAsync();
        };
    }

    private void ConfigureGrid()
    {
        HomelyUi.StyleGrid(_grid, ThemeHelper.AdminBlue);
        _grid.AutoGenerateColumns = false;
        _grid.ReadOnly = false;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "colCheck", HeaderText = "✓", Width = 36, AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colName", HeaderText = "Họ tên", ReadOnly = true, FillWeight = 26 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRoom", HeaderText = "Căn", ReadOnly = true, FillWeight = 12 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPhone", HeaderText = "SĐT", ReadOnly = true, FillWeight = 18 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colEmail", HeaderText = "Email", ReadOnly = true, FillWeight = 28 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus", HeaderText = "Trạng thái", ReadOnly = true, FillWeight = 16 });

        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (_, e) =>
        {
            if (!_suppressCellCheck && e.ColumnIndex == 0) UpdateBulkSummary();
        };
        _grid.SelectionChanged += (_, _) => BindSelectedProfile();
    }

    private static void AddKvRow(Control parent, string label, Label valueLabel, int x, int y)
    {
        parent.Controls.Add(new Label { Text = label, Font = new Font("Segoe UI", 8.5F), ForeColor = ThemeHelper.TextMuted, Location = new Point(x, y), Size = new Size(100, 18) });
        valueLabel.Location = new Point(x + 104, y);
        valueLabel.Size = new Size(235, 18);
        valueLabel.Font = HomelyUi.FontBody;
        valueLabel.Text = "—";
        parent.Controls.Add(valueLabel);
    }

    private void SetBulkAction(string action)
    {
        _bulkAction = action;
        _btnBulkLock.BackColor = action == "LOCK" ? ThemeHelper.AdminBlue.PrimarySoft : Color.White;
        _btnBulkUnlock.BackColor = action == "UNLOCK" ? ThemeHelper.AdminBlue.PrimarySoft : Color.White;
        _btnBulkDelete.BackColor = action == "DELETE" ? ThemeHelper.DangerSoft : Color.White;
        UpdateBulkSummary();
    }

    private List<long> CheckedUserIds()
    {
        var ids = new List<long>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Cells[0].Value is true && row.Tag is AdminUserDto u)
                ids.Add(u.UserId);
        }
        return ids;
    }

    private void UpdateBulkSummary()
    {
        var count = CheckedUserIds().Count;
        var label = _bulkAction switch
        {
            "UNLOCK" => "Mở khóa",
            "DELETE" => "Xóa",
            _ => "Khóa"
        };
        _lblBulkSummary.Text = $"Đã chọn {count} · {label}";
    }

    private void ClearAllChecks()
    {
        _suppressCellCheck = true;
        foreach (DataGridViewRow row in _grid.Rows) row.Cells[0].Value = false;
        _suppressCellCheck = false;
        UpdateBulkSummary();
    }

    private async Task ApplyBulkAsync()
    {
        var ids = CheckedUserIds();
        if (ids.Count == 0)
        {
            HomelyUi.ShowInfo("Vui lòng tích chọn ít nhất 1 cư dân trong bảng.");
            return;
        }
        if (_bulkAction == "DELETE" && !HomelyUi.Confirm($"Xác nhận xóa {ids.Count} tài khoản đã chọn?")) return;
        try
        {
            var res = await AdminApi.BulkActionUsersAsync(ids, _bulkAction);
            HomelyUi.ShowInfo(res?.Message ?? "Đã thực hiện thao tác hàng loạt.");
            await LoadDataAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private AdminUserDto? SelectedUser()
    {
        if (_grid.CurrentRow?.Tag is AdminUserDto u) return u;
        return null;
    }

    private void BindSelectedProfile()
    {
        var u = SelectedUser();
        if (u == null)
        {
            _lblProfName.Text = "Chưa chọn cư dân";
            _lblProfSub.Text = "—";
            _lblProfEmail.Text = _lblProfPhone.Text = _lblProfCccd.Text = _lblProfDob.Text = _lblProfAddress.Text = _lblProfVerified.Text = "—";
            return;
        }

        _lblProfName.Text = u.FullName;
        var roomText = string.IsNullOrWhiteSpace(u.RoomCode) ? "Chưa có dữ liệu căn hộ." : $"Phòng {u.RoomCode}";
        _lblProfSub.Text = $"{FormatStatus(u.Status)} · {roomText}";
        _lblProfEmail.Text = u.Email ?? "—";
        _lblProfPhone.Text = u.Phone ?? "—";
        _lblProfCccd.Text = string.IsNullOrWhiteSpace(u.Cccd) ? (u.CccdMasked ?? "—") : u.Cccd;
        _lblProfDob.Text = string.IsNullOrWhiteSpace(u.DateOfBirth) ? "—" : u.DateOfBirth;
        _lblProfAddress.Text = string.IsNullOrWhiteSpace(u.Address) ? "—" : u.Address;
        _lblProfVerified.Text = u.EmailVerified ? "Đã xác minh" : "Chưa xác minh";
    }

    private static string FormatStatus(string status) => status switch
    {
        "ACTIVE" => "Hoạt động",
        "LOCKED" => "Đã khóa",
        "PENDING" => "Chờ duyệt",
        "DELETED" => "Đã xóa",
        _ => status
    };

    private async Task LoadRoomsAsync()
    {
        try
        {
            _rooms = await AdminApi.ListUserRoomsAsync() ?? new();
            _cboRoom.Items.Clear();
            _cboRoom.Items.Add("Mọi căn");
            foreach (var r in _rooms) _cboRoom.Items.Add(r.RoomCode);
            _cboRoom.SelectedIndex = 0;
        }
        catch { }
    }

    private async Task LoadDataAsync()
    {
        try
        {
            long? roomId = null;
            if (_cboRoom.SelectedIndex > 0 && _cboRoom.SelectedIndex - 1 < _rooms.Count)
                roomId = _rooms[_cboRoom.SelectedIndex - 1].RoomId;

            var status = _cboStatus.SelectedIndex <= 0 ? null : _cboStatus.SelectedItem?.ToString();
            var res = await AdminApi.ListUsersAsync(roomId, status, _includeDeleted, _txtSearch.Text.Trim(), _page, PageSize);
            if (res == null) return;

            _items = res.Items;
            _total = res.Total;

            if (res.Stats != null)
            {
                _lblTotal.Text = res.Stats.Total.ToString();
                _lblActive.Text = res.Stats.Active.ToString();
                _lblLocked.Text = res.Stats.Locked.ToString();
                _lblMonth.Text = res.Stats.CreatedMonth.ToString();
            }

            _suppressCellCheck = true;
            _grid.Rows.Clear();
            foreach (var u in _items)
            {
                var idx = _grid.Rows.Add(
                    false,
                    u.FullName,
                    string.IsNullOrWhiteSpace(u.RoomCode) ? "—" : u.RoomCode,
                    u.Phone ?? "—",
                    u.Email ?? "—",
                    FormatStatus(u.Status)
                );
                _grid.Rows[idx].Tag = u;
            }
            _suppressCellCheck = false;

            _lblPaging.Text = $"Trang {_page} — {_items.Count}/{_total} bản ghi";
            _btnPrev.Enabled = _page > 1;
            _btnNext.Enabled = _page * PageSize < _total;

            BindSelectedProfile();
            UpdateBulkSummary();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }
}
