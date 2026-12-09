using Homely.Client.Admin.Popups;
using Homely.Client.Shared.Contracts;
using Homely.Client.Shared.UI;
using Homely.Client.User.Api;
using Homely.Client.User.Dtos;
using Homely.Client.User.Popups;

namespace Homely.Client.User.Forms;

public sealed class UserServicesView : UserControl
{
    private readonly ThemePalette _palette = ThemeHelper.UserGreen;
    private readonly Label _lblActive;
    private readonly Label _lblPending;
    private readonly Label _lblMonthlyCost;
    private readonly Label _lblExpiring;

    private readonly ComboBox _cboStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 185, Font = HomelyUi.FontBody };
    private readonly TextBox _txtSearch = new() { Width = 210, PlaceholderText = "Tìm tên, mã dịch vụ...", Font = HomelyUi.FontBody };
    private readonly DataGridView _gridCatalog = new();
    private readonly DataGridView _gridSubs = new();

    private readonly Button _btnViewCatalogDetail;
    private readonly Button _btnSubscribe;
    private readonly Button _btnRenew;
    private readonly Button _btnCancel;
    private readonly Button _btnViewSubDetail;
    private readonly Button _btnMeters;
    private readonly Panel _pnlNoContractBanner;
    private readonly Label _lblNoContractBanner;
    private bool _hasActiveContract;

    // Tab 2: Lịch sử đã đóng tiền
    private readonly ComboBox _cboHistCat = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, Font = HomelyUi.FontBody };
    private readonly DateTimePicker _dtpHistFrom = new() { Format = DateTimePickerFormat.Short, Width = 115, ShowCheckBox = true, Checked = false, Font = HomelyUi.FontBody };
    private readonly DateTimePicker _dtpHistTo = new() { Format = DateTimePickerFormat.Short, Width = 115, ShowCheckBox = true, Checked = false, Font = HomelyUi.FontBody };
    private readonly DataGridView _gridHistory = new();
    private readonly Label _lblHistDetail = new() { AutoSize = true, Font = HomelyUi.FontBody, MaximumSize = new Size(360, 0), UseMnemonic = false };
    private List<PaidHistoryItemDto> _histItems = new();

    private List<UserAvailableServiceDto> _avail = new();
    private List<UserSubscriptionDto> _subs = new();

    public UserServicesView()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Row 0: Header (gọn, toàn bộ nút chuyển sang Panel phải)
        var headerCard = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Margin = new Padding(0, 0, 0, 10) };
        headerCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var titleFlow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        titleFlow.Controls.Add(ServiceUiHelper.MakeLabel("Dịch vụ căn hộ & Lịch sử thanh toán", HomelyUi.FontTitle, ThemeHelper.TextPrimary));
        var lblSubTitle = ServiceUiHelper.MakeLabel("Xem danh mục dịch vụ tòa nhà bên trái, thao tác và theo dõi các dịch vụ bạn đang sử dụng bên phải.", HomelyUi.FontSubtitle, ThemeHelper.TextMuted);
        lblSubTitle.MaximumSize = new Size(920, 0);
        titleFlow.Controls.Add(lblSubTitle);

        headerCard.RowCount = 1;
        headerCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        headerCard.Controls.Add(titleFlow, 0, 0);

        // Row 1: 4 KPI
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Đang sử dụng", out _lblActive, "Cố định & tùy chọn", _palette, true), 0, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Chờ duyệt / TT", out _lblPending, "Chờ thanh toán hoặc BQL", _palette), 1, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Chi phí dự kiến/tháng", out _lblMonthlyCost, "Chưa gồm điện/nước biến đổi", _palette), 2, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Sắp hết hạn", out _lblExpiring, "Trong 30 ngày tới", _palette), 3, 0);

        // Row 2: TabControl (Tab 1: Dịch vụ căn hộ, Tab 2: Lịch sử đã đóng tiền)
        var tabs = new TabControl { Dock = DockStyle.Fill, Font = HomelyUi.FontBody };

        // --- TAB 1 ---
        var tabSubs = new TabPage("Dịch vụ căn hộ") { BackColor = ThemeHelper.PageBg, Padding = new Padding(4) };
        var subLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        subLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        subLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        subLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _pnlNoContractBanner = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            BackColor = Color.FromArgb(254, 243, 199),
            Padding = new Padding(14, 10, 14, 10),
            Margin = new Padding(0, 0, 0, 10),
            Visible = false
        };
        _pnlNoContractBanner.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(245, 158, 11));
            e.Graphics.DrawRectangle(pen, 0, 0, _pnlNoContractBanner.Width - 1, _pnlNoContractBanner.Height - 1);
        };
        _lblNoContractBanner = new Label
        {
            Text = "Bạn chưa có phòng (chưa có hợp đồng thuê phòng có hiệu lực). Vui lòng chọn phòng và hoàn tất ký số hợp đồng 2 bên để xem danh mục và sử dụng dịch vụ căn hộ.",
            Font = HomelyUi.FontBodyBold,
            ForeColor = Color.FromArgb(146, 64, 14),
            AutoSize = true,
            MaximumSize = new Size(980, 0),
            UseMnemonic = false
        };
        _pnlNoContractBanner.Controls.Add(_lblNoContractBanner);

        var filterCard = HomelyUi.MakeCardPanel(new Padding(12, 10, 12, 10));
        filterCard.Dock = DockStyle.Fill;
        filterCard.AutoSize = true;
        filterCard.Margin = new Padding(0, 0, 0, 10);
        var filterFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        _cboStatus.Items.AddRange(new object[] { "Trạng thái: Tất cả", "Đang dùng (ACTIVE)", "Chờ thanh toán (PENDING_PAYMENT)", "Chờ duyệt (PENDING)", "Đã hủy (CANCELLED)", "Từ chối (REJECTED)" });
        _cboStatus.SelectedIndex = 0;
        var btnSearch = ServiceUiHelper.MakePrimaryBtn("Tìm kiếm", _palette);
        var btnRefresh = ServiceUiHelper.MakeOutlineBtn("Làm mới");
        _cboStatus.Margin = _txtSearch.Margin = new Padding(0, 4, 10, 4);
        btnSearch.Margin = new Padding(0, 0, 8, 0);
        filterFlow.Controls.AddRange(new Control[] { _cboStatus, _txtSearch, btnSearch, btnRefresh });
        filterCard.Controls.Add(filterFlow);

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));

        // Cột trái: Danh mục dịch vụ của tòa nhà
        var leftCard = HomelyUi.MakeCardPanel(new Padding(14));
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 10, 0);
        HomelyUi.StyleGrid(_gridCatalog, _palette);
        _gridCatalog.Dock = DockStyle.Fill;
        var lblGridTitle = ServiceUiHelper.MakeLabel("Danh mục dịch vụ tòa nhà", HomelyUi.FontSection, ThemeHelper.TextPrimary);
        lblGridTitle.Dock = DockStyle.Top;
        lblGridTitle.Height = 28;
        leftCard.Controls.Add(_gridCatalog);
        leftCard.Controls.Add(lblGridTitle);

        // Panel phải duy nhất: Nửa trên cụm nút chức năng | Nửa dưới Dịch vụ tôi đang sử dụng
        var rightStack = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        rightStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var actionsCard = HomelyUi.MakeCardPanel(new Padding(14));
        actionsCard.Dock = DockStyle.Fill;
        actionsCard.AutoSize = true;
        actionsCard.Margin = new Padding(0, 0, 0, 10);
        var lblActionsTitle = ServiceUiHelper.MakeLabel("Chức năng dịch vụ", HomelyUi.FontSection, _palette.Primary);
        lblActionsTitle.Dock = DockStyle.Top;
        lblActionsTitle.Height = 26;

        var actionsFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(0, 6, 0, 0) };
        _btnViewCatalogDetail = ServiceUiHelper.MakeOutlineBtn("Xem chi tiết dịch vụ", _palette);
        _btnSubscribe = ServiceUiHelper.MakePrimaryBtn("Đăng ký dịch vụ", _palette);
        _btnCancel = ServiceUiHelper.MakeDangerBtn("Hủy dịch vụ tùy chọn");
        _btnRenew = ServiceUiHelper.MakeOutlineBtn("Gia hạn dịch vụ", _palette);
        _btnMeters = ServiceUiHelper.MakeOutlineBtn("Lịch sử chỉ số điện/nước", _palette);
        var btnRefreshAll = ServiceUiHelper.MakeOutlineBtn("Làm mới");
        foreach (Control c in new Control[] { _btnViewCatalogDetail, _btnSubscribe, _btnCancel, _btnRenew, _btnMeters, btnRefreshAll })
            c.Margin = new Padding(0, 0, 8, 8);
        actionsFlow.Controls.AddRange(new Control[] { _btnViewCatalogDetail, _btnSubscribe, _btnCancel, _btnRenew, _btnMeters, btnRefreshAll });
        actionsCard.Controls.Add(actionsFlow);
        actionsCard.Controls.Add(lblActionsTitle);

        var mySubsCard = HomelyUi.MakeCardPanel(new Padding(14));
        mySubsCard.Dock = DockStyle.Fill;
        HomelyUi.StyleGrid(_gridSubs, _palette);
        _gridSubs.Dock = DockStyle.Fill;

        var subsHeader = new Panel { Dock = DockStyle.Top, Height = 36 };
        var lblSubsTitle = ServiceUiHelper.MakeLabel("Dịch vụ tôi đang sử dụng", HomelyUi.FontSection, ThemeHelper.TextPrimary);
        lblSubsTitle.Dock = DockStyle.Left;
        lblSubsTitle.AutoSize = true;
        _btnViewSubDetail = ServiceUiHelper.MakeOutlineBtn("Xem chi tiết đã đăng ký", _palette);
        _btnViewSubDetail.Dock = DockStyle.Right;
        _btnViewSubDetail.Height = 30;
        subsHeader.Controls.Add(lblSubsTitle);
        subsHeader.Controls.Add(_btnViewSubDetail);

        mySubsCard.Controls.Add(_gridSubs);
        mySubsCard.Controls.Add(subsHeader);

        rightStack.Controls.Add(actionsCard, 0, 0);
        rightStack.Controls.Add(mySubsCard, 0, 1);

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightStack, 1, 0);

        subLayout.Controls.Add(filterCard, 0, 0);
        subLayout.Controls.Add(_pnlNoContractBanner, 0, 1);
        subLayout.Controls.Add(split, 0, 2);
        tabSubs.Controls.Add(subLayout);

        // --- TAB 2: LỊCH SỬ ĐÃ ĐÓNG TIỀN ---
        var tabHist = new TabPage("Lịch sử đã đóng tiền") { BackColor = ThemeHelper.PageBg, Padding = new Padding(4) };
        var histLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        histLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        histLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var histFilterCard = HomelyUi.MakeCardPanel(new Padding(12, 10, 12, 10));
        histFilterCard.Dock = DockStyle.Fill;
        histFilterCard.AutoSize = true;
        histFilterCard.Margin = new Padding(0, 0, 0, 10);
        var histFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        _cboHistCat.Items.AddRange(new object[] { "Tất cả", "Tiền phòng", "Cố định", "Điện nước", "Tùy chọn - Đăng ký mới", "Tùy chọn - Gia hạn" });
        _cboHistCat.SelectedIndex = 0;
        var btnHistFilter = ServiceUiHelper.MakePrimaryBtn("Lọc lịch sử", _palette);
        histFlow.Controls.AddRange(new Control[]
        {
            ServiceUiHelper.MakeLabel("Loại:", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary), _cboHistCat,
            ServiceUiHelper.MakeLabel("Từ ngày:", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary), _dtpHistFrom,
            ServiceUiHelper.MakeLabel("Đến ngày:", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary), _dtpHistTo,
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

        tabs.TabPages.Add(tabSubs);
        tabs.TabPages.Add(tabHist);

        layout.Controls.Add(headerCard, 0, 0);
        layout.Controls.Add(kpiRow, 0, 1);
        layout.Controls.Add(tabs, 0, 2);
        Controls.Add(layout);

        // Events
        btnSearch.Click += async (_, _) => await LoadDataAsync();
        btnRefresh.Click += async (_, _) => await LoadDataAsync();
        btnRefreshAll.Click += async (_, _) => await LoadDataAsync();
        _cboStatus.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) await LoadDataAsync(); };
        _gridCatalog.SelectionChanged += (_, _) => UpdateActionButtons();
        _gridSubs.SelectionChanged += (_, _) => UpdateActionButtons();
        _gridSubs.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) ShowSubDetailPopup(); };

        btnHistFilter.Click += async (_, _) => await LoadPaidHistoryAsync();
        _cboHistCat.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) await LoadPaidHistoryAsync(); };
        _gridHistory.SelectionChanged += (_, _) => RenderSelectedHistoryDetail();

        _btnViewCatalogDetail.Click += (_, _) => ShowCatalogDetailPopup();
        _btnSubscribe.Click += async (_, _) =>
        {
            var cat = SelectedCatalog();
            using var dlg = new UserSubscribeServicePopup(_avail, cat?.ServiceId);
            if (dlg.ShowDialog(FindForm()) == DialogResult.OK) await LoadDataAsync();
        };
        _btnRenew.Click += async (_, _) => await RenewSelectedAsync();
        _btnCancel.Click += async (_, _) => await CancelSelectedAsync();
        _btnViewSubDetail.Click += (_, _) => ShowSubDetailPopup();
        _btnMeters.Click += (_, _) =>
        {
            using var dlg = new UserMeterHistoryPopup();
            dlg.ShowDialog(FindForm());
        };

        Load += async (_, _) => await LoadDataAsync();
    }

    private UserAvailableServiceDto? SelectedCatalog()
    {
        if (_gridCatalog.CurrentRow == null || _gridCatalog.CurrentRow.Index < 0 || _gridCatalog.CurrentRow.Index >= _avail.Count) return null;
        return _avail[_gridCatalog.CurrentRow.Index];
    }

    private UserSubscriptionDto? SelectedSub()
    {
        if (_gridSubs.CurrentRow == null || _gridSubs.CurrentRow.Index < 0 || _gridSubs.CurrentRow.Index >= _subs.Count) return null;
        return _subs[_gridSubs.CurrentRow.Index];
    }

    private async Task LoadDataAsync()
    {
        try
        {
            var stats = await UserApi.GetServiceStatsAsync();
            var availRes = await UserApi.ListAvailableServicesAsync();

            _hasActiveContract = (stats?.HasActiveContract == true) && (availRes?.HasActiveContract == true);
            _pnlNoContractBanner.Visible = !_hasActiveContract;

            if (!_hasActiveContract)
            {
                _lblActive.Text = "0";
                _lblPending.Text = "0";
                _lblMonthlyCost.Text = HomelyUi.FormatVnd(0);
                _lblExpiring.Text = "0";
                _avail = new();
                _subs = new();
                _gridCatalog.DataSource = null;
                _gridSubs.DataSource = null;
                UpdateActionButtons();
                await LoadPaidHistoryAsync();
                return;
            }

            if (stats != null)
            {
                _lblActive.Text = stats.ActiveCount.ToString();
                _lblPending.Text = stats.PendingCount.ToString();
                _lblMonthlyCost.Text = HomelyUi.FormatVnd(stats.MonthlyCost);
                _lblExpiring.Text = stats.ExpiringCount.ToString();
            }

            _avail = availRes?.Items ?? new();
            _gridCatalog.DataSource = _avail.Select(a => new
            {
                Ma = a.ServiceCode,
                TenDichVu = a.ServiceName,
                LoaiTinhPhi = a.IsMetered ? "Theo chỉ số" : (!a.RequiresSubscription || string.Equals(a.ServiceType, "Fixed", StringComparison.OrdinalIgnoreCase) ? "Cố định" : "Tùy chọn"),
                DonVi = a.Unit,
                DonGia = HomelyUi.FormatVnd(a.UnitPrice),
                TrangThai = a.Status == "ACTIVE" ? "Đang cung cấp" : "Ngừng cung cấp"
            }).ToList();

            var st = _cboStatus.SelectedIndex switch
            {
                1 => "ACTIVE",
                2 => "PENDING_PAYMENT",
                3 => "PENDING",
                4 => "CANCELLED",
                5 => "REJECTED",
                _ => "ALL"
            };
            _subs = await UserApi.ListMySubscriptionsAsync(st, _txtSearch.Text.Trim()) ?? new();
            _gridSubs.DataSource = _subs.Select(s => new
            {
                DichVu = s.ServiceName,
                Loai = s.IsFixed ? "Cố định" : "Tùy chọn",
                SL = s.Quantity,
                BienSo = string.IsNullOrWhiteSpace(s.LicensePlate) ? "-" : s.LicensePlate,
                ThoiGian = $"{FormatDateDisplay(s.StartDate)} - {(string.IsNullOrWhiteSpace(s.EndDate) ? "Theo HĐ" : FormatDateDisplay(s.EndDate))}",
                TrangThai = FormatSubStatus(s.Status)
            }).ToList();

            UpdateActionButtons();
            await LoadPaidHistoryAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task LoadPaidHistoryAsync()
    {
        try
        {
            var cat = _cboHistCat.SelectedItem?.ToString();
            var fromD = _dtpHistFrom.Checked ? _dtpHistFrom.Value.ToString("yyyy-MM-dd") : null;
            var toD = _dtpHistTo.Checked ? _dtpHistTo.Value.ToString("yyyy-MM-dd") : null;
            var res = await UserApi.ListMyPaidHistoryAsync(cat, fromD, toD);
            _histItems = res?.Items ?? new();
            _gridHistory.DataSource = _histItems.Select(x => new
            {
                MaGD = x.TransactionRef,
                NgayDong = FormatDateTimeDisplay(x.PaidAt),
                DichVu = x.ServiceName,
                PhanLoai = x.CategoryLabel,
                Phong = x.RoomCode,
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

    private static string FormatSubStatus(string? st) => st switch
    {
        "ACTIVE" => "Đang dùng",
        "PENDING" => "Chờ duyệt",
        "PENDING_PAYMENT" => "Chờ thanh toán",
        "CANCELLED" => "Đã hủy",
        "REJECTED" => "Bị từ chối",
        "EXPIRED" => "Hết hạn",
        _ => st ?? "-"
    };

    private static string FormatDateDisplay(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "—";
        return DateTime.TryParse(raw, out var dt) ? dt.ToString("dd/MM/yyyy") : raw;
    }

    private void UpdateActionButtons()
    {
        if (!_hasActiveContract)
        {
            _btnViewCatalogDetail.Enabled = false;
            _btnSubscribe.Enabled = false;
            _btnViewSubDetail.Enabled = false;
            _btnRenew.Enabled = false;
            _btnCancel.Enabled = false;
            _btnMeters.Enabled = false;
            return;
        }

        _btnMeters.Enabled = true;
        var cat = SelectedCatalog();
        _btnViewCatalogDetail.Enabled = cat != null;
        bool isOpt = cat != null && !cat.IsMetered && cat.RequiresSubscription && !string.Equals(cat.ServiceType, "Fixed", StringComparison.OrdinalIgnoreCase);
        _btnSubscribe.Enabled = isOpt;

        var s = SelectedSub();
        _btnViewSubDetail.Enabled = s != null;
        _btnRenew.Enabled = s != null && !s.IsFixed && s.Status == "ACTIVE";
        _btnCancel.Enabled = s != null && !s.IsFixed && (s.Status is "PENDING" or "PENDING_PAYMENT" or "ACTIVE") && s.CanCancel;
    }

    private void ShowCatalogDetailPopup()
    {
        var cat = SelectedCatalog();
        if (cat == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 dịch vụ ở danh mục bên trái."); return; }
        var loaiText = cat.IsMetered ? "Theo chỉ số đồng hồ" : (!cat.RequiresSubscription || string.Equals(cat.ServiceType, "Fixed", StringComparison.OrdinalIgnoreCase) ? "Cố định (Mặc định theo hợp đồng)" : "Tùy chọn (Đăng ký theo nhu cầu)");
        var info =
            $"Mã dịch vụ: {cat.ServiceCode}\n" +
            $"Tên dịch vụ: {cat.ServiceName}\n" +
            $"Nhóm dịch vụ: {cat.Category}\n" +
            $"Loại tính phí: {loaiText}\n" +
            $"Đơn vị tính: {cat.Unit}\n" +
            $"Đơn giá hiện hành: {HomelyUi.FormatVnd(cat.UnitPrice)} / {cat.BillingUnit}\n" +
            $"Trạng thái: {(cat.Status == "ACTIVE" ? "Đang cung cấp" : "Ngừng cung cấp")}\n" +
            $"Mô tả: {(string.IsNullOrWhiteSpace(cat.Description) ? "Áp dụng theo quy định tòa nhà" : cat.Description)}";
        ShowInfoModal($"Chi tiết dịch vụ — {cat.ServiceName}", info);
    }

    private void ShowSubDetailPopup()
    {
        var s = SelectedSub();
        if (s == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 dịch vụ trong danh sách đang sử dụng."); return; }
        var info =
            $"Mã dịch vụ: {s.ServiceCode}\n" +
            $"Tên dịch vụ: {s.ServiceName}\n" +
            $"Phân loại: {(s.IsFixed ? "Dịch vụ cố định (theo hợp đồng)" : $"Dịch vụ tùy chọn ({s.BillingUnit})")}\n" +
            $"Đơn giá: {HomelyUi.FormatVnd(s.UnitPrice)} / {s.BillingUnit}\n" +
            $"Số lượng: {s.Quantity}\n" +
            $"Biển số xe: {(string.IsNullOrWhiteSpace(s.LicensePlate) ? "Không có" : s.LicensePlate)}\n" +
            $"Thời gian: {FormatDateDisplay(s.StartAt ?? s.StartDate)} → {(string.IsNullOrWhiteSpace(s.EndAt ?? s.EndDate) ? "Theo hợp đồng" : FormatDateDisplay(s.EndAt ?? s.EndDate))}\n" +
            $"Tổng tiền gói: {HomelyUi.FormatVnd(s.TotalAmount)}\n" +
            $"Mã hóa đơn: {(string.IsNullOrWhiteSpace(s.InvoiceCode) ? "—" : s.InvoiceCode)}\n" +
            $"Trạng thái hóa đơn: {(string.IsNullOrWhiteSpace(s.InvoiceStatus) ? "—" : s.InvoiceStatus)}\n" +
            $"Trạng thái dịch vụ: {FormatSubStatus(s.Status)}";
        ShowInfoModal($"Chi tiết đã đăng ký — {s.ServiceName}", info);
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
            Text = body.Replace("\n", Environment.NewLine)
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

    private async Task RenewSelectedAsync()
    {
        var s = SelectedSub();
        if (s == null || s.IsFixed || s.Status != "ACTIVE") return;
        using var dlg = new RenewServiceDialog(s);
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
            await LoadDataAsync();
    }

    private async Task CancelSelectedAsync()
    {
        var s = SelectedSub();
        if (s == null) return;
        if (s.IsFixed)
        {
            HomelyUi.ShowError("Dịch vụ cố định bắt buộc của tòa nhà không thể tự hủy.");
            return;
        }
        if (!HomelyUi.Confirm($"Xác nhận hủy dịch vụ \"{s.ServiceName}\"?")) return;
        try
        {
            var res = await UserApi.CancelSubscriptionAsync(s.SubscriptionId);
            HomelyUi.ShowInfo(res?.Message ?? "Đã hủy dịch vụ.");
            await LoadDataAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private sealed class RenewServiceDialog : Form
    {
        private readonly UserSubscriptionDto _sub;
        private readonly DateTime _minStart;
        private readonly DateTimePicker _dtpStart = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy HH:mm", Font = HomelyUi.FontBody };
        private readonly NumericUpDown _numDur = new() { Minimum = 1, Maximum = 365, Value = 1, Font = HomelyUi.FontBody };
        private readonly Label _lblCalc;
        private readonly Button _btnOk;

        public RenewServiceDialog(UserSubscriptionDto sub)
        {
            _sub = sub;
            Text = $"Gia hạn dịch vụ: {sub.ServiceName}";
            Size = new Size(500, 420);
            MinimumSize = new Size(460, 380);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = ThemeHelper.PageBg;
            ShowInTaskbar = false;

            _minStart = DateTime.TryParse(sub.EndAt ?? sub.EndDate, out var dt) ? dt : DateTime.Now;
            _dtpStart.MinDate = _minStart;
            _dtpStart.Value = _minStart;

            var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 16, 14) };
            var tbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            ServiceUiHelper.AddField(tbl, $"Thời gian bắt đầu gia hạn (>= {_minStart:dd/MM/yyyy HH:mm}) *", _dtpStart);
            ServiceUiHelper.AddField(tbl, $"Thời lượng gia hạn ({sub.BillingUnit}) *", _numDur);

            _lblCalc = ServiceUiHelper.MakeLabel("—", HomelyUi.FontBodyBold, ThemeHelper.UserGreen.Primary);
            _lblCalc.MaximumSize = new Size(430, 0);
            tbl.RowCount++;
            tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tbl.Controls.Add(_lblCalc, 0, tbl.RowCount - 1);
            body.Controls.Add(tbl);

            var footer = ServiceUiHelper.MakeFooter(out var flow);
            _btnOk = ServiceUiHelper.MakePrimaryBtn("Tạo hóa đơn gia hạn", ThemeHelper.UserGreen);
            var btnCancel = ServiceUiHelper.MakeOutlineBtn("Đóng");
            btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
            _btnOk.Click += async (_, _) => await ConfirmRenewAsync();
            flow.Controls.Add(_btnOk);
            flow.Controls.Add(btnCancel);

            var header = new Panel { Dock = DockStyle.Top, Height = 76, BackColor = ThemeHelper.UserGreen.Primary, Padding = new Padding(20, 10, 20, 8) };
            header.Controls.Add(new Label { Text = "Gia hạn dịch vụ tùy chọn", Font = new Font("Segoe UI", 13.5F, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, UseMnemonic = false, Location = new Point(20, 10) });
            header.Controls.Add(new Label { Text = "Thời hạn sẽ được nối dài sau khi bạn thanh toán hóa đơn gia hạn.", Font = HomelyUi.FontSubtitle, ForeColor = Color.FromArgb(235, 250, 240), AutoSize = true, MaximumSize = new Size(440, 0), UseMnemonic = false, Location = new Point(20, 38) });

            Controls.Add(body);
            Controls.Add(footer);
            Controls.Add(header);

            _dtpStart.ValueChanged += (_, _) => UpdateCalc();
            _numDur.ValueChanged += (_, _) => UpdateCalc();
            UpdateCalc();
        }

        private void UpdateCalc()
        {
            int dur = (int)_numDur.Value;
            DateTime start = _dtpStart.Value;
            DateTime end = _sub.BillingUnit switch
            {
                "Ngày" => start.AddDays(dur),
                "Năm" => start.AddYears(dur),
                _ => start.AddMonths(dur)
            };
            decimal total = _sub.UnitPrice * dur * Math.Max(1, _sub.Quantity);
            _lblCalc.Text =
                $"Thời gian kết thúc mới (sau khi đóng tiền): {end:dd/MM/yyyy HH:mm}\n" +
                $"Hạn thanh toán: Trước {start:dd/MM/yyyy HH:mm}\n" +
                $"Số tiền cần đóng: {HomelyUi.FormatVnd(total)} ({dur} {_sub.BillingUnit})";
        }

        private async Task ConfirmRenewAsync()
        {
            _btnOk.Enabled = false;
            try
            {
                var res = await UserApi.RenewSubscriptionAsync(_sub.SubscriptionId, _dtpStart.Value.ToString("yyyy-MM-ddTHH:mm:ss"), (int)_numDur.Value);
                HomelyUi.ShowInfo(res?.Message ?? "Đã tạo hóa đơn gia hạn dịch vụ.");
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
            finally { if (!IsDisposed) _btnOk.Enabled = true; }
        }
    }
}
