using System.Text.Json;
using Homely.Client.Shared.UI;

namespace Homely.Client.Shared.Contracts;

/// <summary>
/// Màn hình chuyên biệt "Xác thực chứng từ" dùng chung cho Admin (#2563EB) và User (#16A34A).
/// Hỗ trợ 3 cách kiểm tra: chọn hợp đồng từ danh sách, tra cứu theo mã/hash/serial, hoặc nạp file .json.
/// </summary>
public sealed class ContractVerificationControl : UserControl
{
    private readonly ThemePalette _palette;
    private readonly ComboBox _cboContracts = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340, Font = HomelyUi.FontBody };
    private readonly TextBox _txtLookup = new() { Width = 300, PlaceholderText = "Nhập mã HĐ (VD: HD-2026-003), SHA-256 hoặc Serial...", Font = HomelyUi.FontBody };
    private readonly TextBox _txtJsonPath = new() { Width = 300, ReadOnly = true, PlaceholderText = "Chưa chọn file chứng từ .json...", Font = HomelyUi.FontBody };
    private readonly Button _btnVerifySelected;
    private readonly Button _btnVerifyLookup;
    private readonly Button _btnVerifyFile;

    private readonly Panel _bannerPanel;
    private readonly Label _lblVerdict;
    private readonly Label _lblIntegrity;
    private readonly DataGridView _gridSigners = new();
    private readonly TextBox _txtContractContent = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill,
        BackColor = Color.FromArgb(248, 250, 252),
        ForeColor = ThemeHelper.TextPrimary,
        Font = HomelyUi.FontBody,
        BorderStyle = BorderStyle.FixedSingle
    };
    private readonly DataGridView _gridLogs = new();

    private List<ContractDetailDto> _contracts = new();
    private string? _loadedJsonContent;

    public ContractVerificationControl(ThemePalette palette)
    {
        _palette = palette;
        Dock = DockStyle.Fill;
        BackColor = ThemeHelper.PageBg;
        AutoScroll = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Padding = new Padding(0, 0, 8, 12)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Header
        var header = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 12) };
        header.Controls.Add(ContractUi.MakeLabel("Xác thực chứng từ & Chữ ký số (CA 5050)", HomelyUi.FontTitle, ThemeHelper.TextPrimary));
        header.Controls.Add(ContractUi.MakeLabel("Kiểm tra tính pháp lý, toàn vẹn SHA-256 và xác minh chi tiết người đã ký trên hợp đồng điện tử.", HomelyUi.FontSubtitle, ThemeHelper.TextMuted));
        root.RowCount++;
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(header, 0, 0);

        // Card 1: 3 phương thức tra cứu/kiểm tra
        var inputCard = HomelyUi.MakeCardPanel(new Padding(18));
        inputCard.Dock = DockStyle.Fill;
        inputCard.AutoSize = true;
        inputCard.Margin = new Padding(0, 0, 0, 14);

        var inputTbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
        inputTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        inputTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        inputTbl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        // Row 0: Chọn từ danh sách
        _btnVerifySelected = ContractUi.MakePrimaryBtn("Xác thực chứng từ", _palette);
        var btnRefreshList = ContractUi.MakeOutlineBtn("Tải lại DS");
        var act1 = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        _btnVerifySelected.Margin = new Padding(0, 0, 8, 0);
        act1.Controls.AddRange(new Control[] { _btnVerifySelected, btnRefreshList });
        AddInputRow(inputTbl, 0, "1. Chọn hợp đồng trong hệ thống:", _cboContracts, act1);

        // Row 1: Nhập mã / hash / serial
        _btnVerifyLookup = ContractUi.MakeOutlineBtn("Tra cứu & Xác thực", _palette);
        AddInputRow(inputTbl, 1, "2. Tra cứu mã HĐ / Hash / Serial:", _txtLookup, _btnVerifyLookup);

        // Row 2: Nạp file .json
        var btnBrowse = ContractUi.MakeOutlineBtn("Chọn file .json...");
        _btnVerifyFile = ContractUi.MakeOutlineBtn("Giám định file .json", _palette);
        _btnVerifyFile.Enabled = false;
        var act3 = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        btnBrowse.Margin = new Padding(0, 0, 8, 0);
        act3.Controls.AddRange(new Control[] { btnBrowse, _btnVerifyFile });
        AddInputRow(inputTbl, 2, "3. Nạp file chứng từ (.json):", _txtJsonPath, act3);

        inputCard.Controls.Add(inputTbl);
        root.RowCount++;
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(inputCard, 0, 1);

        // Card 2: Banner kết quả
        _bannerPanel = HomelyUi.MakeCardPanel(new Padding(16));
        _bannerPanel.Dock = DockStyle.Fill;
        _bannerPanel.AutoSize = true;
        _bannerPanel.Margin = new Padding(0, 0, 0, 14);
        var bannerTbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        bannerTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bannerTbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        bannerTbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _lblVerdict = ContractUi.MakeLabel("Chưa thực hiện xác thực. Vui lòng chọn hợp đồng hoặc nhập thông tin tra cứu rồi bấm \"Xác thực chứng từ\".", HomelyUi.FontSection, ThemeHelper.TextMuted);
        _lblVerdict.MaximumSize = new Size(920, 0);
        _lblIntegrity = ContractUi.MakeLabel("Mã băm SHA-256: —", HomelyUi.FontBody, ThemeHelper.TextMuted);
        _lblIntegrity.MaximumSize = new Size(920, 0);
        _lblIntegrity.Margin = new Padding(0, 6, 0, 0);
        bannerTbl.Controls.Add(_lblVerdict, 0, 0);
        bannerTbl.Controls.Add(_lblIntegrity, 0, 1);
        _bannerPanel.Controls.Add(bannerTbl);
        root.RowCount++;
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(_bannerPanel, 0, 2);

        // Card 3: Bảng chi tiết người đã ký
        var signersCard = HomelyUi.MakeCardPanel(new Padding(16));
        signersCard.Dock = DockStyle.Fill;
        signersCard.Height = 200;
        signersCard.Margin = new Padding(0, 0, 0, 14);
        HomelyUi.StyleGrid(_gridSigners, _palette);
        _gridSigners.Dock = DockStyle.Fill;
        var lblSignersTitle = ContractUi.MakeLabel("Chi tiết người đã ký chứng từ (Bên cho thuê & Bên thuê)", HomelyUi.FontSection, ThemeHelper.TextPrimary);
        lblSignersTitle.Dock = DockStyle.Top;
        lblSignersTitle.Height = 28;
        signersCard.Controls.Add(_gridSigners);
        signersCard.Controls.Add(lblSignersTitle);
        root.RowCount++;
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 214));
        root.Controls.Add(signersCard, 0, 3);

        // Card 4: Nội dung & điều khoản hợp đồng
        var contentCard = HomelyUi.MakeCardPanel(new Padding(16));
        contentCard.Dock = DockStyle.Fill;
        contentCard.Height = 200;
        contentCard.Margin = new Padding(0, 0, 0, 14);
        var lblContentTitle = ContractUi.MakeLabel("Nội dung & Điều khoản hợp đồng", HomelyUi.FontSection, ThemeHelper.TextPrimary);
        lblContentTitle.Dock = DockStyle.Top;
        lblContentTitle.Height = 28;
        contentCard.Controls.Add(_txtContractContent);
        contentCard.Controls.Add(lblContentTitle);
        root.RowCount++;
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 214));
        root.Controls.Add(contentCard, 0, 4);

        // Card 5: Lịch sử ký & xác thực
        var logsCard = HomelyUi.MakeCardPanel(new Padding(16));
        logsCard.Dock = DockStyle.Fill;
        logsCard.Height = 210;
        HomelyUi.StyleGrid(_gridLogs, _palette);
        _gridLogs.Dock = DockStyle.Fill;
        var lblLogsTitle = ContractUi.MakeLabel("Nhật ký ký số & Giám định CA", HomelyUi.FontSection, ThemeHelper.TextPrimary);
        lblLogsTitle.Dock = DockStyle.Top;
        lblLogsTitle.Height = 28;
        logsCard.Controls.Add(_gridLogs);
        logsCard.Controls.Add(lblLogsTitle);
        root.RowCount++;
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 220));
        root.Controls.Add(logsCard, 0, 5);

        Controls.Add(root);

        // Events
        btnRefreshList.Click += async (_, _) => await LoadContractsAsync();
        _btnVerifySelected.Click += async (_, _) => await VerifySelectedAsync();
        _btnVerifyLookup.Click += async (_, _) => await VerifyLookupAsync();
        btnBrowse.Click += (_, _) => BrowseJsonFile();
        _btnVerifyFile.Click += async (_, _) => await VerifyFileAsync();

        Load += async (_, _) => await LoadContractsAsync();
    }

    private static void AddInputRow(TableLayoutPanel tbl, int row, string caption, Control input, Control action)
    {
        tbl.RowCount = Math.Max(tbl.RowCount, row + 1);
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var lbl = ContractUi.MakeLabel(caption, HomelyUi.FontBodyBold, ThemeHelper.TextPrimary);
        lbl.Anchor = AnchorStyles.Left;
        lbl.Margin = new Padding(0, 8, 12, 8);
        input.Dock = DockStyle.Fill;
        input.Margin = new Padding(0, 6, 12, 8);
        action.Margin = new Padding(0, 2, 0, 8);
        tbl.Controls.Add(lbl, 0, row);
        tbl.Controls.Add(input, 1, row);
        tbl.Controls.Add(action, 2, row);
    }

    private async Task LoadContractsAsync()
    {
        try
        {
            var all = await ContractApi.ListAllAsync() ?? new();
            _contracts = all.Where(c => ContractApi.IsSignedLegalState(c.Status)).ToList();
            _cboContracts.Items.Clear();
            foreach (var c in _contracts)
            {
                _cboContracts.Items.Add($"{c.ContractCode} — {c.RoomCode} — {c.ResidentName} ({ContractApi.FormatStatus(c.Status)})");
            }
            if (_cboContracts.Items.Count > 0)
            {
                var activeIdx = _contracts.FindIndex(c => c.Status == "HieuLuc");
                _cboContracts.SelectedIndex = activeIdx >= 0 ? activeIdx : 0;
            }
        }
        catch (Exception ex)
        {
            HomelyUi.ShowError("Không tải được danh sách hợp đồng: " + ex.Message);
        }
    }

    private void BrowseJsonFile()
    {
        using var ofd = new OpenFileDialog { Filter = "Chứng từ JSON (*.json)|*.json" };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        _txtJsonPath.Text = ofd.FileName;
        _loadedJsonContent = File.ReadAllText(ofd.FileName);
        _btnVerifyFile.Enabled = true;
    }

    private async Task VerifySelectedAsync()
    {
        if (_cboContracts.SelectedIndex < 0 || _cboContracts.SelectedIndex >= _contracts.Count)
        {
            HomelyUi.ShowInfo("Vui lòng chọn 1 hợp đồng để xác thực.");
            return;
        }
        var c = _contracts[_cboContracts.SelectedIndex];
        _btnVerifySelected.Enabled = false;
        try
        {
            var res = await ContractApi.VerifyLookupAsync(c.ContractCode, null, null, null);
            if (res != null) RenderResult(res);
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        finally { if (!IsDisposed) _btnVerifySelected.Enabled = true; }
    }

    private async Task VerifyLookupAsync()
    {
        var q = _txtLookup.Text.Trim();
        if (string.IsNullOrEmpty(q)) { HomelyUi.ShowInfo("Vui lòng nhập mã hợp đồng, mã SHA-256 hoặc serial chứng thư."); return; }

        _btnVerifyLookup.Enabled = false;
        try
        {
            var isHash = q.Length == 64 && q.All(Uri.IsHexDigit);
            var isSerial = q.StartsWith("CA-", StringComparison.OrdinalIgnoreCase) || q.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
            var res = await ContractApi.VerifyLookupAsync(
                isHash || isSerial ? null : q,
                isHash ? q : null,
                null,
                isSerial ? q : null);
            if (res != null) RenderResult(res);
        }
        catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        finally { if (!IsDisposed) _btnVerifyLookup.Enabled = true; }
    }

    private async Task VerifyFileAsync()
    {
        if (string.IsNullOrWhiteSpace(_loadedJsonContent)) return;
        _btnVerifyFile.Enabled = false;
        try
        {
            JsonElement envelope;
            try
            {
                envelope = JsonSerializer.Deserialize<JsonElement>(_loadedJsonContent);
            }
            catch (JsonException)
            {
                ShowInvalidFileBanner("File không đúng định dạng gói chứng từ hợp đồng số chuẩn (lỗi cú pháp JSON).");
                return;
            }
            if (envelope.ValueKind != JsonValueKind.Object)
            {
                ShowInvalidFileBanner("File không đúng định dạng gói chứng từ hợp đồng số chuẩn (JSON phải là đối tượng).");
                return;
            }
            var res = await ContractApi.VerifyOfflineAsync(envelope);
            if (res != null) RenderResult(res);
        }
        catch (Exception ex)
        {
            ShowInvalidFileBanner("File không đúng định dạng gói chứng từ hợp đồng số chuẩn: " + ex.Message);
        }
        finally { if (!IsDisposed) _btnVerifyFile.Enabled = true; }
    }

    private void ShowInvalidFileBanner(string message)
    {
        _bannerPanel.BackColor = Color.FromArgb(254, 242, 242);
        _lblVerdict.ForeColor = ThemeHelper.Danger;
        _lblVerdict.Text = "✖ TỪ CHỐI GIÁM ĐỊNH: " + message;
        _lblIntegrity.Text = "Toàn vẹn SHA-256: Không thể xác thực do file đầu vào không hợp lệ.";
        _txtContractContent.Text = "";
        _gridSigners.DataSource = null;
        _gridLogs.DataSource = null;
    }

    private void RenderResult(VerifyResponseDto res)
    {
        bool ok = res.IsValid;
        _bannerPanel.BackColor = ok ? Color.FromArgb(240, 253, 244) : Color.FromArgb(254, 242, 242);
        _lblVerdict.ForeColor = ok ? ThemeHelper.UserGreen.PrimaryText : ThemeHelper.Danger;
        var caNote = res.CaReachable == false ? " (Lưu ý: CA 5050 đang offline — hiển thị đối chiếu SHA-256 nội bộ)" : string.Empty;
        _lblVerdict.Text = (ok ? "✔ HỢP LỆ: " : "✖ CHƯA HỢP LỆ / CẢNH BÁO: ") + res.Verdict + caNote;

        var ic = res.IntegrityCheck;
        _lblIntegrity.Text = ic != null
            ? $"Toàn vẹn SHA-256: {(ic.Passed ? "Khớp" : "Không khớp")}  |  Hash gốc: {ic.ClaimedHash ?? "-"}  |  Chi tiết: {ic.Details}"
            : "Toàn vẹn SHA-256: —";

        _txtContractContent.Text = string.IsNullOrWhiteSpace(res.ContractContent)
            ? "(Không có nội dung điều khoản đính kèm trong kết quả giám định)"
            : res.ContractContent.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);

        var signers = res.Signers ?? new();
        _gridSigners.DataSource = signers.Select(s => new
        {
            VaiTro = s.RoleLabel,
            HoTen = s.FullName ?? "-",
            Email = s.Email ?? "-",
            SerialChungThu = s.CertSerial ?? "Chưa ký",
            NhaCungCapCA = s.CaIssuer ?? "Homely Root CA",
            ThoiGianKy = ContractUi.FormatDateTime(s.SignedAt),
            TrangThai = s.CaValid == true ? "✔ Hợp lệ (CA)" : (s.IsSigned ? (s.Message ?? "Đã ký") : "Chưa ký")
        }).ToList();

        var logs = res.SignatureLogs ?? new();
        _gridLogs.DataSource = logs.Select(l => new
        {
            ThoiGian = ContractUi.FormatDateTime(l.SignedAt),
            HanhDong = l.Action,
            VaiTro = l.SignerRole,
            NguoiThucHien = l.SignerName ?? "-",
            SerialCA = l.CertSerial ?? "-",
            KetQua = l.IsValid == true ? "Hợp lệ" : (l.IsValid == false ? "Không hợp lệ" : "-"),
            ChiTiet = l.Details ?? "-"
        }).ToList();
    }
}
