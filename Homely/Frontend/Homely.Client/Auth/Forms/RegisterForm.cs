using System.Text.RegularExpressions;
using Homely.Client.Auth.Api;
using Homely.Client.Auth.Dtos;
using Homely.Client.Shared.UI;

namespace Homely.Client.Auth.Forms;

public sealed class RegisterForm : Form
{
    private readonly TextBox _txtUsername = new() { PlaceholderText = "VD: nguyenvanan" };
    private readonly TextBox _txtFullName = new() { PlaceholderText = "VD: Nguyễn Văn An" };
    private readonly TextBox _txtEmail = new() { PlaceholderText = "VD: user@gmail.com" };
    private readonly TextBox _txtPhone = new() { PlaceholderText = "VD: 0901234567" };
    private readonly TextBox _txtCccd = new() { MaxLength = 12, PlaceholderText = "12 chữ số CCCD" };
    private readonly TextBox _txtPassword = new();
    private readonly TextBox _txtConfirm = new();
    private readonly Label _lblPwHint;
    private readonly Button _btnSubmit;

    public RegisterForm()
    {
        Text = "Homely — Đăng ký tài khoản cư dân";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(456, 530);
        BackColor = ThemeHelper.CardBg;
        AutoScaleMode = AutoScaleMode.Dpi;

        var header = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = ThemeHelper.AuthRed.Primary, Padding = new Padding(20, 14, 20, 12) };
        header.Controls.Add(new Label { Text = "Đăng ký tài khoản mới (Xác thực OTP & CA)", Font = HomelyUi.FontSection, ForeColor = Color.White, Dock = DockStyle.Fill, UseMnemonic = false });

        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        int y = 14;
        AddField(body, "Tên đăng nhập (Username) *", _txtUsername, ref y);
        AddField(body, "Họ và tên *", _txtFullName, ref y);
        AddField(body, "Email (bắt buộc có '@') *", _txtEmail, ref y);
        AddField(body, "Số điện thoại (10–11 số) *", _txtPhone, ref y);
        AddField(body, "Số CCCD (đúng 12 số) *", _txtCccd, ref y);
        AddField(body, "Mật khẩu mạnh *", _txtPassword, ref y, isPassword: true);

        _lblPwHint = new Label
        {
            Text = "Yêu cầu: ≥ 8 ký tự, gồm chữ HOA, chữ thường, chữ số và ký tự đặc biệt.",
            Font = new Font("Segoe UI", 8.2F),
            ForeColor = ThemeHelper.TextMuted,
            Location = new Point(28, y - 6),
            MaximumSize = new Size(384, 0),
            AutoSize = true,
            UseMnemonic = false
        };
        body.Controls.Add(_lblPwHint);
        y += 28;

        AddField(body, "Nhập lại mật khẩu *", _txtConfirm, ref y, isPassword: true);

        _btnSubmit = HomelyUi.MakePrimaryButton("Gửi OTP & Đăng ký", ThemeHelper.AuthRed, 384, 38);
        _btnSubmit.Location = new Point(28, y + 4);
        _btnSubmit.Click += async (_, _) => await SubmitAsync();
        body.Controls.Add(_btnSubmit);

        Controls.Add(body);
        Controls.Add(header);
        AcceptButton = _btnSubmit;
    }

    private static void AddField(Control parent, string label, TextBox tb, ref int y, bool isPassword = false)
    {
        parent.Controls.Add(new Label { Text = label, Font = HomelyUi.FontBodyBold, Location = new Point(28, y), AutoSize = true, UseMnemonic = false });
        tb.Location = new Point(28, y + 20);
        tb.Size = new Size(384, 26);
        tb.Font = HomelyUi.FontBody;
        if (isPassword) tb.UseSystemPasswordChar = true;
        parent.Controls.Add(tb);
        y += 54;
    }

    private static string? ValidateStrongPassword(string pw)
    {
        if (pw.Length < 8) return "Mật khẩu phải có ít nhất 8 ký tự.";
        if (!Regex.IsMatch(pw, "[A-Z]")) return "Mật khẩu phải có ít nhất 1 chữ viết hoa (A-Z).";
        if (!Regex.IsMatch(pw, "[a-z]")) return "Mật khẩu phải có ít nhất 1 chữ viết thường (a-z).";
        if (!Regex.IsMatch(pw, "[0-9]")) return "Mật khẩu phải có ít nhất 1 chữ số (0-9).";
        if (!Regex.IsMatch(pw, @"[^A-Za-z0-9\s]")) return "Mật khẩu phải có ít nhất 1 ký tự đặc biệt (VD: !@#$%^&*).";
        return null;
    }

    private async Task SubmitAsync()
    {
        var username = _txtUsername.Text.Trim();
        var fullName = _txtFullName.Text.Trim();
        var email = _txtEmail.Text.Trim();
        var phone = _txtPhone.Text.Trim();
        var cccd = _txtCccd.Text.Trim();
        var pw = _txtPassword.Text;

        if (!Regex.IsMatch(username, @"^[A-Za-z0-9._-]{3,100}$"))
        {
            HomelyUi.ShowError("Tên đăng nhập phải từ 3–100 ký tự (chỉ gồm chữ, số, '.', '_', '-').");
            return;
        }
        if (fullName.Length < 2)
        {
            HomelyUi.ShowError("Vui lòng nhập đầy đủ Họ và tên.");
            return;
        }
        if (!email.Contains('@') || !Regex.IsMatch(email, @"^[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}$"))
        {
            HomelyUi.ShowError("Email không hợp lệ (bắt buộc chứa '@' và đúng định dạng email).");
            return;
        }
        if (!Regex.IsMatch(phone, @"^0\d{9,10}$"))
        {
            HomelyUi.ShowError("Số điện thoại không hợp lệ (bắt đầu bằng 0, gồm 10–11 chữ số).");
            return;
        }
        if (!Regex.IsMatch(cccd, @"^\d{12}$"))
        {
            HomelyUi.ShowError("Số CCCD phải gồm đúng 12 chữ số.");
            return;
        }
        var pwErr = ValidateStrongPassword(pw);
        if (pwErr != null)
        {
            HomelyUi.ShowError(pwErr);
            return;
        }
        if (pw != _txtConfirm.Text)
        {
            HomelyUi.ShowError("Mật khẩu nhập lại không khớp.");
            return;
        }

        _btnSubmit.Enabled = false;
        _btnSubmit.Text = "Đang gửi OTP từ CA...";
        try
        {
            var res = await AuthApi.RegisterAsync(new RegisterRequest
            {
                Username = username,
                FullName = fullName,
                Email = email,
                Phone = phone,
                Cccd = cccd,
                Password = pw,
                Role = "USER"
            });
            if (res == null) return;

            using var otpDlg = new OtpVerificationDialog(
                ThemeHelper.AuthRed,
                "Xác thực OTP Đăng ký (CA 5050)",
                "CA Server (5050) đã gửi 1 mã OTP duy nhất để xác thực danh tính và cấp chứng thư số.",
                res.Email ?? email,
                async otp =>
                {
                    await AuthApi.VerifyRegisterOtpAsync(res.UserId, otp);
                },
                async () =>
                {
                    var again = await AuthApi.ResendRegisterOtpAsync(res.UserId);
                    return new OtpResendResult
                    {
                        ExpiresInSeconds = again?.ExpiresInSeconds > 0 ? again.ExpiresInSeconds : 300,
                        ResendAfterSeconds = again?.ResendAfterSeconds > 0 ? again.ResendAfterSeconds : 60,
                        Message = again?.Message,
                        DebugOtp = again?.DebugOtp
                    };
                },
                res.ExpiresInSeconds > 0 ? res.ExpiresInSeconds : 300,
                res.ResendAfterSeconds > 0 ? res.ResendAfterSeconds : 60,
                res.DebugOtp);

            if (otpDlg.ShowDialog(this) == DialogResult.OK)
            {
                HomelyUi.ShowInfo("Đăng ký thành công! Tài khoản đã được kích hoạt và cấp chứng thư số CA.");
                DialogResult = DialogResult.OK;
                Close();
            }
        }
        catch (Exception ex)
        {
            HomelyUi.ShowError(ex.Message);
        }
        finally
        {
            if (!IsDisposed)
            {
                _btnSubmit.Enabled = true;
                _btnSubmit.Text = "Gửi OTP & Đăng ký";
            }
        }
    }
}
