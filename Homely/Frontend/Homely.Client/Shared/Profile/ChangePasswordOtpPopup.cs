using System.Text.RegularExpressions;
using Homely.Client.Shared.Auth;
using Homely.Client.Shared.UI;

namespace Homely.Client.Shared.Profile;

/// <summary>
/// Popup "Đổi mật khẩu (Xác thực OTP)" dùng chung Admin/User.
/// Luồng: nhập mật khẩu hiện tại -> "Gửi mã OTP" (đếm ngược 60s) -> nhập OTP + mật khẩu mới -> "Xác nhận đổi mật khẩu".
/// </summary>
public sealed class ChangePasswordOtpPopup : Form
{
    private const int ResendSeconds = 60;

    private readonly ThemePalette _palette;
    private readonly string _accountEmail;
    private readonly TextBox _txtOld = NewPassword();
    private readonly TextBox _txtNew = NewPassword();
    private readonly TextBox _txtConfirm = NewPassword();
    private readonly TextBox _txtOtp = new() { MaxLength = 6, Font = new Font("Segoe UI", 12F, FontStyle.Bold), TextAlign = HorizontalAlignment.Center, Width = 150 };
    private readonly CheckBox _chkShow = new() { Text = "Hiện mật khẩu", AutoSize = true, Font = HomelyUi.FontBody, UseMnemonic = false };
    private readonly Button _btnSendOtp;
    private readonly Button _btnConfirm;
    private readonly Label _lblEmailInfo;
    private readonly Label _lblStrength;
    private readonly Label _lblMatch;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private int _countdown;
    private bool _otpSent;

    public ChangePasswordOtpPopup(ThemePalette palette, string? accountEmail)
    {
        _palette = palette;
        _accountEmail = string.IsNullOrWhiteSpace(accountEmail) ? AuthSession.Email : accountEmail.Trim();

        Text = "Đổi mật khẩu (Xác thực OTP)";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(520, 610);
        BackColor = Color.White;
        Font = HomelyUi.FontBody;
        AutoScroll = true;

        var header = new Panel { Dock = DockStyle.Top, Height = 70, BackColor = _palette.Primary };
        var lblTitle = ProfileUi.MakeLabel("Đổi mật khẩu", new Font("Segoe UI", 14F, FontStyle.Bold), Color.White);
        lblTitle.Location = new Point(24, 10);
        var lblSub = ProfileUi.MakeLabel("Xác thực bằng mã OTP 6 số gửi qua email tài khoản.", HomelyUi.FontSubtitle, Color.FromArgb(235, 245, 255));
        lblSub.Location = new Point(26, 42);
        header.Controls.Add(lblTitle);
        header.Controls.Add(lblSub);

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            Padding = new Padding(24, 16, 24, 12),
            AutoScroll = true
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void AddRow(Control c, int bottom = 4)
        {
            c.Margin = new Padding(0, 0, 0, bottom);
            body.RowCount++;
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.Controls.Add(c, 0, body.RowCount - 1);
        }

        AddRow(Caption("Mật khẩu hiện tại"));
        _txtOld.Dock = DockStyle.Fill;
        AddRow(_txtOld, 12);

        AddRow(Caption("Mật khẩu mới"));
        _txtNew.Dock = DockStyle.Fill;
        AddRow(_txtNew, 2);
        _lblStrength = ProfileUi.MakeLabel("Tối thiểu 8 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt.", new Font("Segoe UI", 8.5F), ThemeHelper.TextMuted);
        _lblStrength.MaximumSize = new Size(460, 0);
        AddRow(_lblStrength, 10);

        AddRow(Caption("Xác nhận mật khẩu mới"));
        _txtConfirm.Dock = DockStyle.Fill;
        AddRow(_txtConfirm, 2);
        _lblMatch = ProfileUi.MakeLabel(" ", new Font("Segoe UI", 8.5F), ThemeHelper.TextMuted);
        AddRow(_lblMatch, 4);
        AddRow(_chkShow, 14);

        AddRow(Caption("Mã OTP (6 số)"));
        var otpRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
        _txtOtp.Margin = new Padding(0, 0, 10, 0);
        _btnSendOtp = HomelyUi.MakeOutlineButton("Gửi mã OTP", 150, 32);
        _btnSendOtp.ForeColor = _palette.Primary;
        _btnSendOtp.FlatAppearance.BorderColor = _palette.Primary;
        _btnSendOtp.Margin = new Padding(0);
        otpRow.Controls.Add(_txtOtp);
        otpRow.Controls.Add(_btnSendOtp);
        AddRow(otpRow, 6);

        _lblEmailInfo = ProfileUi.MakeLabel($"Mã OTP sẽ được gửi tới: {(_accountEmail.Length > 0 ? _accountEmail : "(email tài khoản)")}", new Font("Segoe UI", 8.5F), ThemeHelper.TextMuted);
        _lblEmailInfo.MaximumSize = new Size(460, 0);
        AddRow(_lblEmailInfo, 4);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 64, Padding = new Padding(24, 14, 24, 14) };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeHelper.Border);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };
        _btnConfirm = HomelyUi.MakePrimaryButton("Xác nhận đổi mật khẩu", _palette, 200, 36);
        _btnConfirm.Dock = DockStyle.Right;
        var btnCancel = HomelyUi.MakeOutlineButton("Hủy", 90, 36);
        btnCancel.Dock = DockStyle.Right;
        btnCancel.Click += (_, _) => Close();
        footer.Controls.Add(btnCancel);
        footer.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 10 });
        footer.Controls.Add(_btnConfirm);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(header);
        CancelButton = btnCancel;

        // Events
        _chkShow.CheckedChanged += (_, _) =>
        {
            var show = _chkShow.Checked;
            _txtOld.UseSystemPasswordChar = _txtNew.UseSystemPasswordChar = _txtConfirm.UseSystemPasswordChar = !show;
        };
        _txtOtp.KeyPress += (_, e) => { if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true; };
        _txtNew.TextChanged += (_, _) => { UpdateStrength(); UpdateMatch(); };
        _txtConfirm.TextChanged += (_, _) => UpdateMatch();
        _btnSendOtp.Click += async (_, _) => await SendOtpAsync();
        _btnConfirm.Click += async (_, _) => await ConfirmAsync();
        _timer.Tick += (_, _) => TickCountdown();
        FormClosed += (_, _) => _timer.Stop();
    }

    private static TextBox NewPassword() => new() { UseSystemPasswordChar = true, MaxLength = 128, Font = new Font("Segoe UI", 10.5F) };

    private static Label Caption(string text) => ProfileUi.MakeLabel(text, HomelyUi.FontBodyBold, ThemeHelper.TextPrimary);

    // ======================================================================
    // Validation
    // ======================================================================
    private static List<string> PasswordProblems(string pw)
    {
        var errors = new List<string>();
        if (pw.Length < 8) errors.Add("tối thiểu 8 ký tự");
        if (!Regex.IsMatch(pw, "[A-Z]")) errors.Add("chữ hoa");
        if (!Regex.IsMatch(pw, "[a-z]")) errors.Add("chữ thường");
        if (!Regex.IsMatch(pw, @"\d")) errors.Add("chữ số");
        if (!Regex.IsMatch(pw, "[^A-Za-z0-9]")) errors.Add("ký tự đặc biệt");
        return errors;
    }

    private void UpdateStrength()
    {
        var pw = _txtNew.Text;
        if (pw.Length == 0)
        {
            _lblStrength.Text = "Tối thiểu 8 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt.";
            _lblStrength.ForeColor = ThemeHelper.TextMuted;
            return;
        }
        var problems = PasswordProblems(pw);
        if (problems.Count == 0)
        {
            _lblStrength.Text = "✔ Mật khẩu mạnh.";
            _lblStrength.ForeColor = _palette.Primary;
        }
        else
        {
            _lblStrength.Text = "Còn thiếu: " + string.Join(", ", problems) + ".";
            _lblStrength.ForeColor = ThemeHelper.Warning;
        }
    }

    private void UpdateMatch()
    {
        if (_txtConfirm.Text.Length == 0) { _lblMatch.Text = " "; return; }
        var ok = _txtConfirm.Text == _txtNew.Text;
        _lblMatch.Text = ok ? "✔ Mật khẩu xác nhận khớp." : "✖ Mật khẩu xác nhận chưa khớp.";
        _lblMatch.ForeColor = ok ? _palette.Primary : ThemeHelper.Danger;
    }

    // ======================================================================
    // OTP
    // ======================================================================
    private async Task SendOtpAsync()
    {
        if (string.IsNullOrEmpty(_txtOld.Text))
        {
            HomelyUi.ShowError("Vui lòng nhập mật khẩu hiện tại trước khi gửi mã OTP.");
            _txtOld.Focus();
            return;
        }

        _btnSendOtp.Enabled = false;
        _btnSendOtp.Text = "Đang gửi...";
        try
        {
            var res = await ProfileApi.RequestChangePasswordOtpAsync(_txtOld.Text);
            _otpSent = true;
            var email = res?.Email ?? _accountEmail;
            if (res?.EmailSent == true)
            {
                _lblEmailInfo.Text = $"✔ Đã gửi mã OTP tới: {email} (hiệu lực {Math.Max(1, (res.ExpiresInSeconds) / 60)} phút).";
                _lblEmailInfo.ForeColor = _palette.Primary;
            }
            else
            {
                _lblEmailInfo.Text = $"Email nhận mã: {email}. {res?.Message}";
                _lblEmailInfo.ForeColor = ThemeHelper.Warning;
            }

            if (!string.IsNullOrWhiteSpace(res?.DebugOtp))
            {
                _txtOtp.Text = res.DebugOtp;
                HomelyUi.ShowInfo($"{res.Message}\n\nMã OTP (chế độ test): {res.DebugOtp}", "OTP chế độ test");
            }

            StartCountdown(res?.ResendAfterSeconds > 0 ? res.ResendAfterSeconds : ResendSeconds);
            _txtOtp.Focus();
        }
        catch (Exception ex)
        {
            _btnSendOtp.Enabled = true;
            _btnSendOtp.Text = "Gửi mã OTP";
            HomelyUi.ShowError(ex.Message, "Không gửi được mã OTP");
        }
    }

    private void StartCountdown(int seconds)
    {
        _countdown = seconds;
        _btnSendOtp.Enabled = false;
        _btnSendOtp.Text = $"Gửi lại ({_countdown}s)";
        _timer.Start();
    }

    private void TickCountdown()
    {
        _countdown--;
        if (_countdown <= 0)
        {
            _timer.Stop();
            _btnSendOtp.Enabled = true;
            _btnSendOtp.Text = "Gửi lại mã OTP";
            return;
        }
        _btnSendOtp.Text = $"Gửi lại ({_countdown}s)";
    }

    private async Task ConfirmAsync()
    {
        var oldPw = _txtOld.Text;
        var newPw = _txtNew.Text;
        var otp = _txtOtp.Text.Trim();

        if (string.IsNullOrEmpty(oldPw)) { HomelyUi.ShowError("Vui lòng nhập mật khẩu hiện tại."); _txtOld.Focus(); return; }
        var problems = PasswordProblems(newPw);
        if (problems.Count > 0) { HomelyUi.ShowError("Mật khẩu mới chưa đủ mạnh. Còn thiếu: " + string.Join(", ", problems) + "."); _txtNew.Focus(); return; }
        if (newPw == oldPw) { HomelyUi.ShowError("Mật khẩu mới phải khác mật khẩu hiện tại."); _txtNew.Focus(); return; }
        if (newPw != _txtConfirm.Text) { HomelyUi.ShowError("Mật khẩu xác nhận không khớp."); _txtConfirm.Focus(); return; }
        if (!_otpSent && otp.Length == 0) { HomelyUi.ShowError("Vui lòng bấm \"Gửi mã OTP\" để nhận mã xác thực qua email."); return; }
        if (!Regex.IsMatch(otp, @"^\d{6}$")) { HomelyUi.ShowError("Mã OTP phải gồm đúng 6 chữ số."); _txtOtp.Focus(); return; }

        _btnConfirm.Enabled = false;
        var oldText = _btnConfirm.Text;
        _btnConfirm.Text = "Đang xử lý...";
        try
        {
            var res = await ProfileApi.ConfirmChangePasswordAsync(oldPw, newPw, otp);
            if (!string.IsNullOrWhiteSpace(res?.AccessToken))
            {
                // Backend đã thu hồi token cũ -> cập nhật phiên mới để không bị đăng xuất.
                AuthSession.UpdateTokens(res.AccessToken!, res.RefreshToken ?? string.Empty);
            }
            _timer.Stop();
            HomelyUi.ShowInfo(res?.Message ?? "Đổi mật khẩu thành công.");
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            HomelyUi.ShowError(ex.Message, "Đổi mật khẩu thất bại");
        }
        finally
        {
            if (!IsDisposed)
            {
                _btnConfirm.Enabled = true;
                _btnConfirm.Text = oldText;
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
