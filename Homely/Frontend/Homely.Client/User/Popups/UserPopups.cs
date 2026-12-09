using Homely.Client.Shared.UI;
using Homely.Client.User.Api;
using Homely.Client.User.Dtos;

namespace Homely.Client.User.Popups;

public sealed class VietQrPaymentDialog : Form
{
    private readonly Label _lblLeftAmount = new();
    private readonly PictureBox _picQr = new();
    private readonly Label _lblInvHeader = new();
    private readonly Label _lblInvMeta = new();
    private readonly Label _lblInvTotals = new();
    private readonly Label _lblRemaining = new();
    private readonly NumericUpDown _numAmount = new() { Minimum = 1000, Maximum = 1000000000, Increment = 1000, ThousandsSeparator = true };
    private readonly Label _lblStatus = new();
    private readonly TextBox _txtCode = new() { ReadOnly = true };
    private readonly Label _lblBankInfo = new();
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 3000 };

    private readonly long _invoiceId;
    private decimal _remainingAmount;
    private string _currentPaymentCode = string.Empty;

    public VietQrPaymentDialog(long invoiceId, string invoiceCode, decimal amount)
    {
        _invoiceId = invoiceId;
        _remainingAmount = amount;
        Text = "Thanh toán VietQR";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(740, 520);
        BackColor = ThemeHelper.PageBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        // Top Header matching Screenshot 2
        var header = new Panel { Dock = DockStyle.Top, Height = 86, BackColor = Color.White, Padding = new Padding(20, 12, 20, 10) };
        header.Controls.Add(new Label { Text = "THANH TOÁN VIETQR", Font = new Font("Segoe UI", 16F, FontStyle.Bold), ForeColor = ThemeHelper.UserGreen.Primary, Location = new Point(20, 10), AutoSize = true, UseMnemonic = false });
        header.Controls.Add(new Label { Text = "CHUYỂN KHOẢN ĐÚNG NỘI DUNG VÀ SỐ TIỀN", Font = HomelyUi.FontBodyBold, ForeColor = ThemeHelper.UserGreen.PrimaryText, Location = new Point(20, 42), AutoSize = true, UseMnemonic = false });
        header.Controls.Add(new Label { Text = "Hệ thống tự động xác nhận hóa đơn ngay khi nhận biến động số dư từ SePay.", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Location = new Point(20, 62), AutoSize = true, UseMnemonic = false });

        // Left Card (Amount + QR PNG)
        var leftCard = HomelyUi.MakeCardPanel(new Padding(16));
        leftCard.Location = new Point(16, 102);
        leftCard.Size = new Size(300, 344);

        _lblLeftAmount.Font = new Font("Segoe UI", 18F, FontStyle.Bold);
        _lblLeftAmount.ForeColor = ThemeHelper.UserGreen.Primary;
        _lblLeftAmount.Dock = DockStyle.Top;
        _lblLeftAmount.Height = 42;
        _lblLeftAmount.TextAlign = ContentAlignment.MiddleCenter;
        _lblLeftAmount.Text = HomelyUi.FormatVnd(amount);

        _picQr.Dock = DockStyle.Fill;
        _picQr.SizeMode = PictureBoxSizeMode.Zoom;
        leftCard.Controls.Add(_picQr);
        leftCard.Controls.Add(_lblLeftAmount);

        // Right Card (Details, custom amount, Generate QR, copy code, bank info)
        var rightCard = HomelyUi.MakeCardPanel(new Padding(18));
        rightCard.Location = new Point(328, 102);
        rightCard.Size = new Size(396, 344);

        _lblInvHeader.Font = HomelyUi.FontSection;
        _lblInvHeader.Location = new Point(18, 14);
        _lblInvHeader.AutoSize = true;
        _lblInvHeader.Text = invoiceCode;

        _lblInvMeta.Font = HomelyUi.FontSubtitle;
        _lblInvMeta.ForeColor = ThemeHelper.TextMuted;
        _lblInvMeta.Location = new Point(18, 38);
        _lblInvMeta.AutoSize = true;

        _lblInvTotals.Font = HomelyUi.FontSubtitle;
        _lblInvTotals.ForeColor = ThemeHelper.TextMuted;
        _lblInvTotals.Location = new Point(18, 56);
        _lblInvTotals.AutoSize = true;

        _lblRemaining.Font = new Font("Segoe UI", 13F, FontStyle.Bold);
        _lblRemaining.ForeColor = ThemeHelper.UserGreen.Primary;
        _lblRemaining.Location = new Point(18, 78);
        _lblRemaining.AutoSize = true;
        _lblRemaining.Text = $"Còn {HomelyUi.FormatVnd(amount)}";

        rightCard.Controls.Add(new Label { Text = "Số tiền thanh toán (VND)", Font = HomelyUi.FontSubtitle, ForeColor = ThemeHelper.TextMuted, Location = new Point(18, 110), AutoSize = true });
        _numAmount.Location = new Point(18, 130);
        _numAmount.Width = 175;
        _numAmount.Value = Math.Clamp(amount, 1000, 1000000000);

        var btnUseFull = HomelyUi.MakeOutlineButton("Dùng toàn bộ số dư", 170, 28);
        btnUseFull.AutoSize = true;
        btnUseFull.Location = new Point(202, 128);
        btnUseFull.Click += (_, _) => _numAmount.Value = Math.Clamp(_remainingAmount, 1000, 1000000000);

        var btnCreateQr = HomelyUi.MakePrimaryButton("Tạo QR VietQR", ThemeHelper.UserGreen, 145, 34);
        btnCreateQr.AutoSize = true;
        btnCreateQr.Location = new Point(18, 166);
        btnCreateQr.Click += async (_, _) => await GenerateQrAsync(_numAmount.Value);

        _lblStatus.Location = new Point(18, 212);
        _lblStatus.Size = new Size(360, 22);
        _lblStatus.Font = HomelyUi.FontSubtitle;
        _lblStatus.ForeColor = ThemeHelper.UserGreen.Primary;
        _lblStatus.Text = "Đang chờ thanh toán (tự động kiểm tra mỗi 3 giây)...";

        _txtCode.Location = new Point(18, 240);
        _txtCode.Width = 246;
        _txtCode.Font = HomelyUi.FontBodyBold;

        var btnCopy = HomelyUi.MakeOutlineButton("Sao chép mã", 108, 28);
        btnCopy.AutoSize = true;
        btnCopy.Location = new Point(272, 238);
        btnCopy.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_txtCode.Text))
            {
                Clipboard.SetText(_txtCode.Text);
                HomelyUi.ShowInfo($"Đã sao chép mã chuyển khoản: {_txtCode.Text}");
            }
        };

        _lblBankInfo.Location = new Point(18, 286);
        _lblBankInfo.Size = new Size(360, 36);
        _lblBankInfo.Font = HomelyUi.FontSubtitle;
        _lblBankInfo.ForeColor = ThemeHelper.TextMuted;

        rightCard.Controls.AddRange(new Control[]
        {
            _lblInvHeader, _lblInvMeta, _lblInvTotals, _lblRemaining,
            _numAmount, btnUseFull, btnCreateQr, _lblStatus, _txtCode, btnCopy, _lblBankInfo
        });

        // Bottom buttons matching Screenshot 2
        var btnCheckNow = HomelyUi.MakeOutlineButton("Kiểm tra ngay", 120, 32);
        var btnHistory = HomelyUi.MakeOutlineButton("Xem lịch sử", 110, 32);
        var btnClose = HomelyUi.MakeOutlineButton("Đóng", 86, 32);
        foreach (Button b in new[] { btnCheckNow, btnHistory, btnClose }) b.AutoSize = true;

        btnCheckNow.Location = new Point(16, 464);
        btnHistory.Location = new Point(144, 464);
        btnClose.Location = new Point(264, 464);

        btnCheckNow.Click += async (_, _) => await PollStatusAsync(manual: true);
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
        btnClose.Click += (_, _) => Close();

        Controls.AddRange(new Control[] { leftCard, rightCard, btnCheckNow, btnHistory, btnClose, header });

        _pollTimer.Tick += async (_, _) => await PollStatusAsync(manual: false);
        Load += async (_, _) => await GenerateQrAsync(_remainingAmount);
        FormClosed += (_, _) => _pollTimer.Stop();
    }

    private async Task GenerateQrAsync(decimal requestedAmount)
    {
        _pollTimer.Stop();
        _lblStatus.ForeColor = ThemeHelper.UserGreen.Primary;
        _lblStatus.Text = "Đang tạo mã VietQR...";
        try
        {
            var res = await UserApi.StartVietQrPaymentAsync(_invoiceId, requestedAmount);
            if (res == null) return;

            _currentPaymentCode = res.PaymentCode;
            _remainingAmount = res.RemainingAmount;
            _lblLeftAmount.Text = HomelyUi.FormatVnd(requestedAmount);
            _lblInvHeader.Text = $"{res.InvoiceCode} · {res.RoomCode}";
            _lblInvMeta.Text = $"Kỳ {res.BillingPeriod} · Hạn {res.DueDate}";
            _lblInvTotals.Text = $"Tổng {HomelyUi.FormatVnd(res.TotalAmount)} · Đã thu {HomelyUi.FormatVnd(res.PaidAmount)}";
            _lblRemaining.Text = $"Còn {HomelyUi.FormatVnd(res.RemainingAmount)}";
            _txtCode.Text = res.PaymentCode;
            _lblBankInfo.Text = $"{res.BankId} · STK {res.BankAccountNo} · {res.BankAccountName}";

            var pngBytes = await UserApi.DownloadQrPngAsync(res.QrUrl);
            using var ms = new MemoryStream(pngBytes);
            _picQr.Image?.Dispose();
            _picQr.Image = Image.FromStream(ms);

            _lblStatus.Text = "Đang chờ thanh toán (tự động kiểm tra mỗi 3 giây)...";
            _pollTimer.Start();
        }
        catch (Exception ex)
        {
            _lblStatus.ForeColor = ThemeHelper.Danger;
            _lblStatus.Text = ex.Message;
        }
    }

    private async Task PollStatusAsync(bool manual)
    {
        if (string.IsNullOrWhiteSpace(_currentPaymentCode)) return;
        try
        {
            var st = await UserApi.GetPaymentStatusByCodeAsync(_currentPaymentCode);
            if (st != null && string.Equals(st.Status, "PAID", StringComparison.OrdinalIgnoreCase))
            {
                _pollTimer.Stop();
                _lblStatus.Text = "Thanh toán thành công!";
                HomelyUi.ShowInfo("Đã xác nhận thanh toán thành công qua SePay.");
                DialogResult = DialogResult.OK;
                Close();
            }
            else if (manual)
            {
                HomelyUi.ShowInfo("Chưa nhận được biến động số dư từ SePay cho mã này.");
            }
        }
        catch (Exception ex)
        {
            if (manual) HomelyUi.ShowError(ex.Message);
        }
    }
}

public sealed class UserPaymentHistoryDialog : Form
{
    public UserPaymentHistoryDialog(List<UserPaymentHistoryDto> items)
    {
        Text = "Lịch sử thanh toán của tôi";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(680, 380);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        var grid = new DataGridView { Location = new Point(16, 16), Size = new Size(644, 300) };
        HomelyUi.StyleGrid(grid, ThemeHelper.UserGreen);
        grid.DataSource = items.Select(x => new
        {
            MaCK = x.Reference,
            HoaDon = x.InvoiceCode,
            PhuongThuc = x.Provider,
            SoTien = HomelyUi.FormatVnd(x.ExpectedAmount),
            TrangThai = x.Status,
            Ngay = x.CreatedAt
        }).ToList();

        var btnClose = HomelyUi.MakeOutlineButton("Đóng", 90, 32);
        btnClose.AutoSize = true;
        btnClose.Location = new Point(570, 330);
        btnClose.Click += (_, _) => Close();
        Controls.AddRange(new Control[] { grid, btnClose });
    }
}

public sealed class UserFeedbackDialog : Form
{
    private readonly TextBox _txtRoom = new() { Text = "A101" };
    private readonly TextBox _txtTitle = new();
    private readonly TextBox _txtDesc = new() { Multiline = true, Height = 100 };

    public UserFeedbackDialog()
    {
        Text = "Gửi phản ánh / kiến nghị";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(420, 330);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        Controls.Add(new Label { Text = "Mã phòng *", Font = HomelyUi.FontBodyBold, Location = new Point(24, 20), AutoSize = true });
        _txtRoom.Location = new Point(24, 42);
        _txtRoom.Width = 368;

        Controls.Add(new Label { Text = "Tiêu đề *", Font = HomelyUi.FontBodyBold, Location = new Point(24, 78), AutoSize = true });
        _txtTitle.Location = new Point(24, 100);
        _txtTitle.Width = 368;

        Controls.Add(new Label { Text = "Nội dung chi tiết *", Font = HomelyUi.FontBodyBold, Location = new Point(24, 136), AutoSize = true });
        _txtDesc.Location = new Point(24, 158);
        _txtDesc.Width = 368;

        var btnSend = HomelyUi.MakePrimaryButton("Gửi phản ánh", ThemeHelper.UserGreen, 368, 36);
        btnSend.Location = new Point(24, 274);
        btnSend.Click += async (_, _) =>
        {
            try
            {
                await UserApi.SendFeedbackAsync(_txtTitle.Text.Trim(), _txtDesc.Text.Trim(), _txtRoom.Text.Trim());
                HomelyUi.ShowInfo("Đã gửi phản ánh tới Ban Quản Lý.");
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        Controls.AddRange(new Control[] { _txtRoom, _txtTitle, _txtDesc, btnSend });
    }
}

public sealed class UserChangePasswordDialog : Form
{
    private readonly TextBox _txtCurrent = new() { UseSystemPasswordChar = true };
    private readonly TextBox _txtNew = new() { UseSystemPasswordChar = true };
    private readonly TextBox _txtConfirm = new() { UseSystemPasswordChar = true };

    public UserChangePasswordDialog()
    {
        Text = "Đổi mật khẩu";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(380, 280);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        Controls.Add(new Label { Text = "Mật khẩu hiện tại", Font = HomelyUi.FontBodyBold, Location = new Point(24, 20), AutoSize = true });
        _txtCurrent.Location = new Point(24, 42);
        _txtCurrent.Width = 328;

        Controls.Add(new Label { Text = "Mật khẩu mới (>= 6 ký tự)", Font = HomelyUi.FontBodyBold, Location = new Point(24, 80), AutoSize = true });
        _txtNew.Location = new Point(24, 102);
        _txtNew.Width = 328;

        Controls.Add(new Label { Text = "Nhập lại mật khẩu mới", Font = HomelyUi.FontBodyBold, Location = new Point(24, 140), AutoSize = true });
        _txtConfirm.Location = new Point(24, 162);
        _txtConfirm.Width = 328;

        var btnSave = HomelyUi.MakePrimaryButton("Cập nhật mật khẩu", ThemeHelper.UserGreen, 328, 36);
        btnSave.Location = new Point(24, 214);
        btnSave.Click += async (_, _) =>
        {
            if (_txtNew.Text != _txtConfirm.Text)
            {
                HomelyUi.ShowError("Mật khẩu xác nhận không khớp.");
                return;
            }
            try
            {
                await UserApi.ChangePasswordAsync(_txtCurrent.Text, _txtNew.Text);
                HomelyUi.ShowInfo("Đổi mật khẩu thành công.");
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { HomelyUi.ShowError(ex.Message); }
        };
        Controls.AddRange(new Control[] { _txtCurrent, _txtNew, _txtConfirm, btnSave });
    }
}
