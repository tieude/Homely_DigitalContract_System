using Homely.Client.Shared.UI;
using Homely.Client.User.Api;
using Homely.Client.User.Dtos;
using Homely.Client.User.Popups;

namespace Homely.Client.User.Forms;

public sealed class UserBillingView : UserControl
{
    private readonly Label _lblUnpaid;
    private readonly Label _lblPaid;
    private readonly Label _lblOutstanding;
    private readonly Label _lblNearestDue;

    private readonly CheckBox _chkMonth = new() { Checked = false, Width = 20 };
    private readonly ComboBox _cboMonth = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 105 };
    private readonly ComboBox _cboStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly TextBox _txtSearch = new() { Width = 195, PlaceholderText = "Mã hóa đơn" };
    private readonly DataGridView _grid = new();
    private readonly Label _lblPaging = new();
    private readonly Button _btnPrev = HomelyUi.MakeOutlineButton("< Trước", 82, 30);
    private readonly Button _btnNext = HomelyUi.MakeOutlineButton("Sau >", 82, 30);

    private readonly Label _lblVietQrSummary = new();
    private readonly DataGridView _gridItems = new();
    private readonly Label _lblDetailTitle = new();
    private readonly Label _lblDetailMeta = new();
    private readonly Label _lblDetailStatus = new();
    private readonly Label _lblDetailFooter = new();

    private List<UserInvoiceDto> _items = new();
    private int _page = 1;
    private const int PageSize = 15;
    private long _total;

    public UserBillingView()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 114));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // 1. Header
        var header = new Panel { Dock = DockStyle.Fill };
        header.Controls.Add(new Label { Text = "Hóa đơn & Thanh toán", Font = HomelyUi.FontTitle, ForeColor = ThemeHelper.TextPrimary, Location = new Point(0, 0), AutoSize = true, UseMnemonic = false });
        header.Controls.Add(new Label { Text = "Tổng quan hóa đơn chung theo căn hộ.", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Location = new Point(0, 30), AutoSize = true, UseMnemonic = false });

        // 2. KPI Row matching Screenshot 1
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Padding = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Chưa thanh toán", out _lblUnpaid, "Hóa đơn còn số dư", ThemeHelper.UserGreen, true), 0, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Đã thanh toán", out _lblPaid, "Đã thanh toán đủ", ThemeHelper.UserGreen), 1, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Tổng cần đóng", out _lblOutstanding, "Số dư của bạn", ThemeHelper.UserGreen), 2, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Hạn gần nhất", out _lblNearestDue, "Hóa đơn chưa trả", ThemeHelper.UserGreen), 3, 0);

        // 3. Split: Left 58% table | Right 42% (Thanh toán VietQR + Chi tiết hóa đơn)
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));

        var leftCard = HomelyUi.MakeCardPanel(new Padding(14));
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 10, 0);

        var leftTop = new Panel { Dock = DockStyle.Top, Height = 72 };
        leftTop.Controls.Add(new Label { Text = "Hóa đơn của bạn", Font = HomelyUi.FontSection, Location = new Point(0, 2), AutoSize = true, UseMnemonic = false });

        var filterFlow = new FlowLayoutPanel { Location = new Point(0, 34), Size = new Size(780, 34), WrapContents = false };
        _cboMonth.Items.Add("11/2026");
        _cboMonth.SelectedIndex = 0;
        _cboStatus.Items.AddRange(new object[] { "Trạng thái", "UNPAID", "PARTIAL", "PAID", "OVERDUE" });
        _cboStatus.SelectedIndex = 0;
        var btnSearch = HomelyUi.MakePrimaryButton("Tìm", ThemeHelper.UserGreen, 68, 28);
        btnSearch.AutoSize = true;
        filterFlow.Controls.AddRange(new Control[] { _chkMonth, _cboMonth, _cboStatus, _txtSearch, btnSearch });
        leftTop.Controls.Add(filterFlow);

        HomelyUi.StyleGrid(_grid, ThemeHelper.UserGreen);
        _grid.Dock = DockStyle.Fill;
        _grid.SelectionChanged += async (_, _) => await LoadDetailAsync();

        var leftBottom = new Panel { Dock = DockStyle.Bottom, Height = 36, Padding = new Padding(0, 4, 0, 0) };
        _btnPrev.AutoSize = true;
        _btnNext.AutoSize = true;
        _btnPrev.Location = new Point(0, 4);
        _btnNext.Location = new Point(88, 4);
        _lblPaging.Location = new Point(182, 10);
        _lblPaging.AutoSize = true;
        _lblPaging.Font = HomelyUi.FontSubtitle;
        _lblPaging.ForeColor = ThemeHelper.TextMuted;
        leftBottom.Controls.AddRange(new Control[] { _btnPrev, _btnNext, _lblPaging });

        leftCard.Controls.Add(_grid);
        leftCard.Controls.Add(leftBottom);
        leftCard.Controls.Add(leftTop);

        // Right Stack: Top Thanh toán VietQR + Bottom Detail
        var rightStack = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 36));
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 64));

        var payCard = HomelyUi.MakeCardPanel(new Padding(16));
        payCard.Dock = DockStyle.Fill;
        payCard.Margin = new Padding(0, 0, 0, 10);
        payCard.Controls.Add(new Label { Text = "Thanh toán VietQR", Font = HomelyUi.FontSection, Location = new Point(16, 12), AutoSize = true, UseMnemonic = false });

        var btnPay = HomelyUi.MakePrimaryButton("Thanh toán VietQR", ThemeHelper.UserGreen, 145, 32);
        var btnHistory = HomelyUi.MakeOutlineButton("Lịch sử", 85, 32);
        var btnRefresh = HomelyUi.MakeOutlineButton("Cập nhật", 95, 32);
        foreach (Button b in new[] { btnPay, btnHistory, btnRefresh }) b.AutoSize = true;

        btnPay.Location = new Point(16, 44);
        btnHistory.Location = new Point(168, 44);
        btnRefresh.Location = new Point(260, 44);

        _lblVietQrSummary.Location = new Point(16, 86);
        _lblVietQrSummary.MaximumSize = new Size(380, 0);
        _lblVietQrSummary.AutoSize = true;
        _lblVietQrSummary.Font = HomelyUi.FontSubtitle;
        _lblVietQrSummary.ForeColor = ThemeHelper.TextMuted;
        _lblVietQrSummary.Text = "Nhấn Thanh toán VietQR để tạo mã QR động và tự động xác nhận qua SePay.";
        payCard.Controls.AddRange(new Control[] { btnPay, btnHistory, btnRefresh, _lblVietQrSummary });

        var detCard = HomelyUi.MakeCardPanel(new Padding(16));
        detCard.Dock = DockStyle.Fill;
        var detTop = new Panel { Dock = DockStyle.Top, Height = 64 };
        _lblDetailTitle.Font = HomelyUi.FontSection;
        _lblDetailTitle.Location = new Point(0, 0);
        _lblDetailTitle.AutoSize = true;
        _lblDetailTitle.Text = "Chi tiết hóa đơn";
        _lblDetailMeta.Font = HomelyUi.FontSubtitle;
        _lblDetailMeta.ForeColor = ThemeHelper.TextMuted;
        _lblDetailMeta.Location = new Point(0, 24);
        _lblDetailMeta.AutoSize = true;
        _lblDetailStatus.Font = HomelyUi.FontSubtitle;
        _lblDetailStatus.Location = new Point(0, 42);
        _lblDetailStatus.AutoSize = true;
        detTop.Controls.AddRange(new Control[] { _lblDetailTitle, _lblDetailMeta, _lblDetailStatus });

        HomelyUi.StyleGrid(_gridItems, ThemeHelper.UserGreen);
        _gridItems.Dock = DockStyle.Fill;

        var detBottom = new Panel { Dock = DockStyle.Bottom, Height = 32, Padding = new Padding(0, 6, 0, 0) };
        _lblDetailFooter.Font = HomelyUi.FontBodyBold;
        _lblDetailFooter.Location = new Point(0, 6);
        _lblDetailFooter.AutoSize = true;
        detBottom.Controls.Add(_lblDetailFooter);

        detCard.Controls.Add(_gridItems);
        detCard.Controls.Add(detBottom);
        detCard.Controls.Add(detTop);

        rightStack.Controls.Add(payCard, 0, 0);
        rightStack.Controls.Add(detCard, 0, 1);

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightStack, 1, 0);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(kpiRow, 0, 1);
        layout.Controls.Add(split, 0, 2);
        Controls.Add(layout);

        btnRefresh.Click += async (_, _) => await LoadDataAsync();
        btnSearch.Click += async (_, _) => { _page = 1; await LoadDataAsync(); };
        _btnPrev.Click += async (_, _) => { if (_page > 1) { _page--; await LoadDataAsync(); } };
        _btnNext.Click += async (_, _) => { if (_page * PageSize < _total) { _page++; await LoadDataAsync(); } };

        btnHistory.Click += async (_, _) =>
        {
            try
            {
                var hist = await UserApi.ListPaymentHistoryAsync();
                using var dlg = new UserPaymentHistoryDialog(hist?.Items ?? new());
                dlg.ShowDialog(this);
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        btnPay.Click += async (_, _) =>
        {
            var inv = Selected();
            if (inv == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 hóa đơn."); return; }
            if (inv.Status == "PAID" || inv.RemainingAmount <= 0)
            {
                HomelyUi.ShowInfo("Hóa đơn này đã thanh toán đủ.");
                return;
            }
            using var dlg = new VietQrPaymentDialog(inv.InvoiceId, inv.InvoiceCode, inv.RemainingAmount);
            if (dlg.ShowDialog(this) == DialogResult.OK)
                await LoadDataAsync();
        };

        Load += async (_, _) => await LoadDataAsync();
    }

    private UserInvoiceDto? Selected()
    {
        if (_grid.CurrentRow == null || _grid.CurrentRow.Index < 0 || _grid.CurrentRow.Index >= _items.Count) return null;
        return _items[_grid.CurrentRow.Index];
    }

    private static string FormatStatus(string st) => st switch
    {
        "UNPAID" => "Chưa thanh toán",
        "PARTIAL" => "Thu một phần",
        "PAID" => "Đã thanh toán",
        "OVERDUE" => "Quá hạn",
        _ => st
    };

    private async Task LoadDataAsync()
    {
        try
        {
            var st = _cboStatus.SelectedIndex <= 0 ? null : _cboStatus.SelectedItem?.ToString();
            string? monthFilter = null;
            if (_chkMonth.Checked && _cboMonth.SelectedItem != null)
            {
                var parts = _cboMonth.SelectedItem.ToString()!.Split('/');
                if (parts.Length == 2) monthFilter = $"{parts[1]}-{parts[0]}";
            }

            var res = await UserApi.ListMyInvoicesAsync(st, monthFilter, _txtSearch.Text.Trim(), _page, PageSize);
            if (res == null) return;

            _items = res.Items;
            _total = res.Total;
            if (res.Stats != null)
            {
                _lblUnpaid.Text = res.Stats.Unpaid.ToString();
                _lblPaid.Text = res.Stats.Paid.ToString();
                _lblOutstanding.Text = HomelyUi.FormatVnd(res.Stats.Outstanding);
                _lblNearestDue.Text = string.IsNullOrWhiteSpace(res.Stats.NearestDue) ? "—" : res.Stats.NearestDue;
                _lblVietQrSummary.Text = $"Số dư chung {HomelyUi.FormatVnd(res.Stats.Outstanding)}.\r\nNhấn Thanh toán VietQR để tạo mã QR động và tự động xác nhận qua SePay.";
            }

            _grid.DataSource = _items.Select(i => new
            {
                MaHoaDon = i.InvoiceCode,
                Can = i.RoomCode,
                Ky = i.BillingPeriod ?? "—",
                TongTien = HomelyUi.FormatVnd(i.TotalAmount),
                TrangThai = FormatStatus(i.Status)
            }).ToList();

            var totalPages = Math.Max(1, (int)Math.Ceiling(_total / (double)PageSize));
            _lblPaging.Text = $"Trang {_page}/{totalPages} · {_total} hóa đơn";
            _btnPrev.Enabled = _page > 1;
            _btnNext.Enabled = _page * PageSize < _total;

            await LoadDetailAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task LoadDetailAsync()
    {
        var inv = Selected();
        if (inv == null)
        {
            _lblDetailTitle.Text = "Chi tiết hóa đơn";
            _lblDetailMeta.Text = "—";
            _lblDetailStatus.Text = "";
            _lblDetailFooter.Text = "";
            _gridItems.DataSource = null;
            return;
        }
        _lblDetailTitle.Text = inv.InvoiceCode;
        _lblDetailMeta.Text = $"{inv.RoomCode} · Kỳ {inv.BillingPeriod ?? "—"} · Hạn {inv.DueDate}";
        _lblDetailStatus.Text = FormatStatus(inv.Status);
        _lblDetailFooter.Text = $"Tổng {HomelyUi.FormatVnd(inv.TotalAmount)} · Đã thu {HomelyUi.FormatVnd(inv.PaidAmount)} · Còn {HomelyUi.FormatVnd(inv.RemainingAmount)}";
        try
        {
            var detail = await UserApi.GetMyInvoiceDetailAsync(inv.InvoiceId);
            _gridItems.DataSource = (detail?.Items ?? new()).Select(it => new
            {
                KhoanPhi = it.Description,
                Luong = it.QuantityLabel ?? $"{it.Quantity:g} {it.Unit}".Trim(),
                ThanhTien = HomelyUi.FormatVnd(it.Amount)
            }).ToList();
        }
        catch { _gridItems.DataSource = null; }
    }
}
