using Homely.Client.Shared.UI;
using Homely.Client.User.Api;

namespace Homely.Client.User.Forms;

public sealed class UserDashboardView : UserControl
{
    private readonly Label _lblRoom;
    private readonly Label _lblUnpaidCount;
    private readonly Label _lblUnpaidTotal;
    private readonly Label _lblUnreadNotif;
    private readonly DataGridView _gridInvoices = new();
    private readonly DataGridView _gridNotifs = new();

    public UserDashboardView()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 118));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new Panel { Dock = DockStyle.Fill };
        header.Controls.Add(new Label { Text = "Thông tin phòng ở, hóa đơn cần thanh toán và thông báo mới nhất.", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Location = new Point(0, 32), AutoSize = true });
        header.Controls.Add(new Label { Text = "Tổng quan Cư dân", Font = HomelyUi.FontTitle, ForeColor = ThemeHelper.TextPrimary, Location = new Point(0, 2), AutoSize = true });

        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Padding = new Padding(0, 0, 0, 12) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Phòng đang ở", out _lblRoom, "Trạng thái cư trú", ThemeHelper.UserGreen, true), 0, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Hóa đơn chưa TT", out _lblUnpaidCount, "Cần thanh toán", ThemeHelper.UserGreen), 1, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Tổng tiền cần đóng", out _lblUnpaidTotal, "VNĐ", ThemeHelper.UserGreen), 2, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Thông báo mới", out _lblUnreadNotif, "Chưa đọc", ThemeHelper.UserGreen), 3, 0);

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        var leftCard = HomelyUi.MakeCardPanel(new Padding(16));
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 8, 0);
        HomelyUi.StyleGrid(_gridInvoices, ThemeHelper.UserGreen);
        _gridInvoices.Dock = DockStyle.Fill;
        leftCard.Controls.Add(_gridInvoices);
        leftCard.Controls.Add(new Label { Text = "Hóa đơn gần đây", Font = HomelyUi.FontSection, Dock = DockStyle.Top, Height = 30 });

        var rightCard = HomelyUi.MakeCardPanel(new Padding(16));
        rightCard.Dock = DockStyle.Fill;
        rightCard.Margin = new Padding(8, 0, 0, 0);
        HomelyUi.StyleGrid(_gridNotifs, ThemeHelper.UserGreen);
        _gridNotifs.Dock = DockStyle.Fill;
        rightCard.Controls.Add(_gridNotifs);
        rightCard.Controls.Add(new Label { Text = "Thông báo từ Ban Quản Lý", Font = HomelyUi.FontSection, Dock = DockStyle.Top, Height = 30 });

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
            var data = await UserApi.GetDashboardAsync();
            if (data == null) return;
            _lblRoom.Text = data.Room?.RoomCode ?? "Chưa có";
            _lblUnpaidCount.Text = data.UnpaidInvoices.ToString();
            _lblUnpaidTotal.Text = HomelyUi.FormatVnd(data.UnpaidTotal);
            _lblUnreadNotif.Text = data.UnreadNotifications.ToString();

            _gridInvoices.DataSource = data.RecentInvoices.Select(i => new
            {
                MaHD = i.InvoiceCode,
                Ky = i.BillingMonth,
                SoTien = HomelyUi.FormatVnd(i.TotalAmount),
                TrangThai = i.Status
            }).ToList();

            _gridNotifs.DataSource = data.RecentNotifications.Select(n => new
            {
                TieuDe = n.Title,
                Loai = n.Category,
                Ngay = n.EventDate,
                TrangThai = n.IsRead ? "Đã đọc" : "Chưa đọc"
            }).ToList();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }
}
