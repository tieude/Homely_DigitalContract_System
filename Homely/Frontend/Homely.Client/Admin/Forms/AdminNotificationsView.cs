using System.Globalization;
using System.Text.Json;
using Homely.Client.Admin.Api;
using Homely.Client.Admin.Dtos;
using Homely.Client.Shared.Api;
using Homely.Client.Shared.UI;

namespace Homely.Client.Admin.Forms;

public sealed class AdminNotificationsView : UserControl
{
    private readonly Label _lblTotal;
    private readonly Label _lblSent;
    private readonly Label _lblDraft;
    private readonly Label _lblMonth;

    // Top mode switch & toolbar
    private readonly Button _btnModeNotif = HomelyUi.MakePrimaryButton("Thông báo gửi cư dân", ThemeHelper.AdminBlue, 185, 34);
    private readonly Button _btnModeFeedback = HomelyUi.MakeOutlineButton("Phản ánh từ cư dân (0)", 220, 34);
    private readonly FlowLayoutPanel _notifToolbar = new() { Dock = DockStyle.Right, Width = 470, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };

    private readonly Panel _notifWorkspace = new() { Dock = DockStyle.Fill };
    private readonly Panel _feedbackWorkspace = new() { Dock = DockStyle.Fill, Visible = false };

    // --- Mode 1: Notifications (Admin -> User) ---
    private readonly ComboBox _cboCat = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 128 };
    private readonly ComboBox _cboTargetFilter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 126 };
    private readonly TextBox _txtSearch = new() { Width = 165, PlaceholderText = "Nhập từ khóa..." };
    private readonly DataGridView _gridNotif = new();
    private readonly Label _lblNotifPage = new() { AutoSize = true, ForeColor = ThemeHelper.TextMuted };
    private readonly Button _btnNotifPrev = HomelyUi.MakeOutlineButton("< Trước", 82, 28);
    private readonly Button _btnNotifNext = HomelyUi.MakeOutlineButton("Sau >", 82, 28);

    // Right Top: Compose notification
    private readonly TextBox _txtTitle = new() { Dock = DockStyle.Fill, PlaceholderText = "Nhập tiêu đề thông báo..." };
    private readonly ComboBox _cboFormCat = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly DateTimePicker _dtEvent = new() { Dock = DockStyle.Fill, Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy" };
    private readonly TextBox _txtContent = new() { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Nhập nội dung thông báo..." };
    private readonly Button _btnSaveDraft = HomelyUi.MakeOutlineButton("Lưu", 92, 34);
    private readonly Button _btnSendNow = HomelyUi.MakePrimaryButton("Gửi thông báo", ThemeHelper.AdminBlue, 138, 34);

    // Right Bottom: Select target
    private readonly Button _btnTargetAll = HomelyUi.MakePrimaryButton("Toàn bộ", ThemeHelper.AdminBlue, 96, 30);
    private readonly Button _btnTargetBlock = HomelyUi.MakeOutlineButton("Theo khu", 96, 30);
    private readonly Button _btnTargetRoom = HomelyUi.MakeOutlineButton("Theo phòng", 104, 30);
    private readonly Label _lblTargetHint = new() { Dock = DockStyle.Fill, ForeColor = ThemeHelper.TextMuted, Padding = new Padding(4, 10, 4, 4), UseMnemonic = false };
    private readonly CheckedListBox _chkTargets = new() { Dock = DockStyle.Fill, CheckOnClick = true, BorderStyle = BorderStyle.FixedSingle, Visible = false };

    // --- Mode 2: Resident Feedbacks (User -> Admin) ---
    private readonly ComboBox _cboFbStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 145 };
    private readonly TextBox _txtFbSearch = new() { Width = 190, PlaceholderText = "Tìm tiêu đề, cư dân, phòng..." };
    private readonly DataGridView _gridFb = new();
    private readonly Label _lblFbPage = new() { AutoSize = true, ForeColor = ThemeHelper.TextMuted };
    private readonly Button _btnFbPrev = HomelyUi.MakeOutlineButton("< Trước", 82, 28);
    private readonly Button _btnFbNext = HomelyUi.MakeOutlineButton("Sau >", 82, 28);

    private readonly Label _lblFbTitle = new() { AutoSize = true, Font = HomelyUi.FontSection, ForeColor = ThemeHelper.TextPrimary, UseMnemonic = false };
    private readonly Label _lblFbMeta = new() { AutoSize = true, ForeColor = ThemeHelper.TextMuted, UseMnemonic = false };
    private readonly TextBox _txtFbDesc = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(248, 250, 252) };
    private readonly PictureBox _picFbImage = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(241, 245, 249), BorderStyle = BorderStyle.FixedSingle };
    private readonly Label _lblFbNoImg = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = ThemeHelper.TextMuted, Text = "Không có ảnh đính kèm" };
    private readonly ComboBox _cboFbUpdateStatus = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _txtFbAdminReply = new() { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Nhập nội dung phản hồi gửi cư dân..." };
    private readonly Button _btnFbSubmitReply = HomelyUi.MakePrimaryButton("Cập nhật & Gửi phản hồi", ThemeHelper.AdminBlue, 195, 34);

    // State
    private List<NotificationDto> _notifs = new();
    private List<NotificationTargetBlockDto> _blocks = new();
    private List<NotificationTargetRoomDto> _rooms = new();
    private List<AdminFeedbackDto> _feedbacks = new();
    private long? _editingNotifId;
    private string _selectedTargetType = "Toàn bộ";
    private int _notifPage = 1;
    private long _notifTotal;
    private int _fbPage = 1;
    private long _fbTotal;
    private const int PageSize = 6;
    private AdminFeedbackDto? _selectedFeedback;

    private static readonly string[] Categories = { "Bảo trì", "Họp cư dân", "Mất điện", "Mất nước", "Thu phí", "Quy định", "Hệ thống", "Hợp đồng", "Hóa đơn" };

    public AdminNotificationsView()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 102));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 110));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // 1. Header + Mode Switcher + Toolbar
        var header = new Panel { Dock = DockStyle.Fill };
        header.Controls.Add(new Label { Text = "Quản lý thông báo", Font = HomelyUi.FontTitle, ForeColor = ThemeHelper.TextPrimary, Location = new Point(0, 0), AutoSize = true, UseMnemonic = false });
        header.Controls.Add(new Label { Text = "Tạo, chỉnh sửa, xóa, gửi thông báo đến cư dân và xử lý phản ánh hai chiều.", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Location = new Point(0, 32), AutoSize = true, UseMnemonic = false });

        var btnAdd = HomelyUi.MakePrimaryButton("+ Tạo thông báo", ThemeHelper.AdminBlue, 138, 32);
        var btnEdit = HomelyUi.MakeOutlineButton("Chỉnh sửa", 98, 32);
        var btnSend = HomelyUi.MakeOutlineButton("Gửi đến cư dân", 128, 32);
        var btnDelete = HomelyUi.MakeDangerOutlineButton("Xóa", 76, 32);
        _notifToolbar.Controls.AddRange(new Control[] { btnDelete, btnSend, btnEdit, btnAdd });
        header.Controls.Add(_notifToolbar);

        var modeBar = new FlowLayoutPanel { Location = new Point(0, 58), Size = new Size(460, 40), WrapContents = false };
        _btnModeNotif.AutoSize = true;
        _btnModeFeedback.AutoSize = true;
        modeBar.Controls.AddRange(new Control[] { _btnModeNotif, _btnModeFeedback });
        header.Controls.Add(modeBar);

        // 2. KPI Row
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Padding = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Tổng thông báo", out _lblTotal, "Tất cả thông báo", ThemeHelper.AdminBlue, true), 0, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Đã gửi", out _lblSent, "Đến cư dân", ThemeHelper.AdminBlue), 1, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Bản nháp", out _lblDraft, "Chưa gửi", ThemeHelper.AdminBlue), 2, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Gửi trong tháng", out _lblMonth, $"Tháng {DateTime.Today:MM/yyyy}", ThemeHelper.AdminBlue), 3, 0);

        // 3. Workspaces
        BuildNotificationWorkspace();
        BuildFeedbackWorkspace();

        var workspaceHost = new Panel { Dock = DockStyle.Fill };
        workspaceHost.Controls.Add(_notifWorkspace);
        workspaceHost.Controls.Add(_feedbackWorkspace);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(kpiRow, 0, 1);
        layout.Controls.Add(workspaceHost, 0, 2);
        Controls.Add(layout);

        // Mode switch events
        _btnModeNotif.Click += async (_, _) => await SwitchModeAsync(false);
        _btnModeFeedback.Click += async (_, _) => await SwitchModeAsync(true);

        // Top toolbar actions
        btnAdd.Click += (_, _) => ResetComposeForm();
        btnEdit.Click += (_, _) => LoadSelectedToCompose(true);
        btnSend.Click += async (_, _) => await SendSelectedDraftAsync();
        btnDelete.Click += async (_, _) => await DeleteSelectedAsync();

        Load += async (_, _) =>
        {
            await LoadTargetsAsync();
            await LoadNotificationsAsync();
            await RefreshFeedbackBadgeAsync();
        };
    }

    private void BuildNotificationWorkspace()
    {
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));

        // Left Card
        var leftCard = HomelyUi.MakeCardPanel(new Padding(14));
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 10, 0);

        var leftTop = new Panel { Dock = DockStyle.Top, Height = 72 };
        leftTop.Controls.Add(new Label { Text = "Danh sách thông báo", Font = HomelyUi.FontSection, Location = new Point(0, 0), AutoSize = true });

        var filterFlow = new FlowLayoutPanel { Location = new Point(0, 32), Size = new Size(760, 36), WrapContents = false };
        _cboCat.Items.Add("Loại");
        _cboCat.Items.AddRange(Categories);
        _cboCat.SelectedIndex = 0;
        _cboTargetFilter.Items.AddRange(new object[] { "Đối tượng", "Toàn bộ", "Theo khu", "Theo phòng" });
        _cboTargetFilter.SelectedIndex = 0;
        var btnSearch = HomelyUi.MakePrimaryButton("Tìm kiếm", ThemeHelper.AdminBlue, 90, 29);
        filterFlow.Controls.AddRange(new Control[] { _cboCat, _cboTargetFilter, _txtSearch, btnSearch });
        leftTop.Controls.Add(filterFlow);

        HomelyUi.StyleGrid(_gridNotif, ThemeHelper.AdminBlue);
        _gridNotif.Dock = DockStyle.Fill;
        _gridNotif.SelectionChanged += (_, _) => LoadSelectedToCompose(false);

        var pagerBar = new Panel { Dock = DockStyle.Bottom, Height = 36 };
        _lblNotifPage.Location = new Point(0, 9);
        var pBtns = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 185, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 4, 0, 0) };
        pBtns.Controls.AddRange(new Control[] { _btnNotifNext, _btnNotifPrev });
        pagerBar.Controls.AddRange(new Control[] { _lblNotifPage, pBtns });

        leftCard.Controls.Add(_gridNotif);
        leftCard.Controls.Add(pagerBar);
        leftCard.Controls.Add(leftTop);

        // Right Column: Compose (54%) + Target (46%)
        var rightSplit = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        rightSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 54));
        rightSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 46));

        var composeCard = HomelyUi.MakeCardPanel(new Padding(16));
        composeCard.Dock = DockStyle.Fill;
        composeCard.Margin = new Padding(0, 0, 0, 10);

        var cLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 5, ColumnCount = 1 };
        cLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        cLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        cLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        cLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        cLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

        cLayout.Controls.Add(new Label { Text = "Soạn thông báo", Font = HomelyUi.FontSection, ForeColor = ThemeHelper.TextPrimary, Dock = DockStyle.Fill }, 0, 0);

        var tWrap = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        tWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        tWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        tWrap.Controls.Add(new Label { Text = "Tiêu đề", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Dock = DockStyle.Fill }, 0, 0);
        tWrap.Controls.Add(_txtTitle, 0, 1);
        cLayout.Controls.Add(tWrap, 0, 1);

        var rowCatDate = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        rowCatDate.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
        rowCatDate.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        rowCatDate.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        rowCatDate.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        _cboFormCat.Items.AddRange(Categories);
        _cboFormCat.SelectedIndex = 0;
        rowCatDate.Controls.Add(new Label { Text = "Loại", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Dock = DockStyle.Fill }, 0, 0);
        rowCatDate.Controls.Add(new Label { Text = "Thời gian", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Dock = DockStyle.Fill }, 1, 0);
        rowCatDate.Controls.Add(_cboFormCat, 0, 1);
        rowCatDate.Controls.Add(_dtEvent, 1, 1);
        cLayout.Controls.Add(rowCatDate, 0, 2);

        var cntWrap = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        cntWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        cntWrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        cntWrap.Controls.Add(new Label { Text = "Nội dung", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Dock = DockStyle.Fill }, 0, 0);
        cntWrap.Controls.Add(_txtContent, 0, 1);
        cLayout.Controls.Add(cntWrap, 0, 3);

        var cBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
        _btnSaveDraft.AutoSize = true;
        _btnSendNow.AutoSize = true;
        cBtns.Controls.AddRange(new Control[] { _btnSaveDraft, _btnSendNow });
        cLayout.Controls.Add(cBtns, 0, 4);
        composeCard.Controls.Add(cLayout);

        // Target Card
        var targetCard = HomelyUi.MakeCardPanel(new Padding(16));
        targetCard.Dock = DockStyle.Fill;

        var tgLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        tgLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        tgLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        tgLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        tgLayout.Controls.Add(new Label { Text = "Chọn đối tượng nhận", Font = HomelyUi.FontSection, ForeColor = ThemeHelper.TextPrimary, Dock = DockStyle.Fill }, 0, 0);
        var tgBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        tgBtns.Controls.AddRange(new Control[] { _btnTargetAll, _btnTargetBlock, _btnTargetRoom });
        tgLayout.Controls.Add(tgBtns, 0, 1);

        var tgBody = new Panel { Dock = DockStyle.Fill };
        _lblTargetHint.Text = "Thông báo sẽ được gửi đến toàn bộ cư dân đang hoạt động trong tòa nhà.";
        tgBody.Controls.Add(_chkTargets);
        tgBody.Controls.Add(_lblTargetHint);
        tgLayout.Controls.Add(tgBody, 0, 2);
        targetCard.Controls.Add(tgLayout);

        rightSplit.Controls.Add(composeCard, 0, 0);
        rightSplit.Controls.Add(targetCard, 0, 1);

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightSplit, 1, 0);
        _notifWorkspace.Controls.Add(split);

        // Events
        btnSearch.Click += async (_, _) => { _notifPage = 1; await LoadNotificationsAsync(); };
        _cboCat.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) { _notifPage = 1; await LoadNotificationsAsync(); } };
        _cboTargetFilter.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) { _notifPage = 1; await LoadNotificationsAsync(); } };
        _txtSearch.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _notifPage = 1; await LoadNotificationsAsync(); } };
        _btnNotifPrev.Click += async (_, _) => { if (_notifPage > 1) { _notifPage--; await LoadNotificationsAsync(); } };
        _btnNotifNext.Click += async (_, _) => { if (_notifPage * PageSize < _notifTotal) { _notifPage++; await LoadNotificationsAsync(); } };

        _btnTargetAll.Click += (_, _) => SetTargetMode("Toàn bộ");
        _btnTargetBlock.Click += (_, _) => SetTargetMode("Theo khu");
        _btnTargetRoom.Click += (_, _) => SetTargetMode("Theo phòng");
        _btnSaveDraft.Click += async (_, _) => await SaveNotificationAsync(false);
        _btnSendNow.Click += async (_, _) => await SaveNotificationAsync(true);
    }

    private void BuildFeedbackWorkspace()
    {
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));

        // Left Card: Feedback list
        var leftCard = HomelyUi.MakeCardPanel(new Padding(14));
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 10, 0);

        var leftTop = new Panel { Dock = DockStyle.Top, Height = 72 };
        leftTop.Controls.Add(new Label { Text = "Phản ánh & Khiếu nại từ cư dân", Font = HomelyUi.FontSection, Location = new Point(0, 0), AutoSize = true });

        var filterFlow = new FlowLayoutPanel { Location = new Point(0, 32), Size = new Size(760, 36), WrapContents = false };
        _cboFbStatus.Items.AddRange(new object[] { "Tất cả trạng thái", "Chờ xử lý", "Đang xử lý", "Đã xử lý" });
        _cboFbStatus.SelectedIndex = 0;
        var btnFbSearch = HomelyUi.MakePrimaryButton("Tìm kiếm", ThemeHelper.AdminBlue, 90, 29);
        filterFlow.Controls.AddRange(new Control[] { _cboFbStatus, _txtFbSearch, btnFbSearch });
        leftTop.Controls.Add(filterFlow);

        HomelyUi.StyleGrid(_gridFb, ThemeHelper.AdminBlue);
        _gridFb.Dock = DockStyle.Fill;
        _gridFb.SelectionChanged += async (_, _) => await OnSelectFeedbackAsync();

        var pagerBar = new Panel { Dock = DockStyle.Bottom, Height = 36 };
        _lblFbPage.Location = new Point(0, 9);
        var pBtns = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 185, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 4, 0, 0) };
        pBtns.Controls.AddRange(new Control[] { _btnFbNext, _btnFbPrev });
        pagerBar.Controls.AddRange(new Control[] { _lblFbPage, pBtns });

        leftCard.Controls.Add(_gridFb);
        leftCard.Controls.Add(pagerBar);
        leftCard.Controls.Add(leftTop);

        // Right Card: Feedback Detail + Image Preview + Reply
        var rightCard = HomelyUi.MakeCardPanel(new Padding(16));
        rightCard.Dock = DockStyle.Fill;

        var rLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 6, ColumnCount = 1 };
        rLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        rLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
        rLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        rLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
        rLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var fbHeader = new Panel { Dock = DockStyle.Fill };
        _lblFbTitle.Location = new Point(0, 0);
        _lblFbTitle.Text = "Chọn phản ánh để xem chi tiết";
        _lblFbMeta.Location = new Point(0, 26);
        _lblFbMeta.Text = "—";
        fbHeader.Controls.AddRange(new Control[] { _lblFbTitle, _lblFbMeta });
        rLayout.Controls.Add(fbHeader, 0, 0);

        rLayout.Controls.Add(_txtFbDesc, 0, 1);

        var imgHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 6) };
        imgHost.Controls.Add(_picFbImage);
        imgHost.Controls.Add(_lblFbNoImg);
        rLayout.Controls.Add(imgHost, 0, 2);

        var stWrap = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        stWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        stWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        _cboFbUpdateStatus.Items.AddRange(new object[] { "Chờ xử lý", "Đang xử lý", "Đã xử lý" });
        _cboFbUpdateStatus.SelectedIndex = 0;
        stWrap.Controls.Add(new Label { Text = "Trạng thái xử lý", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Dock = DockStyle.Fill }, 0, 0);
        stWrap.Controls.Add(_cboFbUpdateStatus, 0, 1);
        rLayout.Controls.Add(stWrap, 0, 3);

        var repWrap = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        repWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        repWrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        repWrap.Controls.Add(new Label { Text = "Phản hồi của Ban quản lý", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Dock = DockStyle.Fill }, 0, 0);
        repWrap.Controls.Add(_txtFbAdminReply, 0, 1);
        rLayout.Controls.Add(repWrap, 0, 4);

        var repFoot = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 0) };
        _btnFbSubmitReply.AutoSize = true;
        _btnFbSubmitReply.Location = new Point(0, 6);
        repFoot.Controls.Add(_btnFbSubmitReply);
        rLayout.Controls.Add(repFoot, 0, 5);

        rightCard.Controls.Add(rLayout);
        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightCard, 1, 0);
        _feedbackWorkspace.Controls.Add(split);

        btnFbSearch.Click += async (_, _) => { _fbPage = 1; await LoadFeedbacksAsync(); };
        _cboFbStatus.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) { _fbPage = 1; await LoadFeedbacksAsync(); } };
        _txtFbSearch.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _fbPage = 1; await LoadFeedbacksAsync(); } };
        _btnFbPrev.Click += async (_, _) => { if (_fbPage > 1) { _fbPage--; await LoadFeedbacksAsync(); } };
        _btnFbNext.Click += async (_, _) => { if (_fbPage * PageSize < _fbTotal) { _fbPage++; await LoadFeedbacksAsync(); } };
        _btnFbSubmitReply.Click += async (_, _) => await SubmitFeedbackReplyAsync();
    }

    private async Task SwitchModeAsync(bool showFeedbacks)
    {
        _notifWorkspace.Visible = !showFeedbacks;
        _feedbackWorkspace.Visible = showFeedbacks;
        _notifToolbar.Visible = !showFeedbacks;

        _btnModeNotif.BackColor = showFeedbacks ? Color.White : ThemeHelper.AdminBlue.Primary;
        _btnModeNotif.ForeColor = showFeedbacks ? ThemeHelper.TextPrimary : Color.White;
        _btnModeFeedback.BackColor = showFeedbacks ? ThemeHelper.AdminBlue.Primary : Color.White;
        _btnModeFeedback.ForeColor = showFeedbacks ? Color.White : ThemeHelper.TextPrimary;

        if (showFeedbacks) await LoadFeedbacksAsync();
        else await LoadNotificationsAsync();
    }

    private async Task LoadTargetsAsync()
    {
        try
        {
            _blocks = await AdminApi.ListNotificationTargetBlocksAsync() ?? new();
            _rooms = await AdminApi.ListNotificationTargetRoomsAsync() ?? new();
        }
        catch { }
    }

    private async Task RefreshFeedbackBadgeAsync()
    {
        try
        {
            var res = await AdminApi.ListFeedbacksAsync(null, null, 1, 1);
            var pending = res?.PendingCount ?? 0;
            _btnModeFeedback.Text = $"Phản ánh từ cư dân ({pending} chờ xử lý)";
        }
        catch { }
    }

    private async Task LoadNotificationsAsync()
    {
        try
        {
            string? cat = _cboCat.SelectedIndex > 0 ? _cboCat.Text : null;
            string? target = _cboTargetFilter.SelectedIndex > 0 ? _cboTargetFilter.Text : null;
            string? q = string.IsNullOrWhiteSpace(_txtSearch.Text) ? null : _txtSearch.Text.Trim();

            var res = await AdminApi.ListNotificationsAsync(cat, target, null, q, _notifPage, PageSize);
            if (res?.Stats != null)
            {
                _lblTotal.Text = res.Stats.Total.ToString("N0");
                _lblSent.Text = res.Stats.Sent.ToString("N0");
                _lblDraft.Text = res.Stats.Draft.ToString("N0");
                _lblMonth.Text = res.Stats.SentThisMonth.ToString("N0");
            }

            _notifs = res?.Items ?? new();
            _notifTotal = res?.Total ?? _notifs.Count;

            _gridNotif.DataSource = _notifs.Select(n => new
            {
                n.NotificationId,
                TieuDe = n.Title,
                Loai = n.Category,
                DoiTuong = FormatTarget(n.TargetType, n.TargetList),
                ThoiGian = FormatDate(n.EventDate),
                TrangThai = n.Status == "SENT" ? "Đã gửi" : "Bản nháp"
            }).ToList();

            if (_gridNotif.Columns["NotificationId"] != null) _gridNotif.Columns["NotificationId"].Visible = false;
            if (_gridNotif.Columns["TieuDe"] != null) _gridNotif.Columns["TieuDe"].HeaderText = "Tiêu đề";
            if (_gridNotif.Columns["Loai"] != null) _gridNotif.Columns["Loai"].HeaderText = "Loại";
            if (_gridNotif.Columns["DoiTuong"] != null) _gridNotif.Columns["DoiTuong"].HeaderText = "Đối tượng";
            if (_gridNotif.Columns["ThoiGian"] != null) _gridNotif.Columns["ThoiGian"].HeaderText = "Thời gian";
            if (_gridNotif.Columns["TrangThai"] != null) _gridNotif.Columns["TrangThai"].HeaderText = "Trạng thái";

            var totalPages = Math.Max(1, (int)Math.Ceiling(_notifTotal / (double)PageSize));
            _lblNotifPage.Text = $"Hiển thị {_notifs.Count} / {_notifTotal} bản ghi (Trang {_notifPage}/{totalPages})";
            _btnNotifPrev.Enabled = _notifPage > 1;
            _btnNotifNext.Enabled = _notifPage < totalPages;
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private void LoadSelectedToCompose(bool focusTitle)
    {
        if (_gridNotif.CurrentRow == null) return;
        if (_gridNotif.CurrentRow.Cells["NotificationId"]?.Value is not long nid) return;
        var n = _notifs.FirstOrDefault(x => x.NotificationId == nid);
        if (n == null) return;

        _editingNotifId = n.NotificationId;
        _txtTitle.Text = n.Title;
        _txtContent.Text = n.Content;
        var idx = _cboFormCat.Items.IndexOf(n.Category);
        _cboFormCat.SelectedIndex = idx >= 0 ? idx : 0;
        if (DateTime.TryParse(n.EventDate, out var dt)) _dtEvent.Value = dt;

        List<string> savedTargets = new();
        try
        {
            if (!string.IsNullOrWhiteSpace(n.TargetList))
                savedTargets = JsonSerializer.Deserialize<List<string>>(n.TargetList) ?? new();
        }
        catch { }

        SetTargetMode(string.IsNullOrWhiteSpace(n.TargetType) ? "Toàn bộ" : n.TargetType, savedTargets);
        bool isDraft = n.Status != "SENT";
        _btnSendNow.Enabled = isDraft;
        if (focusTitle) _txtTitle.Focus();
    }

    private void ResetComposeForm()
    {
        _editingNotifId = null;
        _txtTitle.Clear();
        _txtContent.Clear();
        _cboFormCat.SelectedIndex = 0;
        _dtEvent.Value = DateTime.Today;
        _btnSendNow.Enabled = true;
        SetTargetMode("Toàn bộ");
        _txtTitle.Focus();
    }

    private void SetTargetMode(string targetType, List<string>? preselected = null)
    {
        _selectedTargetType = targetType;
        SetTargetButtonStyle(_btnTargetAll, targetType == "Toàn bộ");
        SetTargetButtonStyle(_btnTargetBlock, targetType == "Theo khu");
        SetTargetButtonStyle(_btnTargetRoom, targetType == "Theo phòng");

        _chkTargets.Items.Clear();
        if (targetType == "Toàn bộ")
        {
            _chkTargets.Visible = false;
            _lblTargetHint.Visible = true;
            return;
        }

        _lblTargetHint.Visible = false;
        _chkTargets.Visible = true;
        var selectedSet = new HashSet<string>(preselected ?? new List<string>(), StringComparer.OrdinalIgnoreCase);

        if (targetType == "Theo khu")
        {
            foreach (var b in _blocks)
            {
                var label = $"{b.BlockName} ({b.ResidentCount} cư dân)";
                int idx = _chkTargets.Items.Add(new TargetItem(b.BlockName, label));
                if (selectedSet.Contains(b.BlockName)) _chkTargets.SetItemChecked(idx, true);
            }
        }
        else if (targetType == "Theo phòng")
        {
            foreach (var r in _rooms)
            {
                var resident = string.IsNullOrWhiteSpace(r.ResidentName) ? "Trống" : r.ResidentName;
                var label = $"{r.RoomCode} - {r.BuildingBlock} ({resident})";
                int idx = _chkTargets.Items.Add(new TargetItem(r.RoomCode, label));
                if (selectedSet.Contains(r.RoomCode)) _chkTargets.SetItemChecked(idx, true);
            }
        }
    }

    private static void SetTargetButtonStyle(Button btn, bool active)
    {
        btn.BackColor = active ? ThemeHelper.AdminBlue.Primary : Color.White;
        btn.ForeColor = active ? Color.White : ThemeHelper.TextPrimary;
    }

    private List<string> GetCheckedTargetValues() =>
        _chkTargets.CheckedItems.OfType<TargetItem>().Select(x => x.Value).ToList();

    private async Task SaveNotificationAsync(bool sendNow)
    {
        var title = _txtTitle.Text.Trim();
        var content = _txtContent.Text.Trim();
        if (title.Length < 3) { HomelyUi.ShowError("Tiêu đề thông báo phải từ 3 ký tự trở lên."); return; }
        if (content.Length < 5) { HomelyUi.ShowError("Nội dung thông báo phải từ 5 ký tự trở lên."); return; }

        var targets = GetCheckedTargetValues();
        if (_selectedTargetType != "Toàn bộ" && targets.Count == 0)
        {
            HomelyUi.ShowError("Vui lòng tick chọn ít nhất 1 khu hoặc phòng nhận thông báo.");
            return;
        }

        try
        {
            var body = new
            {
                title,
                content,
                category = _cboFormCat.Text,
                event_date = _dtEvent.Value.ToString("yyyy-MM-dd"),
                target_type = _selectedTargetType,
                target_list = targets,
                send_now = sendNow
            };

            if (_editingNotifId.HasValue)
            {
                await AdminApi.UpdateNotificationAsync(_editingNotifId.Value, body);
                if (sendNow)
                {
                    var sentRes = await AdminApi.SendNotificationAsync(_editingNotifId.Value, _selectedTargetType, targets);
                    HomelyUi.ShowInfo(sentRes?.Message ?? "Đã gửi thông báo đến cư dân.");
                }
                else
                {
                    HomelyUi.ShowInfo("Đã lưu thông báo.");
                }
            }
            else
            {
                await AdminApi.CreateNotificationAsync(body);
                HomelyUi.ShowInfo(sendNow ? "Đã tạo và gửi thông báo tới cư dân." : "Đã lưu bản nháp thông báo.");
            }

            ResetComposeForm();
            await LoadNotificationsAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task SendSelectedDraftAsync()
    {
        if (!_editingNotifId.HasValue) { HomelyUi.ShowError("Vui lòng chọn một bản nháp để gửi."); return; }
        await SaveNotificationAsync(true);
    }

    private async Task DeleteSelectedAsync()
    {
        if (!_editingNotifId.HasValue) { HomelyUi.ShowError("Vui lòng chọn một bản nháp để xóa."); return; }
        if (!HomelyUi.Confirm("Xóa bản nháp thông báo này?")) return;
        try
        {
            var res = await AdminApi.DeleteNotificationAsync(_editingNotifId.Value);
            HomelyUi.ShowInfo(res?.Message ?? "Đã xóa bản nháp.");
            ResetComposeForm();
            await LoadNotificationsAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    // --- Feedbacks ---
    private async Task LoadFeedbacksAsync()
    {
        try
        {
            string? status = _cboFbStatus.SelectedIndex switch
            {
                1 => "PENDING",
                2 => "IN_PROGRESS",
                3 => "RESOLVED",
                _ => null
            };
            string? q = string.IsNullOrWhiteSpace(_txtFbSearch.Text) ? null : _txtFbSearch.Text.Trim();

            var res = await AdminApi.ListFeedbacksAsync(status, q, _fbPage, PageSize);
            _feedbacks = res?.Items ?? new();
            _fbTotal = res?.Total ?? _feedbacks.Count;
            _btnModeFeedback.Text = $"Phản ánh từ cư dân ({res?.PendingCount ?? 0} chờ xử lý)";

            _gridFb.DataSource = _feedbacks.Select(f => new
            {
                f.FeedbackId,
                TieuDe = f.Title,
                CuDan = f.ResidentName,
                CanHo = f.RoomCode,
                ThoiGian = FormatDate(f.CreatedAt),
                TrangThai = MapFbStatus(f.Status)
            }).ToList();

            if (_gridFb.Columns["FeedbackId"] != null) _gridFb.Columns["FeedbackId"].Visible = false;
            if (_gridFb.Columns["TieuDe"] != null) _gridFb.Columns["TieuDe"].HeaderText = "Tiêu đề";
            if (_gridFb.Columns["CuDan"] != null) _gridFb.Columns["CuDan"].HeaderText = "Cư dân";
            if (_gridFb.Columns["CanHo"] != null) _gridFb.Columns["CanHo"].HeaderText = "Căn hộ";
            if (_gridFb.Columns["ThoiGian"] != null) _gridFb.Columns["ThoiGian"].HeaderText = "Thời gian";
            if (_gridFb.Columns["TrangThai"] != null) _gridFb.Columns["TrangThai"].HeaderText = "Trạng thái";

            var totalPages = Math.Max(1, (int)Math.Ceiling(_fbTotal / (double)PageSize));
            _lblFbPage.Text = $"Hiển thị {_feedbacks.Count} / {_fbTotal} bản ghi (Trang {_fbPage}/{totalPages})";
            _btnFbPrev.Enabled = _fbPage > 1;
            _btnFbNext.Enabled = _fbPage < totalPages;
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task OnSelectFeedbackAsync()
    {
        if (_gridFb.CurrentRow == null) return;
        if (_gridFb.CurrentRow.Cells["FeedbackId"]?.Value is not long fid) return;

        var fb = _feedbacks.FirstOrDefault(x => x.FeedbackId == fid);
        if (fb == null) return;
        _selectedFeedback = fb;

        _lblFbTitle.Text = fb.Title;
        _lblFbMeta.Text = $"{fb.ResidentName} · Phòng {fb.RoomCode} · {FormatDate(fb.CreatedAt)}";
        _txtFbDesc.Text = fb.Description;
        _txtFbAdminReply.Text = fb.AdminReply ?? string.Empty;
        _cboFbUpdateStatus.SelectedIndex = fb.Status switch
        {
            "IN_PROGRESS" => 1,
            "RESOLVED" => 2,
            _ => 0
        };

        _picFbImage.Image?.Dispose();
        _picFbImage.Image = null;

        if (!string.IsNullOrWhiteSpace(fb.ImageUrl))
        {
            _lblFbNoImg.Visible = false;
            _picFbImage.Visible = true;
            try
            {
                var bytes = await BaseApiClient.GetBytesAsync(fb.ImageUrl);
                using var ms = new MemoryStream(bytes);
                _picFbImage.Image = Image.FromStream(ms);
            }
            catch
            {
                _picFbImage.Visible = false;
                _lblFbNoImg.Text = "Không tải được ảnh đính kèm";
                _lblFbNoImg.Visible = true;
            }
        }
        else
        {
            _picFbImage.Visible = false;
            _lblFbNoImg.Text = "Không có ảnh đính kèm";
            _lblFbNoImg.Visible = true;
        }
    }

    private async Task SubmitFeedbackReplyAsync()
    {
        if (_selectedFeedback == null)
        {
            HomelyUi.ShowError("Vui lòng chọn phản ánh cần xử lý.");
            return;
        }
        var statusCode = _cboFbUpdateStatus.SelectedIndex switch
        {
            1 => "IN_PROGRESS",
            2 => "RESOLVED",
            _ => "PENDING"
        };
        try
        {
            var res = await AdminApi.RespondFeedbackAsync(_selectedFeedback.FeedbackId, statusCode, _txtFbAdminReply.Text.Trim());
            HomelyUi.ShowInfo(res?.Message ?? "Đã cập nhật trạng thái và phản hồi cư dân.");
            await LoadFeedbacksAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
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

    private static string MapFbStatus(string status) => status switch
    {
        "PENDING" => "Chờ xử lý",
        "IN_PROGRESS" => "Đang xử lý",
        "RESOLVED" => "Đã xử lý",
        _ => status
    };

    private sealed class TargetItem
    {
        public string Value { get; }
        private readonly string _label;
        public TargetItem(string value, string label) { Value = value; _label = label; }
        public override string ToString() => _label;
    }
}
