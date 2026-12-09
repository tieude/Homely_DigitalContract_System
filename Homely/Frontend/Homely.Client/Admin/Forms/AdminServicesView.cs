using Homely.Client.Admin.Api;
using Homely.Client.Admin.Dtos;
using Homely.Client.Admin.Popups;
using Homely.Client.Shared.UI;

namespace Homely.Client.Admin.Forms;

public sealed class AdminServicesView : UserControl
{
    private readonly ThemePalette _palette = ThemeHelper.AdminBlue;
    private readonly Label _lblTotal;
    private readonly Label _lblSubs;
    private readonly Label _lblFixed;
    private readonly Label _lblOptional;
    private readonly Label _lblPageInfo;

    private readonly DataGridView _grid = new();
    private readonly DataGridView _gridSubs = new();
    private readonly ComboBox _cboType = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 155, Font = HomelyUi.FontBody };
    private readonly ComboBox _cboStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150, Font = HomelyUi.FontBody };
    private readonly TextBox _txtSearch = new() { Width = 200, PlaceholderText = "Tìm mã, tên dịch vụ...", Font = HomelyUi.FontBody };

    private readonly Button _btnPrev;
    private readonly Button _btnNext;

    private List<ServiceDto> _items = new();
    private List<ServiceSubscriberDto> _subs = new();
    private int _page = 1;
    private int _totalPages = 1;

    // Tab 2: Lịch sử đã đóng tiền (Toàn tòa nhà)
    private readonly ComboBox _cboHistBlock = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100, Font = HomelyUi.FontBody };
    private readonly TextBox _txtHistRoom = new() { Width = 110, PlaceholderText = "Phòng...", Font = HomelyUi.FontBody };
    private readonly ComboBox _cboHistCat = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 185, Font = HomelyUi.FontBody };
    private readonly DateTimePicker _dtpHistFrom = new() { Format = DateTimePickerFormat.Short, Width = 110, ShowCheckBox = true, Checked = false, Font = HomelyUi.FontBody };
    private readonly DateTimePicker _dtpHistTo = new() { Format = DateTimePickerFormat.Short, Width = 110, ShowCheckBox = true, Checked = false, Font = HomelyUi.FontBody };
    private readonly DataGridView _gridHistory = new();
    private readonly Label _lblHistDetail = new() { AutoSize = true, Font = HomelyUi.FontBody, MaximumSize = new Size(360, 0), UseMnemonic = false };
    private List<Homely.Client.User.Dtos.PaidHistoryItemDto> _histItems = new();

    public AdminServicesView()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Row 0: Header (gọn, toàn bộ nút chuyển sang Panel phải)
        var headerCard = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Margin = new Padding(0, 0, 0, 10) };
        headerCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var titleFlow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        titleFlow.Controls.Add(ServiceUiHelper.MakeLabel("Quản lý dịch vụ tòa nhà", HomelyUi.FontTitle, ThemeHelper.TextPrimary));
        titleFlow.Controls.Add(ServiceUiHelper.MakeLabel("Thiết lập danh mục dịch vụ, đơn giá, ghi chỉ số điện/nước và quản lý cư dân đang sử dụng.", HomelyUi.FontSubtitle, ThemeHelper.TextMuted));
        headerCard.RowCount = 1;
        headerCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        headerCard.Controls.Add(titleFlow, 0, 0);

        // Row 1: 4 KPI
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Tổng dịch vụ", out _lblTotal, "Đang hoạt động toàn tòa nhà", _palette, true), 0, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Cư dân đang dùng", out _lblSubs, "Lượt đăng ký đang hiệu lực", _palette), 1, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Dịch vụ cố định", out _lblFixed, "Áp dụng cho mọi căn hộ", _palette), 2, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Dịch vụ tùy chọn", out _lblOptional, "Cư dân tự đăng ký", _palette), 3, 0);

        // Row 2: Filter bar
        var filterCard = HomelyUi.MakeCardPanel(new Padding(12, 10, 12, 10));
        filterCard.Dock = DockStyle.Fill;
        filterCard.AutoSize = true;
        filterCard.Margin = new Padding(0, 0, 0, 10);
        var filterFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        _cboType.Items.AddRange(new object[] { "Loại: Tất cả", "Tùy chọn (OPTIONAL)", "Cố định (FIXED)", "Theo chỉ số (METERED)" });
        _cboType.SelectedIndex = 0;
        _cboStatus.Items.AddRange(new object[] { "Trạng thái: Tất cả", "Đang hoạt động (ACTIVE)", "Ngừng cung cấp (INACTIVE)" });
        _cboStatus.SelectedIndex = 0;
        var btnSearch = ServiceUiHelper.MakePrimaryBtn("Tìm kiếm", _palette);
        var btnRefresh = ServiceUiHelper.MakeOutlineBtn("Làm mới");
        _cboType.Margin = _cboStatus.Margin = _txtSearch.Margin = new Padding(0, 4, 10, 4);
        btnSearch.Margin = new Padding(0, 0, 8, 0);
        filterFlow.Controls.AddRange(new Control[] { _cboType, _cboStatus, _txtSearch, btnSearch, btnRefresh });
        filterCard.Controls.Add(filterFlow);

        // Row 3: Split List (Left 58%) + Detail & Subscribers (Right 42%)
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));

        var leftCard = HomelyUi.MakeCardPanel(new Padding(14));
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 10, 0);
        HomelyUi.StyleGrid(_grid, _palette);
        _grid.Dock = DockStyle.Fill;

        var pager = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(0, 8, 0, 0) };
        _btnPrev = ServiceUiHelper.MakeOutlineBtn("← Trước");
        _btnNext = ServiceUiHelper.MakeOutlineBtn("Sau →");
        _lblPageInfo = ServiceUiHelper.MakeLabel("Trang 1 / 1", HomelyUi.FontBodyBold, ThemeHelper.TextMuted);
        _btnPrev.Dock = DockStyle.Left;
        _btnNext.Dock = DockStyle.Right;
        _lblPageInfo.Dock = DockStyle.Fill;
        _lblPageInfo.TextAlign = ContentAlignment.MiddleCenter;
        pager.Controls.Add(_lblPageInfo);
        pager.Controls.Add(_btnPrev);
        pager.Controls.Add(_btnNext);
        leftCard.Controls.Add(_grid);
        leftCard.Controls.Add(pager);

        var rightStack = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        rightStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Nửa trên Panel phải: Cụm nút chức năng
        var actionsCard = HomelyUi.MakeCardPanel(new Padding(14));
        actionsCard.Dock = DockStyle.Fill;
        actionsCard.AutoSize = true;
        actionsCard.Margin = new Padding(0, 0, 0, 10);
        var lblActionsTitle = ServiceUiHelper.MakeLabel("Thao tác quản trị dịch vụ", HomelyUi.FontSection, _palette.Primary);
        lblActionsTitle.Dock = DockStyle.Top;
        lblActionsTitle.Height = 26;

        var actionsFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(0, 6, 0, 0) };
        var btnViewDetail = ServiceUiHelper.MakePrimaryBtn("Xem chi tiết dịch vụ", _palette);
        var btnAdd = ServiceUiHelper.MakePrimaryBtn("+ Thêm dịch vụ", _palette);
        var btnEdit = ServiceUiHelper.MakeOutlineBtn("Sửa dịch vụ", _palette);
        var btnToggle = ServiceUiHelper.MakeOutlineBtn("Bật / Tắt trạng thái");
        var btnDelete = ServiceUiHelper.MakeDangerBtn("Xóa / Ngừng áp dụng");
        var btnMeter = ServiceUiHelper.MakePrimaryBtn("Ghi chỉ số dịch vụ", _palette);
        var btnManageSubs = ServiceUiHelper.MakeOutlineBtn("Quản lý & Duyệt đăng ký", _palette);
        var btnRefreshAll = ServiceUiHelper.MakeOutlineBtn("Làm mới");
        foreach (Control c in new Control[] { btnViewDetail, btnAdd, btnEdit, btnToggle, btnDelete, btnMeter, btnManageSubs, btnRefreshAll })
            c.Margin = new Padding(0, 0, 8, 8);
        actionsFlow.Controls.AddRange(new Control[] { btnViewDetail, btnAdd, btnEdit, btnToggle, btnDelete, btnMeter, btnManageSubs, btnRefreshAll });
        actionsCard.Controls.Add(actionsFlow);
        actionsCard.Controls.Add(lblActionsTitle);

        // Nửa dưới Panel phải: Danh sách căn hộ / cư dân đang dùng
        var subsCard = HomelyUi.MakeCardPanel(new Padding(14));
        subsCard.Dock = DockStyle.Fill;
        HomelyUi.StyleGrid(_gridSubs, _palette);
        _gridSubs.Dock = DockStyle.Fill;

        var subsHeader = new Panel { Dock = DockStyle.Top, Height = 36 };
        var lblSubsTitle = ServiceUiHelper.MakeLabel("Danh sách căn hộ / cư dân đang dùng", HomelyUi.FontSection, ThemeHelper.TextPrimary);
        lblSubsTitle.Dock = DockStyle.Left;
        lblSubsTitle.AutoSize = true;
        var btnViewSubDetail = ServiceUiHelper.MakeOutlineBtn("Xem chi tiết đăng ký", _palette);
        btnViewSubDetail.Dock = DockStyle.Right;
        btnViewSubDetail.Height = 30;
        subsHeader.Controls.Add(lblSubsTitle);
        subsHeader.Controls.Add(btnViewSubDetail);

        subsCard.Controls.Add(_gridSubs);
        subsCard.Controls.Add(subsHeader);

        rightStack.Controls.Add(actionsCard, 0, 0);
        rightStack.Controls.Add(subsCard, 0, 1);

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightStack, 1, 0);

        var tabs = new TabControl { Dock = DockStyle.Fill, Font = HomelyUi.FontBody };

        var tabServices = new TabPage("Danh mục & Đăng ký dịch vụ") { BackColor = ThemeHelper.PageBg, Padding = new Padding(4) };
        var svcLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        svcLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        svcLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        svcLayout.Controls.Add(filterCard, 0, 0);
        svcLayout.Controls.Add(split, 0, 1);
        tabServices.Controls.Add(svcLayout);

        var tabHist = new TabPage("Lịch sử đã đóng tiền (Toàn tòa nhà)") { BackColor = ThemeHelper.PageBg, Padding = new Padding(4) };
        var histLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        histLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        histLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var histFilterCard = HomelyUi.MakeCardPanel(new Padding(12, 10, 12, 10));
        histFilterCard.Dock = DockStyle.Fill;
        histFilterCard.AutoSize = true;
        histFilterCard.Margin = new Padding(0, 0, 0, 10);
        var histFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        _cboHistBlock.Items.AddRange(new object[] { "ALL", "A", "B", "C", "D", "E" });
        _cboHistBlock.SelectedIndex = 0;
        _cboHistCat.Items.AddRange(new object[] { "Tất cả", "Tiền phòng", "Cố định", "Điện nước", "Tùy chọn - Đăng ký mới", "Tùy chọn - Gia hạn" });
        _cboHistCat.SelectedIndex = 0;
        var btnHistFilter = ServiceUiHelper.MakePrimaryBtn("Lọc lịch sử", _palette);
        histFlow.Controls.AddRange(new Control[]
        {
            ServiceUiHelper.MakeLabel("Tòa:", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary), _cboHistBlock,
            _txtHistRoom,
            ServiceUiHelper.MakeLabel("Loại:", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary), _cboHistCat,
            ServiceUiHelper.MakeLabel("Từ:", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary), _dtpHistFrom,
            ServiceUiHelper.MakeLabel("Đến:", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary), _dtpHistTo,
            btnHistFilter
        });
        histFilterCard.Controls.Add(histFlow);

        var histSplit = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        histSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        histSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));

        var histLeft = HomelyUi.MakeCardPanel(new Padding(12));
        histLeft.Dock = DockStyle.Fill;
        histLeft.Margin = new Padding(0, 0, 10, 0);
        HomelyUi.StyleGrid(_gridHistory, _palette);
        _gridHistory.Dock = DockStyle.Fill;
        histLeft.Controls.Add(_gridHistory);

        var histRight = HomelyUi.MakeCardPanel(new Padding(16));
        histRight.Dock = DockStyle.Fill;
        histRight.AutoScroll = true;
        histRight.Controls.Add(ServiceUiHelper.MakeLabel("Chi tiết khoản đã thanh toán", HomelyUi.FontSection, _palette.Primary));
        _lblHistDetail.Location = new Point(16, 48);
        _lblHistDetail.Text = "Chọn 1 giao dịch bên trái để xem chi tiết.";
        histRight.Controls.Add(_lblHistDetail);

        histSplit.Controls.Add(histLeft, 0, 0);
        histSplit.Controls.Add(histRight, 1, 0);
        histLayout.Controls.Add(histFilterCard, 0, 0);
        histLayout.Controls.Add(histSplit, 0, 1);
        tabHist.Controls.Add(histLayout);

        tabs.TabPages.Add(tabServices);
        tabs.TabPages.Add(tabHist);

        layout.RowCount = 3;
        layout.Controls.Add(headerCard, 0, 0);
        layout.Controls.Add(kpiRow, 0, 1);
        layout.Controls.Add(tabs, 0, 2);
        Controls.Add(layout);

        btnHistFilter.Click += async (_, _) => await LoadPaidHistoryAsync();
        _cboHistBlock.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) await LoadPaidHistoryAsync(); };
        _cboHistCat.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) await LoadPaidHistoryAsync(); };
        _gridHistory.SelectionChanged += (_, _) => RenderSelectedHistoryDetail();

        // Events
        btnSearch.Click += async (_, _) => { _page = 1; await LoadDataAsync(); };
        btnRefresh.Click += async (_, _) => await LoadDataAsync();
        _cboType.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) { _page = 1; await LoadDataAsync(); } };
        _cboStatus.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) { _page = 1; await LoadDataAsync(); } };
        _btnPrev.Click += async (_, _) => { if (_page > 1) { _page--; await LoadDataAsync(); } };
        _btnNext.Click += async (_, _) => { if (_page < _totalPages) { _page++; await LoadDataAsync(); } };
        _grid.SelectionChanged += async (_, _) => await LoadSelectedDetailAsync();

        btnViewDetail.Click += (_, _) => ShowServiceDetailPopup();
        btnAdd.Click += async (_, _) =>
        {
            using var dlg = new ServiceFormPopup();
            if (dlg.ShowDialog(FindForm()) == DialogResult.OK) await LoadDataAsync();
        };
        btnEdit.Click += async (_, _) => await EditSelectedAsync();
        btnToggle.Click += async (_, _) => await ToggleSelectedAsync();
        btnDelete.Click += async (_, _) => await DeleteSelectedAsync();
        btnMeter.Click += (_, _) =>
        {
            using var dlg = new MeterReadingPopup();
            dlg.ShowDialog(FindForm());
        };
        btnManageSubs.Click += async (_, _) =>
        {
            using var dlg = new ServiceSubscriptionsManagePopup();
            dlg.ShowDialog(FindForm());
            await LoadDataAsync();
        };
        btnRefreshAll.Click += async (_, _) => await LoadDataAsync();
        btnViewSubDetail.Click += (_, _) => ShowSubscriberDetailPopup();
        _gridSubs.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) ShowSubscriberDetailPopup(); };

        Load += async (_, _) => await LoadDataAsync();
    }

    private ServiceDto? SelectedService()
    {
        if (_grid.CurrentRow == null || _grid.CurrentRow.Index < 0 || _grid.CurrentRow.Index >= _items.Count) return null;
        return _items[_grid.CurrentRow.Index];
    }

    private async Task LoadDataAsync()
    {
        try
        {
            var stats = await AdminApi.GetServiceStatsAsync();
            if (stats != null)
            {
                _lblTotal.Text = stats.TotalServices.ToString();
                _lblSubs.Text = stats.ActiveSubscribers.ToString();
                _lblFixed.Text = stats.FixedServices.ToString();
                _lblOptional.Text = stats.OptionalServices.ToString();
            }

            var typeFilter = _cboType.SelectedIndex switch { 1 => "OPTIONAL", 2 => "FIXED", 3 => "METERED", _ => "ALL" };
            var statusFilter = _cboStatus.SelectedIndex switch { 1 => "ACTIVE", 2 => "INACTIVE", _ => "ALL" };
            var res = await AdminApi.ListServicesPagedAsync(typeFilter, statusFilter, _txtSearch.Text.Trim(), _page, 10);
            if (res == null) return;

            _items = res.Items;
            _totalPages = Math.Max(1, res.TotalPages);
            _lblPageInfo.Text = $"Trang {res.Page} / {_totalPages} (Tổng: {res.Total})";
            _btnPrev.Enabled = _page > 1;
            _btnNext.Enabled = _page < _totalPages;

            _grid.DataSource = _items.Select(s => new
            {
                Ma = s.ServiceCode,
                TenDichVu = s.ServiceName,
                Loai = s.IsMetered ? "Theo chỉ số" : (s.RequiresSubscription ? "Tùy chọn" : "Cố định"),
                DonVi = s.Unit,
                MucPhi = HomelyUi.FormatVnd(s.UnitPrice),
                DangDung = s.SubscriberCount,
                TrangThai = s.Status == "ACTIVE" ? "Đang cung cấp" : "Ngừng cung cấp"
            }).ToList();

            await LoadSelectedDetailAsync();
            await LoadPaidHistoryAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task LoadPaidHistoryAsync()
    {
        try
        {
            var blk = _cboHistBlock.SelectedItem?.ToString();
            var cat = _cboHistCat.SelectedItem?.ToString();
            var fromD = _dtpHistFrom.Checked ? _dtpHistFrom.Value.ToString("yyyy-MM-dd") : null;
            var toD = _dtpHistTo.Checked ? _dtpHistTo.Value.ToString("yyyy-MM-dd") : null;
            var res = await AdminApi.ListAdminPaidHistoryAsync(blk, _txtHistRoom.Text.Trim(), cat, fromD, toD);
            _histItems = res?.Items ?? new();
            _gridHistory.DataSource = _histItems.Select(x => new
            {
                MaGD = x.TransactionRef,
                NgayDong = FormatDateTimeDisplay(x.PaidAt),
                CuDan = x.ResidentName,
                Phong = x.RoomCode,
                DichVu = x.ServiceName,
                PhanLoai = x.CategoryLabel,
                SoTien = HomelyUi.FormatVnd(x.TotalPaid)
            }).ToList();
            RenderSelectedHistoryDetail();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private void RenderSelectedHistoryDetail()
    {
        if (_gridHistory.CurrentRow == null || _gridHistory.CurrentRow.Index < 0 || _gridHistory.CurrentRow.Index >= _histItems.Count)
        {
            _lblHistDetail.Text = "Chọn 1 giao dịch bên trái để xem chi tiết.";
            return;
        }
        var x = _histItems[_gridHistory.CurrentRow.Index];
        var extra = x.CategoryLabel switch
        {
            "Điện nước" =>
                $"Kỳ tháng: {x.PeriodLabel ?? "—"}\n" +
                $"Chỉ số cũ: {x.PreviousIndex?.ToString("N2") ?? "—"}  |  Chỉ số mới: {x.CurrentIndex?.ToString("N2") ?? "—"}\n" +
                $"Sản lượng tiêu thụ: {x.UsageAmount?.ToString("N2") ?? "—"} {x.Unit ?? ""}\n" +
                $"Đơn giá áp dụng: {HomelyUi.FormatVnd(x.UnitPrice)} / {x.Unit ?? ""}",
            "Tùy chọn - Đăng ký mới" or "Tùy chọn - Gia hạn" =>
                $"Từ: {FormatDateTimeDisplay(x.StartAt)}  →  Đến: {FormatDateTimeDisplay(x.EndAt)}\n" +
                $"Thời lượng: {x.DurationLabel ?? "—"}\n" +
                $"Đơn giá: {HomelyUi.FormatVnd(x.UnitPrice)} / {x.Unit ?? "—"}\n" +
                $"Biển số xe: {(string.IsNullOrWhiteSpace(x.LicensePlate) ? "Không có" : x.LicensePlate)}",
            _ =>
                $"Kỳ hạn / Số lượng: {x.DurationLabel ?? "—"}\n" +
                $"Đơn giá: {HomelyUi.FormatVnd(x.UnitPrice)}"
        };
        _lblHistDetail.Text =
            $"Mã hóa đơn: {x.InvoiceCode}\n" +
            $"Mã giao dịch SePay: {x.TransactionRef}\n" +
            $"Ngày giờ đóng tiền: {FormatDateTimeDisplay(x.PaidAt)}\n" +
            $"Dịch vụ: {x.ServiceName}\n" +
            $"Phân loại: {x.CategoryLabel}\n" +
            $"Tòa & Phòng: Tòa {x.BuildingBlock} - {x.RoomCode}\n" +
            $"Cư dân: {x.ResidentName}\n" +
            $"Tổng tiền đã đóng: {HomelyUi.FormatVnd(x.TotalPaid)}\n\n" +
            $"--- Chi tiết theo loại ---\n{extra}";
    }

    private static string FormatDateTimeDisplay(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "—";
        return DateTime.TryParse(raw, out var dt) ? dt.ToString("dd/MM/yyyy HH:mm:ss") : raw;
    }

    private async Task LoadSelectedDetailAsync()
    {
        var sel = SelectedService();
        if (sel == null)
        {
            _subs = new();
            _gridSubs.DataSource = null;
            return;
        }

        try
        {
            _subs = await AdminApi.ListServiceSubscribersAsync(sel.ServiceId) ?? new();
            _gridSubs.DataSource = _subs.Select(x => new
            {
                CuDan = x.FullName,
                Phong = x.RoomCode ?? "-",
                SL = x.Quantity,
                BienSo = string.IsNullOrWhiteSpace(x.LicensePlate) ? "-" : x.LicensePlate,
                ThoiGian = $"{FormatDateDisplay(x.StartDate)} - {FormatDateDisplay(x.EndDate)}",
                TrangThai = x.Status
            }).ToList();
        }
        catch { }
    }

    private static string FormatDateDisplay(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "—";
        return DateTime.TryParse(raw, out var dt) ? dt.ToString("dd/MM/yyyy") : raw;
    }

    private void ShowServiceDetailPopup()
    {
        var sel = SelectedService();
        if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 dịch vụ bên trái để xem chi tiết."); return; }
        var loaiText = sel.IsMetered ? "Theo chỉ số đồng hồ" : (sel.RequiresSubscription ? "Tùy chọn (Cư dân tự đăng ký)" : "Cố định (Bắt buộc toàn tòa nhà)");
        var info =
            $"Mã dịch vụ: {sel.ServiceCode}\n" +
            $"Tên dịch vụ: {sel.ServiceName}\n" +
            $"Nhóm dịch vụ: {sel.Category}\n" +
            $"Loại tính phí: {loaiText}\n" +
            $"Đơn vị tính: {sel.Unit}\n" +
            $"Đơn giá hiện hành: {HomelyUi.FormatVnd(sel.UnitPrice)} / {sel.Unit}\n" +
            $"Cho phép chọn số lượng: {(sel.ChoPhepChonSoLuong ? "Có" : "Không (mặc định 1)")}\n" +
            $"Số lượt đang dùng: {sel.SubscriberCount}" + (sel.MaxSlots.HasValue ? $" / {sel.MaxSlots} chỗ" : string.Empty) + "\n" +
            $"Trạng thái: {(sel.Status == "ACTIVE" ? "Đang cung cấp" : "Ngừng cung cấp")}\n" +
            $"Phạm vi / Mô tả: {(string.IsNullOrWhiteSpace(sel.Description) ? "Áp dụng toàn chung cư" : sel.Description)}";
        ShowInfoModal($"Chi tiết dịch vụ — {sel.ServiceName}", info);
    }

    private void ShowSubscriberDetailPopup()
    {
        var sel = SelectedService();
        if (_gridSubs.CurrentRow == null || _gridSubs.CurrentRow.Index < 0 || _gridSubs.CurrentRow.Index >= _subs.Count)
        {
            HomelyUi.ShowInfo("Vui lòng chọn 1 cư dân đang dùng trong danh sách phía dưới.");
            return;
        }
        var x = _subs[_gridSubs.CurrentRow.Index];
        var info =
            $"Cư dân: {x.FullName}\n" +
            $"Phòng: {x.RoomCode ?? "—"}\n" +
            $"Dịch vụ: {sel?.ServiceName ?? "—"}\n" +
            $"Đơn giá: {HomelyUi.FormatVnd(x.UnitPrice)} / {sel?.Unit ?? "đơn vị"}\n" +
            $"Số lượng: {x.Quantity}\n" +
            $"Biển số xe: {(string.IsNullOrWhiteSpace(x.LicensePlate) ? "Không có" : x.LicensePlate)}\n" +
            $"Ngày bắt đầu: {FormatDateDisplay(x.StartDate)}\n" +
            $"Thời gian đăng ký: {x.DurationValue} {sel?.BillingUnit ?? "tháng"} (đến {FormatDateDisplay(x.EndDate)})\n" +
            $"Tổng tiền gói: {HomelyUi.FormatVnd(x.TotalAmount)}\n" +
            $"Mã hóa đơn: {(string.IsNullOrWhiteSpace(x.InvoiceCode) ? "Chưa phát sinh" : x.InvoiceCode)}\n" +
            $"Trạng thái thanh toán: {(string.IsNullOrWhiteSpace(x.InvoiceStatus) ? "—" : x.InvoiceStatus)}\n" +
            $"Trạng thái đăng ký: {x.Status}";
        ShowInfoModal($"Chi tiết đăng ký — {x.FullName}", info);
    }

    private void ShowInfoModal(string title, string body)
    {
        using var dlg = new Form
        {
            Text = title,
            Size = new Size(520, 390),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = Color.White
        };
        var txt = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = Color.White,
            Font = HomelyUi.FontBody,
            Text = body.Replace("\n", Environment.NewLine),
            Padding = new Padding(16)
        };
        var wrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18) };
        wrap.Controls.Add(txt);
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 50, Padding = new Padding(14, 8, 14, 8), BackColor = Color.FromArgb(248, 250, 252) };
        var btnClose = ServiceUiHelper.MakePrimaryBtn("Đóng", _palette);
        btnClose.Dock = DockStyle.Right;
        btnClose.Click += (_, _) => dlg.Close();
        footer.Controls.Add(btnClose);
        dlg.Controls.Add(wrap);
        dlg.Controls.Add(footer);
        dlg.ShowDialog(FindForm());
    }

    private async Task EditSelectedAsync()
    {
        var sel = SelectedService();
        if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 dịch vụ cần sửa."); return; }
        using var dlg = new ServiceFormPopup(sel);
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) await LoadDataAsync();
    }

    private async Task ToggleSelectedAsync()
    {
        var sel = SelectedService();
        if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 dịch vụ."); return; }
        try
        {
            var res = await AdminApi.ToggleServiceStatusAsync(sel.ServiceId);
            HomelyUi.ShowInfo(res?.Message ?? "Đã đổi trạng thái dịch vụ.");
            await LoadDataAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task DeleteSelectedAsync()
    {
        var sel = SelectedService();
        if (sel == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 dịch vụ cần xóa."); return; }
        if (!HomelyUi.Confirm($"Xác nhận xóa / ngừng áp dụng dịch vụ \"{sel.ServiceName}\"?")) return;
        try
        {
            var res = await AdminApi.DeleteServiceAsync(sel.ServiceId);
            HomelyUi.ShowInfo(res?.Message ?? "Đã ngừng cung cấp dịch vụ.");
            await LoadDataAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }
}
