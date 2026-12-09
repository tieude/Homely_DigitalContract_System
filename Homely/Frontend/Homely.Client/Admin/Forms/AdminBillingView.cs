using Homely.Client.Admin.Api;
using Homely.Client.Admin.Dtos;
using Homely.Client.Admin.Popups;
using Homely.Client.Shared.UI;

namespace Homely.Client.Admin.Forms;

public sealed class AdminBillingView : UserControl
{
    private readonly Label _lblTotal;
    private readonly Label _lblUnpaid;
    private readonly Label _lblPaid;
    private readonly Label _lblRealPaid;
    private Label _lblDemoSub = null!;

    private readonly ComboBox _cboMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 135 };
    private readonly CheckBox _chkMonth = new() { Checked = false, Width = 20 };
    private readonly ComboBox _cboMonth = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 105 };
    private readonly ComboBox _cboStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly TextBox _txtSearch = new() { Width = 195, PlaceholderText = "Mã hóa đơn" };
    private readonly DataGridView _gridInvoices = new();
    private readonly Label _lblPaging = new();
    private readonly Button _btnPrev = HomelyUi.MakeOutlineButton("< Trước", 82, 30);
    private readonly Button _btnNext = HomelyUi.MakeOutlineButton("Sau >", 82, 30);

    // Right top: Detail
    private readonly Label _lblDetTitle = new();
    private readonly Label _lblDetMeta = new();
    private readonly Label _lblDetStatus = new();
    private readonly DataGridView _gridItems = new();
    private readonly Label _lblDetFooter = new();

    private List<AdminInvoiceDto> _invoices = new();
    private int _page = 1;
    private const int PageSize = 15;
    private long _total;

    public AdminBillingView()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 114));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // 1. Header + Toolbar matching Screenshot 3
        var header = new Panel { Dock = DockStyle.Fill };
        header.Controls.Add(new Label { Text = "Quản lý hóa đơn", Font = HomelyUi.FontTitle, ForeColor = ThemeHelper.TextPrimary, Location = new Point(0, 0), AutoSize = true, UseMnemonic = false });

        var toolbar = new FlowLayoutPanel { Location = new Point(0, 42), Size = new Size(920, 38), WrapContents = false };
        var btnCreate = HomelyUi.MakePrimaryButton("+ Tạo hóa đơn", ThemeHelper.AdminBlue, 130, 32);
        var btnPricing = HomelyUi.MakeOutlineButton("Quản lý bảng giá", 135, 32);
        var btnReconcile = HomelyUi.MakeOutlineButton("Đối soát", 95, 32);
        foreach (Button b in new[] { btnCreate, btnPricing, btnReconcile }) b.AutoSize = true;

        _cboMode.Items.AddRange(new object[] { "Thật + DEMO", "Chỉ hóa đơn thật", "Chỉ DEMO" });
        _cboMode.SelectedIndex = 0;
        _cboMode.Margin = new Padding(8, 4, 0, 0);

        toolbar.Controls.AddRange(new Control[] { btnCreate, btnPricing, btnReconcile, _cboMode });
        header.Controls.Add(toolbar);

        // 2. KPI Row matching Screenshot 3
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Padding = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Tổng hóa đơn", out _lblTotal, "Theo bộ lọc danh sách", ThemeHelper.AdminBlue, true), 0, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Chưa thanh toán", out _lblUnpaid, "Theo bộ lọc danh sách", ThemeHelper.AdminBlue), 1, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Đã thanh toán", out _lblPaid, "Theo bộ lọc danh sách", ThemeHelper.AdminBlue), 2, 0);

        var realCard = HomelyUi.MakeKpiCard("Thực thu", out _lblRealPaid, "DEMO 0 đ", ThemeHelper.AdminBlue);
        _lblDemoSub = HomelyUi.FindKpiSubLabel(realCard);
        kpiRow.Controls.Add(realCard, 3, 0);

        // 3. Split: Left 58% table | Right 42% (Detail + Lập hóa đơn theo kỳ)
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));

        var leftCard = HomelyUi.MakeCardPanel(new Padding(14));
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 10, 0);

        var leftTop = new Panel { Dock = DockStyle.Top, Height = 72 };
        leftTop.Controls.Add(new Label { Text = "Danh sách hóa đơn", Font = HomelyUi.FontSection, Location = new Point(0, 2), AutoSize = true, UseMnemonic = false });

        var filterFlow = new FlowLayoutPanel { Location = new Point(0, 34), Size = new Size(780, 34), WrapContents = false };
        _cboMonth.Items.Add("11/2026");
        _cboMonth.SelectedIndex = 0;
        _cboStatus.Items.AddRange(new object[] { "Trạng thái", "UNPAID", "PARTIAL", "PAID", "OVERDUE", "CANCELLED" });
        _cboStatus.SelectedIndex = 0;
        var btnSearch = HomelyUi.MakePrimaryButton("Tìm", ThemeHelper.AdminBlue, 68, 28);
        btnSearch.AutoSize = true;
        filterFlow.Controls.AddRange(new Control[] { _chkMonth, _cboMonth, _cboStatus, _txtSearch, btnSearch });
        leftTop.Controls.Add(filterFlow);

        HomelyUi.StyleGrid(_gridInvoices, ThemeHelper.AdminBlue);
        _gridInvoices.Dock = DockStyle.Fill;
        _gridInvoices.SelectionChanged += async (_, _) => await LoadDetailAsync();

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

        leftCard.Controls.Add(_gridInvoices);
        leftCard.Controls.Add(leftBottom);
        leftCard.Controls.Add(leftTop);

        // Right Stack: Top Detail Card + Bottom Period Billing Card
        var rightStack = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 68));
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 32));

        var detCard = HomelyUi.MakeCardPanel(new Padding(16));
        detCard.Dock = DockStyle.Fill;
        detCard.Margin = new Padding(0, 0, 0, 10);

        var detTop = new Panel { Dock = DockStyle.Top, Height = 64 };
        _lblDetTitle.Font = HomelyUi.FontSection;
        _lblDetTitle.Location = new Point(0, 0);
        _lblDetTitle.AutoSize = true;
        _lblDetTitle.Text = "Chi tiết hóa đơn";
        _lblDetMeta.Font = HomelyUi.FontSubtitle;
        _lblDetMeta.ForeColor = ThemeHelper.TextMuted;
        _lblDetMeta.Location = new Point(0, 24);
        _lblDetMeta.AutoSize = true;
        _lblDetStatus.Font = HomelyUi.FontSubtitle;
        _lblDetStatus.Location = new Point(0, 42);
        _lblDetStatus.AutoSize = true;
        detTop.Controls.AddRange(new Control[] { _lblDetTitle, _lblDetMeta, _lblDetStatus });

        HomelyUi.StyleGrid(_gridItems, ThemeHelper.AdminBlue);
        _gridItems.Dock = DockStyle.Fill;

        var detBottom = new Panel { Dock = DockStyle.Bottom, Height = 68, Padding = new Padding(0, 6, 0, 0) };
        _lblDetFooter.Font = HomelyUi.FontBodyBold;
        _lblDetFooter.Location = new Point(0, 4);
        _lblDetFooter.AutoSize = true;
        var btnAdjust = HomelyUi.MakeOutlineButton("Điều chỉnh / hủy", 130, 32);
        btnAdjust.AutoSize = true;
        btnAdjust.Location = new Point(0, 30);
        detBottom.Controls.AddRange(new Control[] { _lblDetFooter, btnAdjust });

        detCard.Controls.Add(_gridItems);
        detCard.Controls.Add(detBottom);
        detCard.Controls.Add(detTop);

        var periodCard = HomelyUi.MakeCardPanel(new Padding(16));
        periodCard.Dock = DockStyle.Fill;
        periodCard.Controls.Add(new Label { Text = "Lập hóa đơn theo kỳ", Font = HomelyUi.FontSection, Location = new Point(16, 12), AutoSize = true, UseMnemonic = false });
        periodCard.Controls.Add(new Label { Text = "Chọn kỳ và căn hộ để xem giá áp dụng, nhập điện nước và tính trước khi phát hành.", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Location = new Point(16, 38), MaximumSize = new Size(380, 0), AutoSize = true });
        var btnWizard = HomelyUi.MakePrimaryButton("Mở quy trình lập", ThemeHelper.AdminBlue, 145, 34);
        var btnDebts = HomelyUi.MakeOutlineButton("Công nợ theo căn", 135, 34);
        btnWizard.AutoSize = true;
        btnDebts.AutoSize = true;
        btnWizard.Location = new Point(16, 86);
        btnDebts.Location = new Point(172, 86);
        periodCard.Controls.AddRange(new Control[] { btnWizard, btnDebts });

        rightStack.Controls.Add(detCard, 0, 0);
        rightStack.Controls.Add(periodCard, 0, 1);

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightStack, 1, 0);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(kpiRow, 0, 1);
        layout.Controls.Add(split, 0, 2);
        Controls.Add(layout);

        // Events
        btnSearch.Click += async (_, _) => { _page = 1; await LoadDataAsync(); };
        _cboMode.SelectedIndexChanged += async (_, _) => { if (_cboMode.Focused) { _page = 1; await LoadDataAsync(); } };
        _btnPrev.Click += async (_, _) => { if (_page > 1) { _page--; await LoadDataAsync(); } };
        _btnNext.Click += async (_, _) => { if (_page * PageSize < _total) { _page++; await LoadDataAsync(); } };

        btnCreate.Click += async (_, _) =>
        {
            try
            {
                var opts = await AdminApi.GetInvoiceOptionsAsync();
                if (opts == null || opts.Rooms.Count == 0) { HomelyUi.ShowInfo("Chưa có phòng đang ở."); return; }
                using var dlg = new CreateInvoiceDialog(opts.Rooms);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadDataAsync();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        btnPricing.Click += (_, _) =>
        {
            using var dlg = new PriceManagementDialog();
            dlg.ShowDialog(this);
        };
        btnReconcile.Click += async (_, _) =>
        {
            try
            {
                var data = await AdminApi.GetReconciliationAsync();
                if (data == null) return;
                using var dlg = new SepayHistoryDialog(data);
                dlg.ShowDialog(this);
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        btnAdjust.Click += async (_, _) =>
        {
            var inv = Selected();
            if (inv == null) { HomelyUi.ShowInfo("Vui lòng chọn 1 hóa đơn."); return; }
            try
            {
                var detail = await AdminApi.GetInvoiceDetailAsync(inv.InvoiceId);
                if (detail == null) return;
                using var dlg = new InvoiceAdjustmentDialog(detail);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadDataAsync();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        btnWizard.Click += async (_, _) =>
        {
            try
            {
                var opts = await AdminApi.GetInvoiceOptionsAsync();
                if (opts == null || opts.Rooms.Count == 0) { HomelyUi.ShowInfo("Chưa có phòng đang ở."); return; }
                using var dlg = new PeriodBillingWizardDialog(opts);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadDataAsync();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        btnDebts.Click += async (_, _) =>
        {
            try
            {
                var res = await AdminApi.GetDebtsByRoomAsync();
                using var dlg = new RoomDebtsDialog(res?.Items ?? new());
                dlg.ShowDialog(this);
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };

        Load += async (_, _) => await LoadDataAsync();
    }

    private AdminInvoiceDto? Selected()
    {
        if (_gridInvoices.CurrentRow == null || _gridInvoices.CurrentRow.Index < 0 || _gridInvoices.CurrentRow.Index >= _invoices.Count) return null;
        return _invoices[_gridInvoices.CurrentRow.Index];
    }

    private static string FormatStatus(string st) => st switch
    {
        "UNPAID" => "Chưa thanh toán",
        "PARTIAL" => "Thu một phần",
        "PAID" => "Đã thanh toán",
        "OVERDUE" => "Quá hạn",
        "CANCELLED" => "Đã hủy",
        _ => st
    };

    private async Task LoadDataAsync()
    {
        try
        {
            var mode = _cboMode.SelectedIndex switch { 1 => "REAL", 2 => "DEMO", _ => "ALL" };
            var st = _cboStatus.SelectedIndex <= 0 ? null : _cboStatus.SelectedItem?.ToString();
            string? monthFilter = null;
            if (_chkMonth.Checked && _cboMonth.SelectedItem != null)
            {
                var parts = _cboMonth.SelectedItem.ToString()!.Split('/');
                if (parts.Length == 2) monthFilter = $"{parts[1]}-{parts[0]}";
            }

            var invRes = await AdminApi.ListInvoicesAsync(_txtSearch.Text.Trim(), st, mode, monthFilter, _page, PageSize);
            if (invRes == null) return;

            _invoices = invRes.Items;
            _total = invRes.Total;
            if (invRes.Summary != null)
            {
                _lblTotal.Text = invRes.Summary.Total.ToString();
                _lblUnpaid.Text = invRes.Summary.Unpaid.ToString();
                _lblPaid.Text = invRes.Summary.Paid.ToString();
                _lblRealPaid.Text = HomelyUi.FormatVnd(invRes.Summary.PaidAmount);
                _lblDemoSub.Text = $"DEMO {HomelyUi.FormatVnd(invRes.Summary.DemoReceived)}";
            }

            _gridInvoices.DataSource = _invoices.Select(i => new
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
            _lblDetTitle.Text = "Chi tiết hóa đơn";
            _lblDetMeta.Text = "—";
            _lblDetStatus.Text = "";
            _lblDetFooter.Text = "";
            _gridItems.DataSource = null;
            return;
        }
        _lblDetTitle.Text = inv.InvoiceCode;
        _lblDetMeta.Text = $"{inv.RoomCode} · Kỳ {inv.BillingPeriod ?? "—"} · Hạn {inv.DueDate}";
        _lblDetStatus.Text = FormatStatus(inv.Status);
        _lblDetFooter.Text = $"Tổng {HomelyUi.FormatVnd(inv.TotalAmount)} · Đã thu {HomelyUi.FormatVnd(inv.PaidAmount)} · Còn {HomelyUi.FormatVnd(inv.RemainingAmount)}";
        try
        {
            var detail = await AdminApi.GetInvoiceDetailAsync(inv.InvoiceId);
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
