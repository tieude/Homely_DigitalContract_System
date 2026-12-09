using Homely.Client.Admin.Api;
using Homely.Client.Shared.UI;

namespace Homely.Client.Admin.Forms;

public sealed class AdminDashboardView : UserControl
{
    private readonly Label _lblTotalRooms;
    private readonly Label _lblTotalResidents;
    private readonly Label _lblUnpaidInvoices;
    private readonly Label _lblPendingRequests;
    private readonly DataGridView _gridInvoices = new();
    private readonly DataGridView _gridRequests = new();

    public AdminDashboardView()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 3,
            ColumnCount = 1
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 118));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Header
        var header = new Panel { Dock = DockStyle.Fill };
        header.Controls.Add(new Label
        {
            Text = "Tổng quan vận hành tòa nhà, hóa đơn và yêu cầu hợp đồng.",
            Font = HomelyUi.FontSubtitle,
            ForeColor = ThemeHelper.TextMuted,
            Location = new Point(0, 32),
            AutoSize = true
        });
        header.Controls.Add(new Label
        {
            Text = "Dashboard Quản trị",
            Font = HomelyUi.FontTitle,
            ForeColor = ThemeHelper.TextPrimary,
            Location = new Point(0, 2),
            AutoSize = true
        });
        var btnRefresh = HomelyUi.MakePrimaryButton("Làm mới", ThemeHelper.AdminBlue, 110, 34);
        btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnRefresh.Location = new Point(header.Width - 115, 10);
        btnRefresh.Click += async (_, _) => await LoadDataAsync();
        header.Controls.Add(btnRefresh);

        // KPI Row
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Padding = new Padding(0, 0, 0, 12) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Tổng số phòng", out _lblTotalRooms, "Đang quản lý", ThemeHelper.AdminBlue, true), 0, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Tổng cư dân", out _lblTotalResidents, "Tài khoản cư dân", ThemeHelper.AdminBlue), 1, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Hóa đơn chưa TT", out _lblUnpaidInvoices, "Cần theo dõi", ThemeHelper.AdminBlue), 2, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Yêu cầu hợp đồng", out _lblPendingRequests, "Đang chờ xử lý", ThemeHelper.AdminBlue), 3, 0);

        // Split tables
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        var leftCard = HomelyUi.MakeCardPanel(new Padding(16));
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 8, 0);
        leftCard.Controls.Add(_gridInvoices);
        leftCard.Controls.Add(new Label { Text = "Hóa đơn chưa thanh toán gần đây", Font = HomelyUi.FontSection, Dock = DockStyle.Top, Height = 30 });
        HomelyUi.StyleGrid(_gridInvoices, ThemeHelper.AdminBlue);
        _gridInvoices.Dock = DockStyle.Fill;

        var rightCard = HomelyUi.MakeCardPanel(new Padding(16));
        rightCard.Dock = DockStyle.Fill;
        rightCard.Margin = new Padding(8, 0, 0, 0);
        rightCard.Controls.Add(_gridRequests);
        rightCard.Controls.Add(new Label { Text = "Yêu cầu hợp đồng chờ duyệt", Font = HomelyUi.FontSection, Dock = DockStyle.Top, Height = 30 });
        HomelyUi.StyleGrid(_gridRequests, ThemeHelper.AdminBlue);
        _gridRequests.Dock = DockStyle.Fill;

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightCard, 1, 0);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(kpiRow, 0, 1);
        layout.Controls.Add(split, 0, 2);
        Controls.Add(layout);

        Load += async (_, _) => await LoadDataAsync();
    }

    private async Task LoadDataAsync()
    {
        try
        {
            var data = await AdminApi.GetDashboardAsync();
            if (data == null) return;
            _lblTotalRooms.Text = data.TotalRooms.ToString();
            _lblTotalResidents.Text = data.TotalResidents.ToString();
            _lblUnpaidInvoices.Text = data.UnpaidInvoices.ToString();
            _lblPendingRequests.Text = data.PendingRequests.ToString();

            _gridInvoices.DataSource = data.RecentInvoices.Select(x => new
            {
                MaHD = x.InvoiceCode,
                Phong = x.RoomCode,
                SoTien = HomelyUi.FormatVnd(x.TotalAmount),
                HanTT = x.DueDate,
                TrangThai = x.Status
            }).ToList();

            _gridRequests.DataSource = data.RecentRequests.Select(x => new
            {
                ID = x.RequestId,
                Phong = x.RoomCode ?? "-",
                CuDan = x.ResidentName,
                Loai = x.RequestType,
                TrangThai = x.Status
            }).ToList();
        }
        catch (Exception ex)
        {
            HomelyUi.ShowError(ex.Message);
        }
    }
}
