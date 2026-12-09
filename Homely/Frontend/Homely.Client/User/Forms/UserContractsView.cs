using System.Text.Json;
using System.Text.RegularExpressions;
using Homely.Client.Shared.Contracts;
using Homely.Client.Shared.UI;

namespace Homely.Client.User.Forms;

public sealed class UserContractsView : UserControl
{
    private sealed record StatusFilterItem(string Code, string Label);

    private readonly ThemePalette _palette = ThemeHelper.UserGreen;
    private readonly DataGridView _grid = new();
    private readonly ComboBox _cboStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 195, Font = HomelyUi.FontBody };
    private readonly TextBox _txtSearch = new() { Width = 210, PlaceholderText = "Tìm mã HĐ, phòng...", Font = HomelyUi.FontBody };

    private readonly Label _lblKpiTotal;
    private readonly Label _lblKpiPending;
    private readonly Label _lblKpiActive;
    private readonly Label _lblKpiEnded;
    private readonly Label _lblStatusBadge = new() { AutoSize = true, Padding = new Padding(10, 4, 10, 4), Font = HomelyUi.FontBodyBold, UseMnemonic = false };
    private readonly Label _lblContractSummary = new() { AutoSize = true, Font = HomelyUi.FontBodyBold, UseMnemonic = false };

    private readonly List<StatusFilterItem> _statuses = new()
    {
        new("ALL", "Tất cả trạng thái"),
        new("Draft", "Nháp / Thương lượng"),
        new("Pending_User_Sign", "Chờ user ký"),
        new("HieuLuc", "Có hiệu lực"),
        new("HetHan", "Đã hết hạn"),
        new("ChamDutTruocThoiHan", "Chấm dứt trước thời hạn"),
    };

    private List<ContractDetailDto> _items = new();
    private ContractDetailDto? _selectedDetail;

    // (1) Cụm nút chức năng theo trạng thái
    private readonly Button _btnView;
    private readonly Button _btnEditReq;
    private readonly Button _btnSign;
    private readonly Button _btnRejectEdit;
    private readonly Button _btnVerify1Click;
    private readonly Button _btnDownloadJson;
    private readonly Button _btnDownloadPdf;
    private readonly Button _btnEarlyTerminate;

    // (2) Khung gửi yêu cầu & lịch sử phản hồi
    private readonly DataGridView _gridReqs = new();
    private readonly TextBox _txtReqSent = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Height = 58, Dock = DockStyle.Top, Font = HomelyUi.FontBody };
    private readonly TextBox _txtReqResp = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Height = 68, Dock = DockStyle.Top, Font = HomelyUi.FontBody };
    private readonly TextBox _txtReqReply = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, Height = 50, Dock = DockStyle.Top, PlaceholderText = "Nhập tin nhắn phản hồi lại cho Admin...", Font = HomelyUi.FontBody };
    private readonly Button _btnReqReply;
    private readonly Button _btnReqCancel;
    private List<ContractRequestItemDto> _reqs = new();

    public UserContractsView()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 114));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var headerCard = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Margin = new Padding(0, 0, 0, 10) };
        headerCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var titleFlow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        titleFlow.Controls.Add(ContractUi.MakeLabel("Hợp đồng & Yêu cầu của tôi", HomelyUi.FontTitle, ThemeHelper.TextPrimary));
        titleFlow.Controls.Add(ContractUi.MakeLabel("Theo dõi 5 trạng thái hợp đồng, ký số OTP CA 5050, giám định chứng từ và trao đổi yêu cầu với Ban Quản Lý.", HomelyUi.FontSubtitle, ThemeHelper.TextMuted));
        headerCard.Controls.Add(titleFlow, 0, 0);

        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Tổng hợp đồng", out _lblKpiTotal, "Hợp đồng của tôi", _palette, filled: true), 0, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Nháp & Chờ user ký", out _lblKpiPending, "Draft / Chờ ký", _palette), 1, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Có hiệu lực", out _lblKpiActive, "Đã hoàn tất 2 bên", _palette), 2, 0);
        kpiRow.Controls.Add(HomelyUi.MakeKpiCard("Hết hạn / Chấm dứt", out _lblKpiEnded, "HetHan / ChamDut", _palette), 3, 0);

        var filterCard = HomelyUi.MakeCardPanel(new Padding(12, 10, 12, 10));
        filterCard.Dock = DockStyle.Fill;
        filterCard.AutoSize = true;
        filterCard.Margin = new Padding(0, 0, 0, 10);
        var filterFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        foreach (var s in _statuses) _cboStatus.Items.Add(s.Label);
        _cboStatus.SelectedIndex = 0;
        var btnSearch = ContractUi.MakePrimaryBtn("Tìm kiếm", _palette);
        var btnRefresh = ContractUi.MakeOutlineBtn("Làm mới");
        _cboStatus.Margin = new Padding(0, 4, 10, 4);
        _txtSearch.Margin = new Padding(0, 4, 10, 4);
        filterFlow.Controls.AddRange(new Control[] { _cboStatus, _txtSearch, btnSearch, btnRefresh });
        filterCard.Controls.Add(filterFlow);

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));

        var leftCard = HomelyUi.MakeCardPanel(new Padding(14));
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 10, 0);
        HomelyUi.StyleGrid(_grid, _palette);
        _grid.Dock = DockStyle.Fill;
        leftCard.Controls.Add(_grid);

        var rightCard = HomelyUi.MakeCardPanel(new Padding(14));
        rightCard.Dock = DockStyle.Fill;
        var rightLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        rightLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rightLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rightLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var topInfo = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 6) };
        topInfo.Controls.AddRange(new Control[] { _lblContractSummary, _lblStatusBadge });

        // (1) Cụm nút chức năng theo trạng thái
        _btnView = ContractUi.MakeOutlineBtn("Xem hợp đồng", _palette);
        _btnEditReq = ContractUi.MakeOutlineBtn("Gửi yêu cầu chỉnh sửa", _palette);
        _btnSign = ContractUi.MakePrimaryBtn("Ký hợp đồng", _palette);
        _btnRejectEdit = ContractUi.MakeDangerBtn("Từ chối & Yêu cầu sửa lại");
        _btnVerify1Click = ContractUi.MakePrimaryBtn("Kiểm tra tính hợp lệ (1-Click)", _palette);
        _btnDownloadJson = ContractUi.MakeOutlineBtn("Tải file chứng từ (.json)", _palette);
        _btnDownloadPdf = ContractUi.MakeOutlineBtn("Tải file PDF", _palette);
        _btnEarlyTerminate = ContractUi.MakeDangerBtn("Chấm dứt hợp đồng");

        var actBox = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 10) };
        foreach (Control c in new Control[] { _btnView, _btnEditReq, _btnSign, _btnRejectEdit, _btnVerify1Click, _btnDownloadJson, _btnDownloadPdf, _btnEarlyTerminate })
        {
            c.Margin = new Padding(0, 0, 8, 6);
            actBox.Controls.Add(c);
        }

        // (2) Khung yêu cầu & lịch sử phản hồi
        var reqPanel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(0, 6, 4, 0) };
        HomelyUi.StyleGrid(_gridReqs, _palette);
        _gridReqs.Height = 135;
        _gridReqs.Dock = DockStyle.Top;

        _btnReqReply = ContractUi.MakePrimaryBtn("Gửi phản hồi thảo luận", _palette);
        _btnReqCancel = ContractUi.MakeDangerBtn("Hủy yêu cầu");
        var reqActFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
        reqActFlow.Controls.AddRange(new Control[] { _btnReqReply, _btnReqCancel });

        var lReply = ContractUi.MakeLabel("Phản hồi lại cho Admin (khi Đã phản hồi):", HomelyUi.FontBodyBold, _palette.Primary); lReply.Dock = DockStyle.Top;
        var lResp = ContractUi.MakeLabel("Nội dung đã phản hồi từ Admin:", HomelyUi.FontBodyBold, _palette.Primary); lResp.Dock = DockStyle.Top;
        var lSent = ContractUi.MakeLabel("Nội dung đã gửi:", HomelyUi.FontBodyBold, _palette.Primary); lSent.Dock = DockStyle.Top;
        var lReqTitle = ContractUi.MakeLabel("Lịch sử yêu cầu của tôi", HomelyUi.FontSection, ThemeHelper.TextPrimary); lReqTitle.Dock = DockStyle.Top;

        reqPanel.Controls.Add(reqActFlow);
        reqPanel.Controls.Add(_txtReqReply);
        reqPanel.Controls.Add(lReply);
        reqPanel.Controls.Add(_txtReqResp);
        reqPanel.Controls.Add(lResp);
        reqPanel.Controls.Add(_txtReqSent);
        reqPanel.Controls.Add(lSent);
        reqPanel.Controls.Add(_gridReqs);
        reqPanel.Controls.Add(lReqTitle);

        rightLayout.Controls.Add(topInfo, 0, 0);
        rightLayout.Controls.Add(actBox, 0, 1);
        rightLayout.Controls.Add(reqPanel, 0, 2);
        rightCard.Controls.Add(rightLayout);

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightCard, 1, 0);
        layout.Controls.Add(headerCard, 0, 0);
        layout.Controls.Add(kpiRow, 0, 1);
        layout.Controls.Add(filterCard, 0, 2);
        layout.Controls.Add(split, 0, 3);
        Controls.Add(layout);

        btnSearch.Click += async (_, _) => await LoadDataAsync();
        btnRefresh.Click += async (_, _) => await LoadDataAsync();
        _cboStatus.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) await LoadDataAsync(); };
        _grid.SelectionChanged += async (_, _) => await LoadSelectedDetailAsync();
        _gridReqs.SelectionChanged += (_, _) => RenderSelectedReq();

        _btnView.Click += (_, _) => { if (_selectedDetail != null) { using var dlg = new ContractViewerPopup(_palette, _selectedDetail); dlg.ShowDialog(FindForm()); } };
        _btnEditReq.Click += async (_, _) => await SendEditRequestAsync();
        _btnSign.Click += async (_, _) => await SignContractAsync();
        _btnRejectEdit.Click += async (_, _) => await RejectAndRequestEditAsync();
        _btnVerify1Click.Click += async (_, _) => await Verify1ClickAsync();
        _btnDownloadJson.Click += async (_, _) => await DownloadSignedJsonAsync();
        _btnDownloadPdf.Click += async (_, _) => await DownloadPdfAsync();
        _btnEarlyTerminate.Click += async (_, _) => await EarlyTerminateAsync();

        _btnReqReply.Click += async (_, _) => await ReplySelectedReqAsync();
        _btnReqCancel.Click += async (_, _) => await CancelSelectedReqAsync();

        Load += async (_, _) => await LoadDataAsync();
    }

    private ContractDetailDto? SelectedRow() =>
        _grid.CurrentRow != null && _grid.CurrentRow.Index >= 0 && _grid.CurrentRow.Index < _items.Count ? _items[_grid.CurrentRow.Index] : null;

    private async Task LoadDataAsync()
    {
        try
        {
            var statusCode = _cboStatus.SelectedIndex >= 0 && _cboStatus.SelectedIndex < _statuses.Count ? _statuses[_cboStatus.SelectedIndex].Code : "ALL";
            var res = await ContractApi.GetSummaryAsync(statusCode, null, _txtSearch.Text.Trim(), 1, 50);
            if (res != null)
            {
                _lblKpiTotal.Text = res.Kpis.TotalContracts.ToString();
                _lblKpiPending.Text = res.Kpis.PendingSignCount.ToString();
                _lblKpiActive.Text = res.Kpis.ActiveCount.ToString();
                _lblKpiEnded.Text = res.Kpis.ExpiringOrEndedCount.ToString();

                _items = res.Items;
                _grid.DataSource = _items.Select(c => new
                {
                    MaHD = c.ContractCode,
                    Phong = c.RoomCode,
                    ThoiHan = $"{c.StartDate} -> {c.EndDate}",
                    GiaThang = HomelyUi.FormatVnd(c.MonthlyPrice),
                    TrangThai = ContractApi.FormatStatus(c.Status)
                }).ToList();

                if (_items.Count > 0) await LoadSelectedDetailAsync();
                else UpdateButtons(null);
            }
            await LoadMyRequestsAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task LoadSelectedDetailAsync()
    {
        var row = SelectedRow();
        if (row == null) { _selectedDetail = null; UpdateButtons(null); return; }
        try { _selectedDetail = await ContractApi.GetDetailAsync(row.ContractId) ?? row; }
        catch { _selectedDetail = row; }
        UpdateButtons(_selectedDetail);
    }

    private void UpdateButtons(ContractDetailDto? c)
    {
        if (c == null)
        {
            _lblContractSummary.Text = "Chưa chọn hợp đồng";
            _lblStatusBadge.Text = "";
            _btnView.Visible = _btnEditReq.Visible = _btnSign.Visible = _btnRejectEdit.Visible = false;
            _btnVerify1Click.Visible = _btnDownloadJson.Visible = _btnDownloadPdf.Visible = _btnEarlyTerminate.Visible = false;
            return;
        }
        var (fg, bg) = ContractApi.GetStatusColors(c.Status);
        _lblContractSummary.Text = $"{c.ContractCode} — Phòng {c.RoomCode} ({Math.Max(1, c.LeaseMonths)} tháng)";
        _lblStatusBadge.Text = ContractApi.FormatStatus(c.Status);
        _lblStatusBadge.ForeColor = fg;
        _lblStatusBadge.BackColor = bg;

        bool isDraft = c.Status == "Draft";
        bool isWaitingUser = c.Status is "Pending_User_Sign" or "ChoUserKy";
        bool isSigned = ContractApi.IsSignedLegalState(c.Status);
        bool isActive = c.Status is "HieuLuc" or "Completed" or "Active";

        _btnView.Visible = true;
        _btnEditReq.Visible = isDraft;
        _btnSign.Visible = isWaitingUser;
        _btnRejectEdit.Visible = isWaitingUser;

        _btnVerify1Click.Visible = isSigned;
        _btnDownloadJson.Visible = isSigned;
        _btnDownloadPdf.Visible = isSigned;
        _btnEarlyTerminate.Visible = isActive;
    }

    private async Task SignContractAsync()
    {
        if (_selectedDetail == null || _selectedDetail.Status is not ("Pending_User_Sign" or "ChoUserKy")) return;
        if (await ContractSignOtpPopup.SignWithOtpAsync(FindForm(), _palette, _selectedDetail, false))
            await LoadDataAsync();
    }

    private async Task SendEditRequestAsync()
    {
        if (_selectedDetail == null || _selectedDetail.Status != "Draft") return;
        using var dlg = new Form { Text = "Gửi yêu cầu chỉnh sửa bản nháp", Size = new Size(440, 250), StartPosition = FormStartPosition.CenterParent, BackColor = ThemeHelper.PageBg };
        var txt = new TextBox { Multiline = true, Location = new Point(16, 40), Size = new Size(390, 100), Font = HomelyUi.FontBody, PlaceholderText = "VD: Nhờ sửa lại ngày bắt đầu thuê sang mùng 5..." };
        var btn = ContractUi.MakePrimaryBtn("Gửi yêu cầu", _palette);
        btn.Location = new Point(16, 152);
        btn.Click += (_, _) => { if (txt.Text.Trim().Length < 3) { HomelyUi.ShowError("Nhập ít nhất 3 ký tự."); return; } dlg.DialogResult = DialogResult.OK; dlg.Close(); };
        var lbl = ContractUi.MakeLabel($"Hợp đồng {_selectedDetail.ContractCode} — Nội dung cần chỉnh sửa:", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary); lbl.Location = new Point(16, 14);
        dlg.Controls.AddRange(new Control[] { lbl, txt, btn });
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
        {
            await ContractApi.CreateRequestAsync(new { contract_id = _selectedDetail.ContractId, room_id = _selectedDetail.RoomId, request_type = "ChinhSuaNhap", request_notes = txt.Text.Trim() });
            HomelyUi.ShowInfo("Đã gửi yêu cầu chỉnh sửa cho Admin.");
            await LoadMyRequestsAsync();
        }
    }

    private async Task RejectAndRequestEditAsync()
    {
        if (_selectedDetail == null) return;
        using var dlg = new Form { Text = "Từ chối & Yêu cầu sửa lại", Size = new Size(440, 250), StartPosition = FormStartPosition.CenterParent, BackColor = ThemeHelper.PageBg };
        var txt = new TextBox { Multiline = true, Location = new Point(16, 40), Size = new Size(390, 100), Font = HomelyUi.FontBody };
        var btn = ContractUi.MakeDangerBtn("Xác nhận từ chối & đẩy về Nháp");
        btn.Location = new Point(16, 152);
        btn.Click += (_, _) => { if (txt.Text.Trim().Length < 3) { HomelyUi.ShowError("Nhập lý do ít nhất 3 ký tự."); return; } dlg.DialogResult = DialogResult.OK; dlg.Close(); };
        var lbl = ContractUi.MakeLabel("Lý do từ chối & nội dung cần sửa lại:", HomelyUi.FontBodyBold, ThemeHelper.TextPrimary); lbl.Location = new Point(16, 14);
        dlg.Controls.AddRange(new Control[] { lbl, txt, btn });
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
        {
            var res = await ContractApi.RejectAndRequestEditAsync(_selectedDetail.ContractId, txt.Text.Trim());
            HomelyUi.ShowInfo(res?.Message ?? "Đã chuyển hợp đồng về Nháp.");
            await LoadDataAsync();
        }
    }

    private async Task EarlyTerminateAsync()
    {
        if (_selectedDetail == null || _selectedDetail.Status != "HieuLuc") return;
        if (!HomelyUi.Confirm($"Chấm dứt hợp đồng {_selectedDetail.ContractCode} trước thời hạn?\nBạn sẽ được gỡ khỏi phòng {_selectedDetail.RoomCode} và có thể đăng ký phòng khác.")) return;
        try
        {
            var reqOtp = await ContractApi.RequestEarlyTerminationAsync(_selectedDetail.ContractId);
            string? dbg = reqOtp.TryGetProperty("debug_otp", out var dp) ? dp.GetString() : null;
            using var dlg = new Form { Text = "Xác nhận OTP Chấm dứt hợp đồng", Size = new Size(420, 230), StartPosition = FormStartPosition.CenterParent, BackColor = ThemeHelper.PageBg };
            var lbl = ContractUi.MakeLabel(reqOtp.TryGetProperty("message", out var mp) ? mp.GetString() ?? "" : "Nhập mã OTP 6 số:", HomelyUi.FontBody, ThemeHelper.TextPrimary);
            lbl.Location = new Point(16, 14); lbl.MaximumSize = new Size(370, 0);
            var txtOtp = new TextBox { Location = new Point(16, 64), Width = 370, MaxLength = 6, Font = HomelyUi.FontBody, Text = dbg ?? "" };
            var btn = ContractUi.MakeDangerBtn("Xác nhận chấm dứt hợp đồng");
            btn.Location = new Point(16, 110);
            btn.Click += (_, _) => { if (!Regex.IsMatch(txtOtp.Text.Trim(), @"^\d{6}$")) { HomelyUi.ShowError("OTP phải gồm 6 chữ số."); return; } dlg.DialogResult = DialogResult.OK; dlg.Close(); };
            dlg.Controls.AddRange(new Control[] { lbl, txtOtp, btn });
            if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
            {
                var res = await ContractApi.ConfirmEarlyTerminationAsync(_selectedDetail.ContractId, txtOtp.Text.Trim());
                HomelyUi.ShowInfo(res?.Message ?? "Đã chấm dứt hợp đồng trước thời hạn.");
                await LoadDataAsync();
            }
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

    private async Task DownloadSignedJsonAsync()
    {
        if (_selectedDetail == null) return;
        using var sfd = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "HopDong_Signed.json" };
        if (sfd.ShowDialog(FindForm()) != DialogResult.OK) return;
        try
        {
            var json = await ContractApi.ExportJsonAsync(_selectedDetail.ContractId);
            await File.WriteAllTextAsync(sfd.FileName, JsonSerializer.Serialize(json, new JsonSerializerOptions { WriteIndented = true }));
            HomelyUi.ShowInfo("Đã tải gói chứng từ HopDong_Signed.json thành công.");
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task DownloadPdfAsync()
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

    private async Task LoadMyRequestsAsync()
    {
        _reqs = await ContractApi.ListRequestsAsync() ?? new();
        _gridReqs.DataSource = _reqs.Select(r => new
        {
            MaYC = r.RequestId,
            Loai = ContractApi.FormatRequestType(r.RequestType),
            Phong = r.RoomCode ?? "—",
            TrangThai = ContractApi.FormatRequestStatus(r.Status)
        }).ToList();
        RenderSelectedReq();
    }

    private ContractRequestItemDto? SelectedReq() =>
        _gridReqs.CurrentRow != null && _gridReqs.CurrentRow.Index >= 0 && _gridReqs.CurrentRow.Index < _reqs.Count ? _reqs[_gridReqs.CurrentRow.Index] : null;

    private void RenderSelectedReq()
    {
        var r = SelectedReq();
        _btnReqReply.Enabled = _btnReqCancel.Enabled = true;
        if (r == null) { _txtReqSent.Text = _txtReqResp.Text = ""; return; }
        _txtReqSent.Text = r.RequestNotes;
        _txtReqResp.Text = r.AdminResponse ?? "(Chưa có phản hồi từ Admin)";
    }

    private async Task ReplySelectedReqAsync()
    {
        var r = SelectedReq();
        if (r == null) { MessageBox.Show("Vui lòng chọn một yêu cầu trong danh sách!"); return; }
        if (string.IsNullOrWhiteSpace(_txtReqReply.Text)) { HomelyUi.ShowError("Vui lòng nhập nội dung phản hồi."); return; }
        try
        {
            await ContractApi.ReplyRequestAsync(r.RequestId, _txtReqReply.Text.Trim());
            _txtReqReply.Clear();
            HomelyUi.ShowInfo("Đã gửi phản hồi thảo luận.");
            await LoadMyRequestsAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }

    private async Task CancelSelectedReqAsync()
    {
        var r = SelectedReq();
        if (r == null) { MessageBox.Show("Vui lòng chọn một yêu cầu trong danh sách!"); return; }
        if (!HomelyUi.Confirm("Xác nhận hủy yêu cầu này?")) return;
        try
        {
            await ContractApi.CancelRequestAsync(r.RequestId);
            HomelyUi.ShowInfo("Đã hủy yêu cầu.");
            await LoadMyRequestsAsync();
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
    }
}
