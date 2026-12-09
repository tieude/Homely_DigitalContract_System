using System.Text.Json;
using Homely.Client.Admin.Api;
using Homely.Client.Admin.Dtos;
using Homely.Client.Shared.Contracts;
using Homely.Client.Shared.UI;

namespace Homely.Client.Admin.Forms;

public sealed class AdminContractsView : UserControl
{
    private readonly ThemePalette _palette = ThemeHelper.AdminBlue;
    private readonly DataGridView _gridResidents = new();
    private readonly ComboBox _cboResidentContracts = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, Font = HomelyUi.FontBodyBold };
    private readonly Label _lblStatusBadge = new() { AutoSize = true, Padding = new Padding(10, 4, 10, 4), Font = HomelyUi.FontBodyBold, UseMnemonic = false };
    private readonly TextBox _txtSearch = new() { Width = 220, PlaceholderText = "Tìm tên cư dân, CCCD, SĐT...", Font = HomelyUi.FontBody };

    private readonly Label _lblKpiTotal;
    private readonly Label _lblKpiPending;
    private readonly Label _lblKpiActive;
    private readonly Label _lblKpiEnded;

    // Phần 1 panel phải: Cụm nút chức năng theo trạng thái
    private readonly Button _btnView;
    private readonly Button _btnEdit;
    private readonly Button _btnDelete;
    private readonly Button _btnSign;
    private readonly Button _btnRevoke;
    private readonly Button _btnVerify1Click;
    private readonly Button _btnExportJson;
    private readonly Button _btnExportPdf;

    // Phần 2 panel phải: Khung xem & phản hồi yêu cầu của User
    private readonly DataGridView _gridReqs = new();
    private readonly TextBox _txtReqSent = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Height = 58, Dock = DockStyle.Top, Font = HomelyUi.FontBody };
    private readonly TextBox _txtReqHistory = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Height = 68, Dock = DockStyle.Top, Font = HomelyUi.FontBody };
    private readonly TextBox _txtReqReply = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, Height = 52, Dock = DockStyle.Top, PlaceholderText = "Nhập phản hồi hoặc lý do từ chối...", Font = HomelyUi.FontBody };
    private readonly Button _btnReqReply;
    private readonly Button _btnReqAccept;
    private readonly Button _btnReqReject;

    private List<RoomDto> _allRooms = new();
    private List<AdminUserDto> _allUsers = new();
    private List<ContractDetailDto> _allContracts = new();
    private List<AdminUserDto> _filteredResidents = new();
    private List<ContractDetailDto> _residentContracts = new();
    private List<ContractRequestItemDto> _allReqs = new();
    private List<ContractRequestItemDto> _shownReqs = new();
    private ContractDetailDto? _selectedDetail;

    public AdminContractsView()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 114));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Row 0: Header
        var headerCard = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Margin = new Padding(0, 0, 0, 10) };
        headerCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var titleFlow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        titleFlow.Controls.Add(ContractUi.MakeLabel("Quản lý hợp đồng thuê căn hộ", HomelyUi.FontTitle, ThemeHelper.TextPrimary));
        titleFlow.Controls.Add(ContractUi.MakeLabel("Chọn cư dân bên trái, chọn hợp đồng và thao tác theo 5 trạng thái vòng đời (CA 5050).", HomelyUi.FontSubtitle, ThemeHelper.TextMuted));

        var topActions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0) };
        var btnCreate = ContractUi.MakePrimaryBtn("+ Tạo hợp đồng mới", _palette);
        var btnRefresh = ContractUi.MakeOutlineBtn("Làm mới dữ liệu");
        foreach (Control c in new Control[] { btnCreate, btnRefresh }) c.Margin = new Padding(0, 0, 8, 6);
        topActions.Controls.AddRange(new Control[] { btnCreate, btnRefresh });

        headerCard.RowCount = 2;
        headerCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        headerCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        headerCard.Controls.Add(titleFlow, 0, 0);
        headerCard.Controls.Add(topActions, 0, 1);

        // Row 1: 4 KPI Cards
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Tổng hợp đồng", out _lblKpiTotal, "Tất cả trạng thái", _palette, filled: true), 0, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Nháp & Chờ user ký", out _lblKpiPending, "Draft / Chờ ký", _palette), 1, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Có hiệu lực", out _lblKpiActive, "Đã ký số 2 bên", _palette), 2, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Hết hạn / Chấm dứt", out _lblKpiEnded, "HetHan / ChamDut", _palette), 3, 0);

        // Row 2: Search bar
        var filterCard = HomelyUi.MakeCardPanel(new Padding(12, 10, 12, 10));
        filterCard.Dock = DockStyle.Fill;
        filterCard.AutoSize = true;
        filterCard.Margin = new Padding(0, 0, 0, 10);
        var filterFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        var btnSearch = ContractUi.MakePrimaryBtn("Tìm cư dân", _palette);
        _txtSearch.Margin = new Padding(0, 4, 10, 4);
        filterFlow.Controls.AddRange(new Control[] { _txtSearch, btnSearch });
        filterCard.Controls.Add(filterFlow);

        // Row 3: Left = Residents Grid | Right = ComboBox + (1) Action Buttons + (2) User Requests Panel
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));

        var leftCard = HomelyUi.MakeCardPanel(new Padding(14));
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 10, 0);
        HomelyUi.StyleGrid(_gridResidents, _palette);
        _gridResidents.Dock = DockStyle.Fill;
        var lblLeftTitle = ContractUi.MakeLabel("Danh sách Cư dân (User)", HomelyUi.FontSection, ThemeHelper.TextPrimary);
        lblLeftTitle.Dock = DockStyle.Top;
        lblLeftTitle.Height = 28;
        leftCard.Controls.Add(_gridResidents);
        leftCard.Controls.Add(lblLeftTitle);

        var rightCard = HomelyUi.MakeCardPanel(new Padding(14));
        rightCard.Dock = DockStyle.Fill;
        var rightLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        rightLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rightLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rightLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Top of right panel: ComboBox + Status Badge
        var cboPanel = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 0, 0, 8) };
        cboPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cboPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var lblCbo = ContractUi.MakeLabel("Hợp đồng của cư dân đang chọn:", HomelyUi.FontBodyBold, _palette.Primary);
        cboPanel.Controls.Add(lblCbo, 0, 0);
        cboPanel.Controls.Add(_lblStatusBadge, 1, 0);
        cboPanel.Controls.Add(_cboResidentContracts, 0, 1);
        cboPanel.SetColumnSpan(_cboResidentContracts, 2);

        // (1) Cụm nút chức năng theo trạng thái
        _btnView = ContractUi.MakeOutlineBtn("Xem hợp đồng", _palette);
        _btnEdit = ContractUi.MakeOutlineBtn("Sửa nội dung", _palette);
        _btnDelete = ContractUi.MakeDangerBtn("Xóa nháp");
        _btnSign = ContractUi.MakePrimaryBtn("Chốt & Ký (Admin)", _palette);
        _btnRevoke = ContractUi.MakeOutlineBtn("Thu hồi hợp đồng");
        _btnVerify1Click = ContractUi.MakePrimaryBtn("Kiểm tra tính hợp lệ (1-Click)", _palette);
        _btnExportJson = ContractUi.MakeOutlineBtn("Tải file chứng từ (.json)", _palette);
        _btnExportPdf = ContractUi.MakeOutlineBtn("Tải file PDF", _palette);

        var actBox = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 10) };
        foreach (Control c in new Control[] { _btnView, _btnEdit, _btnDelete, _btnSign, _btnRevoke, _btnVerify1Click, _btnExportJson, _btnExportPdf })
        {
            c.Margin = new Padding(0, 0, 8, 6);
            actBox.Controls.Add(c);
        }

        // (2) Khung xem & phản hồi yêu cầu của User
        var reqCard = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(0, 6, 4, 0) };
        HomelyUi.StyleGrid(_gridReqs, _palette);
        _gridReqs.Height = 135;
        _gridReqs.Dock = DockStyle.Top;

        _btnReqReply = ContractUi.MakeOutlineBtn("Gửi phản hồi (Thảo luận)", _palette);
        _btnReqAccept = ContractUi.MakePrimaryBtn("Chấp nhận", _palette);
        _btnReqReject = ContractUi.MakeDangerBtn("Từ chối");
        var reqActFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
        reqActFlow.Controls.AddRange(new Control[] { _btnReqReply, _btnReqAccept, _btnReqReject });

        var lNew = ContractUi.MakeLabel("Phản hồi mới của Admin:", HomelyUi.FontBodyBold, _palette.Primary); lNew.Dock = DockStyle.Top;
        var lHist = ContractUi.MakeLabel("Lịch sử phản hồi / Thảo luận:", HomelyUi.FontBodyBold, _palette.Primary); lHist.Dock = DockStyle.Top;
        var lSent = ContractUi.MakeLabel("Nội dung yêu cầu của User:", HomelyUi.FontBodyBold, _palette.Primary); lSent.Dock = DockStyle.Top;
        var lReqTitle = ContractUi.MakeLabel("Yêu cầu từ Cư dân", HomelyUi.FontSection, ThemeHelper.TextPrimary); lReqTitle.Dock = DockStyle.Top;

        reqCard.Controls.Add(reqActFlow);
        reqCard.Controls.Add(_txtReqReply);
        reqCard.Controls.Add(lNew);
        reqCard.Controls.Add(_txtReqHistory);
        reqCard.Controls.Add(lHist);
        reqCard.Controls.Add(_txtReqSent);
        reqCard.Controls.Add(lSent);
        reqCard.Controls.Add(_gridReqs);
        reqCard.Controls.Add(lReqTitle);

        rightLayout.Controls.Add(cboPanel, 0, 0);
        rightLayout.Controls.Add(actBox, 0, 1);
        rightLayout.Controls.Add(reqCard, 0, 2);
        rightCard.Controls.Add(rightLayout);

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightCard, 1, 0);

        layout.Controls.Add(headerCard, 0, 0);
        layout.Controls.Add(kpiRow, 0, 1);
        layout.Controls.Add(filterCard, 0, 2);
        layout.Controls.Add(split, 0, 3);
        Controls.Add(layout);

        btnSearch.Click += (_, _) => FilterResidentsGrid();
        btnRefresh.Click += async (_, _) => await LoadAllAsync();
        btnCreate.Click += async (_, _) => await CreateContractAsync();

        _gridResidents.SelectionChanged += (_, _) => OnResidentSelected();
        _cboResidentContracts.SelectedIndexChanged += async (_, _) => await OnContractComboChangedAsync();

        _btnView.Click += (_, _) => { if (_selectedDetail != null) { using var dlg = new ContractViewerPopup(_palette, _selectedDetail); dlg.ShowDialog(FindForm()); } };
        _btnEdit.Click += async (_, _) => await EditContractAsync();
        _btnDelete.Click += async (_, _) => await DeleteDraftAsync();
        _btnSign.Click += async (_, _) => await SignContractAsync();
        _btnRevoke.Click += async (_, _) => await RevokeContractAsync();
        _btnVerify1Click.Click += async (_, _) => await Verify1ClickAsync();
        _btnExportJson.Click += async (_, _) => await ExportJsonAsync();
        _btnExportPdf.Click += async (_, _) => await ExportPdfAsync();

        _gridReqs.SelectionChanged += (_, _) => RenderSelectedReq();
        _btnReqReply.Click += async (_, _) => await ReplyReqAsync();
        _btnReqAccept.Click += async (_, _) => await AcceptReqAsync();
        _btnReqReject.Click += async (_, _) => await RejectReqAsync();

        Load += async (_, _) => await LoadAllAsync();
    }

    private async Task LoadAllAsync()
    {
        try
        {
            var roomsRes = await AdminApi.ListRoomsAsync(page: 1, pageSize: 100);
            _allRooms = roomsRes?.Items ?? new();
            var usersRes = await AdminApi.ListUsersAsync(page: 1, pageSize: 100);
            _allUsers = usersRes?.Items ?? new();

            var sum = await ContractApi.GetSummaryAsync("ALL", null, null, 1, 100);
            if (sum != null)
            {
                _lblKpiTotal.Text = sum.Kpis.TotalContracts.ToString();
                _lblKpiPending.Text = sum.Kpis.PendingSignCount.ToString();
                _lblKpiActive.Text = sum.Kpis.ActiveCount.ToString();
                _lblKpiEnded.Text = sum.Kpis.ExpiringOrEndedCount.ToString();
                _allContracts = sum.Items;
            }
            _allReqs = await ContractApi.ListRequestsAsync("ALL") ?? new();
            FilterResidentsGrid();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private void FilterResidentsGrid()
    {
        var kw = _txtSearch.Text.Trim();
        _filteredResidents = _allUsers
            .Where(u => string.IsNullOrWhiteSpace(kw)
                || u.FullName.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || (u.CccdMasked ?? "").Contains(kw, StringComparison.OrdinalIgnoreCase)
                || (u.Phone ?? "").Contains(kw, StringComparison.OrdinalIgnoreCase))
            .ToList();

        _gridResidents.DataSource = _filteredResidents.Select(u => new
        {
            MaCuDan = u.UserId,
            HoTen = u.FullName,
            CCCD = u.CccdMasked ?? "—",
            SDT = u.Phone ?? "—",
            SoHopDong = _allContracts.Count(c => c.ResidentId == u.UserId)
        }).ToList();
        OnResidentSelected();
    }

    private void OnResidentSelected()
    {
        _cboResidentContracts.Items.Clear();
        _residentContracts.Clear();
        _selectedDetail = null;

        if (_gridResidents.CurrentRow == null || _gridResidents.CurrentRow.Index < 0 || _gridResidents.CurrentRow.Index >= _filteredResidents.Count)
        {
            _shownReqs = _allReqs;
            BindReqsGrid();
            UpdateActionButtons(null);
            return;
        }
        var u = _filteredResidents[_gridResidents.CurrentRow.Index];
        _residentContracts = _allContracts.Where(c => c.ResidentId == u.UserId).OrderByDescending(c => c.ContractId).ToList();
        foreach (var c in _residentContracts)
            _cboResidentContracts.Items.Add($"{c.ContractCode} - Phòng {c.RoomCode} [{ContractApi.FormatStatus(c.Status)}]");

        var resReqs = _allReqs.Where(r => r.RequesterId == u.UserId).ToList();
        _shownReqs = resReqs.Count > 0 ? resReqs : _allReqs;
        BindReqsGrid();

        if (_cboResidentContracts.Items.Count > 0) _cboResidentContracts.SelectedIndex = 0;
        else UpdateActionButtons(null);
    }

    private async Task OnContractComboChangedAsync()
    {
        var idx = _cboResidentContracts.SelectedIndex;
        if (idx < 0 || idx >= _residentContracts.Count) { _selectedDetail = null; UpdateActionButtons(null); return; }
        var item = _residentContracts[idx];
        try { _selectedDetail = await ContractApi.GetDetailAsync(item.ContractId) ?? item; }
        catch { _selectedDetail = item; }
        UpdateActionButtons(_selectedDetail);
    }

    private void UpdateActionButtons(ContractDetailDto? c)
    {
        if (c == null)
        {
            _lblStatusBadge.Text = "Chưa chọn hợp đồng";
            _lblStatusBadge.ForeColor = ColorTranslator.FromHtml("#475569");
            _lblStatusBadge.BackColor = ColorTranslator.FromHtml("#F1F5F9");
            _btnView.Visible = _btnEdit.Visible = _btnDelete.Visible = _btnSign.Visible = _btnRevoke.Visible = false;
            _btnVerify1Click.Visible = _btnExportJson.Visible = _btnExportPdf.Visible = false;
            return;
        }
        var (fg, bg) = ContractApi.GetStatusColors(c.Status);
        _lblStatusBadge.Text = ContractApi.FormatStatus(c.Status);
        _lblStatusBadge.ForeColor = fg;
        _lblStatusBadge.BackColor = bg;

        bool isDraft = c.Status == "Draft";
        bool isWaitingUser = c.Status is "Pending_User_Sign" or "ChoUserKy";
        bool isSigned = ContractApi.IsSignedLegalState(c.Status);

        _btnView.Visible = true;
        _btnEdit.Visible = isDraft;
        _btnDelete.Visible = isDraft;
        _btnSign.Visible = isDraft;
        _btnRevoke.Visible = isWaitingUser;

        _btnVerify1Click.Visible = isSigned;
        _btnExportJson.Visible = isSigned;
        _btnExportPdf.Visible = isSigned;
    }

    private void BindReqsGrid()
    {
        _gridReqs.DataSource = _shownReqs.Select(r => new
        {
            MaYC = r.RequestId,
            CuDan = r.RequesterName,
            Loai = ContractApi.FormatRequestType(r.RequestType),
            Phong = r.RoomCode ?? "—",
            TrangThai = ContractApi.FormatRequestStatus(r.Status)
        }).ToList();
        RenderSelectedReq();
    }

    private ContractRequestItemDto? SelectedReq() =>
        _gridReqs.CurrentRow != null && _gridReqs.CurrentRow.Index >= 0 && _gridReqs.CurrentRow.Index < _shownReqs.Count ? _shownReqs[_gridReqs.CurrentRow.Index] : null;

    private void RenderSelectedReq()
    {
        var r = SelectedReq();
        _btnReqReply.Enabled = _btnReqAccept.Enabled = _btnReqReject.Enabled = true;
        if (r == null) { _txtReqSent.Text = _txtReqHistory.Text = ""; return; }
        _txtReqSent.Text = $"[{ContractApi.FormatRequestType(r.RequestType)}] Phòng: {r.RoomCode ?? "—"} | Bắt đầu: {r.ExpectedStartDate ?? "—"} | Thời hạn: {(r.LeaseMonths.HasValue ? $"{r.LeaseMonths} tháng" : "—")}\r\n{r.RequestNotes}";
        _txtReqHistory.Text = r.AdminResponse ?? "(Chưa có phản hồi)";
    }

    private async Task CreateContractAsync()
    {
        using var dlg = new ContractEditorPopup(_palette, _allRooms, _allUsers);
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) await LoadAllAsync();
    }

    private async Task EditContractAsync()
    {
        if (_selectedDetail == null || _selectedDetail.Status != "Draft") return;
        using var dlg = new ContractEditorPopup(_palette, _allRooms, _allUsers, _selectedDetail);
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) await LoadAllAsync();
    }

    private async Task DeleteDraftAsync()
    {
        if (_selectedDetail == null || _selectedDetail.Status != "Draft") return;
        if (!HomelyUi.Confirm($"Xóa bản nháp {_selectedDetail.ContractCode}?")) return;
        try { await ContractApi.DeleteAsync(_selectedDetail.ContractId); await LoadAllAsync(); }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task SignContractAsync()
    {
        if (_selectedDetail == null || _selectedDetail.Status != "Draft") return;
        if (await ContractSignOtpPopup.SignWithOtpAsync(FindForm(), _palette, _selectedDetail, true))
            await LoadAllAsync();
    }

    private async Task RevokeContractAsync()
    {
        if (_selectedDetail == null || _selectedDetail.Status is not ("Pending_User_Sign" or "ChoUserKy")) return;
        if (!HomelyUi.Confirm($"Thu hồi hợp đồng {_selectedDetail.ContractCode} về Nháp?")) return;
        try
        {
            var res = await ContractApi.RevokeAsync(_selectedDetail.ContractId);
            HomelyUi.ShowInfo(res?.Message ?? "Đã thu hồi về Nháp.");
            await LoadAllAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task Verify1ClickAsync()
    {
        if (_selectedDetail == null) return;
        try
        {
            var res = await ContractApi.Verify1ClickAsync(_selectedDetail.ContractId);
            HomelyUi.ShowInfo($"{res?.Verdict}\nHợp lệ: {(res?.IsValid == true ? "CÓ" : "KHÔNG")}\nSHA-256: {_selectedDetail.ContractHashSha256}");
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task ExportJsonAsync()
    {
        if (_selectedDetail == null) return;
        using var sfd = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = $"HopDong_{_selectedDetail.ContractCode}_Signed.json" };
        if (sfd.ShowDialog(FindForm()) != DialogResult.OK) return;
        try
        {
            var json = await ContractApi.ExportJsonAsync(_selectedDetail.ContractId);
            await File.WriteAllTextAsync(sfd.FileName, JsonSerializer.Serialize(json, new JsonSerializerOptions { WriteIndented = true }));
            HomelyUi.ShowInfo("Đã tải file chứng từ (.json) thành công.");
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task ExportPdfAsync()
    {
        if (_selectedDetail == null) return;
        using var sfd = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = $"HopDong_{_selectedDetail.ContractCode}.pdf" };
        if (sfd.ShowDialog(FindForm()) != DialogResult.OK) return;
        try
        {
            var bytes = await ContractApi.ExportPdfAsync(_selectedDetail.ContractId);
            await File.WriteAllBytesAsync(sfd.FileName, bytes);
            HomelyUi.ShowInfo("Đã tải file PDF thành công.");
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task ReplyReqAsync()
    {
        var r = SelectedReq();
        if (r == null) { MessageBox.Show("Vui lòng chọn một yêu cầu trong danh sách!"); return; }
        if (string.IsNullOrWhiteSpace(_txtReqReply.Text)) { HomelyUi.ShowError("Vui lòng nhập nội dung phản hồi."); return; }
        try
        {
            await ContractApi.ReplyRequestAsync(r.RequestId, _txtReqReply.Text.Trim());
            _txtReqReply.Clear();
            HomelyUi.ShowInfo("Đã gửi phản hồi thảo luận.");
            await LoadAllAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task RejectReqAsync()
    {
        var r = SelectedReq();
        if (r == null) { MessageBox.Show("Vui lòng chọn một yêu cầu trong danh sách!"); return; }
        if (string.IsNullOrWhiteSpace(_txtReqReply.Text)) { HomelyUi.ShowError("Vui lòng nhập lý do từ chối."); return; }
        try
        {
            await ContractApi.RejectRequestAsync(r.RequestId, _txtReqReply.Text.Trim());
            _txtReqReply.Clear();
            HomelyUi.ShowInfo("Đã từ chối yêu cầu.");
            await LoadAllAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task AcceptReqAsync()
    {
        var r = SelectedReq();
        if (r == null) { MessageBox.Show("Vui lòng chọn một yêu cầu trong danh sách!"); return; }
        try
        {
            var res = await ContractApi.AcceptRequestAsync(r.RequestId, _txtReqReply.Text.Trim());
            if (res == null) return;
            if (res.Branch == "CREATE_DRAFT")
            {
                using var confirm = new Form { Text = $"Accept tạo Hợp đồng Nháp — {res.RoomCode}", Size = new Size(460, 340), StartPosition = FormStartPosition.CenterParent, BackColor = ThemeHelper.PageBg };
                var lbl = ContractUi.MakeLabel($"Cư dân: {res.ResidentName}\nPhòng: {res.RoomCode}\nTừ: {res.StartDate} → {res.EndDate} ({res.LeaseMonths} tháng)\nGiá thuê: {HomelyUi.FormatVnd(res.MonthlyPrice)}/tháng\nTổng tiền: {HomelyUi.FormatVnd(res.TotalAmount)}", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary);
                lbl.Location = new Point(20, 20);
                lbl.MaximumSize = new Size(400, 0);
                var btnOk = ContractUi.MakePrimaryBtn("Accept tạo (Lưu Nháp)", _palette);
                btnOk.Location = new Point(20, 200);
                btnOk.Click += async (_, _) =>
                {
                    btnOk.Enabled = false;
                    try
                    {
                        await ContractApi.CreateAsync(new
                        {
                            title = res.Title, room_id = res.RoomId, resident_id = res.ResidentId,
                            start_date = res.StartDate, end_date = res.EndDate, lease_months = res.LeaseMonths,
                            monthly_price = res.MonthlyPrice, deposit_amount = res.DepositAmount, payment_cycle_months = 1,
                            terms_content = res.TermsContent ?? "Điều khoản thuê căn hộ Homely.", contract_type = "LEASE", request_id = res.RequestId
                        });
                        confirm.DialogResult = DialogResult.OK;
                        confirm.Close();
                    }
                    catch (Exception ex) { HomelyUi.ShowError(ex.Message); if (!confirm.IsDisposed) btnOk.Enabled = true; }
                };
                confirm.Controls.AddRange(new Control[] { lbl, btnOk });
                if (confirm.ShowDialog(FindForm()) == DialogResult.OK) await LoadAllAsync();
            }
            else
            {
                HomelyUi.ShowInfo(res.Message ?? "Đã chấp nhận và cập nhật bản nháp.");
                await LoadAllAsync();
            }
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }
}
