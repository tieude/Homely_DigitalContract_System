using System.Globalization;
using System.Text.Json;
using Homely.Client.Shared.Api;
using Homely.Client.Shared.UI;
using Homely.Client.User.Api;
using Homely.Client.User.Dtos;

namespace Homely.Client.User.Forms;

public sealed class UserNotificationsView : UserControl
{
    private readonly Label _lblUnread;
    private readonly Label _lblTotal;
    private readonly Label _lblFeedbackTotal;
    private readonly Label _lblFeedbackPending;

    private readonly Button _btnTabNotifs;
    private readonly Button _btnTabFeedbacks;
    private readonly Panel _notifsPanel = new() { Dock = DockStyle.Fill };
    private readonly Panel _feedbacksPanel = new() { Dock = DockStyle.Fill, Visible = false };

    // Left: Notifications
    private readonly ComboBox _cboCat = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 128 };
    private readonly ComboBox _cboRead = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 118 };
    private readonly TextBox _txtSearch = new() { Width = 165, PlaceholderText = "Nhập từ khóa..." };
    private readonly DataGridView _gridNotifs = new();
    private readonly Label _lblPageInfo = new() { AutoSize = true, ForeColor = ThemeHelper.TextMuted };
    private readonly Button _btnPrev = HomelyUi.MakeOutlineButton("< Trước", 82, 28);
    private readonly Button _btnNext = HomelyUi.MakeOutlineButton("Sau >", 82, 28);

    // Left: Submitted Feedbacks
    private readonly DataGridView _gridFeedbacks = new();
    private readonly Button _btnReloadFb = HomelyUi.MakeOutlineButton("Tải lại", 84, 28);

    // Right Top: Notification Detail (or Feedback Reply Detail)
    private readonly Label _lblDetTitle = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label _lblDetBadge = new() { AutoSize = true, Padding = new Padding(8, 3, 8, 3) };
    private readonly Label _lblDetType = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label _lblDetDate = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label _lblDetTarget = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label _lblDetSender = new() { AutoSize = true, UseMnemonic = false };
    private readonly TextBox _txtDetContent = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill,
        BackColor = Color.FromArgb(240, 253, 244),
        BorderStyle = BorderStyle.FixedSingle,
        Font = HomelyUi.FontBody
    };
    private readonly Button _btnReplyNotif = HomelyUi.MakeOutlineButton("Gửi phản hồi / khiếu nại", 185, 32);

    // Right Bottom: Send New Feedback
    private readonly TextBox _txtFbTitle = new() { Dock = DockStyle.Fill, PlaceholderText = "Nhập tiêu đề phản ánh..." };
    private readonly TextBox _txtFbDesc = new() { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Mô tả chi tiết sự cố..." };
    private readonly Button _btnPickImage = HomelyUi.MakeOutlineButton("+ Chọn ảnh", 120, 30);
    private readonly Label _lblImageName = new() { AutoSize = true, ForeColor = ThemeHelper.TextMuted, Text = "Chưa chọn ảnh", UseMnemonic = false };
    private readonly TextBox _txtFbRoom = new() { Dock = DockStyle.Fill, Text = "A101" };
    private readonly Button _btnSubmitFb = HomelyUi.MakePrimaryButton("Gửi phản ánh", ThemeHelper.UserGreen, 128, 34);
    private readonly Button _btnCancelFb = HomelyUi.MakeOutlineButton("Hủy", 78, 34);

    private List<UserNotificationDto> _notifs = new();
    private List<UserFeedbackDto> _feedbacks = new();
    private UserNotificationDto? _selectedNotif;
    private long? _relatedNotificationId;
    private string? _pickedImageName;
    private string? _pickedImageBase64;
    private string _defaultRoom = "A101";
    private int _page = 1;
    private const int PageSize = 6;
    private long _totalNotifs;
    private bool _showingFeedbacks;

    public UserNotificationsView()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 110));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Header
        var header = new Panel { Dock = DockStyle.Fill };
        header.Controls.Add(new Label
        {
            Text = "Thông báo & Phản ánh",
            Font = HomelyUi.FontTitle,
            ForeColor = ThemeHelper.TextPrimary,
            Location = new Point(0, 2),
            AutoSize = true,
            UseMnemonic = false
        });
        header.Controls.Add(new Label
        {
            Text = "Xem thông báo từ ban quản lý, lọc tìm kiếm và gửi phản ánh sự cố kèm hình ảnh.",
            Font = HomelyUi.FontSubtitle,
            ForeColor = ThemeHelper.TextMuted,
            Location = new Point(0, 34),
            AutoSize = true,
            UseMnemonic = false
        });

        var actions = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 360, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 12, 0, 0), WrapContents = false };
        var btnNewFb = HomelyUi.MakePrimaryButton("+ Gửi phản ánh mới", ThemeHelper.UserGreen, 155, 34);
        var btnMarkAll = HomelyUi.MakeOutlineButton("Đọc tất cả", 112, 34);
        btnNewFb.AutoSize = true;
        btnMarkAll.AutoSize = true;
        actions.Controls.AddRange(new Control[] { btnNewFb, btnMarkAll });
        header.Controls.Add(actions);

        // 4 KPI Cards
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Padding = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Chưa đọc", out _lblUnread, "Thông báo mới", ThemeHelper.UserGreen, true), 0, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Tổng thông báo", out _lblTotal, "Đã nhận", ThemeHelper.UserGreen), 1, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Phản ánh đã gửi", out _lblFeedbackTotal, "Từ trước đến nay", ThemeHelper.UserGreen), 2, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Đang xử lý", out _lblFeedbackPending, "Chờ ban quản lý", ThemeHelper.UserGreen), 3, 0);

        // Split: Left 58% | Right 42%
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));

        // Left Card
        var leftCard = HomelyUi.MakeCardPanel(new Padding(14));
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 10, 0);

        var tabBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, WrapContents = false };
        _btnTabNotifs = HomelyUi.MakePrimaryButton("Danh sách thông báo", ThemeHelper.UserGreen, 165, 32);
        _btnTabFeedbacks = HomelyUi.MakeOutlineButton("Phản ánh đã gửi", 150, 32);
        tabBar.Controls.AddRange(new Control[] { _btnTabNotifs, _btnTabFeedbacks });

        // Notifications sub-panel
        var filterBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, WrapContents = false };
        _cboCat.Items.AddRange(new object[] { "Loại: Tất cả", "Hệ thống", "Hợp đồng", "Hóa đơn", "Bảo trì", "Họp cư dân", "Mất nước", "Mất điện", "Thu phí", "Quy định" });
        _cboCat.SelectedIndex = 0;
        _cboRead.Items.AddRange(new object[] { "Trạng thái", "Chưa đọc", "Đã đọc" });
        _cboRead.SelectedIndex = 0;
        var btnSearch = HomelyUi.MakePrimaryButton("Tìm kiếm", ThemeHelper.UserGreen, 90, 29);
        filterBar.Controls.AddRange(new Control[] { _cboCat, _cboRead, _txtSearch, btnSearch });

        HomelyUi.StyleGrid(_gridNotifs, ThemeHelper.UserGreen);
        _gridNotifs.Dock = DockStyle.Fill;
        _gridNotifs.SelectionChanged += async (_, _) => await OnSelectNotificationAsync();

        var pagerBar = new Panel { Dock = DockStyle.Bottom, Height = 36 };
        _lblPageInfo.Location = new Point(0, 9);
        var pagerBtns = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 185, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 4, 0, 0) };
        pagerBtns.Controls.AddRange(new Control[] { _btnNext, _btnPrev });
        pagerBar.Controls.AddRange(new Control[] { _lblPageInfo, pagerBtns });

        _notifsPanel.Controls.Add(_gridNotifs);
        _notifsPanel.Controls.Add(pagerBar);
        _notifsPanel.Controls.Add(filterBar);

        // Feedbacks sub-panel
        var fbTop = new Panel { Dock = DockStyle.Top, Height = 38 };
        fbTop.Controls.Add(new Label { Text = "Lịch sử phản ánh & phản hồi từ Ban quản lý", Font = HomelyUi.FontBody, ForeColor = ThemeHelper.TextMuted, Location = new Point(0, 8), AutoSize = true });
        _btnReloadFb.Dock = DockStyle.Right;
        fbTop.Controls.Add(_btnReloadFb);

        HomelyUi.StyleGrid(_gridFeedbacks, ThemeHelper.UserGreen);
        _gridFeedbacks.Dock = DockStyle.Fill;
        _gridFeedbacks.SelectionChanged += (_, _) => OnSelectFeedback();
        _feedbacksPanel.Controls.Add(_gridFeedbacks);
        _feedbacksPanel.Controls.Add(fbTop);

        var leftBody = new Panel { Dock = DockStyle.Fill };
        leftBody.Controls.Add(_notifsPanel);
        leftBody.Controls.Add(_feedbacksPanel);
        leftCard.Controls.Add(leftBody);
        leftCard.Controls.Add(tabBar);

        // Right Column: Detail (52%) + Feedback Form (48%)
        var rightSplit = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        rightSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        rightSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        // Right Top Card: Detail
        var detailCard = HomelyUi.MakeCardPanel(new Padding(16));
        detailCard.Dock = DockStyle.Fill;
        detailCard.Margin = new Padding(0, 0, 0, 10);

        var detLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1 };
        detLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        detLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        detLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        detLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

        var detTitleRow = new Panel { Dock = DockStyle.Fill };
        _lblDetTitle.Font = HomelyUi.FontSection;
        _lblDetTitle.ForeColor = ThemeHelper.TextPrimary;
        _lblDetTitle.Location = new Point(0, 4);
        _lblDetTitle.MaximumSize = new Size(340, 28);
        _lblDetTitle.Text = "Chọn thông báo để xem";
        _lblDetBadge.Dock = DockStyle.Right;
        _lblDetBadge.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        _lblDetBadge.TextAlign = ContentAlignment.MiddleCenter;
        _lblDetBadge.Text = "";
        detTitleRow.Controls.AddRange(new Control[] { _lblDetTitle, _lblDetBadge });

        var metaGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        metaGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        metaGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _lblDetType.ForeColor = ThemeHelper.TextMuted;
        _lblDetDate.ForeColor = ThemeHelper.TextMuted;
        _lblDetTarget.ForeColor = ThemeHelper.TextMuted;
        _lblDetSender.ForeColor = ThemeHelper.TextMuted;
        metaGrid.Controls.Add(_lblDetType, 0, 0);
        metaGrid.Controls.Add(_lblDetDate, 1, 0);
        metaGrid.Controls.Add(_lblDetTarget, 0, 1);
        metaGrid.Controls.Add(_lblDetSender, 1, 1);

        var detFooter = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 0) };
        _btnReplyNotif.AutoSize = true;
        _btnReplyNotif.Location = new Point(0, 6);
        detFooter.Controls.Add(_btnReplyNotif);

        detLayout.Controls.Add(detTitleRow, 0, 0);
        detLayout.Controls.Add(metaGrid, 0, 1);
        detLayout.Controls.Add(_txtDetContent, 0, 2);
        detLayout.Controls.Add(detFooter, 0, 3);
        detailCard.Controls.Add(detLayout);

        // Right Bottom Card: Gửi phản ánh mới
        var fbCard = HomelyUi.MakeCardPanel(new Padding(16));
        fbCard.Dock = DockStyle.Fill;

        var fbLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 5, ColumnCount = 1 };
        fbLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        fbLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        fbLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        fbLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        fbLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

        fbLayout.Controls.Add(new Label { Text = "Gửi phản ánh mới", Font = HomelyUi.FontSection, ForeColor = ThemeHelper.TextPrimary, Dock = DockStyle.Fill, UseMnemonic = false }, 0, 0);

        var titleWrap = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        titleWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        titleWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        titleWrap.Controls.Add(new Label { Text = "Tiêu đề", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Dock = DockStyle.Fill }, 0, 0);
        titleWrap.Controls.Add(_txtFbTitle, 0, 1);
        fbLayout.Controls.Add(titleWrap, 0, 1);

        var descWrap = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        descWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        descWrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        descWrap.Controls.Add(new Label { Text = "Mô tả sự cố", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Dock = DockStyle.Fill }, 0, 0);
        descWrap.Controls.Add(_txtFbDesc, 0, 1);
        fbLayout.Controls.Add(descWrap, 0, 2);

        var rowImgRoom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        rowImgRoom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        rowImgRoom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        rowImgRoom.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        rowImgRoom.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        rowImgRoom.Controls.Add(new Label { Text = "Ảnh đính kèm (.jpg, .png)", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Dock = DockStyle.Fill }, 0, 0);
        rowImgRoom.Controls.Add(new Label { Text = "Phòng", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Dock = DockStyle.Fill }, 1, 0);

        var imgFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        _lblImageName.Margin = new Padding(6, 7, 0, 0);
        _lblImageName.MaximumSize = new Size(140, 22);
        imgFlow.Controls.AddRange(new Control[] { _btnPickImage, _lblImageName });
        rowImgRoom.Controls.Add(imgFlow, 0, 1);
        rowImgRoom.Controls.Add(_txtFbRoom, 1, 1);
        fbLayout.Controls.Add(rowImgRoom, 0, 3);

        var fbBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
        _btnSubmitFb.AutoSize = true;
        _btnCancelFb.AutoSize = true;
        fbBtns.Controls.AddRange(new Control[] { _btnSubmitFb, _btnCancelFb });
        fbLayout.Controls.Add(fbBtns, 0, 4);

        fbCard.Controls.Add(fbLayout);

        rightSplit.Controls.Add(detailCard, 0, 0);
        rightSplit.Controls.Add(fbCard, 0, 1);

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightSplit, 1, 0);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(kpiRow, 0, 1);
        layout.Controls.Add(split, 0, 2);
        Controls.Add(layout);

        // Events
        _btnTabNotifs.Click += (_, _) => SwitchLeftTab(false);
        _btnTabFeedbacks.Click += async (_, _) => { SwitchLeftTab(true); await LoadFeedbacksAsync(); };
        _btnReloadFb.Click += async (_, _) => await LoadFeedbacksAsync();

        btnSearch.Click += async (_, _) => { _page = 1; await LoadNotificationsAsync(); };
        _cboCat.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) { _page = 1; await LoadNotificationsAsync(); } };
        _cboRead.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) { _page = 1; await LoadNotificationsAsync(); } };
        _txtSearch.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _page = 1; await LoadNotificationsAsync(); } };
        _btnPrev.Click += async (_, _) => { if (_page > 1) { _page--; await LoadNotificationsAsync(); } };
        _btnNext.Click += async (_, _) => { if (_page * PageSize < _totalNotifs) { _page++; await LoadNotificationsAsync(); } };

        btnMarkAll.Click += async (_, _) => await MarkAllReadAsync();
        btnNewFb.Click += (_, _) => PrepareNewFeedback(null);
        _btnReplyNotif.Click += (_, _) => PrepareNewFeedback(_selectedNotif);
        _btnPickImage.Click += (_, _) => PickImage();
        _btnSubmitFb.Click += async (_, _) => await SubmitFeedbackAsync();
        _btnCancelFb.Click += (_, _) => ClearFeedbackForm();

        Load += async (_, _) =>
        {
            await LoadDefaultRoomAsync();
            await LoadNotificationsAsync();
        };
    }

    private void SwitchLeftTab(bool showFeedbacks)
    {
        _showingFeedbacks = showFeedbacks;
        _notifsPanel.Visible = !showFeedbacks;
        _feedbacksPanel.Visible = showFeedbacks;

        _btnTabNotifs.BackColor = showFeedbacks ? Color.White : ThemeHelper.UserGreen.Primary;
        _btnTabNotifs.ForeColor = showFeedbacks ? ThemeHelper.TextPrimary : Color.White;
        _btnTabFeedbacks.BackColor = showFeedbacks ? ThemeHelper.UserGreen.Primary : Color.White;
        _btnTabFeedbacks.ForeColor = showFeedbacks ? Color.White : ThemeHelper.TextPrimary;
    }

    private async Task LoadDefaultRoomAsync()
    {
        try
        {
            var myRoom = await UserApi.GetMyRoomAsync();
            if (myRoom?.HasRoom == true && myRoom.Room != null && !string.IsNullOrWhiteSpace(myRoom.Room.RoomCode))
            {
                _defaultRoom = myRoom.Room.RoomCode;
                _txtFbRoom.Text = _defaultRoom;
            }
        }
        catch
        {
            // Keep fallback A101
        }
    }

    private async Task LoadNotificationsAsync()
    {
        try
        {
            string? cat = _cboCat.SelectedIndex > 0 ? _cboCat.Text : null;
            bool? isRead = _cboRead.SelectedIndex switch { 1 => false, 2 => true, _ => null };
            string? q = string.IsNullOrWhiteSpace(_txtSearch.Text) ? null : _txtSearch.Text.Trim();

            var res = await UserApi.ListNotificationsAsync(cat, isRead, q, _page, PageSize);
            if (res?.Stats != null)
            {
                _lblUnread.Text = res.Stats.Unread.ToString("N0");
                _lblTotal.Text = res.Stats.Total.ToString("N0");
                _lblFeedbackTotal.Text = res.Stats.FeedbackTotal.ToString("N0");
                _lblFeedbackPending.Text = res.Stats.FeedbackPending.ToString("N0");
            }

            _notifs = res?.Items ?? new();
            _totalNotifs = res?.Total ?? _notifs.Count;

            _gridNotifs.DataSource = _notifs.Select(n => new
            {
                n.NotificationId,
                TieuDe = n.Title,
                Loai = n.Category,
                ThoiGian = FormatDate(n.EventDate),
                TrangThai = n.IsRead ? "Đã đọc" : "Chưa đọc"
            }).ToList();

            if (_gridNotifs.Columns["NotificationId"] != null) _gridNotifs.Columns["NotificationId"].Visible = false;
            if (_gridNotifs.Columns["TieuDe"] != null) { _gridNotifs.Columns["TieuDe"].HeaderText = "Tiêu đề"; _gridNotifs.Columns["TieuDe"].FillWeight = 38; }
            if (_gridNotifs.Columns["Loai"] != null) { _gridNotifs.Columns["Loai"].HeaderText = "Loại"; _gridNotifs.Columns["Loai"].FillWeight = 20; }
            if (_gridNotifs.Columns["ThoiGian"] != null) { _gridNotifs.Columns["ThoiGian"].HeaderText = "Thời gian"; _gridNotifs.Columns["ThoiGian"].FillWeight = 20; }
            if (_gridNotifs.Columns["TrangThai"] != null) { _gridNotifs.Columns["TrangThai"].HeaderText = "Trạng thái"; _gridNotifs.Columns["TrangThai"].FillWeight = 22; }

            var totalPages = Math.Max(1, (int)Math.Ceiling(_totalNotifs / (double)PageSize));
            _lblPageInfo.Text = $"Hiển thị {_notifs.Count} / {_totalNotifs} bản ghi (Trang {_page}/{totalPages})";
            _btnPrev.Enabled = _page > 1;
            _btnNext.Enabled = _page < totalPages;
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task LoadFeedbacksAsync()
    {
        try
        {
            _feedbacks = await UserApi.ListMyFeedbacksAsync() ?? new();
            _gridFeedbacks.DataSource = _feedbacks.Select(f => new
            {
                f.FeedbackId,
                TieuDe = f.Title,
                Phong = f.RoomCode,
                ThoiGian = FormatDate(f.CreatedAt),
                TrangThai = MapFeedbackStatus(f.Status)
            }).ToList();

            if (_gridFeedbacks.Columns["FeedbackId"] != null) _gridFeedbacks.Columns["FeedbackId"].Visible = false;
            if (_gridFeedbacks.Columns["TieuDe"] != null) _gridFeedbacks.Columns["TieuDe"].HeaderText = "Tiêu đề";
            if (_gridFeedbacks.Columns["Phong"] != null) _gridFeedbacks.Columns["Phong"].HeaderText = "Phòng";
            if (_gridFeedbacks.Columns["ThoiGian"] != null) _gridFeedbacks.Columns["ThoiGian"].HeaderText = "Thời gian";
            if (_gridFeedbacks.Columns["TrangThai"] != null) _gridFeedbacks.Columns["TrangThai"].HeaderText = "Trạng thái";
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task OnSelectNotificationAsync()
    {
        if (_showingFeedbacks || _gridNotifs.CurrentRow == null) return;
        if (_gridNotifs.CurrentRow.Cells["NotificationId"]?.Value is not long nid) return;

        try
        {
            var det = await UserApi.MarkNotificationReadAsync(nid);
            if (det == null) return;
            _selectedNotif = det;

            _lblDetTitle.Text = det.Title;
            _lblDetBadge.Text = det.IsRead ? "Đã đọc" : "Chưa đọc";
            _lblDetBadge.BackColor = det.IsRead ? Color.FromArgb(243, 244, 246) : Color.FromArgb(254, 243, 199);
            _lblDetBadge.ForeColor = det.IsRead ? ThemeHelper.TextMuted : Color.FromArgb(180, 83, 9);

            _lblDetType.Text = $"Loại: {det.Category}";
            _lblDetDate.Text = $"Thời gian: {FormatDate(det.EventDate)}";
            _lblDetTarget.Text = $"Đối tượng: {FormatTarget(det.TargetType, det.TargetList)}";
            _lblDetSender.Text = $"Người gửi: {det.SenderName ?? "Ban quản lý"}";
            _txtDetContent.Text = det.Content;
            _btnReplyNotif.Visible = true;

            var item = _notifs.FirstOrDefault(x => x.NotificationId == nid);
            if (item != null && !item.IsRead)
            {
                item.IsRead = true;
                if (_gridNotifs.CurrentRow.Cells["TrangThai"] != null)
                    _gridNotifs.CurrentRow.Cells["TrangThai"].Value = "Đã đọc";
                var stats = await UserApi.GetNotificationStatsAsync();
                if (stats != null) _lblUnread.Text = stats.Unread.ToString("N0");
            }
        }
        catch { }
    }

    private void OnSelectFeedback()
    {
        if (!_showingFeedbacks || _gridFeedbacks.CurrentRow == null) return;
        if (_gridFeedbacks.CurrentRow.Cells["FeedbackId"]?.Value is not long fid) return;

        var fb = _feedbacks.FirstOrDefault(x => x.FeedbackId == fid);
        if (fb == null) return;

        _lblDetTitle.Text = fb.Title;
        _lblDetBadge.Text = MapFeedbackStatus(fb.Status);
        _lblDetBadge.BackColor = fb.Status == "RESOLVED" ? Color.FromArgb(220, 252, 231) : Color.FromArgb(254, 243, 199);
        _lblDetBadge.ForeColor = fb.Status == "RESOLVED" ? ThemeHelper.UserGreen.Primary : Color.FromArgb(180, 83, 9);

        _lblDetType.Text = $"Phòng: {fb.RoomCode}";
        _lblDetDate.Text = $"Ngày gửi: {FormatDate(fb.CreatedAt)}";
        _lblDetTarget.Text = string.IsNullOrWhiteSpace(fb.ImageUrl) ? "Ảnh: Không có" : "Ảnh: Đã đính kèm";
        _lblDetSender.Text = "Phản hồi của BQL";
        _txtDetContent.Text = $"Nội dung phản ánh:\r\n{fb.Description}\r\n\r\n" +
                              $"--- Phản hồi từ Ban quản lý ---\r\n" +
                              (string.IsNullOrWhiteSpace(fb.AdminReply) ? "(Đang chờ Ban quản lý phản hồi)" : fb.AdminReply);
        _btnReplyNotif.Visible = false;
    }

    private async Task MarkAllReadAsync()
    {
        try
        {
            var res = await UserApi.MarkAllNotificationsReadAsync();
            HomelyUi.ShowInfo(res?.Message ?? "Đã đánh dấu đã đọc tất cả thông báo.");
            await LoadNotificationsAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private void PrepareNewFeedback(UserNotificationDto? notif)
    {
        if (notif != null)
        {
            _relatedNotificationId = notif.NotificationId;
            _txtFbTitle.Text = $"Phản hồi: {notif.Title}";
            _txtFbDesc.Focus();
        }
        else
        {
            ClearFeedbackForm();
            _txtFbTitle.Focus();
        }
    }

    private void PickImage()
    {
        using var ofd = new OpenFileDialog
        {
            Title = "Chọn ảnh đính kèm (.jpg, .png)",
            Filter = "Hình ảnh (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png"
        };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var bytes = File.ReadAllBytes(ofd.FileName);
            if (bytes.Length == 0 || bytes.Length > 2 * 1024 * 1024)
            {
                HomelyUi.ShowError("Ảnh đính kèm phải có dung lượng từ 1 byte đến tối đa 2 MB.");
                return;
            }
            _pickedImageName = Path.GetFileName(ofd.FileName);
            _pickedImageBase64 = Convert.ToBase64String(bytes);
            _lblImageName.Text = _pickedImageName;
        }
        catch (Exception ex)
        {
            HomelyUi.ShowError("Không thể đọc file ảnh: " + ex.Message);
        }
    }

    private async Task SubmitFeedbackAsync()
    {
        var title = _txtFbTitle.Text.Trim();
        var desc = _txtFbDesc.Text.Trim();
        var room = _txtFbRoom.Text.Trim();

        if (title.Length < 3) { HomelyUi.ShowError("Tiêu đề phản ánh phải từ 3 ký tự trở lên."); return; }
        if (desc.Length < 5) { HomelyUi.ShowError("Mô tả sự cố phải từ 5 ký tự trở lên."); return; }
        if (string.IsNullOrWhiteSpace(room)) { HomelyUi.ShowError("Vui lòng nhập mã phòng."); return; }

        try
        {
            _btnSubmitFb.Enabled = false;
            await UserApi.SendFeedbackAsync(title, desc, room, _relatedNotificationId, _pickedImageName, _pickedImageBase64);
            HomelyUi.ShowInfo("Đã gửi phản ánh tới Ban Quản Lý.");
            ClearFeedbackForm();
            await LoadNotificationsAsync();
            if (_showingFeedbacks) await LoadFeedbacksAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        finally { _btnSubmitFb.Enabled = true; }
    }

    private void ClearFeedbackForm()
    {
        _relatedNotificationId = null;
        _pickedImageName = null;
        _pickedImageBase64 = null;
        _txtFbTitle.Clear();
        _txtFbDesc.Clear();
        _txtFbRoom.Text = _defaultRoom;
        _lblImageName.Text = "Chưa chọn ảnh";
    }

    private static string FormatDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "—";
        if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dto))
            return dto.ToLocalTime().ToString("dd/MM/yyyy");
        if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt.ToString("dd/MM/yyyy");
        return raw.Length >= 10 ? raw[..10] : raw;
    }

    private static string FormatTarget(string targetType, string? targetListJson)
    {
        if (string.IsNullOrWhiteSpace(targetListJson) || targetListJson == "[]")
            return string.IsNullOrWhiteSpace(targetType) ? "Toàn bộ" : targetType;
        try
        {
            var list = JsonSerializer.Deserialize<List<string>>(targetListJson);
            if (list != null && list.Count > 0) return string.Join(", ", list);
        }
        catch { }
        return targetType;
    }

    private static string MapFeedbackStatus(string status) => status switch
    {
        "PENDING" => "Chờ xử lý",
        "IN_PROGRESS" => "Đang xử lý",
        "RESOLVED" => "Đã xử lý",
        _ => status
    };
}
