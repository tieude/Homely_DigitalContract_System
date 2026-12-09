using Homely.Client.Shared.Contracts;
using Homely.Client.Shared.UI;
using Homely.Client.User.Api;
using Homely.Client.User.Dtos;

namespace Homely.Client.User.Forms;

public sealed class UserRoomView : UserControl
{
    private readonly Label _lblKpiRoom;
    private readonly Label _lblKpiPrice;
    private readonly Label _lblKpiOcc;
    private readonly Label _lblKpiContract;

    private readonly Label _lblRoomCode = new();
    private readonly Label _lblRoomName = new();
    private readonly Label _lblStatus = new();
    private readonly Label _lblMoveIn = new();
    private readonly Label _lblArea = new();
    private readonly Label _lblAmenities = new();
    private readonly Label _lblDesc = new();

    private readonly DataGridView _gridMembers = new();
    private readonly DataGridView _gridInvoices = new();
    private readonly DataGridView _gridContracts = new();

    // Tab 2: Danh sách phòng còn trống
    private readonly DataGridView _gridAvailable = new();
    private readonly ComboBox _cboBlock = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110, Font = HomelyUi.FontBody };
    private readonly TextBox _txtRoomSearch = new() { Width = 200, PlaceholderText = "Tìm mã phòng, tiện nghi...", Font = HomelyUi.FontBody };
    private readonly Label _lblAvailNotice = new() { AutoSize = true, Font = HomelyUi.FontBodyBold, ForeColor = Color.FromArgb(180, 83, 9) };
    private readonly Label _lblAvailDetail = new() { AutoSize = true, Font = HomelyUi.FontBody, MaximumSize = new Size(360, 0) };
    private readonly Button _btnRegisterRoom;
    private List<AvailableRoomDto> _availRooms = new();
    private bool _hasExistingRoomOrContract;

    public UserRoomView()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new Panel { Dock = DockStyle.Fill };
        header.Controls.Add(new Label { Text = "Thông tin căn hộ đang ở và danh sách các phòng còn trống trong tòa nhà.", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Location = new Point(0, 32), AutoSize = true, UseMnemonic = false });
        header.Controls.Add(new Label { Text = "Phòng ở & Đăng ký phòng", Font = HomelyUi.FontTitle, ForeColor = ThemeHelper.TextPrimary, Location = new Point(0, 2), AutoSize = true, UseMnemonic = false });

        var btnRefresh = HomelyUi.MakePrimaryButton("Làm mới", ThemeHelper.UserGreen, 110, 34);
        btnRefresh.AutoSize = true;
        btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnRefresh.Location = new Point(header.Width - 115, 10);
        btnRefresh.Click += async (_, _) => await LoadDataAsync();
        header.Controls.Add(btnRefresh);

        var tabs = new TabControl { Dock = DockStyle.Fill, Font = HomelyUi.FontBody };

        // ====================================================================
        // TAB 1: PHÒNG CỦA TÔI
        // ====================================================================
        var tabMyRoom = new TabPage("Phòng của tôi") { BackColor = ThemeHelper.PageBg, Padding = new Padding(6) };
        var myLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        myLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 114));
        myLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Padding = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Phòng của tôi", out _lblKpiRoom, "Đang cư trú", ThemeHelper.UserGreen, true), 0, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Giá thuê / tháng", out _lblKpiPrice, "Theo hợp đồng", ThemeHelper.UserGreen), 1, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Số người ở", out _lblKpiOcc, "Thành viên phòng", ThemeHelper.UserGreen), 2, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Hợp đồng phòng", out _lblKpiContract, "Trạng thái hiệu lực", ThemeHelper.UserGreen), 3, 0);

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        var leftStack = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        leftStack.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        leftStack.RowStyles.Add(new RowStyle(SizeType.Percent, 42));

        var infoCard = HomelyUi.MakeCardPanel(new Padding(16));
        infoCard.Dock = DockStyle.Fill;
        infoCard.Margin = new Padding(0, 0, 8, 10);
        infoCard.AutoScroll = true;
        infoCard.Controls.Add(new Label { Text = "Thông tin căn hộ & tiện ích", Font = HomelyUi.FontSection, Location = new Point(16, 12), AutoSize = true, UseMnemonic = false });

        int y = 46;
        AddKv(infoCard, "Mã phòng", _lblRoomCode, ref y);
        AddKv(infoCard, "Tên phòng", _lblRoomName, ref y);
        AddKv(infoCard, "Trạng thái", _lblStatus, ref y);
        AddKv(infoCard, "Ngày dọn vào", _lblMoveIn, ref y);
        AddKv(infoCard, "Diện tích", _lblArea, ref y);
        AddKv(infoCard, "Tiện ích", _lblAmenities, ref y);
        AddKv(infoCard, "Mô tả", _lblDesc, ref y);

        var membersCard = HomelyUi.MakeCardPanel(new Padding(16));
        membersCard.Dock = DockStyle.Fill;
        membersCard.Margin = new Padding(0, 0, 8, 0);
        HomelyUi.StyleGrid(_gridMembers, ThemeHelper.UserGreen);
        _gridMembers.Dock = DockStyle.Fill;
        membersCard.Controls.Add(_gridMembers);
        membersCard.Controls.Add(new Label { Text = "Người ở cùng", Font = HomelyUi.FontSection, Dock = DockStyle.Top, Height = 28, UseMnemonic = false });

        leftStack.Controls.Add(infoCard, 0, 0);
        leftStack.Controls.Add(membersCard, 0, 1);

        var rightStack = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        var invCard = HomelyUi.MakeCardPanel(new Padding(16));
        invCard.Dock = DockStyle.Fill;
        invCard.Margin = new Padding(8, 0, 0, 10);
        HomelyUi.StyleGrid(_gridInvoices, ThemeHelper.UserGreen);
        _gridInvoices.Dock = DockStyle.Fill;
        invCard.Controls.Add(_gridInvoices);
        invCard.Controls.Add(new Label { Text = "Hóa đơn gần đây của phòng", Font = HomelyUi.FontSection, Dock = DockStyle.Top, Height = 28, UseMnemonic = false });

        var conCard = HomelyUi.MakeCardPanel(new Padding(16));
        conCard.Dock = DockStyle.Fill;
        conCard.Margin = new Padding(8, 0, 0, 0);
        HomelyUi.StyleGrid(_gridContracts, ThemeHelper.UserGreen);
        _gridContracts.Dock = DockStyle.Fill;
        conCard.Controls.Add(_gridContracts);
        conCard.Controls.Add(new Label { Text = "Hợp đồng liên quan", Font = HomelyUi.FontSection, Dock = DockStyle.Top, Height = 28, UseMnemonic = false });

        rightStack.Controls.Add(invCard, 0, 0);
        rightStack.Controls.Add(conCard, 0, 1);

        split.Controls.Add(leftStack, 0, 0);
        split.Controls.Add(rightStack, 1, 0);

        myLayout.Controls.Add(kpiRow, 0, 0);
        myLayout.Controls.Add(split, 0, 1);
        tabMyRoom.Controls.Add(myLayout);

        // ====================================================================
        // TAB 2: DANH SÁCH PHÒNG CÒN TRỐNG
        // ====================================================================
        var tabAvailable = new TabPage("Phòng còn trống") { BackColor = ThemeHelper.PageBg, Padding = new Padding(6) };
        var availLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        availLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        availLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filterCard = HomelyUi.MakeCardPanel(new Padding(12));
        filterCard.Dock = DockStyle.Fill;
        filterCard.AutoSize = true;
        filterCard.Margin = new Padding(0, 0, 0, 10);
        var filterFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        _cboBlock.Items.AddRange(new object[] { "ALL", "A", "B", "C", "D", "E" });
        _cboBlock.SelectedIndex = 0;
        var btnSearchRooms = HomelyUi.MakePrimaryButton("Tìm phòng", ThemeHelper.UserGreen, 110, 34);
        btnSearchRooms.AutoSize = true;
        _btnRegisterRoom = HomelyUi.MakePrimaryButton("Yêu cầu tạo hợp đồng", ThemeHelper.UserGreen, 185, 34);
        _btnRegisterRoom.AutoSize = true;
        filterFlow.Controls.AddRange(new Control[] { _cboBlock, _txtRoomSearch, btnSearchRooms, _btnRegisterRoom, _lblAvailNotice });
        filterCard.Controls.Add(filterFlow);

        var availSplit = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        availSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        availSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));

        var availGridCard = HomelyUi.MakeCardPanel(new Padding(12));
        availGridCard.Dock = DockStyle.Fill;
        availGridCard.Margin = new Padding(0, 0, 10, 0);
        HomelyUi.StyleGrid(_gridAvailable, ThemeHelper.UserGreen);
        _gridAvailable.Dock = DockStyle.Fill;
        availGridCard.Controls.Add(_gridAvailable);

        var availDetailCard = HomelyUi.MakeCardPanel(new Padding(16));
        availDetailCard.Dock = DockStyle.Fill;
        availDetailCard.AutoScroll = true;
        availDetailCard.Controls.Add(new Label { Text = "Chi tiết phòng còn trống", Font = HomelyUi.FontSection, Location = new Point(16, 12), AutoSize = true, UseMnemonic = false });
        _lblAvailDetail.Location = new Point(16, 48);
        _lblAvailDetail.UseMnemonic = false;
        _lblAvailDetail.Text = "Chọn 1 phòng bên trái để xem thông tin chi tiết.";
        availDetailCard.Controls.Add(_lblAvailDetail);

        availSplit.Controls.Add(availGridCard, 0, 0);
        availSplit.Controls.Add(availDetailCard, 1, 0);

        availLayout.Controls.Add(filterCard, 0, 0);
        availLayout.Controls.Add(availSplit, 0, 1);
        tabAvailable.Controls.Add(availLayout);

        tabs.TabPages.Add(tabMyRoom);
        tabs.TabPages.Add(tabAvailable);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(tabs, 0, 1);
        Controls.Add(layout);

        btnSearchRooms.Click += async (_, _) => await LoadAvailableRoomsAsync();
        _cboBlock.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) await LoadAvailableRoomsAsync(); };
        _gridAvailable.SelectionChanged += (_, _) => RenderSelectedAvailableRoom();
        _btnRegisterRoom.Click += async (_, _) => await RegisterSelectedRoomAsync();
        Load += async (_, _) => await LoadDataAsync();
    }

    private static void AddKv(Control parent, string caption, Label valLabel, ref int y)
    {
        parent.Controls.Add(new Label { Text = caption, Font = new Font("Segoe UI", 8.5F), ForeColor = ThemeHelper.TextMuted, Location = new Point(16, y), Size = new Size(105, 18), UseMnemonic = false });
        valLabel.Location = new Point(126, y);
        valLabel.MaximumSize = new Size(340, 0);
        valLabel.AutoSize = true;
        valLabel.UseMnemonic = false;
        valLabel.Font = HomelyUi.FontBodyBold;
        valLabel.Text = "—";
        parent.Controls.Add(valLabel);
        y += 28;
    }

    private async Task LoadDataAsync()
    {
        try
        {
            var data = await UserApi.GetMyRoomAsync();
            _hasExistingRoomOrContract = data != null && (data.HasRoom || data.HasActiveOrPendingContract);

            if (_hasExistingRoomOrContract)
            {
                _btnRegisterRoom.Enabled = false;
                _btnRegisterRoom.Visible = false;
                _lblAvailNotice.Text = "Cư dân đã có phòng / hợp đồng đang hoạt động (mỗi cư dân chỉ được thuê 1 phòng).";
                _lblAvailNotice.Visible = true;
            }
            else
            {
                _btnRegisterRoom.Enabled = true;
                _btnRegisterRoom.Visible = true;
                _lblAvailNotice.Text = string.Empty;
                _lblAvailNotice.Visible = false;
            }

            if (data == null || !data.HasRoom || data.Room == null)
            {
                _lblKpiRoom.Text = "Chưa có";
                _lblKpiPrice.Text = "—";
                _lblKpiOcc.Text = "0";
                _lblKpiContract.Text = data?.HasActiveOrPendingContract == true ? "Đang chờ ký" : "Chưa có";
                _lblRoomCode.Text = "Bạn chưa có phòng đang ở.";
                _lblRoomName.Text = "—";
                _lblStatus.Text = "—";
                _lblMoveIn.Text = "—";
                _lblArea.Text = "—";
                _lblAmenities.Text = "—";
                _lblDesc.Text = "—";
                _gridMembers.DataSource = null;
                _gridInvoices.DataSource = null;
                _gridContracts.DataSource = null;
            }
            else
            {
                var r = data.Room;
                _lblKpiRoom.Text = r.RoomCode;
                _lblKpiPrice.Text = HomelyUi.FormatVnd(r.RentPrice);
                _lblKpiOcc.Text = $"{Math.Max(1, r.CurrentOccupants)}/{r.MaxOccupants} người";
                _lblKpiContract.Text = data.Contracts.FirstOrDefault()?.Status ?? "Đang ở";

                _lblRoomCode.Text = $"{r.RoomCode} (Tòa {r.BuildingBlock} - Tầng {r.FloorNo})";
                _lblRoomName.Text = string.IsNullOrWhiteSpace(r.RoomName) ? $"Phòng {r.RoomCode}" : r.RoomName;
                _lblStatus.Text = "Đang ở";
                _lblMoveIn.Text = r.MoveInDate ?? "—";
                _lblArea.Text = $"{r.AreaM2:N0} m2";
                _lblAmenities.Text = string.IsNullOrWhiteSpace(r.Amenities) ? "—" : r.Amenities;
                _lblDesc.Text = string.IsNullOrWhiteSpace(r.Description) ? "—" : r.Description;

                _gridMembers.DataSource = data.Members.Select(m => new
                {
                    HoTen = m.FullName,
                    CCCD = m.CccdMasked ?? "—",
                    QuanHe = m.Relationship ?? "—"
                }).ToList();

                _gridInvoices.DataSource = data.RecentInvoices.Select(i => new
                {
                    MaHD = i.InvoiceCode,
                    Ky = i.BillingMonth,
                    SoTien = HomelyUi.FormatVnd(i.TotalAmount),
                    TrangThai = i.Status
                }).ToList();

                _gridContracts.DataSource = data.Contracts.Select(c => new
                {
                    MaHD = c.ContractCode,
                    TieuDe = c.Title,
                    ThoiHan = $"{c.StartDate} -> {c.EndDate}",
                    TrangThai = c.Status
                }).ToList();
            }

            await LoadAvailableRoomsAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task LoadAvailableRoomsAsync()
    {
        try
        {
            var block = _cboBlock.SelectedItem?.ToString();
            var res = await UserApi.ListAvailableRoomsAsync(block, _txtRoomSearch.Text.Trim(), 1, 100);
            _availRooms = res?.Items ?? new List<AvailableRoomDto>();
            _gridAvailable.DataSource = _availRooms.Select(r => new
            {
                MaPhong = r.RoomCode,
                Toa = $"Tòa {r.BuildingBlock}",
                Tang = r.FloorNo,
                DienTich = $"{r.AreaM2:N0} m2",
                ChoTrong = $"{r.CurrentOccupants}/{r.MaxOccupants}",
                GiaThue = HomelyUi.FormatVnd(r.RentPrice),
                TienNghi = r.Amenities ?? "—"
            }).ToList();
            RenderSelectedAvailableRoom();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private AvailableRoomDto? SelectedAvailableRoom()
    {
        if (_gridAvailable.CurrentRow == null || _gridAvailable.CurrentRow.Index < 0 || _gridAvailable.CurrentRow.Index >= _availRooms.Count)
            return null;
        return _availRooms[_gridAvailable.CurrentRow.Index];
    }

    private void RenderSelectedAvailableRoom()
    {
        var r = SelectedAvailableRoom();
        if (r == null)
        {
            _lblAvailDetail.Text = "Chọn 1 phòng bên trái để xem thông tin chi tiết.";
            return;
        }
        _lblAvailDetail.Text =
            $"Mã phòng: {r.RoomCode}\n" +
            $"Tên phòng: {r.RoomName ?? r.RoomCode}\n" +
            $"Vị trí: Tòa {r.BuildingBlock} - Tầng {r.FloorNo}\n" +
            $"Diện tích: {r.AreaM2:N2} m2\n" +
            $"Sức chứa: {r.CurrentOccupants}/{r.MaxOccupants} người\n" +
            $"Giá thuê: {HomelyUi.FormatVnd(r.RentPrice)} / tháng\n" +
            $"Tiền cọc: {HomelyUi.FormatVnd(r.DepositAmount)}\n\n" +
            $"Tiện nghi:\n{r.Amenities ?? "—"}\n\n" +
            $"Mô tả:\n{r.Description ?? "—"}";
    }

    private async Task RegisterSelectedRoomAsync()
    {
        if (_hasExistingRoomOrContract)
        {
            HomelyUi.ShowError("Bạn đã có phòng hoặc hợp đồng đang chờ xử lý. Mỗi cư dân chỉ được thuê 1 phòng.");
            return;
        }
        var r = SelectedAvailableRoom();
        if (r == null) { HomelyUi.ShowError("Vui lòng chọn 1 phòng còn trống."); return; }

        using var dlg = new RentRequestDialog(r);
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
            await LoadDataAsync();
    }

    private sealed class RentRequestDialog : Form
    {
        private readonly AvailableRoomDto _room;
        private readonly NumericUpDown _numMonths = new() { Minimum = 6, Maximum = 24, Value = 6, Font = HomelyUi.FontBody, Width = 140 };
        private readonly DateTimePicker _dtpStart = new() { Format = DateTimePickerFormat.Short, MinDate = DateTime.Today, Value = DateTime.Today, Font = HomelyUi.FontBody, Width = 160 };
        private readonly Label _lblCalc = new() { AutoSize = true, Font = HomelyUi.FontBodyBold, ForeColor = ThemeHelper.UserGreen.Primary, MaximumSize = new Size(410, 0), UseMnemonic = false };
        private readonly Button _btnSend;

        public RentRequestDialog(AvailableRoomDto room)
        {
            _room = room;
            Text = $"Yêu cầu tạo hợp đồng — Phòng {room.RoomCode}";
            Size = new Size(470, 380);
            MinimumSize = new Size(440, 340);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = ThemeHelper.PageBg;
            ShowInTaskbar = false;

            var header = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = ThemeHelper.UserGreen.Primary, Padding = new Padding(18, 10, 18, 8) };
            header.Controls.Add(new Label { Text = $"Gửi yêu cầu thuê phòng {room.RoomCode}", Font = new Font("Segoe UI", 13F, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, UseMnemonic = false, Location = new Point(18, 10) });
            header.Controls.Add(new Label { Text = "Chọn thời hạn thuê từ 6 đến 24 tháng để gửi Ban Quản Lý duyệt tạo hợp đồng.", Font = HomelyUi.FontSubtitle, ForeColor = Color.FromArgb(235, 250, 240), AutoSize = true, UseMnemonic = false, Location = new Point(18, 36) });

            var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 10), AutoScroll = true };
            int y = 8;
            body.Controls.Add(new Label { Text = $"Giá thuê 1 tháng: {HomelyUi.FormatVnd(room.RentPrice)}  |  Tiền cọc: {HomelyUi.FormatVnd(room.DepositAmount)}", Font = HomelyUi.FontBodyBold, Location = new Point(18, y), AutoSize = true, UseMnemonic = false });
            y += 32;
            body.Controls.Add(new Label { Text = "Ngày bắt đầu dự kiến *", Font = HomelyUi.FontBodyBold, Location = new Point(18, y), AutoSize = true, UseMnemonic = false });
            _dtpStart.Location = new Point(18, y + 22);
            body.Controls.Add(_dtpStart);
            y += 58;
            body.Controls.Add(new Label { Text = "Số tháng thuê (6 – 24 tháng) *", Font = HomelyUi.FontBodyBold, Location = new Point(18, y), AutoSize = true, UseMnemonic = false });
            _numMonths.Location = new Point(18, y + 22);
            body.Controls.Add(_numMonths);
            y += 58;
            _lblCalc.Location = new Point(18, y);
            body.Controls.Add(_lblCalc);

            var footer = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = Color.White, Padding = new Padding(16, 10, 16, 10) };
            _btnSend = HomelyUi.MakePrimaryButton("Gửi yêu cầu thuê phòng", ThemeHelper.UserGreen, 185, 36);
            _btnSend.AutoSize = true;
            _btnSend.Dock = DockStyle.Right;
            var btnCancel = HomelyUi.MakeOutlineButton("Đóng", 90, 36);
            btnCancel.Dock = DockStyle.Right;
            btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
            _btnSend.Click += async (_, _) => await SendAsync();
            footer.Controls.Add(_btnSend);
            footer.Controls.Add(btnCancel);

            Controls.Add(body);
            Controls.Add(footer);
            Controls.Add(header);

            _numMonths.ValueChanged += (_, _) => UpdateCalc();
            _dtpStart.ValueChanged += (_, _) => UpdateCalc();
            UpdateCalc();
        }

        private void UpdateCalc()
        {
            int months = (int)_numMonths.Value;
            DateTime end = _dtpStart.Value.AddMonths(months);
            decimal total = _room.RentPrice * months;
            _lblCalc.Text =
                $"Ngày kết thúc dự kiến: {end:dd/MM/yyyy}\n" +
                $"Số tiền tạm tính ({months} tháng): {HomelyUi.FormatVnd(total)}";
        }

        private async Task SendAsync()
        {
            _btnSend.Enabled = false;
            try
            {
                int months = (int)_numMonths.Value;
                var startStr = _dtpStart.Value.ToString("yyyy-MM-dd");
                var res = await ContractApi.CreateRequestAsync(new
                {
                    room_id = _room.RoomId,
                    request_type = "TaoHopDong",
                    expected_start_date = startStr,
                    lease_months = months,
                    request_notes = $"Yêu cầu thuê phòng {_room.RoomCode} từ {startStr} thời hạn {months} tháng (tạm tính {HomelyUi.FormatVnd(_room.RentPrice * months)})."
                });
                HomelyUi.ShowInfo(res?.Message ?? "Đã gửi yêu cầu tạo hợp đồng (Đã tiếp nhận).");
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
            finally { if (!IsDisposed) _btnSend.Enabled = true; }
        }
    }
}
